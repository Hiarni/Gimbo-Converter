using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

public sealed record TestRow(string Clip, long SizeBytes, double? RatioToSource, long? ProjectedFullBytes, bool IsReference)
{
    public string File { get; init; } = "";
    public double? Ssim { get; init; }
}

public sealed class TestRun(Profile profile, FfmpegTools tools, IRunObserver observer)
{
    private readonly object _pauseLock = new();
    private FfmpegRun? _current;
    private volatile bool _paused;

    /// <summary>Priorität von ffmpeg (Einstellung „ffmpeg-Priorität“), auch für SSIM-Messung und Referenzschnitt.</summary>
    public System.Diagnostics.ProcessPriorityClass Priority { get; init; } = System.Diagnostics.ProcessPriorityClass.Normal;

    public double ClipStart { get; private set; }
    public double ClipLength { get; private set; }

    public bool IsPaused => _paused;

    // Die Pause gilt für den ganzen Test: ein laufendes ffmpeg wird angehalten, und vor jedem weiteren
    // Schritt (Ausschnitt, SSIM-Messung) wird gewartet. Sonst ginge eine Pause zwischen zwei Schritten verloren.
    public bool Pause()
    {
        lock (_pauseLock)
        {
            _paused = true;
            _current?.Pause();
        }
        return true;
    }

    public bool Resume()
    {
        lock (_pauseLock)
        {
            _paused = false;
            _current?.Resume();
        }
        return true;
    }

    private async Task WaitWhilePausedAsync(CancellationToken ct)
    {
        while (_paused) await Task.Delay(250, ct).ConfigureAwait(false);
    }

    private async Task<RunResult> RunTrackedAsync(FfmpegRun run, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        await WaitWhilePausedAsync(ct).ConfigureAwait(false);
        lock (_pauseLock)
        {
            _current = run;
            if (_paused) run.Pause();
        }
        try
        {
            return await run.RunAsync(progress, ct).ConfigureAwait(false);
        }
        finally
        {
            lock (_pauseLock) _current = null;
        }
    }

    /// <summary>Kein Fortschritt so lange (NAS weg): ffmpeg beenden, sonst blockierte der Test alle weiteren Läufe.</summary>
    public TimeSpan StallTimeout { get; init; } = TimeSpan.FromMinutes(15);

