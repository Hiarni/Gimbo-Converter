using System.Diagnostics;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Media;

public sealed record ProgressInfo(
    double Fraction,
    double PositionSeconds,
    double DurationSeconds,
    double Fps,
    double Speed,
    long SizeBytes,
    double BitrateKbit,
    double ElapsedSeconds,
    double EtaSeconds,
    double EstimatedFinalBytes,
    bool Final)
{
    /// <summary>Anteil der ganzen Datei (0…1), wenn sie aus mehreren ffmpeg-Läufen besteht (Testmodus: ein Ausschnitt je Wert).
    /// -1: unbekannt, dann gilt <see cref="Fraction"/> der laufenden Stufe.</summary>
    public double FileFraction { get; init; } = -1;

    /// <summary>
    /// Der Block zeigt Fortschritt: frame, out_time_us oder total_size hat sich seit dem letzten Block geändert (oder progress=end).
    /// ffmpeg ab 7 schreibt den Block jede Sekunde auch dann, wenn Lesen oder Schreiben (NAS) hängt; nur solche Blöcke sind
    /// ein Lebenszeichen für die Stall-Wächter.
    /// </summary>
    public bool Advanced { get; init; } = true;
}

public sealed class RunOptions
{
    public double DurationSeconds { get; init; }
    public double SourceFps { get; init; }

    public long SourceBytes { get; init; }
    public int EarlyAbortPercent { get; init; }
    public int EarlyAbortFromPercent { get; init; } = 10;

    // Bytes, die nicht mit der Laufzeit wachsen: übernommene MKV-Anhänge (Schriften, siehe EncodePlan.AttachmentBytes), die
    // gleich am Anfang im Kopf stehen. Mit -attach angehängte Dateien (Titelbilder) zählt FfmpegRun selbst dazu.
    // Die Prognose rechnet (Größe − fest) / Anteil + fest, sonst vervielfachte sie den Kopf.
    public long FixedBytes { get; init; }

    public ProcessPriorityClass Priority { get; init; } = ProcessPriorityClass.Normal;

    // Stall-Wächter: kommt so lange (ohne Pause gerechnet) kein Fortschrittsblock mit neuem Stand (frame, out_time_us oder
    // total_size geändert; gleichbleibende Blöcke schreibt ffmpeg ab 7 auch bei hängendem NAS) und ändert sich StallWatchFile nicht
    // (Länge, Schreibzeit; +faststart schreibt am Ende ohne Meldung um), wird ffmpeg samt Unterprozessen beendet. null = aus.
    public TimeSpan? StallTimeout { get; init; }
    public string? StallWatchFile { get; init; }
}

public sealed record RunResult(int ExitCode, bool Aborted, string AbortMessage, bool Cancelled, IReadOnlyList<string> ErrorLines)
{
    public bool Success => !Aborted && !Cancelled && !Stalled && ExitCode == 0;

    public bool Started { get; init; } = true;

    // Vom Stall-Wächter beendet; der Grund steht zusätzlich als letzte Zeile in ErrorLines.
    public bool Stalled { get; init; }
}

public sealed class FfmpegRun
{
    private readonly string _ffmpeg;
    private readonly IReadOnlyList<string> _args;
    private readonly RunOptions _opt;
    private Process? _proc;
    private volatile bool _paused;
    private readonly Stopwatch _sw = new();

    public double ActiveSeconds => (_sw.Elapsed - TimeSpan.FromTicks(Interlocked.Read(ref _sleptTicks))).TotalSeconds;
    private long _sleptTicks;

    public FfmpegRun(string ffmpegPath, IReadOnlyList<string> args, RunOptions options)
    {
        _ffmpeg = ffmpegPath;
        _args = args;
        _opt = options;
    }

    public bool IsPaused => _paused;

    private readonly object _pauseLock = new();
    private bool _started;
    private bool _pendingPause;

    public bool Pause()
    {
        lock (_pauseLock)
        {
            if (_paused || _pendingPause) return false;
            if (!_started) { _pendingPause = true; return true; }
            if (_proc is null) return false;
            _paused = Native.Suspend(_proc);
            if (_paused) _sw.Stop();
            return _paused;
        }
    }

