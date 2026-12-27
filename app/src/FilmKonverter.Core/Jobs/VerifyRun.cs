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

    // Files stammt aus ganzen Ordnern: schon Geprüftes und seither Unverändertes wird wie im normalen Prüflauf übersprungen.
    public bool FromFolder { get; init; }

    // Was in den letzten Minuten geändert wurde, wird vielleicht noch geschrieben und kommt später dran.
    // Gezielt gewählte Dateien warten nur, solange sie noch geschrieben werden.
    public int SkipNewerThanMinutes { get; init; } = 10;
}

public sealed class VerifyRun(Profile profile, FfmpegTools tools, IRunObserver observer) : IFileSkip
{
    private readonly object _pauseLock = new();
    private readonly FileSkipper _skip = new();

    public bool SkipFile(int slot, int number) => _skip.Skip(number);
    private FfmpegRun? _current;
    private volatile bool _paused;
    public RunCounters Counters { get; } = new();
    public bool StopAfterCurrent { get; set; }
    public System.Diagnostics.ProcessPriorityClass Priority { get; init; } = System.Diagnostics.ProcessPriorityClass.Normal;

    // Stall-Wächter wie beim Kodieren: ein ffmpeg, das so lange nichts tut (NAS hängt), wird beendet; nichts wird verändert.
    public TimeSpan? StallTimeout { get; init; } = TimeSpan.FromMinutes(15);

    public bool IsPaused => _paused;

