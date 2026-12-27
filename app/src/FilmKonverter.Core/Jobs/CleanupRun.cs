using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

public sealed class CleanupOptions
{
    public bool DryRun { get; init; }

    public string? Folder { get; init; }

    // Gezielt ausgewählte MKV-Dateien: wird gesetzt, gilt nur diese Liste (statt Folder bzw. Zielordner).
    public IReadOnlyList<string>? Files { get; init; }

    public bool ApplyProfileRules { get; init; } = true;

    public int SkipNewerThanMinutes { get; init; } = 10;
}

public enum ChangeKind
{
    AudioConvert,
    AudioRemove,
    AudioDefault,
    AudioFlags,
    SubtitleRemove,
    SubtitleConvert,
    SubtitleDefault,
    SubtitleFlags,
    Attachments,
    Level,
    Lost,
}

public sealed record FileChange(ChangeKind Kind, string Text);

public sealed record TouchUpPlan(AudioPlan Audio, SubtitlePlan Subs, IReadOnlyList<int> Attachments, HevcLevel.Level? FixLevel,
    IReadOnlyList<FileChange> Changes, IReadOnlyList<FileChange> Losses);

public sealed class CleanupRun(Profile profile, FfmpegTools tools, IRunObserver observer) : IFileSkip
{
    private readonly object _pauseLock = new();
    private readonly FileSkipper _skip = new();

    public bool SkipFile(int slot, int number) => _skip.Skip(number);
    private FfmpegRun? _current;
    private volatile bool _paused;
    public RunCounters Counters { get; } = new();
    public bool StopAfterCurrent { get; set; }
    public System.Diagnostics.ProcessPriorityClass Priority { get; init; } = System.Diagnostics.ProcessPriorityClass.Normal;
    public ProbeCache? Cache { get; init; } = ProbeCache.Shared;
    public bool WriteStatsLog { get; init; } = true;

    // Pause zwischen den Versuchen, eine gerade geöffnete Datei zu ersetzen (Tests verkürzen sie).
    public TimeSpan MoveRetryDelay { get; init; } = FileReplace.DefaultDelay;

    // Stall-Wächter wie beim Kodieren: ein ffmpeg, das so lange nichts tut (NAS hängt), wird beendet; das Original bleibt.
    public TimeSpan? StallTimeout { get; init; } = TimeSpan.FromMinutes(15);

    private sealed class StalledException() : Exception("ffmpeg stalled");

    private static FileEnd Stuck() => new(Outcome.Error,
        L.T("ffmpeg hängt (keine Rückmeldung mehr, Netzwerk oder Datenträger?). Ergebnis verworfen, Original bleibt, nichts vermerkt, beim nächsten Mal erneut.",
            "ffmpeg is stuck (no response, network or disk?). Result discarded, the original stays, nothing noted, tried again next time."));

    public bool IsPaused => _paused;

    // Die Pause gilt für den ganzen Lauf: ein laufendes ffmpeg wird angehalten, und vor der nächsten Datei
    // und vor jedem weiteren ffmpeg-Start wird gewartet. Sonst ginge eine Pause zwischen zwei Schritten (Suche, Prüfung) verloren.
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

    private void Info(string label, string text, LineKind kind = LineKind.Info) => observer.Line(new InfoLine(label, text, kind));

    public static Profile PlayabilityRules(Profile p)
    {
        var r = p.Clone();
        r.AudioLanguages = "";
        r.DefaultAudioLanguage = "";
        r.RemoveCommentary = false;
        r.RemoveAudioDescription = false;
        r.SubtitleLanguages = "";
        r.RemoveImageSubtitles = false;
        r.ForcedSubtitles = ForcedSubtitleMode.Keep;
        r.KeepAttachments = true;
        r.ConvertLosslessAudio = true;
        r.ConvertDts = true;
        return r;
    }

    // Gleicher Ordner unter anderer Schreibweise (Laufwerksbuchstabe gegen UNC): siehe Scanner.RelativeInside.
    public static string? TargetRelative(string root, string outputDir) => Scanner.RelativeInside(root, outputDir);