    public bool Resume()
    {
        lock (_pauseLock)
        {
            if (_pendingPause) { _pendingPause = false; return true; }
            if (_proc is null || !_paused) return false;
            if (Native.Resume(_proc)) { _paused = false; _sw.Start(); }
            return !_paused;
        }
    }

    public async Task<RunResult> RunAsync(IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        // Fortschritt einmal pro Sekunde (Standard 0,5 s): halb so viele Aktualisierungen der Oberfläche, genau genug.
        var args = new List<string> { "-nostdin", "-v", "error", "-nostats", "-stats_period", "1", "-progress", "pipe:1" };
        args.AddRange(_args);
        var psi = ProcessRunner.CreateStartInfo(_ffmpeg, args);

        using var proc = new Process { StartInfo = psi };
        _proc = proc;
        try
        {
            proc.Start();
            Native.KillWithApp(proc);
            Native.SetPriority(proc, _opt.Priority);
        }
        catch (Exception ex)
        {
            return new RunResult(-1, false, "", false, [L.T("ffmpeg konnte nicht gestartet werden: ", "ffmpeg could not be started: ") + ex.Message]) { Started = false };
        }

        var errTask = Task.Run(() => ReadErrorLines(proc.StandardError));
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        _sw.Restart();
        lock (_pauseLock)
        {
            _started = true;
            if (_pendingPause)
            {
                _pendingPause = false;
                _paused = Native.Suspend(proc);
                if (_paused) _sw.Stop();
            }
        }
        var sw = _sw;
        var aborted = false;
        var abortMsg = "";
        var cancelled = false;

        using var reg = ct.Register(() =>
        {
            cancelled = true;
            if (_paused) Native.Resume(proc);
            ProcessRunner.TryKill(proc);
        });

        // Lebenszeichen in aktiver Laufzeit (die Stoppuhr steht während einer Pause): Ticks, damit Interlocked genügt.
        // Zählt nur ein Block mit neuem Stand (ProgressSign); nach einer Pause läuft die Uhr dort weiter, wo sie stand.
        long lastSign = 0;
        var sign = new ProgressSign();
        var fixedBytes = Math.Max(0, _opt.FixedBytes) + AttachedFileBytes(_args);
        var stalled = false;
        using var stallStop = new CancellationTokenSource();
        var stallWatch = _opt.StallTimeout is { } limit && limit > TimeSpan.Zero
            ? WatchStallAsync(limit, proc, () => Interlocked.Read(ref lastSign), () => stalled = true, stallStop.Token)
            : Task.CompletedTask;

        try
        {
            while (true)
            {
                var line = await proc.StandardOutput.ReadLineAsync(CancellationToken.None).ConfigureAwait(false);
                if (line is null) break;
                var k = line.IndexOf('=');
                if (k < 1) continue;
                var key = line[..k].Trim();
                values[key] = line[(k + 1)..].Trim();
                if (key != "progress") continue;

                var final = values[key] == "end";
                var advanced = sign.Next(values, final);
                if (advanced) Interlocked.Exchange(ref lastSign, sw.Elapsed.Ticks);
                var info = Compute(values, ActiveSeconds, final, _opt.DurationSeconds, _opt.SourceFps, fixedBytes) with { Advanced = advanced };
                progress?.Report(info);

                if (!final && _opt.EarlyAbortPercent > 0 && _opt.SourceBytes > 0
                    && info.Fraction >= _opt.EarlyAbortFromPercent / 100d && info.EstimatedFinalBytes > 0
                    && info.EstimatedFinalBytes > _opt.SourceBytes * (_opt.EarlyAbortPercent / 100d))
                {
                    aborted = true;
                    var pctText = (info.EstimatedFinalBytes * 100d / _opt.SourceBytes).ToString("N0", Fmt.De);
                    var atText = (info.Fraction * 100).ToString("N0", Fmt.De);
                    abortMsg = L.T($"Prognose {Fmt.Size(info.EstimatedFinalBytes)} = {pctText} % der Quelle bei {atText} % Fortschritt, Grenze {_opt.EarlyAbortPercent} %",
                                   $"Forecast {Fmt.Size(info.EstimatedFinalBytes)} = {pctText} % of the source at {atText} % progress, limit {_opt.EarlyAbortPercent} %");
                    ProcessRunner.TryKill(proc);
                    break;
                }
            }
            await proc.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            // Normal schon beendet; warf die Schleife (z. B. die Fortschrittsanzeige), sonst schriebe ffmpeg verwaist weiter.
            ProcessRunner.TryKill(proc);
            stallStop.Cancel();
            await stallWatch.ConfigureAwait(false);
            lock (_pauseLock)
            {
                _proc = null;
                _paused = false;
                _pendingPause = false;
            }
            _sw.Stop();
        }

        var errors = await errTask.ConfigureAwait(false);
        if (stalled && !cancelled && !aborted)
        {
            var minutes = _opt.StallTimeout!.Value.TotalMinutes;
            var span = minutes >= 1 ? minutes.ToString("0", Fmt.De) + " min" : _opt.StallTimeout.Value.TotalSeconds.ToString("0", Fmt.De) + " s";
            errors.Add(L.T($"ffmpeg zeigte {span} lang keinen Fortschritt und wurde beendet.", $"ffmpeg showed no progress for {span} and was stopped."));
            return new RunResult(proc.ExitCode == 0 ? -1 : proc.ExitCode, false, "", false, errors) { Stalled = true };
        }
        return new RunResult(proc.ExitCode, aborted, abortMsg, cancelled, errors);
    }

