using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Converting;

public sealed class ConvertOptions
{
    public ConvertTarget Target { get; init; }
    public string? OutputDir { get; init; }
    public bool KeepStructure { get; init; } = true;
    public string Suffix { get; init; } = "";
    public int Parallel { get; init; } = 1;
    public System.Diagnostics.ProcessPriorityClass Priority { get; init; } = System.Diagnostics.ProcessPriorityClass.Normal;
}

public sealed record ConvertJob(int Id, string Source, string? BaseDir = null, MediaInfo? Media = null);

/// <param name="Changes">Änderungen des tatsächlich gelaufenen Plans (nach einem Rückfall die des Ersatzplans), sonst null.</param>
/// <param name="Warnings">Hinweise des tatsächlich gelaufenen Plans, sonst null.</param>
/// <param name="UsedFallback">Der Grafikkarten-Weg ist gescheitert, das Ergebnis stammt aus dem Ersatzplan ohne Grafikkarte.</param>
public sealed record ConvertResult(Outcome Outcome, string Message, string? OutputPath = null, long SourceBytes = 0, long OutputBytes = 0,
                                   IReadOnlyList<string>? Changes = null, IReadOnlyList<string>? Warnings = null, bool UsedFallback = false);

public interface IConvertObserver
{
    void Started(ConvertJob job, string outputPath);
    void Progress(ConvertJob job, ProgressInfo info);
    void Finished(ConvertJob job, ConvertResult result);
}

public sealed class FileConverter(FfmpegTools tools, ConvertCaps caps)
{
    private readonly List<FfmpegRun> _running = [];
    private readonly object _lock = new();
    private volatile bool _paused;

    public bool IsPaused => _paused;

    public void Pause()
    {
        lock (_lock)
        {
            _paused = true;
            foreach (var r in _running) r.Pause();
        }
    }

    public void Resume()
    {
        lock (_lock)
        {
            _paused = false;
            foreach (var r in _running) r.Resume();
        }
    }

    public TimeSpan StallTimeout { get; init; } = TimeSpan.FromMinutes(10);

    // given: in dieser Sitzung schon vergebene Ziele (Quelle|Grundname → Ziel). Eine Quelle bekommt ihr Ziel wieder, und keine andere
    // bekommt es, auch wenn deren Zeile inzwischen entfernt oder „nicht möglich“ ist (sonst „Gibt es schon“ mit fremder Datei).
    public static Dictionary<int, string> ReserveOutputs(IReadOnlyList<ConvertJob> jobs, ConvertOptions opt, Dictionary<string, string>? given = null)
    {
        // Die Quellen der Liste sind belegt: „A\Film.mkv“ nach MP4 darf nicht „A\Film.mp4“ heißen, wenn das selbst eine Quelle ist
        // (sonst „Gibt es schon“ mit Verweis auf die andere Quelle).
        var taken = new HashSet<string>(jobs.Select(j => SafeFullPath(j.Source)).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        if (given is not null) foreach (var p in given.Values) taken.Add(Path.GetFullPath(p));
        var result = new Dictionary<int, string>();
        foreach (var job in jobs)
        {
            var path = ConvertPlanner.OutputPath(job.Source, job.BaseDir, opt.OutputDir, opt.KeepStructure, opt.Target, opt.Suffix);
            var key = (SafeFullPath(job.Source) ?? job.Source) + "|" + path;
            if (given?.TryGetValue(key, out var mine) == true) { result[job.Id] = mine; continue; }
            var dir = Path.GetDirectoryName(path) ?? "";
            var name = Path.GetFileNameWithoutExtension(path);
            var ext = Path.GetExtension(path);
            for (var n = 2; !taken.Add(Path.GetFullPath(path)); n++) path = Path.Combine(dir, $"{name} ({n}){ext}");
            result[job.Id] = path;
            if (given is not null) given[key] = path;
        }
        return result;
    }

    private static string? SafeFullPath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch { return null; }
    }