    private int CountOtherVideos(string root, CancellationToken ct)
    {
        try
        {
            var exts = profile.Extensions.Concat(Profile.DefaultExtensions)
                .Select(e => e.StartsWith('.') ? e : "." + e)
                .Where(e => !e.Equals(".mkv", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return exts.Count == 0 ? 0 : Scanner.Find(root, new ScanFilter { Extensions = exts, Cancel = ct }).Files.Count;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return 0;
        }
    }

    private sealed record FileResult(FileEnd End, IReadOnlyList<FileChange> Changes, bool Counted = false, bool WouldChange = false);

    public async Task RunAsync(CleanupOptions opt, CancellationToken ct)
    {
        // Die Zuordnung Ziel → Quelle (Ablage der Vermerke) bleibt während des Laufs fest.
        using var linked = DataStore.KeepLinked(profile.OutputDir, profile.InputDir);
        var cancelled = false;
        List<string>? files = null;
        var changedFiles = 0;
        var totals = new SortedDictionary<ChangeKind, int>();
        try
        {
            var rules = opt.ApplyProfileRules ? profile : PlayabilityRules(profile);
            var window = TimeSpan.FromMinutes(Math.Max(0, opt.SkipNewerThanMinutes));
            var left = new List<string>();
            string root;
            string? targetRel;
            Dictionary<string, string?>? targetOf = null;
            PickedFiles? picked = null;
            if (opt.Files is { Count: > 0 })
            {
                // Einzeldateien: genau diese Liste, ohne Suche. Ziel und Vermerke je Ordner der Datei bestimmen, so stimmen sie auch,
                // wenn die Dateien aus verschiedenen Ordnern (oder gar nicht aus dem Zielordner) kommen.
                if (!string.IsNullOrWhiteSpace(profile.OutputDir)) await Task.Run(() => DataStore.Sync(profile.OutputDir), ct);
                picked = await Task.Run(() => PickedFiles.Of(opt.Files, [".mkv"], string.IsNullOrWhiteSpace(profile.OutputDir) ? null : profile.OutputDir), ct);
                root = picked.CommonFolder ?? Path.GetDirectoryName(picked.Files.FirstOrDefault() ?? "") ?? "";
                observer.ScanStarted(root);
                var dirs = picked.Files.Select(f => Path.GetDirectoryName(f)!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                targetOf = await Task.Run(() => dirs.ToDictionary(d => d, d => TargetRelative(d, profile.OutputDir), StringComparer.OrdinalIgnoreCase), ct);
                targetRel = null;
                files = picked.Files;
                if (picked.WrongType > 0) left.Add(L.T($"{picked.WrongType} keine MKV-Dateien (nur MKV wird nachgebessert)", $"{picked.WrongType} not MKV files (only MKV is touched up)"));
                left.AddRange(picked.OtherReasons());
                if (picked.Missing > 0) left.Add(L.T($"{picked.Missing} nicht gefunden", $"{picked.Missing} not found"));
                Counters.Filtered = picked.Unsuitable + picked.Missing;
            }
            else
            {
                root = string.IsNullOrWhiteSpace(opt.Folder) ? profile.OutputDir : opt.Folder.Trim();
                if (!Directory.Exists(root)) throw new DirectoryNotFoundException(L.T($"Ordner nicht erreichbar: {root}", $"Folder not reachable: {root}"));
                if (!string.IsNullOrWhiteSpace(profile.OutputDir)) await Task.Run(() => DataStore.Sync(profile.OutputDir), ct);
                observer.ScanStarted(root);
                var (scan, others, rel) = await Task.Run(() => (
                    Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], SkipNewerThan = window, Cancel = ct }),
                    CountOtherVideos(root, ct),
                    TargetRelative(root, profile.OutputDir)), ct);
                files = scan.Files;
                targetRel = rel;
                if (others > 0) left.Add(L.T($"{others} andere Videodateien (nur MKV wird nachgebessert)", $"{others} other video files (only MKV is touched up)"));
                if (scan.TooNew > 0) left.Add(L.T($"{scan.TooNew} in den letzten {opt.SkipNewerThanMinutes} Minuten geändert (werden vielleicht noch geschrieben)", $"{scan.TooNew} changed in the last {opt.SkipNewerThanMinutes} minutes (may still be written)"));
                Counters.Filtered = others + scan.TooNew;
            }
            Counters.Total = files.Count;
            Counters.FilterText = string.Join(", ", left);
            observer.ScanDone(files.Count);
            if (left.Count > 0)
                observer.Status(picked is not null
                    ? L.T($"{files.Count} MKV-Dateien ausgewählt, ausgelassen: {Counters.FilterText}.", $"{files.Count} MKV files selected, left out: {Counters.FilterText}.")
                    : L.T($"{files.Count} MKV-Dateien gefunden, ausgelassen: {Counters.FilterText}.", $"{files.Count} MKV files found, left out: {Counters.FilterText}."));
            if (!opt.ApplyProfileRules)
                observer.Status(L.T("Nur Abspielbarkeit: keine Spur entfällt. Ton, den Fernseher nicht abspielen, wird umgewandelt, auch wenn die Umwandlung im Profil ausgeschaltet ist.",
                                    "Playability only: no track is dropped. Audio that TVs cannot play is converted, even if conversion is switched off in the profile."));
            if (opt.DryRun) observer.Status(L.T("Probelauf: es wird nichts verändert.", "Dry run: nothing is changed."));

            for (var i = 0; i < files.Count; i++)
            {
                if (ct.IsCancellationRequested || StopAfterCurrent) { cancelled = true; break; }
                try { await WaitWhilePausedAsync(ct); }
                catch (OperationCanceledException) { cancelled = true; break; }
                if (ct.IsCancellationRequested || StopAfterCurrent) { cancelled = true; break; }
                var file = files[i];
                long size = 0;
                try { size = new FileInfo(file).Length; } catch { }
                var start = new FileStart(i + 1, files.Count, picked is not null ? picked.Display(file) : Path.GetRelativePath(root, file), file, size);
                observer.FileStarted(start);
                var fct = _skip.Begin(ct, start.Number);
                FileResult res;
                try
                {
                    res = picked is not null && targetOf is not null
                        ? await CleanFileAsync(Path.GetDirectoryName(file)!, targetOf.GetValueOrDefault(Path.GetDirectoryName(file)!), file, opt, rules, window, fct)
                        : await CleanFileAsync(root, targetRel, file, opt, rules, window, fct);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { res = new FileResult(new FileEnd(Outcome.Cancelled, ""), []); }
                // Von Hand übersprungen: nur wenn die Datei nicht schon fertig ersetzt war (dann zählt das Ergebnis).
                if (_skip.End(ct) && res.End.Outcome is Outcome.Cancelled or Outcome.Error) res = new FileResult(FileSkipper.Skipped(), []);
                if (res.Counted)
                {
                    changedFiles++;
                    foreach (var k in res.Changes.Select(c => c.Kind).Distinct()) totals[k] = totals.GetValueOrDefault(k) + 1;
                }
                if (res.WouldChange) { Counters.Processed++; Counters.WouldChange++; }
                else Counters.Count(res.End);
                observer.FileFinished(start, res.End);
                if (res.End.Outcome == Outcome.Cancelled) { cancelled = true; break; }
            }
        }
        finally
        {
            Cache?.Save();
            if (files is not null)
            {
                var text = Summary(opt.DryRun, changedFiles, Counters.Processed, totals);
                observer.Line(new InfoLine(L.T("Summe", "Total"), text, changedFiles > 0 ? LineKind.Ok : LineKind.Dim));
                observer.Status(text);
            }
            observer.RunFinished(Counters, cancelled || ct.IsCancellationRequested);
        }
    }

    public static string KindText(ChangeKind k) => k switch
    {
        ChangeKind.AudioConvert => L.T("Ton umwandeln", "convert audio"),
        ChangeKind.AudioRemove => L.T("Tonspuren entfernen", "remove audio tracks"),
        ChangeKind.AudioDefault => L.T("Standard-Tonspur", "default audio track"),
        ChangeKind.AudioFlags => L.T("Ton-Kennzeichen", "audio flags"),
        ChangeKind.SubtitleRemove => L.T("Untertitel entfernen", "remove subtitles"),
        ChangeKind.SubtitleConvert => L.T("Untertitel umwandeln", "convert subtitles"),
        ChangeKind.SubtitleDefault => L.T("Bild-Untertitel nicht mehr Standard", "image subtitles no longer default"),
        ChangeKind.SubtitleFlags => L.T("Untertitel-Kennzeichen", "subtitle flags"),
        ChangeKind.Attachments => L.T("Anhänge entfernen", "remove attachments"),
        ChangeKind.Level => L.T("Video-Level korrigieren", "correct video level"),
        _ => L.T("nicht übernehmbare Spuren", "tracks that cannot be carried over"),
    };

    public static string Summary(bool dryRun, int changedFiles, int checkedFiles, IReadOnlyDictionary<ChangeKind, int> totals)
    {
        var kinds = string.Join(" · ", totals.Select(t => $"{KindText(t.Key)}: {t.Value}"));
        if (dryRun)
            return changedFiles == 0
                ? L.T($"Probelauf: nichts zu ändern ({checkedFiles} Dateien geprüft).", $"Dry run: nothing to change ({checkedFiles} files checked).")
                : L.T($"Probelauf: zu ändern wären {changedFiles} von {checkedFiles} Dateien, nichts wurde angefasst. Dateien je Änderung: {kinds}",
                      $"Dry run: {changedFiles} of {checkedFiles} files would be changed, nothing was touched. Files per change: {kinds}");
        return changedFiles == 0
            ? L.T($"Nichts nachgebessert ({checkedFiles} Dateien geprüft).", $"Nothing touched up ({checkedFiles} files checked).")
            : L.T($"Nachgebessert: {changedFiles} von {checkedFiles} Dateien. Dateien je Änderung: {kinds}",
                  $"Touched up: {changedFiles} of {checkedFiles} files. Files per change: {kinds}");
    }

    public static TouchUpPlan Analyze(MediaInfo media, Profile profile, Profile rules, bool playabilityOnly)
    {
        var audio = AudioPlanner.Plan(media, rules);
        var subs = AudioPlanner.PlanSubtitles(media, rules);
        var attachments = AudioPlanner.PlanAttachments(media, rules);
        var changes = new List<FileChange>();
        var losses = new List<FileChange>();
        void Add(ChangeKind k, string de, string en) => changes.Add(new FileChange(k, L.T(de, en)));
        StreamInfo? Source(int index) => media.Streams.FirstOrDefault(x => x.Index == index);

        foreach (var r in audio.Removed) Add(ChangeKind.AudioRemove, $"Ton entfernen: {r}", $"remove audio: {r}");
        foreach (var t in audio.Tracks.Where(t => t.Convert))
        {
            var text = t.Codec == "flac"
                ? L.T($"Ton verlustfrei umpacken: {t.Text}", $"repack audio losslessly: {t.Text}")
                : L.T($"Ton umwandeln, damit Fernseher ihn direkt abspielen: {t.Text}", $"convert audio so TVs play it directly: {t.Text}");
            if (t.NewTitle is not null)
                text += t.NewTitle.Length == 0
                    ? L.T($" · Titel „{t.SourceTitle}“ entfällt (nannte das alte Format)", $" · title “{t.SourceTitle}” is dropped (named the old format)")
                    : L.T($" · Titel „{t.SourceTitle}“ wird „{t.NewTitle}“", $" · title “{t.SourceTitle}” becomes “{t.NewTitle}”");
            if (playabilityOnly && t.Codec != "flac" && !(t.Lossless ? profile.ConvertLosslessAudio : profile.ConvertDts))
                text += L.T(" (gehört zur Abspielbarkeit, auch wenn die Umwandlung im Profil ausgeschaltet ist)", " (part of playability, even though conversion is switched off in the profile)");
            changes.Add(new FileChange(ChangeKind.AudioConvert, text));
        }
        if (audio.MovedFirst && audio.Tracks.Count > 0)
            Add(ChangeKind.AudioDefault, $"Standard-Tonspur an die erste Stelle: {audio.Tracks[0].SourceText} (viele Fernseher spielen nur die erste Tonspur direkt ab)",
                $"default audio track to the first position: {audio.Tracks[0].SourceText} (many TVs only play the first audio track directly)");
        foreach (var t in audio.Tracks.Where(t => t.Disposition is not null))
        {
            if (Source(t.SourceIndex) is not { } s || AudioPlanner.CurrentDisposition(s) == t.Disposition) continue;
            var isDefault = t.Disposition!.Contains("default");
            if (isDefault && audio.MovedFirst && t.OutputIndex == 0) continue;
            if (isDefault) Add(ChangeKind.AudioDefault, $"Standard-Tonspur: {t.SourceText}", $"default audio: {t.SourceText}");
            else Add(ChangeKind.AudioFlags, $"Kennzeichen ändern: {t.SourceText}", $"change flags: {t.SourceText}");
        }

        var byRule = subs.Removed.ToList();
        foreach (var u in subs.Unsupported) byRule.Remove(u);
        foreach (var r in byRule) Add(ChangeKind.SubtitleRemove, $"Untertitel entfernen: {r}", $"remove subtitle: {r}");
        foreach (var t in subs.Tracks)
        {
            if (t.Codec is not null) Add(ChangeKind.SubtitleConvert, $"Untertitel umwandeln: {t.SourceText}", $"convert subtitle: {t.SourceText}");
            if (t.Disposition is null || Source(t.SourceIndex) is not { } s || AudioPlanner.CurrentDisposition(s) == t.Disposition) continue;
            if (t.DefaultRemoved)
                Add(ChangeKind.SubtitleDefault, $"Bild-Untertitel nicht mehr als Standard markieren: {t.SourceText} (sonst rechnet der Medienserver beim Abspielen das ganze Video um)",
                    $"no longer flag the image subtitle as default: {t.SourceText} (otherwise the media server converts the whole video on playback)");
            else Add(ChangeKind.SubtitleFlags, $"Untertitel-Kennzeichen: {t.SourceText}", $"subtitle flags: {t.SourceText}");
        }

        var attachCount = media.Attachments.Count();
        if (!rules.KeepAttachments && attachCount > 0)
            Add(ChangeKind.Attachments, $"Anhänge entfernen: {attachCount} (z.B. Schriftarten)", $"remove attachments: {attachCount} (e.g. fonts)");

        var fixLevel = HevcLevel.FixFor(media);
        if (fixLevel is not null)
            Add(ChangeKind.Level, $"Video-Level {HevcLevel.Text(media.Video!.Level)} → {fixLevel.Name} (damit Fernseher direkt abspielen)",
                $"video level {HevcLevel.Text(media.Video!.Level)} → {fixLevel.Name} (so TVs play it directly)");

        void Lose(string de, string en) => losses.Add(new FileChange(ChangeKind.Lost, L.T(de, en)));
        foreach (var u in subs.Unsupported) Lose($"Untertitel entfällt (lässt sich nicht übernehmen): {u}", $"subtitle is lost (cannot be carried over): {u}");
        if (rules.KeepAttachments && attachCount > attachments.Count)
            Lose($"Anhänge ohne Typangabe entfallen: {attachCount - attachments.Count}", $"attachments without a type are lost: {attachCount - attachments.Count}");
        foreach (var s in media.Streams.Where(s => s.CodecType is not ("video" or "audio" or "subtitle" or "attachment")))
        {
            var what = s.CodecName.Length > 0 ? s.CodecName : s.CodecType.Length > 0 ? s.CodecType : "?";
            Lose($"Datenspur entfällt (lässt sich nicht übernehmen): {what}", $"data track is lost (cannot be carried over): {what}");
        }
        return new TouchUpPlan(audio, subs, attachments, fixLevel, changes, losses);
    }

    public static string TempFor(string file) => file + ".gimbo-tmp";

    // Nur frische Zwischendateien zählen als „in Arbeit“, sonst hielte ein Rest nach Absturz die Datei für immer belegt.
    // Laufende Reparaturen halten zusätzlich ihre Sperrdatei. Fehlt die Datei, liefert die Zeit 1601: nicht frisch.
    public static bool FreshTemp(string temp)
    {
        try { return DateTime.UtcNow - File.GetLastWriteTimeUtc(temp) < TimeSpan.FromHours(1); }
        catch { return true; }
    }

    // Rest nach Absturz bei einer Datei, die nichts mehr braucht: sonst fände kein Lauf ihn je wieder. Eine Sperre heißt, ein
    // anderer PC prüft gerade (das kann ohne Schreiben länger als eine Stunde dauern).
    public static void DropStaleTemp(string file)
    {
        var temp = TempFor(file);
        if (File.Exists(temp) && !FreshTemp(temp)
            && !Directory.Exists(Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + ".lock")))
            FileReplace.TryDelete(temp);
    }