    public const int ErrorHead = 400, ErrorTail = 400, ErrorKeep = 200;

    /// <summary>Fehlerausgabe zeilenweise lesen, ohne alles im Speicher zu halten: eine beschädigte Datei kann beim Prüfen
    /// zig MB Fehlerzeilen liefern. Behalten werden die ersten und letzten Zeilen und dazwischen Lese- und Platzfehler
    /// (die entscheiden über das Ergebnis).</summary>
    public static List<string> ReadErrorLines(TextReader reader)
    {
        var head = new List<string>();
        var tail = new Queue<string>();
        var keep = new List<string>();
        var dropped = 0;
        while (reader.ReadLine() is { } line)
        {
            line = line.TrimEnd('\r');
            if (line.Trim().Length == 0) continue;
            if (head.Count < ErrorHead) { head.Add(line); continue; }
            tail.Enqueue(line);
            if (tail.Count <= ErrorTail) continue;
            var old = tail.Dequeue();
            if (keep.Count < ErrorKeep && (FfmpegErrors.IsReadError(old) || FfmpegErrors.IsDiskFull([old]))) keep.Add(old);
            else dropped++;
        }
        if (dropped > 0) keep.Add(L.T($"… {dropped.ToString("N0", Fmt.De)} weitere Meldungen ausgelassen …", $"… {dropped.ToString("N0", Fmt.De)} more messages omitted …"));
        return [.. head, .. keep, .. tail];
    }