    public static bool IsTempName(string file) =>
        System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(file), @"\.[0-9a-f]{6}\.gimbo-tmp$|\.[0-9a-f]{6}\.part\.[A-Za-z0-9]+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Reste eines abgestürzten oder abgewürgten Laufs für diese Ausgabe („Film.mkv.ab12cd.gimbo-tmp“) entfernen. Der Name
    /// hat einen Zufallsteil, sonst fände sie nie wieder jemand. Nur älter als einen Tag: eine gerade laufende Umwandlung (auch eines
    /// anderen PCs) schreibt laufend; eine noch geöffnete Datei lässt sich ohnehin nicht löschen.</summary>
    public static void RemoveStaleTemps(string output, TimeSpan? olderThan = null)
    {
        try
        {
            var dir = Path.GetDirectoryName(output);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var cut = DateTime.UtcNow - (olderThan ?? TimeSpan.FromDays(1));
            var prefix = Path.GetFileName(output) + ".";
            foreach (var f in Directory.EnumerateFiles(dir, prefix + "*.gimbo-tmp"))
            {
                var name = Path.GetFileName(f);
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.Length != prefix.Length + 6 + ".gimbo-tmp".Length || !IsTempName(f)) continue;
                try { if (File.GetLastWriteTimeUtc(f) < cut) File.Delete(f); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    public static string Muxer(string extension) => extension.ToLowerInvariant() switch
    {
        ".mkv" => "matroska",
        ".m4a" => "ipod",
        ".mp3" => "mp3",
        ".flac" => "flac",
        _ => "mp4",
    };

    // reserved: Zielnamen über die ganze Liste (ReserveOutputs), wenn nur ein Teil läuft; sonst nur unter diesen Aufträgen vergeben.
    public async Task RunAsync(IReadOnlyList<ConvertJob> jobs, ConvertOptions opt, IConvertObserver observer, CancellationToken ct, IReadOnlyDictionary<int, string>? reserved = null)
    {
        var outputs = reserved ?? ReserveOutputs(jobs, opt);
        var next = -1;
        var workers = Enumerable.Range(0, Math.Clamp(opt.Parallel, 1, 4)).Select(_ => Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                var i = Interlocked.Increment(ref next);
                if (i >= jobs.Count) break;
                var job = jobs[i];
                ConvertResult res;
                try { res = await ConvertAsync(job, opt, observer, ct, outputs[job.Id]).ConfigureAwait(false); }
                catch (OperationCanceledException) { res = new ConvertResult(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")); }
                catch (Exception ex) { res = new ConvertResult(Outcome.Error, ex.Message); }
                observer.Finished(job, res);
            }
        }, CancellationToken.None)).ToList();
        await Task.WhenAll(workers).ConfigureAwait(false);
    }

    public async Task<ConvertResult> ConvertAsync(ConvertJob job, ConvertOptions opt, IConvertObserver? observer, CancellationToken ct, string? reservedOutput = null)
    {
        var src = job.Source;
        if (!File.Exists(src)) return new ConvertResult(Outcome.Error, L.T("Quelle nicht gefunden.", "Source not found."));
        if (OperatingSystem.IsWindows() && Scanner.StillBeingWritten(src))
            return new ConvertResult(Outcome.Error, L.T("Wird gerade noch geschrieben, später erneut versuchen.", "Still being written, try again later."));
        var media = job.Media is { } known && Unchanged(known, src) ? known : await tools.ProbeAsync(src, ct).ConfigureAwait(false);
        if (media is null) return new ConvertResult(Outcome.Error, L.T("Datei nicht lesbar.", "File not readable."));
        var plan = ConvertPlanner.Plan(media, opt.Target, caps, src);
        if (!plan.Ok) return new ConvertResult(Outcome.Skipped, plan.Error!);

        var output = reservedOutput ?? ConvertPlanner.OutputPath(src, job.BaseDir, opt.OutputDir, opt.KeepStructure, opt.Target, opt.Suffix);
        if (File.Exists(output)) return new ConvertResult(Outcome.AlreadyOk, L.T("Gibt es schon, nichts überschrieben.", "Already exists, nothing overwritten."), output);
        var dir = Path.GetDirectoryName(output)!;
        Directory.CreateDirectory(dir);
        RemoveStaleTemps(output);
        var temp = output + "." + Guid.NewGuid().ToString("N")[..6] + ".gimbo-tmp";
        var srcBytes = new FileInfo(src).Length;
        observer?.Started(job, output);
        string? coverDir = null;
        try
        {
            // Titelbilder für MKV: vorher herausziehen und mit -attach anhängen (gilt für den Ersatzplan genauso, gleiche Quelle).
            var covers = new List<CoverFile>();
            var extraWarnings = new List<string>();
            if (plan.CoverAttachments.Count > 0)
            {
                coverDir = Path.Combine(Path.GetTempPath(), "gimbo-cover-" + Guid.NewGuid().ToString("N")[..10]);
                Directory.CreateDirectory(coverDir);
                foreach (var pic in plan.CoverAttachments)
                {
                    var cover = await CleanupRun.ExtractCoverAsync(tools, src, pic, Path.Combine(coverDir, covers.Count.ToString(Fmt.Inv) + ".bin"), ct).ConfigureAwait(false);
                    if (cover is not null) covers.Add(cover);
                }
                var lost = plan.CoverAttachments.Count - covers.Count;
                if (lost > 0) extraWarnings.Add(L.T($"{lost} Titelbild{(lost == 1 ? "" : "er")} ließ sich nicht übernehmen", $"{lost} cover picture{(lost == 1 ? "" : "s")} could not be carried over"));
            }

            var (fail, end, notes) = await AttemptAsync(job, src, temp, media, plan, covers, opt, observer, ct).ConfigureAwait(false);
            var gpuPlan = plan;
            string? gpuFailure = null;
            // Grafikkarten-Weg gescheitert (libplacebo/Vulkan, CUDA-Dekodierung): Fehler, Hänger oder ein Ergebnis, das die Prüfung
            // verwirft (Laufzeit, Dekodierung). Einmal mit dem Prozessor-Weg wiederholen, nie nach einem Abbruch durch den Nutzer.
            if (fail is not null && ShouldUseFallback(plan, end, ct.IsCancellationRequested))
            {
                gpuFailure = fail.Message;
                plan = plan.Fallback!;
                (fail, end, notes) = await AttemptAsync(job, src, temp, media, plan, covers, opt, observer, ct).ConfigureAwait(false);
            }
            var newWarnings = gpuFailure is null ? [] : plan.Warnings.Except(gpuPlan.Warnings).ToList();
            if (fail is not null)
            {
                FileReplace.TryDelete(temp);
                if (fail.Outcome != Outcome.Error) return fail;
                // Auch der Ersatzplan ist gescheitert: nichts wurde umgewandelt.
                if (gpuFailure is not null) return fail with { Message = fail.Message + " · " + FallbackFailedNote(gpuFailure), Changes = plan.Changes, Warnings = plan.Warnings, UsedFallback = true };
                if (plan.NoFallbackReason is { } why && end is AttemptEnd.FfmpegFailed or AttemptEnd.Stalled or AttemptEnd.Discarded)
                    return fail with { Message = fail.Message + " · " + why };
                return fail;
            }
            if (File.Exists(output)) { FileReplace.TryDelete(temp); return new ConvertResult(Outcome.AlreadyOk, L.T("Inzwischen vorhanden, nichts überschrieben.", "Appeared meanwhile, nothing overwritten."), output); }
            File.Move(temp, output);
            var outBytes = new FileInfo(output).Length;
            var message = $"{Fmt.Size(srcBytes)} » {Fmt.Size(outBytes)}";
            if (gpuFailure is not null) message += " · " + FallbackNote(gpuFailure) + string.Concat(newWarnings.Select(w => " · " + w));
            extraWarnings.AddRange(notes);
            message += string.Concat(extraWarnings.Select(w => " · " + w));
            var warnings = extraWarnings.Count == 0 ? plan.Warnings : [.. plan.Warnings, .. extraWarnings];
            return new ConvertResult(Outcome.Encoded, message, output, srcBytes, outBytes, plan.Changes, warnings, UsedFallback: gpuFailure is not null);
        }
        catch
        {
            FileReplace.TryDelete(temp);
            throw;
        }
        finally
        {
            if (coverDir is not null) { try { Directory.Delete(coverDir, true); } catch { } }
        }
    }

    /// <summary>Wie ein einzelner Versuch geendet hat; entscheidet, ob der Ersatzplan ohne Grafikkarte laufen darf.</summary>
    /// <remarks>OutputError: die Ausgabe ließ sich nicht öffnen oder schreiben (Rechte, Speicherplatz, schreibgeschützt).</remarks>
    public enum AttemptEnd { Ok, Cancelled, Stalled, FfmpegFailed, ReadError, Discarded, OutputError }

    /// <summary>
    /// Ersatzplan ohne Grafikkarte nehmen? Ja, wenn ffmpeg scheitert, hängt oder die Prüfung das Ergebnis verwirft: all das passt
    /// zu Vulkan-/CUDA-Problemen. Nein bei Abbruch durch den Nutzer, bei Lesefehlern der Quelle (Netzwerk, Datenträger) und wenn
    /// die Ausgabe nicht geschrieben werden kann (daran ändert der Prozessor-Weg nichts).
    /// </summary>
    public static bool ShouldUseFallback(ConvertPlan plan, AttemptEnd end, bool userCancelled) =>
        plan.Fallback is not null && !userCancelled && end is AttemptEnd.FfmpegFailed or AttemptEnd.Stalled or AttemptEnd.Discarded;

    public static string FallbackNote(string gpuFailure) =>
        L.T($"Grafikkarten-Weg gescheitert ({gpuFailure}), ohne Grafikkarte umgewandelt", $"GPU path failed ({gpuFailure}), converted without the GPU");

    public static string FallbackFailedNote(string gpuFailure) =>
        L.T($"Grafikkarten-Weg gescheitert ({gpuFailure}), ohne Grafikkarte ebenfalls nicht gelungen", $"GPU path failed ({gpuFailure}), also failed without the GPU");

    private static readonly string[] OutputErrorPatterns =
    [
        "Error opening output",
        "Permission denied",
        "Read-only file system",
    ];

    /// <summary>ffmpeg konnte die Ausgabe nicht öffnen oder schreiben (Rechte, schreibgeschützt, Speicherplatz voll).</summary>
    public static bool IsOutputError(IEnumerable<string> errorLines)
    {
        var lines = errorLines.ToList();
        if (lines.Any(l => l.Contains("Error opening input", StringComparison.OrdinalIgnoreCase))) return false;
        return FfmpegErrors.IsDiskFull(lines) || lines.Any(l => OutputErrorPatterns.Any(p => l.Contains(p, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task<(ConvertResult? Fail, AttemptEnd End, List<string> Notes)> AttemptAsync(ConvertJob job, string src, string temp, MediaInfo media, ConvertPlan plan,
        IReadOnlyList<CoverFile> covers, ConvertOptions opt, IConvertObserver? observer, CancellationToken ct)
    {
        FileReplace.TryDelete(temp);
        var (res, stalled) = await RunPlanAsync(job, src, temp, media, plan, covers, opt, observer, ct).ConfigureAwait(false);
        if (ct.IsCancellationRequested) return (new ConvertResult(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")), AttemptEnd.Cancelled, []);
        if (stalled)
            return (new ConvertResult(Outcome.Error, L.T($"ffmpeg reagiert seit {StallTimeout.TotalMinutes:0} Minuten nicht mehr, abgebrochen.", $"ffmpeg has not responded for {StallTimeout.TotalMinutes:0} minutes, cancelled.")), AttemptEnd.Stalled, []);
        if (res.Cancelled) return (new ConvertResult(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")), AttemptEnd.Cancelled, []);
        if (!res.Success || !File.Exists(temp))
        {
            var why = res.ErrorLines.LastOrDefault(l => !l.StartsWith("Conversion failed", StringComparison.OrdinalIgnoreCase)) ?? $"Exit-Code {res.ExitCode}";
            if (IsOutputError(res.ErrorLines))
                return (new ConvertResult(Outcome.Error, L.T($"Ziel nicht beschreibbar: {why}", $"Target not writable: {why}")), AttemptEnd.OutputError, []);
            return (new ConvertResult(Outcome.Error, L.T($"ffmpeg-Fehler: {why}", $"ffmpeg error: {why}")), AttemptEnd.FfmpegFailed, []);
        }
        if (FfmpegErrors.ReadErrors(res.ErrorLines) is { Count: > 0 } read)
            return (new ConvertResult(Outcome.Error, L.T($"Lesefehler in der Quelle: {read[0]}", $"Read error in the source: {read[0]}")), AttemptEnd.ReadError, []);
        // MP4: der Muxer hat die erste Untertitelspur eingeschaltet, auch wenn sie nicht Standard sein soll – Kennzeichen nachziehen.
        if (plan.Mp4SubtitleDefaults is { } subDefaults && subDefaults.Any(d => !d)) Mp4TrackFlags.ApplySubtitleEnabled(temp, subDefaults);
        var (problem, o) = await CheckAsync(temp, media, plan, ct).ConfigureAwait(false);
        if (problem is not null) return (new ConvertResult(Outcome.Error, L.T($"Verworfen: {problem}", $"Discarded: {problem}")), AttemptEnd.Discarded, []);
        var notes = new List<string>();
        if (plan.Mp4SubtitleDefaults is { } planned && o is not null && !o.Subtitles.Select(s => s.IsDefault).SequenceEqual(planned))
            notes.Add(L.T("Untertitel-Kennzeichen in MP4 nicht genau übernommen: ein Untertitel kann automatisch erscheinen (MKV behält sie)",
                          "subtitle flags not carried over exactly in MP4: a subtitle may appear automatically (MKV keeps them)"));
        return (null, AttemptEnd.Ok, notes);
    }

    public static List<string> BuildArgs(string src, string temp, ConvertPlan plan, IReadOnlyList<CoverFile>? covers = null)
    {
        var args = new List<string> { "-hide_banner", "-y" };
        args.AddRange(plan.PreInput);
        args.AddRange(["-i", src]);
        args.AddRange(plan.Output);
        // Titelbilder als MKV-Anhänge, hinter den übernommenen Anhängen der Quelle.
        var n = plan.AttachmentCount;
        foreach (var c in covers ?? [])
        {
            var spec = "-metadata:s:t:" + n.ToString(Fmt.Inv);
            args.AddRange(["-attach", c.File, spec, "mimetype=" + c.MimeType, spec, "filename=" + c.FileName]);
            if (c.Title.Length > 0) args.AddRange([spec, "title=" + c.Title]);
            n++;
        }
        args.AddRange(["-f", Muxer(plan.Extension), temp]);
        return args;
    }

    private async Task<(RunResult Res, bool Stalled)> RunPlanAsync(ConvertJob job, string src, string temp, MediaInfo media, ConvertPlan plan, IReadOnlyList<CoverFile> covers, ConvertOptions opt, IConvertObserver? observer, CancellationToken ct)
    {
        var run = new FfmpegRun(tools.FfmpegPath, BuildArgs(src, temp, plan, covers), new RunOptions
        {
            DurationSeconds = media.DurationSeconds,
            SourceFps = plan.HasVideo ? media.Fps : 0,
            Priority = opt.Priority,
        });
        lock (_lock)
        {
            _running.Add(run);
            if (_paused) run.Pause();
        }
        RunResult res;
        using var jobCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        static TimeSpan Mono() => TimeSpan.FromMilliseconds(Environment.TickCount64);
        var lastSign = Mono();
        var stalled = false;
        var watch = Task.Run(async () =>
        {
            (long, DateTime)? seen = null;
            var touched = DateTime.UtcNow;
            while (!jobCts.IsCancellationRequested)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(5, StallTimeout.TotalSeconds / 4));
                var before = Mono();
                try { await Task.Delay(delay, jobCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                // Viel länger als geplant: der PC hat geschlafen, das ist kein Hängen.
                if (_paused || run.IsPaused || Mono() - before > delay + StallTimeout / 2)
                {
                    lastSign = Mono();
                    // Angehalten: die Zwischendatei frisch halten, sonst hielten Umbenennen und Duplikate sie nach einer Stunde für einen Rest.
                    if (DateTime.UtcNow - touched > TimeSpan.FromMinutes(10))
                    {
                        touched = DateTime.UtcNow;
                        try { File.SetLastWriteTimeUtc(temp, touched); } catch { }
                    }
                    continue;
                }
                // Lebenszeichen auch ohne Fortschrittszeilen: +faststart schreibt die Datei am Ende um, ohne zu melden
                var now = FileReplace.Stamp(temp);
                // Nur echte Werte: ein wackliges NAS (mal lesbar, mal nicht) zählte sonst bei jedem Wechsel als Lebenszeichen.
                if (now.Bytes >= 0 && now != seen) { if (seen is not null) lastSign = Mono(); seen = now; }
                if (Mono() - lastSign > StallTimeout) { stalled = true; jobCts.Cancel(); return; }
            }
        }, CancellationToken.None);
        try
        {
            // Nur ein Block mit neuem Stand ist ein Lebenszeichen: ffmpeg ab 7 meldet auch bei hängendem NAS jede Sekunde denselben Stand.
            res = await run.RunAsync(new SyncProgress<ProgressInfo>(pi => { if (pi.Advanced) lastSign = Mono(); observer?.Progress(job, pi); }), jobCts.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (_lock) _running.Remove(run);
            jobCts.Cancel();
            await watch.ConfigureAwait(false);
        }
        return (res, stalled);
    }

    private async Task<(string? Problem, MediaInfo? Output)> CheckAsync(string file, MediaInfo source, ConvertPlan plan, CancellationToken ct)
    {
        var o = await tools.ProbeAsync(file, ct).ConfigureAwait(false);
        if (o is null) return (L.T("Ergebnis nicht lesbar", "result not readable"), null);
        if (plan.HasVideo && o.Video is null) return (L.T("Video fehlt", "video missing"), o);
        if (o.Audio.Count() < plan.AudioCount) return (L.T("Tonspuren fehlen", "audio tracks missing"), o);
        if (DurationMismatch(source, o, plan) is not null)
            return (L.T($"Laufzeit {Fmt.Time(o.DurationSeconds)} statt {Fmt.Time(source.DurationSeconds)}", $"duration {Fmt.Time(o.DurationSeconds)} instead of {Fmt.Time(source.DurationSeconds)}"), o);
        if (plan.HasVideo)
        {
            var dec = await ProcessRunner.RunAsync(tools.FfmpegPath, ArgsBuilder.BuildDecodeTest(file, false, FfmpegTools.NullTarget), TimeSpan.FromMinutes(5), ct).ConfigureAwait(false);
            if (dec.ExitCode != 0 || ArgsBuilder.DecodeErrors(dec.StdErr.Split('\n').Where(l => l.Trim().Length > 0)).Count > 0)
                return (L.T("Dekodierprüfung fehlgeschlagen", "decoding check failed"), o);
        }
        return (null, o);
    }

    public static string? DurationMismatch(MediaInfo source, MediaInfo output, ConvertPlan plan)
    {
        if (source.DurationSeconds <= 0 || output.DurationSeconds <= 0) return null;
        var tolerance = plan.Encodes || source.DurationFromTimestamps ? DurationCheck.EncodeTolerance(source) : DurationCheck.CopyTolerance;
        // Mit den Spurlaufzeiten: ein Untertitel, der länger läuft als das Video, verlängert die MKV-Laufzeit, die MP4-Laufzeit nicht.
        return DurationCheck.Matches(source, output, tolerance) ? null : L.T("Laufzeit passt nicht", "duration does not match");
    }

    public static bool Unchanged(MediaInfo media, string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return media.FileWriteTicks != 0 && fi.Exists && fi.Length == media.SizeBytes && fi.LastWriteTimeUtc.Ticks == media.FileWriteTicks;
        }
        catch
        {
            return false;
        }
    }
}