    // SSIM-Messläufe angemeldet wie die Ausschnitte: Pause hält sie an.
    private async Task<string> MeasureRunAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        var res = await RunTrackedAsync(new FfmpegRun(tools.FfmpegPath, args, new RunOptions { Priority = Priority, StallTimeout = StallTimeout + TimeSpan.FromSeconds(2 * LibraryRun.TrimStart(args)) }), null, ct).ConfigureAwait(false);
        if (res.Cancelled) throw new OperationCanceledException(ct);
        return string.Join('\n', res.ErrorLines);
    }

    public string TestFolder(string source) =>
        Path.Combine(DataStore.TestBase, Path.GetFileNameWithoutExtension(source));

    public async Task<List<TestRow>> RunAsync(string source, CancellationToken ct)
    {
        var rows = new List<TestRow>();
        var start = new FileStart(1, 1, Path.GetFileName(source), source);
        observer.FileStarted(start);
        var cancelled = false;
        try
        {
            var media = await tools.ProbeAsync(source, ct) ?? throw new InvalidOperationException(L.T("Datei nicht lesbar.", "File not readable."));
            var caps = await tools.EncodeCapsAsync(profile, ct);
            if (profile.IsAv1 && !caps.Av1) throw new InvalidOperationException(caps.Av1Message);
            var decision = Planner.Decide(media, profile, caps);
            if (decision.Plan is { VideoCopy: true })
            {
                observer.FileFinished(start, new FileEnd(Outcome.Skipped, L.T($"{decision.Message} Hier würde nur der Ton umgewandelt, das Video bleibt: nichts zu testen.", $"{decision.Message} Only the audio would be converted here, the video stays: nothing to test.")));
                return rows;
            }
            if (!decision.Encode)
            {
                observer.FileFinished(start, new FileEnd(Outcome.Skipped, decision.Message));
                return rows;
            }
            if (decision.Plan is { } dv && dv.Video.HasDolbyVision && !tools.CanStripDolbyVision)
            {
                observer.FileFinished(start, new FileEnd(Outcome.Skipped, L.T($"Dolby Vision: mit ffmpeg {tools.Version} nicht sauber umwandelbar (die DV-Kennung bliebe ohne DV-Daten stehen). Das integrierte ffmpeg kann es.",
                    $"Dolby Vision: cannot be converted cleanly with ffmpeg {tools.Version} (the DV flag would remain without DV data). The bundled ffmpeg can do it.")));
                return rows;
            }

            var dir = TestFolder(source);
            Directory.CreateDirectory(dir);
            DataStore.CleanTestClips(dir, TimeSpan.FromDays(3));
            double startSec = profile.TestStartSeconds;
            double len = profile.TestLengthSeconds;
            if (media.PlaySeconds > 0 && startSec + len > media.PlaySeconds)
            {
                startSec = Math.Floor(media.PlaySeconds / 3);
                // Mit der eingestellten Länge lägen die Messstellen der Bildqualität hinter dem Ende.
                len = Math.Min(len, Math.Max(1, Math.Floor(media.PlaySeconds - startSec)));
            }
            ClipStart = startSec;
            ClipLength = len;
            var ss = startSec.ToString(Fmt.Inv);
            var tt = len.ToString(Fmt.Inv);
            observer.Line(new InfoLine("Test", L.T($"Ausschnitt ab {Fmt.Time(startSec)} · {len} Sekunden · Werte {profile.TestValues}", $"Clip from {Fmt.Time(startSec)} · {len} seconds · values {profile.TestValues}")));
            observer.Line(new InfoLine(L.T("Ordner", "Folder"), dir));

            var reference = Path.Combine(dir, "00_Quelle.mkv");
            await WaitWhilePausedAsync(ct);
            var (refOk, refWithAudio) = await CutReferenceAsync(source, reference, media.Video?.Index ?? 0, ss, tt, ct);
            if (!refOk) observer.Line(new InfoLine("00_Quelle", L.T("Referenz-Ausschnitt fehlgeschlagen, Vergleichswerte fehlen.", "Reference clip failed, comparison values are missing."), LineKind.Warn));

            var plans = new Dictionary<string, EncodePlan>(StringComparer.OrdinalIgnoreCase);
            string? skipped = null;
            var values = ParseValues(profile);
            for (var clipIndex = 0; clipIndex < values.Count; clipIndex++)
            {
                var value = values[clipIndex];
                ct.ThrowIfCancellationRequested();
                var p = profile.Clone();
                string clipName;
                if (p.Encoder == EncoderKind.Amf) { p.QpI = value.I; p.QpP = value.P; clipName = $"QP{value.I}-{value.P}"; }
                else { p.Quality = value.I; clipName = (p.Encoder == EncoderKind.Cpu ? "CRF" : "CQ") + value.I; }

                var clipDecision = Planner.Decide(media, p, caps);
                if (clipDecision.Plan is not { } plan)
                {
                    skipped = clipDecision.Message;
                    observer.Line(new InfoLine(L.T("Test", "Test"), L.T("Diese Datei würde mit dem Profil übersprungen: ", "This file would be skipped by the profile: ") + clipDecision.Message, LineKind.Warn));
                    break;
                }
                var output = Path.Combine(dir, clipName + ".mkv");
                FileReplace.TryDelete(output);
                var enc = p.AdjustedFor(plan.Video.DisplayWidth, plan.Video.DisplayHeight);
                if (enc.QualityText != p.QualityText)
                    observer.Line(new InfoLine(clipName, L.T($"mit der Anpassung nach Auflösung: {enc.QualityText}", $"with the per-resolution adjustment: {enc.QualityText}"), LineKind.Dim));
                var res = await EncodeClipAsync(enc, plan, source, media, output, startSec, len, clipName, ct, clipIndex, values.Count);
                // Scheitert die GPU-Kette, einmal mit der normalen Kette.
                if (!res.Success && !res.Cancelled && !res.Aborted && res.Started && plan.HwFrames is not null && Planner.DecideWithoutGpu(media, p, caps).Plan is { } cpuPlan)
                {
                    observer.Line(new InfoLine(clipName, L.T("GPU-Kette nicht möglich, normale Kette.", "GPU pipeline not possible, normal pipeline."), LineKind.Warn));
                    FileReplace.TryDelete(output);
                    plan = cpuPlan;
                    res = await EncodeClipAsync(enc, plan, source, media, output, startSec, len, clipName, ct, clipIndex, values.Count);
                }
                if (res.Cancelled) { FileReplace.TryDelete(output); cancelled = true; break; }
                if (!res.Success)
                {
                    FileReplace.TryDelete(output);
                    observer.Line(new InfoLine(clipName, L.T($"fehlgeschlagen (Exit-Code {res.ExitCode})", $"failed (exit code {res.ExitCode})"), LineKind.Error));
                    continue;
                }
                plans[clipName] = plan;
            }

            // Ohne einen einzigen gelungenen Ausschnitt gibt es nichts zu vergleichen: kein „fertig“ melden.
            if (!cancelled && plans.Count == 0)
            {
                var why = skipped is not null
                    ? new FileEnd(Outcome.Skipped, L.T("Diese Datei würde mit dem Profil übersprungen: ", "This file would be skipped by the profile: ") + skipped)
                    : values.Count == 0
                        ? new FileEnd(Outcome.Error, L.T($"Keine gültigen Testwerte im Profil ({profile.TestValues}).", $"No valid test values in the profile ({profile.TestValues})."))
                        : new FileEnd(Outcome.Error, L.T("Alle Test-Ausschnitte sind fehlgeschlagen, es gibt nichts zu vergleichen.", "All test clips failed, there is nothing to compare."));
                observer.FileFinished(start, why);
                return rows;
            }

            double? refRate = refOk ? await VideoRateAsync(reference, ct) : null;
            double? refTotal = refOk ? await RateAsync(reference, ct) : null;
            var videoShare = refWithAudio
                ? (refRate is double vr && refTotal is double tr && tr > 0 ? Math.Clamp(vr / tr, 0, 1) : 1)
                : (media.VideoRate.Kbit is double mv && media.TotalRateKbit is double mt && mt > 0 ? Math.Clamp(mv / mt, 0, 1) : 1);
            var files = Directory.GetFiles(dir, "*.mkv")
                .Where(f => (refOk && f.Equals(reference, StringComparison.OrdinalIgnoreCase)) || plans.ContainsKey(Path.GetFileNameWithoutExtension(f)))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                var size = new FileInfo(f).Length;
                var rate = await VideoRateAsync(f, ct);
                double? ratio = rate is double r && refRate is double rr && rr > 0 ? r / rr : null;
                long? full = ratio is double q ? (long)(media.SizeBytes * (videoShare * q + (1 - videoShare))) : null;
                var clip = Path.GetFileNameWithoutExtension(f);
                double? ssim = null;
                if (plans.TryGetValue(clip, out var cp) && (await tools.ProbeAsync(f, ct))?.Video is { } cv)
                {
                    observer.Status(L.T($"Messe Bildqualität von {clip} …", $"Measuring picture quality of {clip} …"));
                    ssim = (await QualityCheck.MeasureAsync(tools, source, f, cp, cv.Width, cv.Height, startSec, len, 3, ct, run: MeasureRunAsync,
                        encodeOrigin: _cut is { } c ? LibraryRun.CutOrigin(c) : null))?.Average;
                }
                rows.Add(new TestRow(clip, size, ratio, full, f.Equals(reference, StringComparison.OrdinalIgnoreCase)) { File = f, Ssim = ssim });
            }
            observer.FileFinished(start, new FileEnd(cancelled ? Outcome.Cancelled : Outcome.Encoded, dir));
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            observer.FileFinished(start, new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")));
        }
        catch (Exception ex)
        {
            observer.FileFinished(start, new FileEnd(Outcome.Error, ex.Message));
        }
        return rows;
    }

    private (string[] PreInput, string[] Output)? _cut;

    private async Task<RunResult> EncodeClipAsync(Profile enc, EncodePlan plan, string source, MediaInfo media, string output, double startSec, double len, string clipName, CancellationToken ct,
        int clipIndex = 0, int clipCount = 1)
    {
        // Geschnitten wie die Proben der Zielqualität: bei TS/M2TS landete -ss vor -i sonst Sekunden später auf dem nächsten
        // Schlüsselbild, und die SSIM verglich gegeneinander versetzte Bilder (viel zu niedrige Werte in der Tabelle).
        var (preInput, outCut) = _cut ??= await LibraryRun.ProbeCutAsync(tools, source, media, plan.Video.Index, new ProbeClip(startSec, len), ct);
        var args = ArgsBuilder.BuildEncode(enc, plan, source, output, preInput);
        if (outCut.Length > 0) args.InsertRange(args.Count - 1, outCut);
        var run = new FfmpegRun(tools.FfmpegPath, args, new RunOptions { DurationSeconds = len, SourceFps = plan.OutputFps > 0 ? plan.OutputFps : media.Fps, Priority = Priority,
            // Ohne Sprungpunkt dekodiert ffmpeg bis zum Ausschnitt durch, ohne dass sich der Fortschritt bewegt.
            StallTimeout = preInput.Length == 0 && startSec > 0 ? StallTimeout + TimeSpan.FromSeconds(2 * startSec) : StallTimeout });
        // Anteil der ganzen Datei mitgeben: Ring, Karte und Taskleiste liefen sonst je Ausschnitt von 0 auf 100 % und wieder zurück.
        return await RunTrackedAsync(run, new SyncProgress<ProgressInfo>(pi => observer.Progress(clipName, pi with { FileFraction = RunProgress.ClipFraction(clipIndex, clipCount, pi.Fraction) })), ct);
    }

    private async Task<(bool Ok, bool WithAudio)> CutReferenceAsync(string source, string reference, int videoIndex, string ss, string tt, CancellationToken ct)
    {
        string[] pre = ArgsBuilder.NeedsTimestamps(source) ? ["-fflags", "+genpts"] : [];
        // Erst mit Untertiteln, dann ohne (mov_text passt nicht in MKV), zuletzt nur das Video (LPCM, pcm_dvd, s302m passen auch nicht).
        foreach (var (subs, audio) in new[] { (true, true), (false, true), (false, false) })
        {
            FileReplace.TryDelete(reference);
            var r = await ProcessRunner.RunAsync(tools.FfmpegPath,
                ["-hide_banner", "-v", "error", "-nostdin", "-y", "-ss", ss, "-t", tt, .. pre, "-i", source, "-map", "0:" + videoIndex.ToString(Fmt.Inv),
                 .. audio ? new[] { "-map", "0:a?" } : [], .. subs ? new[] { "-map", "0:s?" } : [], "-c", "copy", reference],
                TimeSpan.FromMinutes(10), ct, Priority);
            if (r.ExitCode == 0 && File.Exists(reference)) return (true, audio);
        }
        FileReplace.TryDelete(reference);
        return (false, false);
    }

    private async Task<double?> VideoRateAsync(string file, CancellationToken ct)
    {
        if (!File.Exists(file)) return null;
        try
        {
            var info = await tools.ProbeAsync(file, ct);
            if (info is null || info.DurationSeconds <= 0) return null;
            var r = await ProcessRunner.RunAsync(tools.FfprobePath,
                ["-v", "error", "-select_streams", "v:0", "-show_entries", "packet=size", "-of", "csv=p=0", file], TimeSpan.FromMinutes(2), ct);
            long sum = 0;
            foreach (var line in r.StdOut.Split('\n'))
                if (long.TryParse(line.Trim().TrimEnd(','), out var n)) sum += n;
            return sum > 0 ? sum / info.DurationSeconds : await RateAsync(file, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return await RateAsync(file, ct);
        }
    }

    private async Task<double?> RateAsync(string file, CancellationToken ct)
    {
        if (!File.Exists(file)) return null;
        var info = await tools.ProbeAsync(file, ct);
        if (info is null || info.DurationSeconds <= 0) return null;
        return new FileInfo(file).Length / info.DurationSeconds;
    }

    public static List<(int I, int P)> ParseValues(Profile p)
    {
        var list = new List<(int, int)>();
        foreach (var token in p.TestValues.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = token.Split('/');
            if (!int.TryParse(parts[0], out var a)) continue;
            var b = parts.Length > 1 && int.TryParse(parts[1], out var bb) ? bb : a + 2;
            list.Add((a, b));
        }
        return list;
    }
}