    // Prüft alle paar Sekunden; die Zeit läuft nur, solange ffmpeg nicht angehalten ist (aktive Stoppuhr).
    private async Task WatchStallAsync(TimeSpan limit, Process proc, Func<long> lastSign, Action markStalled, CancellationToken stop)
    {
        var poll = TimeSpan.FromMilliseconds(Math.Clamp(limit.TotalMilliseconds / 4, 50, 5000));
        var seen = Jobs.FileReplace.Stamp(_opt.StallWatchFile ?? "");
        var fileSign = TimeSpan.Zero;
        var touched = DateTime.UtcNow;
        while (!stop.IsCancellationRequested)
        {
            var before = _sw.Elapsed;
            try { await Task.Delay(poll, stop).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            // Angehalten: die Zwischendatei frisch halten, sonst hielten Umbenennen und Duplikate sie nach einer Stunde für einen Rest.
            if (_paused && _opt.StallWatchFile is { Length: > 0 } watched && DateTime.UtcNow - touched > TimeSpan.FromMinutes(10))
            {
                touched = DateTime.UtcNow;
                try { File.SetLastWriteTimeUtc(watched, touched); } catch { }
            }
            var active = _sw.Elapsed;
            // Viel länger gewartet als geplant: der PC hat geschlafen (Deckel zu, Ruhezustand), die Uhr lief weiter. Neu anfangen,
            // sonst gälte ffmpeg beim Aufwachen als hängend, und Stunden an Kodierung wären verloren.
            if (active - before > poll + limit / 2)
            {
                fileSign = active;
                Interlocked.Add(ref _sleptTicks, (active - before - poll).Ticks);
            }
            var now = Jobs.FileReplace.Stamp(_opt.StallWatchFile ?? "");
            // Nur gültige Stände: ein NAS-Aussetzer meldet „fehlt“ (-1) oder einen Lesefehler (-2). Sonst hielte das Hin und Her
            // zwischen Aussetzer und echtem Stand ein Hängen ewig am Leben. Das erste Entstehen der Datei zählt weiter.
            if (now.Bytes >= 0 && now != seen) { seen = now; fileSign = active; }
            var last = TimeSpan.FromTicks(Math.Max(lastSign(), fileSign.Ticks));
            if (active - last <= limit) continue;
            markStalled();
            ProcessRunner.TryKill(proc);
            return;
        }
    }

    /// <summary>
    /// Merkt sich den Stand des letzten -progress-Blocks (frame, out_time_us, total_size). Next sagt, ob ein Block
    /// Fortschritt zeigt; der erste Block und progress=end zählen immer.
    /// </summary>
    public sealed class ProgressSign
    {
        private string? _last;

        public bool Next(IReadOnlyDictionary<string, string> v, bool final)
        {
            var now = v.GetValueOrDefault("frame") + "|" + v.GetValueOrDefault("out_time_us") + "|" + v.GetValueOrDefault("total_size");
            var changed = final || !string.Equals(now, _last, StringComparison.Ordinal);
            _last = now;
            return changed;
        }
    }

    /// <summary>Summe der Größen aller mit -attach angehängten Dateien (Titelbilder): sie stehen fest im MKV-Kopf.</summary>
    public static long AttachedFileBytes(IReadOnlyList<string> args)
    {
        long sum = 0;
        for (var i = 0; i + 1 < args.Count; i++)
        {
            if (args[i] != "-attach") continue;
            try
            {
                var fi = new FileInfo(args[i + 1]);
                if (fi.Exists) sum += fi.Length;
            }
            catch
            {
            }
        }
        return sum;
    }

    /// <summary>
    /// Fortschritt aus einem Block von -progress. Maßgeblich ist out_time (Zeitstempel der Ausgabe); Bilder ÷ mittlere Bildrate
    /// nur, solange ffmpeg noch keine Zeit meldet (N/A, 0): bei variabler Bildrate liefe der Fortschritt damit zu schnell oder zu langsam.
    /// progress=end ist immer fertig (1). <paramref name="fixedBytes"/> (Anhänge, Titelbilder im Kopf) wächst nicht mit und wird
    /// für die Prognose nicht hochgerechnet.
    /// </summary>
    public static ProgressInfo Compute(IReadOnlyDictionary<string, string> v, double elapsed, bool final, double durationSeconds, double sourceFps, long fixedBytes = 0)
    {
        var t = Fmt.ParseDouble(v.GetValueOrDefault("out_time_us"), 0) / 1_000_000d;
        if (!(t > 0)) t = 0;
        var frames = Fmt.ParseDouble(v.GetValueOrDefault("frame"), 0);
        if (t <= 0 && sourceFps > 0 && frames > 0) t = frames / sourceFps;

        var dur = durationSeconds;
        var frac = dur > 0 ? Math.Min(1.0, t / dur) : -1;
        if (final) frac = 1.0;

        var size = (long)Fmt.ParseDouble(v.GetValueOrDefault("total_size"), 0);
        var eta = frac > 0.005 && elapsed > 3 ? elapsed * (1 - frac) / frac : -1;
        if (final) eta = 0;
        var fix = Math.Clamp(fixedBytes, 0, Math.Max(0, size));
        var est = frac > 0.02 && size > 0 && !final ? (size - fix) / frac + fix : 0;
        return new ProgressInfo(
            Fraction: frac,
            PositionSeconds: t,
            DurationSeconds: dur,
            Fps: Fmt.ParseDouble(v.GetValueOrDefault("fps"), 0),
            Speed: elapsed > 1 && t > 0 ? t / elapsed : 0,
            SizeBytes: size,
            BitrateKbit: size > 0 && t > 1 ? size * 8d / t / 1000d : 0,
            ElapsedSeconds: elapsed,
            EtaSeconds: eta,
            EstimatedFinalBytes: est,
            Final: final);
    }
}