    // Die Pause gilt für den ganzen Lauf: ein laufendes ffmpeg wird angehalten, und vor der nächsten Datei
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
        // Wie die anderen Läufe: eine Profiländerung während des Laufs schreibt die Vermerke nicht in eine andere Ablage.
        using var linked = DataStore.KeepLinked(profile.OutputDir, profile.InputDir);
        try
        {
            var root = profile.OutputDir;
            await Task.Run(() => DataStore.Sync(root), ct);
            List<string> files;
            PickedFiles? picked = null;
            Dictionary<string, string?>? relOf = null;
            if (opt.Files is { Count: > 0 })
            {
                picked = await Task.Run(() => PickedFiles.Of(opt.Files, Extensions(profile), root), ct);
                observer.ScanStarted(picked.CommonFolder ?? root);
                files = picked.Files;
                // Lage im Zielordner je Ordner (auch bei anderer Schreibweise, Laufwerksbuchstabe gegen UNC); null = liegt nicht darin.
                var dirs = files.Select(f => Path.GetDirectoryName(f)!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                relOf = await Task.Run(() => dirs.ToDictionary(d => d, d => string.IsNullOrWhiteSpace(root) ? null : Scanner.RelativeInside(d, root), StringComparer.OrdinalIgnoreCase), ct);
                var left = new List<string>();
                if (picked.WrongType > 0) left.Add(L.T($"{picked.WrongType} keine Videodateien", $"{picked.WrongType} not video files"));
                left.AddRange(picked.OtherReasons());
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
                // Die Tagesgrenze fragt je Datei das NAS ab: mit im Hintergrund und abbrechbar, sonst stünde der Start bei tausenden Folgen.
                var cut = opt.Days > 0 ? DateTime.Now.AddDays(-Math.Min(opt.Days, 36500)) : (DateTime?)null;
                // Nachbessern und Reparieren behalten die alten Zeitstempel: geprüft, aber in anderer Größe, zählt wie neu.
                var (scan, recent) = await Task.Run(() =>
                {
                    var s = Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], SkipNewerThan = Window(opt), Cancel = ct });
                    var sizes = cut is null ? null : MarkList.VerifiedSizes(root);
                    var r = cut is not { } c ? s.Files
                        : s.Files.Where(f =>
                        {
                            ct.ThrowIfCancellationRequested();
                            var fi = new FileInfo(f);
                            return fi.LastWriteTime >= c || fi.CreationTime >= c
                                   || sizes!.TryGetValue(MarkList.VerifyKey(Path.GetRelativePath(root, f)), out var known) && !known.Contains(fi.Length);
                        }).ToList();
                    return (s, r);
                }, ct);
                files = recent;
                if (scan.TooNew > 0)
                {
                    Counters.Filtered = scan.TooNew;
                    Counters.TooNew = scan.TooNew;
                    Counters.FilterText = L.T($"{scan.TooNew} in den letzten {opt.SkipNewerThanMinutes} Minuten geändert (werden vielleicht noch geschrieben)",
                                              $"{scan.TooNew} changed in the last {opt.SkipNewerThanMinutes} minutes (may still be written)");
                    observer.Status(L.T($"{files.Count} Dateien gefunden, ausgelassen: {Counters.FilterText}.", $"{files.Count} files found, left out: {Counters.FilterText}."));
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
                var fct = _skip.Begin(ct, start.Number);
                FileEnd end;
                try { end = await VerifyFileAsync(root, rel, file, opt, fct); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { end = new FileEnd(Outcome.Cancelled, ""); }
                if (_skip.End(ct) && end.Outcome is Outcome.Cancelled or Outcome.Error) end = FileSkipper.Skipped();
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

    private static TimeSpan Window(VerifyOptions opt) => TimeSpan.FromMinutes(Math.Max(0, opt.SkipNewerThanMinutes));

    private static FileEnd TooNew() => new(Outcome.Skipped,
        L.T("Zu neu: wird vielleicht noch geschrieben. Nichts verändert, beim nächsten Prüflauf erneut.", "Too new: may still be being written. Nothing changed, checked again next time."));

    private static FileEnd TooNewChanged() => new(Outcome.Skipped,
        L.T("Zu neu: die Datei hat sich während der Prüfung geändert (wird vielleicht noch geschrieben). Nichts verschoben, nichts vermerkt, beim nächsten Prüflauf erneut.",
            "Too new: the file changed during the check (may still be being written). Nothing moved, nothing noted, checked again next time."));

    private static void ForgetVerified(string root, string marked, long size)
    {
        try
        {
            var f = MarkList.VerifyFile(root, marked, size);
            if (!File.Exists(f)) return;
            File.Delete(f);
            DataStore.BackupDelete(root, f);
        }
        catch
        {
        }
    }

    // ffmpeg kam nicht an die Datei (NAS kurz weg, von einem anderen Programm gesperrt): sagt nichts über die Datei.
    // Eine kaputte Datei meldet beim Öffnen "Invalid data found" und zählt weiter als Schaden. Nur der Grund hinter
    // "Error opening input:" zählt: die Zeile "Error opening input file <Pfad>." enthält den Pfad (z. B. "The Social Network").
    public static bool CannotOpen(string line)
    {
        var reason = ReasonAfter(line, "Error opening input: ") ?? ReasonAfter(line, "Error opening input files: ");
        return reason is not null
            && (reason.Contains("No such file", StringComparison.OrdinalIgnoreCase) || reason.Contains("Permission denied", StringComparison.OrdinalIgnoreCase)
                || LibraryRun.IsIoReadError([reason]));
    }

    /// <summary>Lesen scheiterte an Netz oder Datenträger: sagt nichts darüber, ob die Datei beschädigt ist.</summary>
    public static bool CouldNotRead(IReadOnlyCollection<string> lines) =>
        LibraryRun.IsIoReadError(FfmpegErrors.ReadErrors(lines)) || lines.Any(CannotOpen);

    private static string? ReasonAfter(string line, string marker)
    {
        var i = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        return i < 0 ? null : line[(i + marker.Length)..];
    }

    private async Task<FileEnd> VerifyFileAsync(string root, string? rel, string file, VerifyOptions opt, CancellationToken ct)
    {
        long size;
        DateTime written;
        try
        {
            var fi = new FileInfo(file);
            size = fi.Length;
            written = fi.LastWriteTimeUtc;
            // Eine Datei, die noch geschrieben wird, ergäbe einen falschen DEFEKT-Befund. Gezielt gewählte
            // Dateien warten nur, solange sie noch offen sind (das Zeitfenster gilt für die Suche).
            if (opt.Files is { Count: > 0 } ? Scanner.StillBeingWritten(file) : Scanner.IsFresh(fi, Window(opt))) return TooNew();
        }
        catch
        {
            return new FileEnd(Outcome.Error, L.T("Datei nicht lesbar.", "File not readable."));
        }
        // Vermerke gelten für den Zielordner: unter dem Pfad im Ziel (gleich, wie die Datei gewählt wurde).
        var marked = rel is null ? null : Path.Combine(root, rel);
        // Ausdrücklich gewählt heißt: jetzt prüfen, auch wenn ein Prüfvermerk da ist (der Vermerk wird danach neu geschrieben).
        if (marked is not null && (opt.Files is not { Count: > 0 } || opt.FromFolder) && MarkList.IsVerified(root, marked, size))
            return new FileEnd(Outcome.AlreadyOk, L.T("Bereits geprüft und seitdem unverändert.", "Already checked and unchanged since.")) { Label = Verified };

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
            new RunOptions { DurationSeconds = media.PlaySeconds, SourceFps = media.Fps, Priority = Priority, StallTimeout = StallTimeout });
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
        // Hängt ffmpeg (NAS, Datenträger), sagt das nichts über die Datei: wie ein Lesefehler, nichts verschieben, nichts vermerken.
        if (res.Stalled)
        {
            foreach (var l in res.ErrorLines.TakeLast(3)) observer.Line(new InfoLine("ffmpeg", l, LineKind.Warn));
            return new FileEnd(Outcome.Error, L.T("ffmpeg hängt (keine Rückmeldung mehr, Netzwerk oder Datenträger?). Nichts verändert, beim nächsten Prüflauf erneut.",
                                                  "ffmpeg is stuck (no response, network or disk?). Nothing changed, checked again next time."));
        }

        var errors = ArgsBuilder.DecodeErrors(res.ErrorLines);
        if (CouldNotRead(res.ErrorLines))
        {
            foreach (var l in res.ErrorLines.TakeLast(5)) observer.Line(new InfoLine("ffmpeg", l, LineKind.Warn));
            return new FileEnd(Outcome.Error, L.T("Lesefehler (Netzwerk?). Nichts verändert, beim nächsten Prüflauf erneut.", "Read error (network?). Nothing changed, checked again next time."));
        }
        // Während der Prüfung geändert oder noch offen (Kopie, anderes Werkzeug): der Befund gilt für eine andere Fassung.
        var changed = FileReplace.Stamp(file) != (size, written) || Scanner.StillBeingWritten(file);
        if (errors.Count == 0 && res.ExitCode == 0)
        {
            if (changed) return new FileEnd(Outcome.Skipped, L.T("Datei hat sich während der Prüfung geändert. Nichts vermerkt, beim nächsten Prüflauf erneut.", "File changed during the check. Nothing noted, checked again next time."));
            if (marked is not null) MarkList.MarkVerified(root, marked, size, "im Prueflauf");
            return new FileEnd(Outcome.Encoded, L.T("Vollständig dekodiert, keine Fehler.", "Fully decoded, no errors.")) { Label = Verified };
        }
        foreach (var l in (errors.Count > 0 ? errors : res.ErrorLines).TakeLast(15)) observer.Line(new InfoLine("ffmpeg", l, LineKind.Error));
        if (errors.Count == 0)
        {
            return new FileEnd(Outcome.Error, L.T($"Prüfung unvollständig (Exit-Code {res.ExitCode}). Nichts verändert.", $"Check incomplete (exit code {res.ExitCode}). Nothing changed."));
        }
        // Fehler in einer Datei, die gerade noch wächst, sind kein Schaden: kein DEFEKT-Bericht, nichts verschieben.
        if (changed) return TooNewChanged();
        // Sonst verschöbe jeder Prüflauf die Datei und der nächste Lauf baute sie aus demselben Original wieder auf.
        // Mehr Fehler als beim Übernehmen sind neuer Schaden und zählen wie bei jeder anderen Datei.
        var errorCount = Math.Max(errors.Count, res.DecodeErrorCount);
        if (marked is not null && MarkList.SourceErrors(root, marked, size) is { } known && (known < 0 || SameDamage(known, errorCount)))
        {
            if (known < 0) MarkList.MarkSourceDamaged(root, marked, size, errorCount);
            MarkList.MarkVerified(root, marked, size, "im Prueflauf, Fehler wie im Original");
            return new FileEnd(Outcome.Skipped, L.T("Fehler wie im Original (Video unverändert übernommen). Nichts verschoben.",
                                                    "Same errors as the original (video copied unchanged). Nothing moved."));
        }
        // Ab hier wird vermerkt und verschoben: ein Überspringen, das jetzt noch ankommt, darf das Ergebnis nicht mehr als „nichts verändert“ ausgeben.
        if (!_skip.Commit()) return new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled."));

        try { File.AppendAllText(ReportFile, $"{DateTime.Now:yyyy-MM-dd HH:mm}  DEFEKT  {file}{Environment.NewLine}"); } catch { }
        // Ein älterer Prüfvermerk (gleiche Größe) gilt nicht mehr: sonst übersähe der nächste Prüflauf die Datei.
        if (marked is not null) ForgetVerified(root, marked, size);
        if (!opt.DeleteBroken) return new FileEnd(Outcome.Error, L.T("Beschädigt. Im Prüfbericht vermerkt.", "Damaged. Noted in the verification report."));
        if (rel is null || marked is null)
            return new FileEnd(Outcome.Error, L.T("Beschädigt. Im Prüfbericht vermerkt, nicht verschoben: die Datei liegt nicht im Zielordner des Profils.",
                                                  "Damaged. Noted in the verification report, not moved: the file is not in the profile's target folder."));
        // Alle Arbeitsordner (_Defekt, _Test, _Pruefung, _Originale ...): dort wird nichts verschoben, auch bei anderer Schreibweise des Pfads.
        if (Scanner.ExcludedFolderOf(rel) is { } work)
            return new FileEnd(Outcome.Error, work.Equals(LibraryPaths.BrokenFolder, StringComparison.OrdinalIgnoreCase)
                ? L.T($"Beschädigt. Im Prüfbericht vermerkt, liegt schon in {LibraryPaths.BrokenFolder}.", $"Damaged. Noted in the verification report, already in {LibraryPaths.BrokenFolder}.")
                : L.T($"Beschädigt. Im Prüfbericht vermerkt, nicht verschoben: liegt im Arbeitsordner {work}.", $"Damaged. Noted in the verification report, not moved: it is in the work folder {work}."));

        var target = Path.Combine(root, LibraryPaths.BrokenFolder, rel);
        try
        {
            // Unmittelbar vor dem Verschieben noch einmal: überschreiben (overwrite) darf nur die geprüfte Fassung.
            if (FileReplace.Stamp(file) != (size, written) || Scanner.StillBeingWritten(file)) return TooNewChanged();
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

    // Etwas Spielraum: ein neueres ffmpeg meldet denselben Schaden oft mit ein paar Zeilen mehr. Neuer Schaden bringt viele.
    public static bool SameDamage(int known, int errors) => errors <= known + Math.Max(2, known / 10);
}
