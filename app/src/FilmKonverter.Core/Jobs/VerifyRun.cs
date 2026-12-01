using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

public sealed class VerifyOptions
{
    public int Days { get; init; }

    public bool DeleteBroken { get; init; }

    // Gezielt ausgewählte Dateien: wird gesetzt, gilt nur diese Liste (Days zählt dann nicht). Verschoben nach _Defekt wird
    // nur, was im Zielordner des Profils liegt; Dateien von anderswo werden nur gemeldet.
    public IReadOnlyList<string>? Files { get; init; }
}

public sealed class VerifyRun(Profile profile, FfmpegTools tools, IRunObserver observer)
{
    private readonly object _pauseLock = new();
    private FfmpegRun? _current;
    private volatile bool _paused;
    public RunCounters Counters { get; } = new();
    public bool StopAfterCurrent { get; set; }
    public System.Diagnostics.ProcessPriorityClass Priority { get; init; } = System.Diagnostics.ProcessPriorityClass.Normal;

    public bool IsPaused => _paused;

    // Die Pause gilt für den ganzen Lauf (wie bei RepairRun): ein laufendes ffmpeg wird angehalten, und vor der nächsten Datei
    // wird gewartet. Sonst ginge eine Pause zwischen zwei Dateien (Suche, Sperre, ffprobe) verloren.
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
        while (_paused && !StopAfterCurrent) await Task.Delay(250, ct).ConfigureAwait(false);
    }

    public string ReportFile => Path.Combine(profile.OutputDir, "_Pruefbericht.txt");

    private static string Verified => L.T("GEPRÜFT", "VERIFIED");

    public async Task RunAsync(VerifyOptions opt, CancellationToken ct)
    {
        var cancelled = false;
        try
        {
            var root = profile.OutputDir;
            await Task.Run(() => DataStore.Sync(root), ct);
            List<string> files;
            PickedFiles? picked = null;
            Dictionary<string, string?>? relOf = null;
            if (opt.Files is { Count: > 0 })
            {
                picked = await Task.Run(() => PickedFiles.Of(opt.Files, Extensions(profile)), ct);
                observer.ScanStarted(picked.CommonFolder ?? root);
                files = picked.Files;
                // Lage im Zielordner je Ordner (auch bei anderer Schreibweise, Laufwerksbuchstabe gegen UNC); null = liegt nicht darin.
                var dirs = files.Select(f => Path.GetDirectoryName(f)!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                relOf = await Task.Run(() => dirs.ToDictionary(d => d, d => string.IsNullOrWhiteSpace(root) ? null : Scanner.RelativeInside(d, root), StringComparer.OrdinalIgnoreCase), ct);
                var left = new List<string>();
                if (picked.Unsuitable > 0) left.Add(L.T($"{picked.Unsuitable} keine Videodateien", $"{picked.Unsuitable} not video files"));
                if (picked.Missing > 0) left.Add(L.T($"{picked.Missing} nicht gefunden", $"{picked.Missing} not found"));
                Counters.Filtered = picked.Unsuitable + picked.Missing;
                Counters.FilterText = string.Join(", ", left);
                if (left.Count > 0) observer.Status(L.T($"{files.Count} Dateien ausgewählt, ausgelassen: {Counters.FilterText}.", $"{files.Count} files selected, left out: {Counters.FilterText}."));
                var outside = files.Count(f => relOf[Path.GetDirectoryName(f)!] is null);
                if (outside > 0 && opt.DeleteBroken)
                    observer.Status(L.T($"{outside} der ausgewählten Dateien liegen nicht im Zielordner des Profils: sie werden nur geprüft und gemeldet, nie verschoben.",
                                        $"{outside} of the selected files are not in the profile's target folder: they are only checked and reported, never moved."));
            }
            else
            {
                observer.ScanStarted(root);
                files = await Task.Run(() => Scanner.Find(root, [".mkv"]), ct);
                if (opt.Days > 0)
                {
                    var cut = DateTime.Now.AddDays(-opt.Days);
                    files = files.Where(f => File.GetLastWriteTime(f) >= cut || File.GetCreationTime(f) >= cut).ToList();
                }
            }
            Counters.Total = files.Count;
            observer.ScanDone(files.Count);

            for (var i = 0; i < files.Count; i++)
            {
                if (ct.IsCancellationRequested || StopAfterCurrent) { cancelled = true; break; }
                try { await WaitWhilePausedAsync(ct); }
                catch (OperationCanceledException) { cancelled = true; break; }
                if (ct.IsCancellationRequested || StopAfterCurrent) { cancelled = true; break; }
                var file = files[i];
                // Relativer Pfad im Zielordner (null: liegt nicht darin, dann ohne Vermerk, Sperre und Verschieben).
                string? rel = Path.GetRelativePath(root, file);
                if (relOf is not null)
                {
                    var dirRel = relOf[Path.GetDirectoryName(file)!];
                    rel = dirRel is null ? null : dirRel.Length == 0 ? Path.GetFileName(file) : Path.Combine(dirRel, Path.GetFileName(file));
                }
                var start = new FileStart(i + 1, files.Count, picked is not null ? picked.Display(file) : Path.GetRelativePath(root, file), file);
                observer.FileStarted(start);
                var end = await VerifyFileAsync(root, rel, file, opt, ct);
                Counters.Count(end);
                observer.FileFinished(start, end);
                if (end.Outcome == Outcome.Cancelled) { cancelled = true; break; }
            }
        }
        finally
        {
            observer.RunFinished(Counters, cancelled || ct.IsCancellationRequested);
        }
    }

    private static IEnumerable<string> Extensions(Profile p) => p.Extensions.Concat(Profile.DefaultExtensions).Append(".mkv");

    private async Task<FileEnd> VerifyFileAsync(string root, string? rel, string file, VerifyOptions opt, CancellationToken ct)
    {
        long size;
        try { size = new FileInfo(file).Length; } catch { return new FileEnd(Outcome.Error, L.T("Datei nicht lesbar.", "File not readable.")); }
        // Vermerke gelten für den Zielordner: unter dem Pfad im Ziel (gleich, wie die Datei gewählt wurde).
        var marked = rel is null ? null : Path.Combine(root, rel);
        if (marked is not null && MarkList.IsVerified(root, marked, size)) return new FileEnd(Outcome.AlreadyOk, L.T("Bereits geprüft und seitdem unverändert.", "Already checked and unchanged since.")) { Label = Verified };

        // Gesperrt wird nur im Zielordner (dort arbeiten auch Läufe anderer PCs); außerhalb wird nur gelesen, ohne Sperrdatei.
        FileLock? lkTry = null;
        if (marked is not null)
        {
            string owner;
            try { lkTry = FileLock.TryAcquire(Path.ChangeExtension(file, ".lock"), profile.LockStaleHours, out owner, "Prueflauf"); }
            catch (Exception ex) { return new FileEnd(Outcome.Error, L.T("Sperre nicht möglich: ", "Lock not possible: ") + ex.Message); }
            if (lkTry is null) return new FileEnd(Outcome.OtherPc, L.T($"bei {owner} in Arbeit", $"in progress on {owner}"));
        }
        using var lk = lkTry;

        MediaInfo? media;
        try { media = await tools.ProbeAsync(file, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { media = null; observer.Line(new InfoLine("ffprobe", ex.Message, LineKind.Warn)); }
        if (media is null)
            return new FileEnd(Outcome.Error, L.T("Prüfung nicht möglich (ffprobe liefert nichts). Nichts verändert.", "Check not possible (ffprobe returned nothing). Nothing changed."));

        var run = new FfmpegRun(tools.FfmpegPath, ArgsBuilder.BuildDecodeTest(file, true, FfmpegTools.NullTarget),
            new RunOptions { DurationSeconds = media.DurationSeconds, SourceFps = media.Fps, Priority = Priority });
        try { await WaitWhilePausedAsync(ct); }
        catch (OperationCanceledException) { return new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")); }
        lock (_pauseLock)
        {
            _current = run;
            if (_paused) run.Pause();
        }
        RunResult res;
        try { res = await run.RunAsync(new SyncProgress<ProgressInfo>(pi => observer.Progress("Decode", pi)), ct); }
        finally { lock (_pauseLock) _current = null; }
        if (res.Cancelled) return new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled."));
        if (!res.Started) throw new InvalidOperationException(res.ErrorLines.FirstOrDefault() ?? "ffmpeg");

        var errors = ArgsBuilder.DecodeErrors(res.ErrorLines);
        if (res.ErrorLines.Any(FfmpegErrors.IsReadError))
        {
            foreach (var l in res.ErrorLines.TakeLast(5)) observer.Line(new InfoLine("ffmpeg", l, LineKind.Warn));
            return new FileEnd(Outcome.Error, L.T("Lesefehler (Netzwerk?). Nichts verändert, beim nächsten Prüflauf erneut.", "Read error (network?). Nothing changed, checked again next time."));
        }
        if (errors.Count == 0 && res.ExitCode == 0)
        {
            if (marked is not null) MarkList.MarkVerified(root, marked, size, "im Prueflauf");
            return new FileEnd(Outcome.Encoded, L.T("Vollständig dekodiert, keine Fehler.", "Fully decoded, no errors.")) { Label = Verified };
        }
        foreach (var l in (errors.Count > 0 ? errors : res.ErrorLines).TakeLast(15)) observer.Line(new InfoLine("ffmpeg", l, LineKind.Error));
        if (errors.Count == 0)
        {
            return new FileEnd(Outcome.Error, L.T($"Prüfung unvollständig (Exit-Code {res.ExitCode}). Nichts verändert.", $"Check incomplete (exit code {res.ExitCode}). Nothing changed."));
        }

        try { File.AppendAllText(ReportFile, $"{DateTime.Now:yyyy-MM-dd HH:mm}  DEFEKT  {file}{Environment.NewLine}"); } catch { }
        if (!opt.DeleteBroken) return new FileEnd(Outcome.Error, L.T("Beschädigt. Im Prüfbericht vermerkt.", "Damaged. Noted in the verification report."));
        if (rel is null || marked is null)
            return new FileEnd(Outcome.Error, L.T("Beschädigt. Im Prüfbericht vermerkt, nicht verschoben: die Datei liegt nicht im Zielordner des Profils.",
                                                  "Damaged. Noted in the verification report, not moved: the file is not in the profile's target folder."));
        if (rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0].Equals(LibraryPaths.BrokenFolder, StringComparison.OrdinalIgnoreCase))
            return new FileEnd(Outcome.Error, L.T($"Beschädigt. Im Prüfbericht vermerkt, liegt schon in {LibraryPaths.BrokenFolder}.", $"Damaged. Noted in the verification report, already in {LibraryPaths.BrokenFolder}."));

        var target = Path.Combine(root, LibraryPaths.BrokenFolder, rel);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(file, target, overwrite: true);
        }
        catch (Exception ex)
        {
            return new FileEnd(Outcome.Error, L.T("Beschädigt, Verschieben fehlgeschlagen: ", "Damaged, moving failed: ") + ex.Message);
        }
        MarkList.Clear(root, marked);
        return new FileEnd(Outcome.Error, L.T($"Beschädigt, nach {LibraryPaths.BrokenFolder} verschoben. Der nächste normale Lauf kodiert die Quelle neu.",
                                               $"Damaged, moved to {LibraryPaths.BrokenFolder}. The next normal run re-encodes the source."));
    }
}