    public static DateTime TouchedTime(DateTime oldWriteUtc) => oldWriteUtc.AddSeconds(2);

    private static string Seconds(double s) => s.ToString("0.0", Fmt.De) + " s";

    private static FileEnd TooNew(int minutes) => new(Outcome.Skipped,
        L.T($"Zu neu: in den letzten {minutes} Minuten geändert oder wird noch geschrieben. Beim nächsten Mal.",
            $"Too new: changed in the last {minutes} minutes or still being written. Next time."));

    private async Task<FileResult> CleanFileAsync(string root, string? targetRel, string file, CleanupOptions opt, Profile rules, TimeSpan window, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(file)!;
        var name = Path.GetFileNameWithoutExtension(file);
        var temp = TempFor(file);
        var playabilityOnly = !opt.ApplyProfileRules;
        FileLock? lk = null;
        string? coverDir = null;
        var finished = false;
        static FileResult Plain(FileEnd end) => new(end, []);
        try
        {
            // Arbeitsordner werden nie nachgebessert, auch nicht bei anderer Schreibweise oder wenn einer selbst gewählt wurde:
            // daher über den Pfad relativ zum Zielordner, der von der Schreibweise nicht abhängt.
            var relCheck = targetRel is not null ? Path.Combine(targetRel, Path.GetRelativePath(root, file))
                : Scanner.IsInside(file, profile.OutputDir) ? Path.GetRelativePath(profile.OutputDir, file)
                : null;
            if (relCheck is not null && Scanner.ExcludedFolderOf(relCheck) is { } work)
                return Plain(new FileEnd(Outcome.Skipped, L.T($"Liegt im Arbeitsordner {work}, dort wird nichts nachgebessert.", $"Lies in the work folder {work}, nothing is touched up there.")));

            var seen = new FileInfo(file);
            seen.Refresh();
            if (Scanner.IsFresh(seen, window)) return Plain(TooNew(opt.SkipNewerThanMinutes));

            var media = Cache is not null ? await Cache.GetOrProbeAsync(tools, file, ct) : await tools.ProbeAsync(file, ct);
            if (media?.Video is { CodecName: "hevc", Level: 0 })
            {
                media = await tools.ProbeAsync(file, ct);
                if (media is not null) Cache?.Put(file, media);
            }
            if (media is null) return Plain(new FileEnd(Outcome.Error, L.T("Datei nicht lesbar.", "File not readable.")));
            if (media.Video is null) return Plain(new FileEnd(Outcome.Skipped, L.T("Keine Videospur.", "No video track.")));
            var plan = Analyze(media, profile, rules, playabilityOnly);

            FileResult? Stop(TouchUpPlan p)
            {
                if (p.Changes.Count == 0)
                {
                    DropStaleTemp(file);
                    return Plain(new FileEnd(Outcome.AlreadyOk, L.T("Nichts zu tun.", "Nothing to do.")) { Label = L.T("PASST", "FINE") });
                }
                if (!playabilityOnly || p.Losses.Count == 0) return null;
                foreach (var c in p.Losses) Info(L.T("Hinweis", "Note"), c.Text, LineKind.Warn);
                return Plain(new FileEnd(Outcome.Skipped,
                    L.T($"Nicht verändert: {p.Losses.Count} Spur(en) ließen sich nicht in die neue Datei übernehmen, und „nur Abspielbarkeit“ lässt keine Spur wegfallen. Offen bleibt: {string.Join("; ", p.Changes.Select(c => c.Text))}",
                        $"Not changed: {p.Losses.Count} track(s) could not be carried over into the new file, and “playability only” never drops a track. Still open: {string.Join("; ", p.Changes.Select(c => c.Text))}")));
            }
            if (Stop(plan) is { } early) return early;
            if (Scanner.StillBeingWritten(file)) return Plain(TooNew(opt.SkipNewerThanMinutes));

            List<FileChange> all = [.. plan.Changes, .. plan.Losses];
            void Show()
            {
                foreach (var c in all) Info(L.T("Änderung", "Change"), c.Text, c.Kind == ChangeKind.Lost ? LineKind.Warn : LineKind.Info);
            }
            if (opt.DryRun)
            {
                Show();
                return new FileResult(new FileEnd(Outcome.Skipped,
                    L.T($"Probelauf, würde ändern: {string.Join("; ", all.Select(c => c.Text))}", $"Dry run, would change: {string.Join("; ", all.Select(c => c.Text))}"))
                    { Label = L.T("WÜRDE ÄNDERN", "WOULD CHANGE") }, all, Counted: true, WouldChange: true);
            }

            // Schreibgeschützt (Attribut): vorab melden, statt erst umzuschreiben und dann bei jedem Lauf am Ersetzen zu scheitern.
            if (FileReplace.IsReadOnly(file))
                return Plain(new FileEnd(Outcome.Skipped, L.T("Schreibgeschützt: die Datei ist als schreibgeschützt markiert und bleibt unverändert. Zum Nachbessern den Schreibschutz in den Dateieigenschaften entfernen.",
                    "Read-only: the file is marked read-only and stays unchanged. To touch it up, clear the read-only flag in the file properties.")));

            lk = FileLock.TryAcquire(Path.Combine(dir, name + ".lock"), profile.LockStaleHours, out var owner, "Bereinigung");
            if (lk is null) return Plain(new FileEnd(Outcome.OtherPc, L.T($"bei {owner} in Arbeit", $"in progress on {owner}")));

            var fi = new FileInfo(file);
            if (fi.Length != seen.Length || fi.LastWriteTimeUtc != seen.LastWriteTimeUtc)
                return Plain(new FileEnd(Outcome.Skipped, L.T("Datei hat sich gerade geändert, beim nächsten Mal.", "File just changed, next time.")));
            media = await tools.ProbeAsync(file, ct);
            if (media is null) return Plain(new FileEnd(Outcome.Error, L.T("Datei nicht lesbar.", "File not readable.")));
            if (media.Video is null) return Plain(new FileEnd(Outcome.Skipped, L.T("Keine Videospur.", "No video track.")));
            Cache?.Put(file, media);
            plan = Analyze(media, profile, rules, playabilityOnly);
            if (Stop(plan) is { } nothing) return nothing;
            all = [.. plan.Changes, .. plan.Losses];
            Show();

            var oldBytes = fi.Length;
            var created = fi.CreationTimeUtc;
            var written = fi.LastWriteTimeUtc;
            var v = media.Video;
            var audio = plan.Audio;
            var subs = plan.Subs;

            var extraVideo = media.Streams.Where(s => s.CodecType == "video" && !s.AttachedPic && s.Index != v.Index).Select(s => s.Index).ToList();
            var pictures = media.Streams.Where(s => s.CodecType == "video" && s.AttachedPic).ToList();
            var covers = new List<CoverFile>();
            if (pictures.Count > 0)
            {
                coverDir = Path.Combine(Path.GetTempPath(), "gimbo-cover-" + Guid.NewGuid().ToString("N")[..10]);
                Directory.CreateDirectory(coverDir);
                foreach (var pic in pictures)
                {
                    await WaitWhilePausedAsync(ct);
                    var cover = await ExtractCoverAsync(tools, file, pic, Path.Combine(coverDir, covers.Count.ToString(Fmt.Inv) + ".bin"), ct);
                    if (cover is null)
                        return Plain(new FileEnd(Outcome.Skipped, L.T("Nicht verändert: das Titelbild ließ sich nicht in die neue Datei übernehmen.", "Not changed: the cover picture could not be carried over into the new file.")));
                    covers.Add(cover);
                }
            }

            var encodePlan = new EncodePlan(v, null, Planner.PixelDepth(v.PixFmt) >= 10 ? 10 : 8, v.PixFmt, "", audio,
                L.T("Video unverändert kopiert", "video copied unchanged"), "", subs, plan.Attachments, media.Fps, VideoCopy: true)
                { FixLevel = plan.FixLevel, ExtraVideo = extraVideo, Covers = covers };
            FileReplace.TryDelete(temp);
            var args = ArgsBuilder.BuildEncode(rules, encodePlan, file, temp);
            args.InsertRange(args.Count - 1, ["-f", "matroska"]);
            var run = new FfmpegRun(tools.FfmpegPath, args,
                new RunOptions { DurationSeconds = media.DurationSeconds, SourceFps = media.Fps, Priority = Priority, StallTimeout = StallTimeout, StallWatchFile = temp });
            var res = await RunTrackedAsync(run, new SyncProgress<ProgressInfo>(pi => observer.Progress(L.T("Bereinigen", "Cleaning"), pi)), ct);
            if (res.Cancelled) { FileReplace.TryDeleteOwned(lk, temp); return Plain(new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled."))); }
            if (res.Stalled)
            {
                FileReplace.TryDeleteOwned(lk, temp);
                foreach (var l in res.ErrorLines.TakeLast(3)) Info("ffmpeg", l, LineKind.Warn);
                return Plain(Stuck());
            }
            if (res.ExitCode != 0 || !File.Exists(temp))
            {
                FileReplace.TryDeleteOwned(lk, temp);
                foreach (var l in res.ErrorLines.TakeLast(8)) Info("ffmpeg", l, LineKind.Error);
                return Plain(new FileEnd(Outcome.Error, L.T($"Umschreiben fehlgeschlagen (Exit-Code {res.ExitCode}). Original bleibt.", $"Rewriting failed (exit code {res.ExitCode}). The original stays.")));
            }
            var readErrors = FfmpegErrors.ReadErrors(res.ErrorLines);
            if (readErrors.Count > 0)
            {
                FileReplace.TryDeleteOwned(lk, temp);
                foreach (var l in readErrors.TakeLast(8)) Info("ffmpeg", l, LineKind.Error);
                return Plain(new FileEnd(Outcome.Error, L.T("Verworfen: Lesefehler beim Umschreiben (Netzwerk oder Datenträger?), das Ergebnis wäre unvollständig. Original bleibt.",
                                                            "Discarded: read error while rewriting (network or disk?), the result would be incomplete. The original stays.")));
            }
            var own = FileReplace.Stamp(temp);

            var o = await tools.ProbeAsync(temp, ct);
            int Count(MediaInfo m, Func<StreamInfo, bool> match) => m.Streams.Count(match);
            static bool RealVideo(StreamInfo s) => s.CodecType == "video" && !s.AttachedPic;
            static bool Picture(StreamInfo s) => s.CodecType == "video" && s.AttachedPic;
            string? problem = o?.Video is not { } ov ? L.T("Ergebnis nicht lesbar", "result not readable")
                : !ov.CodecName.Equals(v.CodecName, StringComparison.OrdinalIgnoreCase) || ov.Width != v.Width || ov.Height != v.Height ? L.T("Video verändert", "video changed")
                : Count(o, RealVideo) != 1 + extraVideo.Count ? L.T($"Videospuren fehlen ({Count(o, RealVideo)} statt {1 + extraVideo.Count})", $"video tracks missing ({Count(o, RealVideo)} instead of {1 + extraVideo.Count})")
                : Count(o, Picture) != covers.Count ? L.T("Titelbild fehlt", "cover picture missing")
                : o.Audio.Count() != audio.Tracks.Count ? L.T($"Tonspuren fehlen ({o.Audio.Count()} statt {audio.Tracks.Count})", $"audio tracks missing ({o.Audio.Count()} instead of {audio.Tracks.Count})")
                : o.Subtitles.Count() != subs.Tracks.Count ? L.T($"Untertitel fehlen ({o.Subtitles.Count()} statt {subs.Tracks.Count})", $"subtitles missing ({o.Subtitles.Count()} instead of {subs.Tracks.Count})")
                : o.Attachments.Count() != plan.Attachments.Count ? L.T($"Anhänge fehlen ({o.Attachments.Count()} statt {plan.Attachments.Count})", $"attachments missing ({o.Attachments.Count()} instead of {plan.Attachments.Count})")
                : media.DurationSeconds > 0 && !DurationCheck.Matches(media, o, DurationCheck.CopyTolerance)
                    ? L.T($"Laufzeit weicht ab ({Seconds(o.DurationSeconds)} statt {Seconds(media.DurationSeconds)})", $"duration differs ({Seconds(o.DurationSeconds)} instead of {Seconds(media.DurationSeconds)})")
                : plan.FixLevel is not null && ov.Level > plan.FixLevel.Idc ? L.T("Level nicht korrigiert", "level not corrected")
                : audio.Tracks.Any(t => t.Convert) && DurationCheck.AudioDamaged(media, res)
                  || audio.Tracks.Any(t => t.Convert && DurationCheck.AudioCut(media, media.Streams.FirstOrDefault(s => s.Index == t.SourceIndex), o.Audio.ElementAtOrDefault(t.OutputIndex)))
                    ? DurationCheck.AudioDamagedText()
                : null;
            if (problem is null && !await DecodesCleanAsync(temp, ct))
            {
                if (await DecodesCleanAsync(file, ct)) problem = L.T("Dekodierprüfung fehlgeschlagen", "decoding check failed");
                else
                {
                    await WaitWhilePausedAsync(ct);
                    var src = await tools.CountVideoPacketsAsync(file, Priority, ct);
                    await WaitWhilePausedAsync(ct);
                    var outp = await tools.CountVideoPacketsAsync(temp, Priority, ct);
                    var notWorse = LibraryRun.CopyNotWorse(src, outp);
                    if (notWorse == true)
                        Info(L.T("Hinweis", "Note"), L.T("Das Original war schon beschädigt, das Ergebnis ist nicht schlechter.", "The original was already damaged, the result is not worse."), LineKind.Warn);
                    else if (notWorse is null) problem = L.T("Videobilder lassen sich nicht zählen (Lesefehler, Netzwerk?)", "video frames cannot be counted (read error, network?)");
                    else problem = L.T($"Original zu stark beschädigt (Ergebnis hätte {outp} statt {src} Videobilder)", $"original too damaged (result would have {outp} instead of {src} video frames)");
                }
            }
            if (problem is null && audio.Tracks.Any(t => t.Convert) && DurationCheck.AudioFlawText(res) is { Length: > 0 } flaw)
                Info(L.T("Hinweis", "Note"), L.T($"Ton: {flaw}.", $"Audio: {flaw}."), LineKind.Warn);
            if (problem is not null) { FileReplace.TryDeleteOwned(lk, temp); return Plain(new FileEnd(Outcome.Error, L.T($"Verworfen: {problem}. Original bleibt.", $"Discarded: {problem}. The original stays."))); }

            var newBytes = new FileInfo(temp).Length;
            if (lk.Check() is var lockState && lockState != LockState.Owned)
            {
                if (FileReplace.Stamp(temp) == own) FileReplace.TryDelete(temp);
                // Nicht prüfbar (Ordner kurz weg) ist kein anderer PC: als Fehler melden, beim nächsten Mal erneut.
                return Plain(lockState == LockState.Unknown
                    ? new FileEnd(Outcome.Error, L.T("Sperre nicht prüfbar, der Ordner ist gerade nicht erreichbar (Netzwerk?). Ergebnis verworfen, Original bleibt, beim nächsten Mal erneut.", "Lock cannot be checked, the folder is not reachable right now (network?). Result discarded, the original stays, tried again next time."))
                    : new FileEnd(Outcome.OtherPc, L.T("Sperre wurde inzwischen von einem anderen PC übernommen. Ergebnis verworfen, Original bleibt.", "The lock was taken over by another PC meanwhile. Result discarded, the original stays.")));
            }
            // Während des Umschreibens kann ein anderes Werkzeug (Sonarr/Radarr, Kopieren) die Datei ersetzt haben,
            // die Sperrdatei kennt es nicht. Dann würde die neuere Fassung mit der alten überschrieben.
            fi.Refresh();
            if (!fi.Exists || fi.Length != oldBytes || fi.LastWriteTimeUtc != written)
            {
                FileReplace.TryDelete(temp);
                return Plain(new FileEnd(Outcome.Skipped, L.T("Datei wurde während des Umschreibens verändert. Ergebnis verworfen, die neue Fassung bleibt.", "The file was changed while rewriting. Result discarded, the new version stays.")));
            }
            // Ab hier wird das Original ersetzt: ein Überspringen, das jetzt noch ankommt, darf das Ergebnis nicht mehr als „nichts verändert“ ausgeben.
            if (!_skip.Commit())
            {
                FileReplace.TryDelete(temp);
                return Plain(new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")));
            }
            finished = true;
            try { await FileReplace.MoveAsync(temp, file, MoveRetryDelay, ct, unchanged: () => FileReplace.Stamp(file) == (oldBytes, written)); }
            // Nur eine echte Sperre heißt „geöffnet“; fehlende Rechte meldet der allgemeine Fehler unten mit ihrem Text.
            catch (Exception ex) when (FileReplace.IsInUse(ex) && (FileReplace.IsLocked(ex) || FileReplace.HeldOpen(file)) && File.Exists(file))
            {
                FileReplace.TryDelete(temp);
                return Plain(new FileEnd(Outcome.Error, L.T($"Datei ist gerade geöffnet (Player, Medienserver, Virenscanner?) und ließ sich nach {FileReplace.Attempts} Versuchen nicht ersetzen. Original bleibt, beim nächsten Mal erneut. ({ex.Message})",
                    $"File is open right now (player, media server, virus scanner?) and could not be replaced after {FileReplace.Attempts} attempts. The original stays, tried again next time. ({ex.Message})")));
            }
            if (OperatingSystem.IsWindows()) { try { File.SetCreationTimeUtc(file, created); } catch { } }
            try { File.SetLastWriteTimeUtc(file, TouchedTime(written)); } catch { }
            if (o is not null)
                Cache?.Put(file, new MediaInfo { Path = file, DurationSeconds = o.DurationSeconds, StartSeconds = o.StartSeconds, SizeBytes = newBytes, Streams = o.Streams });
            var relTarget = targetRel is not null ? Path.Combine(targetRel, Path.GetRelativePath(root, file))
                : Scanner.IsInside(file, profile.OutputDir) ? Path.GetRelativePath(profile.OutputDir, file)
                : null;
            if (relTarget is not null) UpdateMarks(profile, relTarget, oldBytes, newBytes);
            var gain = Math.Max(0, oldBytes - newBytes);
            Info(L.T("Größe", "Size"), $"{Fmt.Size(oldBytes)} → {Fmt.Size(newBytes)}", newBytes <= oldBytes ? LineKind.Ok : LineKind.Warn);
            if (WriteStatsLog && relTarget is not null)
            {
                var parts = relTarget.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                StatsLog.Append(profile.OutputDir, new StatsRecord
                {
                    TimeUtc = DateTime.UtcNow, Machine = FileLock.ComputerName, Profile = profile.Name, Encoder = "copy", File = relTarget,
                    Group = parts.Length > 1 ? parts[0] : name, Outcome = "Cleaned", GainBytes = gain, AudioOnly = true,
                    DurationSeconds = media.DurationSeconds, EncodeSeconds = run.ActiveSeconds,
                });
            }
            return new FileResult(new FileEnd(Outcome.Replaced,
                L.T($"Nachgebessert: {string.Join("; ", all.Select(c => c.Text))}", $"Touched up: {string.Join("; ", all.Select(c => c.Text))}"), gain)
                { Label = L.T("NACHGEBESSERT", "TOUCHED UP") }, all, Counted: true);
        }
        catch (OperationCanceledException)
        {
            // Abbruch zwischen zwei Ersetz-Versuchen, und das Original ist schon weg: die Temp-Datei ist die einzige Fassung.
            if (finished && !File.Exists(file) && File.Exists(temp))
                return Plain(new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.") + FileReplace.OnlyIn(temp)));
            // Nur mit eigener Sperre: hat ein anderer PC sie übernommen, gehört die gleichnamige Temp-Datei ihm.
            if (lk is not null && lk.StillOwned()) FileReplace.TryDelete(temp);
            return Plain(new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")));
        }
        catch (StalledException)
        {
            // Die Dekodierprüfung hing: nichts ersetzt, nichts vermerkt.
            if (lk is not null && File.Exists(file)) FileReplace.TryDeleteOwned(lk, temp);
            return Plain(Stuck());
        }
        catch (Exception ex)
        {
            // Ist das Original beim gescheiterten Ersetzen schon weg, ist die Temp-Datei die einzige Fassung: behalten.
            if (lk is not null && File.Exists(file)) FileReplace.TryDeleteOwned(lk, temp);
            else if (lk is not null && File.Exists(temp))
                return Plain(new FileEnd(Outcome.Error, ex.Message + FileReplace.OnlyIn(temp)));
            return Plain(new FileEnd(Outcome.Error, ex.Message));
        }
        finally
        {
            lock (_pauseLock) _current = null;
            lk?.Dispose();
            if (coverDir is not null) { try { Directory.Delete(coverDir, true); } catch { } }
        }
    }


    /// <summary>
    /// Bildformate, die der Matroska-Demuxer als Titelbild (attached_pic) zeigt. Andere (BMP, WebP …) blieben nach dem Anhängen
    /// ein gewöhnlicher Anhang: die Ausgabeprüfung meldete „Titelbild fehlt“. Solche Bilder werden vorher nach PNG umgewandelt.
    /// </summary>
    public static readonly HashSet<string> MkvCoverMimes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/gif", "image/tiff" };

    internal static async Task<CoverFile?> ExtractCoverAsync(FfmpegTools tools, string file, StreamInfo pic, string target, CancellationToken ct)
    {
        var (mime, ext) = CoverType(pic);
        var fileName = pic.Tags.TryGetValue("filename", out var fn) && fn.Trim().Length > 0 ? fn.Trim() : "cover" + ext;
        var toPng = !MkvCoverMimes.Contains(mime);
        string[] output = toPng
            ? ["-frames:v", "1", "-c:v", "png", "-f", "image2", "-update", "1", target]
            : ["-frames:v", "1", "-c", "copy", "-f", "data", target];
        var r = await ProcessRunner.RunAsync(tools.FfmpegPath,
            ["-hide_banner", "-v", "error", "-nostdin", "-y", "-i", file, "-map", "0:" + pic.Index.ToString(Fmt.Inv), .. output],
            TimeSpan.FromMinutes(10), ct);
        if (r.ExitCode != 0 || !File.Exists(target) || new FileInfo(target).Length == 0) return null;
        if (toPng) return new CoverFile(target, "image/png", Path.ChangeExtension(fileName, ".png"), pic.Title);
        return new CoverFile(target, mime, fileName, pic.Title);
    }

    /// <summary>MIME-Typ und Endung eines Titelbilds (Angabe der Spur vor dem Codec); ("", "") = unbekannt.</summary>
    internal static (string Mime, string Ext) CoverType(StreamInfo pic)
    {
        var (mime, ext) = pic.CodecName.ToLowerInvariant() switch
        {
            "mjpeg" => ("image/jpeg", ".jpg"),
            "png" => ("image/png", ".png"),
            "gif" => ("image/gif", ".gif"),
            "tiff" => ("image/tiff", ".tif"),
            "bmp" => ("image/bmp", ".bmp"),
            "webp" => ("image/webp", ".webp"),
            _ => ("", ""),
        };
        if (pic.MimeType.Length > 0) mime = pic.MimeType;
        return (mime, ext);
    }

    // Über FfmpegRun: angemeldet (Pause hält die Prüfung an) und mit der eingestellten Priorität.
    private async Task<bool> DecodesCleanAsync(string file, CancellationToken ct)
    {
        var dec = await RunTrackedAsync(new FfmpegRun(tools.FfmpegPath, ArgsBuilder.BuildDecodeTest(file, false, FfmpegTools.NullTarget), new RunOptions { Priority = Priority, StallTimeout = StallTimeout }), null, ct);
        if (dec.Cancelled) throw new OperationCanceledException(ct);
        if (dec.Stalled) throw new StalledException();
        if (VerifyRun.CouldNotRead(dec.ErrorLines))
            throw new IOException(L.T("Lesefehler bei der Dekodierprüfung (Netzwerk oder Datenträger?), Original bleibt", "read error during the decoding check (network or disk?), the original stays"));
        return dec.Started && dec.ExitCode == 0 && ArgsBuilder.DecodeErrors(dec.ErrorLines).Count == 0;
    }

    // Auch für die Reparatur: deren Ergebnis hat eine neue Größe und würde sonst erneut geprüft und womöglich neu kodiert.
    public static void UpdateMarks(Profile profile, string relTarget, long oldBytes, long newBytes)
    {
        try
        {
            // Der Vermerk „Quelle beschädigt“ hängt an der Größe: samt Fehlerzahl mitnehmen (das Video wird nur kopiert).
            var output = Path.Combine(profile.OutputDir, relTarget);
            if (oldBytes != newBytes && MarkList.SourceErrors(profile.OutputDir, output, oldBytes) is { } known
                && MarkList.MarkSourceDamaged(profile.OutputDir, output, newBytes, known >= 0 ? known : null))
            {
                var old = MarkList.SourceDamagedFile(profile.OutputDir, output, oldBytes);
                try { File.Delete(old); } catch { }
                DataStore.BackupDelete(profile.OutputDir, old);
            }
            var relDir = Path.GetDirectoryName(relTarget) ?? "";
            var name = Path.GetFileNameWithoutExtension(relTarget);
            var srcDir = relDir.Length == 0 ? profile.InputDir : Path.Combine(profile.InputDir, relDir);
            if (!Directory.Exists(srcDir)) return;
            // „Film.avi“ und „Film.mkv“: kodiert wurde nur eine davon, ihr Vermerk zählt (nicht die erste im Ordner).
            foreach (var source in Directory.EnumerateFiles(srcDir, name + ".*").Where(f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase)
                         && profile.Extensions.Any(e => Path.GetExtension(f).Equals(e.StartsWith('.') ? e : "." + e, StringComparison.OrdinalIgnoreCase))))
            {
                var paths = new LibraryPaths(profile.InputDir, profile.OutputDir, source);
                var srcBytes = new FileInfo(source).Length;
                // Nur einen bestehenden Vermerk mitnehmen: Nachbessern prüft Laufzeit und Größe nicht gegen die Vorgaben.
                var oldOk = MarkList.OkFile(paths, profile.MarkTag, srcBytes, oldBytes);
                if (!File.Exists(oldOk)) continue;
                MarkList.MarkOk(paths, profile.MarkTag, srcBytes, newBytes);
                if (oldBytes != newBytes)
                {
                    try { File.Delete(oldOk); } catch { }
                    DataStore.BackupDelete(profile.OutputDir, oldOk);
                }
                return;
            }
        }
        catch
        {
        }
    }
}
