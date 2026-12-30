using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

public sealed class LibraryRun : IFileSkip
{
    private readonly Profile _p;
    private readonly FfmpegTools _tools;
    private readonly IRunObserver _obs;
    private readonly ConcurrentDictionary<int, FfmpegRun> _active = new();
    // Je Platz: Abbruch nur dieser Datei (Überspringen) und Pause nur dieser Datei.
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _fileCts = new();
    // Nummer der Datei je Platz (FileStart.Number), damit „Überspringen“ nur die gemeinte Datei trifft.
    private readonly ConcurrentDictionary<int, int> _fileNo = new();
    private readonly ConcurrentDictionary<int, bool> _slotPaused = new();
    private volatile bool _paused;
    private volatile bool _halt;

    public RunCounters Counters { get; } = new();

    public bool StopAfterCurrent { get; set; }

    public bool IsPaused => _paused;

    // Änderbar: ein Durchlauf über eine große Sammlung dauert Wochen, Einstellungen sollen trotzdem gleich wirken.
    public ProcessPriorityClass Priority { get; set; } = ProcessPriorityClass.Normal;

    public volatile TimeWindow? Window;

    public int Parallel { get; init; } = 1;

    public ProbeCache? Cache { get; init; } = ProbeCache.Shared;

    public LibraryRun(Profile profile, FfmpegTools tools, IRunObserver observer)
    {
        _p = profile;
        _tools = tools;
        _obs = observer;
    }

    public bool Pause()
    {
        lock (_pauseLock)
        {
            _paused = true;
            foreach (var r in _active.Values) r.Pause();
        }
        return true;
    }

    /// <param name="keepFilePauses">
    /// false (Knopf „Fortsetzen“): auch einzeln angehaltene Dateien laufen weiter. true (Ende einer automatischen Pause):
    /// was der User einzeln angehalten hat, bleibt angehalten.
    /// </param>
    public bool Resume(bool keepFilePauses = false)
    {
        lock (_pauseLock)
        {
            _paused = false;
            if (!keepFilePauses) _slotPaused.Clear();
            foreach (var (slot, r) in _active)
                if (!_slotPaused.ContainsKey(slot)) r.Resume();
        }
        return true;
    }

    /// <summary>Grund im Ergebnis einer von Hand übersprungenen Datei (zählt nicht als Fehlversuch, kommt im nächsten Lauf wieder).</summary>
    public const string ManualSkipReason = "manual";

    /// <summary>Bricht nur die Datei auf diesem Platz ab; sie gilt als übersprungen, der Lauf macht mit der nächsten weiter.</summary>
    public bool SkipFile(int slot, int number)
    {
        CancellationTokenSource? cts;
        lock (_pauseLock)
        {
            // Nur die gemeinte Datei: während der Rückfrage kann auf dem Platz schon die nächste laufen.
            if (!_fileCts.TryGetValue(slot, out cts) || _fileNo.GetValueOrDefault(slot) != number) return false;
            _slotPaused.TryRemove(slot, out _);
        }
        // CancelAsync: die Fortsetzungen der wartenden Datei (Sperre prüfen, Temp löschen auf dem NAS) laufen im Hintergrund,
        // nicht auf dem aufrufenden UI-Thread. Sonst fröre das Fenster genau dann ein, wenn das NAS hängt.
        try { _ = cts.CancelAsync(); }
        catch (ObjectDisposedException) { return false; }
        return true;
    }

    // Je Platz: Abbruchsignal nur für die Prüfung der fertigen Datei.
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _checkCts = new();

    /// <summary>Bricht nur die Prüfung der fertigen Datei auf diesem Platz ab; die Datei wird ungeprüft übernommen. false: dort wird gerade nichts oder eine andere geprüft.</summary>
    public bool SkipCheck(int slot, int number)
    {
        CancellationTokenSource? cts;
        lock (_pauseLock)
        {
            if (!_checkCts.TryGetValue(slot, out cts) || _fileNo.GetValueOrDefault(slot) != number) return false;
            _slotPaused.TryRemove(slot, out _);
        }
        try { _ = cts.CancelAsync(); }
        catch (ObjectDisposedException) { return false; }
        return true;
    }

    /// <summary>Hält nur die Datei auf diesem Platz an (ffmpeg), die anderen laufen weiter.</summary>
    public bool PauseFile(int slot)
    {
        // Prüfen und Setzen unter derselben Sperre wie das Ende der Datei: sonst hinge die Pause an der nächsten Datei.
        lock (_pauseLock)
        {
            if (!_fileCts.ContainsKey(slot)) return false;
            _slotPaused[slot] = true;
            if (_active.TryGetValue(slot, out var r)) r.Pause();
        }
        return true;
    }

    public bool ResumeFile(int slot)
    {
        lock (_pauseLock)
        {
            if (!_slotPaused.TryRemove(slot, out _)) return false;
            if (!_paused && _active.TryGetValue(slot, out var r)) r.Resume();
        }
        return true;
    }

    public bool IsFilePaused(int slot) => _slotPaused.ContainsKey(slot);

    private bool SlotHeld(int slot) => _paused || _slotPaused.ContainsKey(slot);

    private readonly object _pauseLock = new();

    private int Limit => _p.EarlyAbortPercent > 0 ? _p.EarlyAbortPercent : 100;

    private int Workers => Math.Clamp(Parallel, 1, 4);

    public async Task RunAsync(CancellationToken ct)
    {
        var cancelled = false;
        var total = 0;
        IDisposable? linked = null;
        try
        {
            if (!Directory.Exists(_p.InputDir)) throw new DirectoryNotFoundException(L.T($"Quellordner nicht erreichbar: {_p.InputDir}", $"Source folder not reachable: {_p.InputDir}"));
            if (string.IsNullOrWhiteSpace(_p.OutputDir)) throw new InvalidOperationException(L.T("Kein Zielordner eingestellt.", "No target folder set."));
            // Auch unter anderer Schreibweise (Z:\ gegen \\nas\): Markierungsdatei statt Textvergleich.
            if (Scanner.IsInside(_p.InputDir, _p.OutputDir) || Scanner.RelativeInside(_p.InputDir, _p.OutputDir) is not null)
                throw new InvalidOperationException(L.T("Der Quellordner liegt im Zielordner (oder ist derselbe). Bitte getrennte Ordner wählen.", "The source folder is inside the target folder (or the same). Please choose separate folders."));
            if (_p.IsAv1 && await _tools.EncodeCapsAsync(_p, ct).ConfigureAwait(false) is { Av1: false } noAv1)
                throw new InvalidOperationException(noAv1.Av1Message);
            Directory.CreateDirectory(_p.OutputDir);
            // Die Zuordnung Ziel → Quelle (Ablage der Vermerke) bleibt während des Laufs fest, auch wenn das Profil sich ändert.
            linked = DataStore.KeepLinked(_p.OutputDir, _p.InputDir);
            await Task.Run(() => DataStore.Sync(_p.OutputDir), ct).ConfigureAwait(false);

            _obs.ScanStarted(QueueOnly ? L.T("Warteschlange", "queue") : _p.InputDir);
            // Mit dem Signal des Laufs: das Auflösen eines großen Ordners auf einem hängenden NAS muss sich abbrechen lassen.
            _queueFilter = ScanFilter.FromProfile(_p, cancel: ct);
            var scan = QueueOnly ? new ScanResult([], 0, 0, 0) : await Task.Run(() => BuildList(ct), ct).ConfigureAwait(false);
            var files = scan.Files;
            total = files.Count;
            Counters.Total = files.Count;
            Counters.Filtered = scan.Filtered;
            Counters.FilterText = scan.FilterText;
            Counters.TooNew = scan.TooNew;
            _obs.ScanDone(files.Count);
            if (scan.Filtered > 0) _obs.Status(L.T($"{files.Count} Dateien gefunden, ausgelassen: {scan.FilterText}.", $"{files.Count} files found, skipped: {scan.FilterText}."));

            var next = -1;
            var anyTaken = false;
            var started = 0;
            var anyCancelled = false;
            var listExhausted = false;
            // Was schon in Counters.Total steckt (Liste und aufgelöste Einträge der Warteschlange): nicht noch einmal zählen.
            lock (_qLock) _counted.UnionWith(files);
            var n = UseQueue || QueueOnly ? Workers : Math.Min(Workers, Math.Max(1, files.Count));
            // Plätze, die gerade eine Datei bearbeiten oder noch eine suchen. Ein freier Platz wartet, solange ein anderer arbeitet,
            // und liest die Warteschlange neu: ein neuer Rechtsklick-Auftrag wartete sonst auf den belegten Platz (bei einem Film Stunden).
            var busy = n;
            var idle = new bool[n];

            void GoIdle(int slot)
            {
                if (idle[slot]) return;
                idle[slot] = true;
                Interlocked.Decrement(ref busy);
            }

            // true: ein anderer Platz arbeitet noch, kurz gewartet, die Warteschlange gleich neu lesen. false: enden.
            async Task<bool> WaitWhileOthersWorkAsync()
            {
                if (Volatile.Read(ref busy) <= 0 || ct.IsCancellationRequested || StopAfterCurrent || _halt) return false;
                try { await Task.Delay(QueueIdlePoll, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return false; }
                return !StopAfterCurrent && !_halt;
            }

            async Task Worker(int slot)
            {
                try
                {
                    await WorkerLoop(slot).ConfigureAwait(false);
                }
                finally
                {
                    if (!idle[slot]) Interlocked.Decrement(ref busy);
                }
            }

            // Alles erledigt: dann weder auf das Zeitfenster warten noch „Speicher voll“ melden, sonst käme das Herunterfahren Stunden später oder nie.
            bool NothingLeft() => (Volatile.Read(ref anyTaken) || QueueOnly && DataStore.State(_p.OutputDir) != SharingState.NotWritable) && Volatile.Read(ref next) + 1 >= files.Count
                && (!UseQueue && !QueueOnly || QueueFinished());

            async Task WorkerLoop(int slot)
            {
                var spaceShown = false;
                while (true)
                {
                    if (ct.IsCancellationRequested || StopAfterCurrent || _halt) return;
                    if (!WindowOpen() && NothingLeft())
                    {
                        listExhausted = true;
                        return;
                    }
                    var over = false;
                    if (!await WaitForWindowAsync(ct, () => over = NothingLeft()).ConfigureAwait(false))
                    {
                        if (over) listExhausted = true;
                        return;
                    }
                    if (!await WaitWhilePausedAsync(ct).ConfigureAwait(false)) return;
                    if (StopAfterCurrent || _halt || ct.IsCancellationRequested) return;
                    if (!await WaitForRootsAsync(ct).ConfigureAwait(false)) return;
                    // Vermerke aus einem Aussetzer der Ablage gleich teilen, nicht erst am Laufende: sonst bearbeiten andere PCs
                    // diese Dateien in einem Dauerlauf tagelang noch einmal, und dieser PC liest so lange den Stand vom Laufbeginn.
                    if (DateTime.UtcNow - _lastPendingSync >= PendingSyncEvery && DataStore.HasPending(_p.OutputDir))
                    {
                        _lastPendingSync = DateTime.UtcNow;
                        await Task.Run(() => DataStore.Sync(_p.OutputDir), ct).ConfigureAwait(false);
                    }
                    // Das Warten auf Quelle und Ziel kann Stunden dauern: danach das Zeitfenster erneut prüfen (Platz folgt direkt).
                    if (!WindowOpen()) continue;
                    if (!EnoughSpace(out var spaceText) && !(CleanLeftTemps() && EnoughSpace(out spaceText)))
                    {
                        if (NothingLeft())
                        {
                            listExhausted = true;
                            return;
                        }
                        // Arbeiten andere Plätze noch (schreiben, prüfen, ersetzen), deren Ende abwarten: ein Frühabbruch oder eine
                        // ersetzte Zieldatei gibt Platz frei.
                        if (OthersBusy(slot) && !_halt)
                        {
                            // Ist der andere Platz pausiert, dauert das Warten: einmal sagen, worauf.
                            if (!spaceShown)
                            {
                                spaceShown = true;
                                _obs.Status(L.T("Wenig Platz im Ziel: warte, bis ein anderer Platz fertig ist.", "Little space in the target: waiting for another slot to finish."));
                            }
                            try { await Task.Delay(SpaceWaitInterval, ct).ConfigureAwait(false); }
                            catch (OperationCanceledException) { return; }
                            continue;
                        }
                        if (!_halt)
                        {
                            _halt = true;
                            Counters.DiskFull = true;
                            _obs.Status(spaceText);
                        }
                        return;
                    }
                    spaceShown = false;
                    string? file = null;
                    string? queueId = null;
                    if (UseQueue || QueueOnly)
                    {
                        var q = NextQueueFile(false) ?? (QueueOnly ? NextQueueFile(true) : null);
                        if (q is { } got)
                        {
                            (file, queueId, var again) = got;
                            lock (_qLock) if (again || _counted.Add(file)) Counters.Total++;
                        }
                        else if (QueueOnly)
                        {
                            GoIdle(slot);
                            // Einträge, die noch zu neu sind (werden vielleicht noch geschrieben): warten statt still zu enden.
                            if (await WaitForFreshQueueAsync(ct).ConfigureAwait(false)) continue;
                            if (await WaitWhileOthersWorkAsync().ConfigureAwait(false)) continue;
                            listExhausted = !ct.IsCancellationRequested && !StopAfterCurrent && !_halt;
                            return;
                        }
                    }
                    if (file is null)
                    {
                        var i = Interlocked.Increment(ref next);
                        if (i >= files.Count)
                        {
                            if (UseQueue && NextQueueFile(true) is { } late)
                            {
                                (file, queueId, var again) = late;
                                lock (_qLock) if (again || _counted.Add(file)) Counters.Total++;
                            }
                            else
                            {
                                if (UseQueue)
                                {
                                    GoIdle(slot);
                                    if (await WaitWhileOthersWorkAsync().ConfigureAwait(false)) continue;
                                    if (StopAfterCurrent || _halt || ct.IsCancellationRequested) return;
                                }
                                listExhausted = true;
                                return;
                            }
                        }
                        else
                        {
                            lock (_qLock)
                                if (!_claimed.Add(files[i])) continue;
                            file = files[i];
                        }
                    }

                    Volatile.Write(ref anyTaken, true);
                    if (idle[slot])
                    {
                        idle[slot] = false;
                        Interlocked.Increment(ref busy);
                    }

                    long srcSize = 0;
                    try { srcSize = new FileInfo(file).Length; } catch { }
                    var number = Interlocked.Increment(ref started);
                    var start = new FileStart(number, Math.Max(number, Counters.Total), Path.GetRelativePath(_p.InputDir, file), file, srcSize, _p.EarlyAbortPercent, slot);
                    _obs.FileStarted(start);
                    if (queueId is not null) Info(L.T("Vorrang", "Priority"), L.T("aus der Warteschlange", "from the queue"), LineKind.Dim, slot);
                    var facts = new FileFacts();
                    bool chosen;
                    lock (_qLock) chosen = _chosen.Contains(file);
                    FileEnd end;
                    string? reason;
                    var netRetries = 0;
                    var transientRetries = 0;
                    var costlyRetries = 0;
                    Attempt attempt;
                    using var fileCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    lock (_pauseLock)
                    {
                        _fileCts[slot] = fileCts;
                        _fileNo[slot] = number;
                    }
                    var fct = fileCts.Token;
                    var ownTemp = new LibraryPaths(_p.InputDir, _p.OutputDir, file).Temp;
                    _inWork[ownTemp] = 0;
                    while (true)
                    {
                        try
                        {
                            attempt = await ProcessOnceAsync(file, fct, slot, facts, chosen).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested && fct.IsCancellationRequested)
                        {
                            attempt = new Attempt(new FileEnd(Outcome.Cancelled, ""), null, new LibraryPaths(_p.InputDir, _p.OutputDir, file), new FileState());
                        }
                        (end, reason) = (attempt.End, attempt.Reason);
                        if (fct.IsCancellationRequested && !ct.IsCancellationRequested) break;
                        // Fehler, weil Quelle oder Ziel weg sind (NAS, WLAN, Standby): warten und dieselbe Datei noch einmal, statt sie als Fehler zu zählen.
                        // Der Fehlversuch wird erst nach dem letzten Versuch vermerkt, sonst sperrt ein flackerndes NAS die Datei in einem Lauf.
                        if (end.Outcome != Outcome.Error || ct.IsCancellationRequested || _halt || netRetries >= MaxNetworkRetries) break;
                        // Beim Warten gilt das Signal der Datei (fct): „Überspringen“ beendet auch ein langes Warten auf NAS oder Zeitfenster.
                        string? missing;
                        try { missing = await MissingRootAsync(fct).ConfigureAwait(false); }
                        catch (OperationCanceledException) { break; }
                        // Transient: ein kurzer Aussetzer (z. B. Sperre nicht prüfbar), der beim Nachsehen schon vorbei sein kann.
                        if (missing is null && !attempt.State.Transient) break;
                        // Sind Quelle und Ziel erreichbar, ist der Aussetzer nach wenigen Versuchen kein Aussetzer mehr (z. B. eine
                        // dauerhaft unlesbare Quelle): nicht zehnmal je Lauf wiederholen, beim nächsten Lauf erneut.
                        // Hänger und Lesefehler kosten eine ganze Kodierung: je Datei nur ein Neuversuch, mit eigenem Zähler.
                        if (missing is null && (attempt.State.Hung || attempt.State.ReadError ? costlyRetries++ >= 1 : transientRetries++ >= MaxTransientRetries)) break;
                        attempt.Release();
                        if (missing is null)
                        {
                            try { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(5000, Math.Max(10, RootRetryInterval.TotalMilliseconds))), fct).ConfigureAwait(false); }
                            catch (OperationCanceledException) { end = new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")); reason = null; break; }
                        }
                        netRetries++;
                        if (missing is not null)
                            Info(L.T("Netzwerk", "Network"), L.T($"{end.Message} · Quelle oder Ziel nicht erreichbar: warte und versuche die Datei danach erneut.", $"{end.Message} · Source or target not reachable: waiting, then trying the file again."), LineKind.Warn, slot);
                        else
                            Info(L.T("Erneut", "Retry"), L.T($"{end.Message} · Versuche die Datei gleich noch einmal.", $"{end.Message} · Trying the file again shortly."), LineKind.Warn, slot);
                        string? stop = null;
                        if (!await WaitForRootsAsync(fct).ConfigureAwait(false))
                            stop = L.T("Angehalten, während auf Quelle oder Ziel gewartet wurde.", "Stopped while waiting for the source or target.");
                        // Das Warten kann Stunden dauern: Zeitfenster und freien Platz vor dem neuen Versuch erneut prüfen.
                        else if (!WindowOpen() && !await WaitForWindowAsync(fct).ConfigureAwait(false))
                            stop = L.T("Angehalten, während auf das Zeitfenster gewartet wurde.", "Stopped while waiting for the time window.");
                        // Den Platz prüft der neue Versuch erst beim Reservieren, nachdem er seine eigene liegengebliebene Zwischendatei
                        // weggeräumt hat: sonst hielte der Lauf wegen genau dieser Reste an.
                        else CleanLeftTemps();
                        if (stop is null && fct.IsCancellationRequested) stop = L.T("Abgebrochen.", "Cancelled.");
                        if (stop is not null)
                        {
                            end = new FileEnd(Outcome.Cancelled, stop);
                            reason = null;
                            break;
                        }
                        facts = new FileFacts();
                        Info(L.T("Netzwerk", "Network"), L.T("Wieder erreichbar, neuer Versuch.", "Reachable again, trying again."), LineKind.Info, slot);
                    }
                    lock (_pauseLock)
                    {
                        _fileCts.TryRemove(slot, out _);
                        _fileNo.TryRemove(slot, out _);
                        _slotPaused.TryRemove(slot, out _);
                    }
                    // Von Hand übersprungen: kein Fehler, kein Vermerk; der Lauf geht mit der nächsten Datei weiter.
                    if (fct.IsCancellationRequested && !ct.IsCancellationRequested && end.Outcome is not (Outcome.Encoded or Outcome.Replaced))
                    {
                        end = new FileEnd(Outcome.Skipped, L.T("Von Hand übersprungen, kommt im nächsten Lauf wieder dran.", "Skipped by hand, comes up again in the next run."));
                        reason = ManualSkipReason;
                    }
                    // Ohne den versprochenen Neuversuch (Lauf angehalten, NAS-Wartezeit erschöpft) ist ein Lesefehler oder Hänger noch kein Fehlversuch.
                    if (costlyRetries == 0 && (attempt.State.ReadError || attempt.State.Hung))
                    {
                        attempt.State.ReadError = false;
                        attempt.State.NotTheFile = true;
                    }
                    try
                    {
                        end = Remember(file, attempt.Paths, attempt.State, end, slot);
                    }
                    finally
                    {
                        attempt.Release();
                    }
                    Counters.Count(end);
                    WriteStats(start, end, reason, facts);
                    var tooNew = end.Outcome == Outcome.Skipped && reason is TooNewReason or SourceChangedReason;
                    // Von Hand übersprungen: der Eintrag bleibt (samt Vorrang), die Datei „kommt im nächsten Lauf wieder dran“.
                    // Fehler, der nicht an der Datei lag (NAS hängt, Ziel nicht beschreibbar): der Eintrag bleibt für den nächsten Lauf.
                    // Ungültige Pfade (Ziel außerhalb, Ausgabe gleich Quelle) bessern sich nicht von selbst: austragen, sonst kämen sie ewig wieder.
                    var final = !tooNew && end.Outcome is not (Outcome.Cancelled or Outcome.OtherPc) && reason != ManualSkipReason
                                && !(end.Outcome == Outcome.Error && attempt.State.NotTheFile && !attempt.State.Marked && attempt.Paths.Problem is null);
                    if (final) NoteArrivals();
                    // Nur Erledigtes deckt einen später eingereihten Eintrag ab; sonst bliebe die Datei trotz Eintrag liegen.
                    lock (_qLock) { if (final) _finishedAt[file] = DateTime.UtcNow; else _finishedAt.Remove(file); }
                    // Beim Bearbeiten doch noch zu neu (wird geschrieben) oder die Quelle hat sich beim Kodieren geändert (wächst noch):
                    // der Eintrag bleibt und kommt später erneut dran, statt als erledigt ausgetragen zu werden.
                    if (queueId is not null && tooNew) QueueFileTooNew(queueId, file);
                    else if (queueId is not null && final) QueueFileDone(queueId);
                    _inWork.TryRemove(ownTemp, out _);
                    _obs.FileFinished(start, end);
                    if (end.Outcome == Outcome.Cancelled) { anyCancelled = true; return; }
                }
            }

            await Task.WhenAll(Enumerable.Range(0, n).Select(slot => Task.Run(() => Worker(slot)))).ConfigureAwait(false);
            cancelled = anyCancelled || _halt || ct.IsCancellationRequested || !listExhausted;
            if (!cancelled && !QueueOnly)
            {
                try { await Task.Run(() => MarkCleanup.RunIfDue(_p.InputDir, _p.OutputDir, ct), ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            }
        }
        finally
        {
            // Was während eines Aussetzers der Ablage lokal vermerkt wurde, gleich übernehmen statt erst beim nächsten Lauf.
            if (linked is not null && DataStore.HasPending(_p.OutputDir))
            {
                DataStore.Recheck(_p.OutputDir);
                DataStore.Sync(_p.OutputDir);
            }
            if (_qRemoveLater.Count > 0)
            {
                DataStore.Recheck(_p.OutputDir);
                _qRemoveRetryAt = DateTime.MinValue;
                RemoveQueueEntries([]);
            }
            linked?.Dispose();
            // Sperren, deren Freigabe wegen eines Aussetzers liegen blieb: jetzt noch einmal versuchen.
            FileLock.RetryPendingReleases();
            Cache?.Save();
            _obs.RunFinished(Counters, cancelled || ct.IsCancellationRequested);
        }
    }

    public bool UseQueue { get; init; }

    public bool QueueOnly { get; init; }

    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly object _qLock = new();
    // Wie oft ein Lauf höchstens offene Vermerke aus einem Aussetzer der Ablage abgleicht (Tests: kürzer).
    public static TimeSpan PendingSyncEvery { get; set; } = TimeSpan.FromMinutes(1);
    private DateTime _lastPendingSync;
    private readonly HashSet<string> _claimed = new(PathComparer);
    // Über einen Eintrag der Warteschlange übernommen (nicht aus der normalen Liste).
    private readonly HashSet<string> _qClaimedFiles = new(PathComparer);
    // Über welchen Eintrag eine Datei kam: wird er ersetzt (neu eingereiht), trägt der neue sie weiter.
    private readonly Dictionary<string, string> _qFileEntry = new(PathComparer);
    private readonly HashSet<string> _qExpanding = [];

    // Dateien, die schon in Counters.Total zählen. Ein Eintrag der Warteschlange zählt beim Auflösen alle seine Dateien auf einmal
    // (ein Ordner mit 20 Folgen zeigt sonst 100 %, 50 %, 67 % …); eine zurückgestellte Datei zählt beim erneuten Abholen nicht neu.
    private readonly HashSet<string> _counted = new(PathComparer);

    // Wie oft ein freier Platz die Warteschlange neu liest, solange ein anderer Platz noch arbeitet (Tests verkürzen das).
    public TimeSpan QueueIdlePoll { get; init; } = TimeSpan.FromSeconds(3);
    private List<QueueEntry> _qEntries = [];
    private (DateTime, long) _qStamp;
    private DateTime _qReadAt = DateTime.MinValue;
    private readonly Dictionary<string, List<string>> _qFiles = [];
    private readonly Dictionary<string, (int Claimed, int Done)> _qProgress = [];
    private readonly HashSet<string> _qExhausted = [];
    private ScanFilter? _queueFilter;

    private readonly HashSet<string> _qKeep = [];

    private readonly HashSet<string> _chosen = new(PathComparer);

    // Wann eine Datei in diesem Lauf fertig wurde und wann ein Eintrag zum ersten Mal in der Warteschlange stand.
    // Kommt ein Eintrag erst nach dem Ende einer Datei dazu (z. B. Bibliothek → Probleme → Kodieren im Dauerbetrieb),
    // gibt er sie für einen weiteren Versuch frei, statt ohne Datei als erledigt aus der Warteschlange zu fallen.
    private readonly Dictionary<string, DateTime> _finishedAt = new(PathComparer);
    private readonly Dictionary<string, DateTime> _qSeenAt = [];

    /// <summary>Einträge der Warteschlange, die dieser Lauf gelesen hat; was später dazukam, braucht einen weiteren Durchgang.</summary>
    public HashSet<string> SeenQueueIds { get { lock (_qLock) return [.. _qSeenAt.Keys]; } }

    // Again: die Datei war in diesem Lauf schon fertig und kommt für einen später eingereihten Eintrag noch einmal dran.
    // War die Warteschlange in diesem Lauf schon geteilt, zeigt sie im Ablage-Aussetzer auf die lokale Kopie: dort fehlen die gemeinsamen
    // Einträge, der Lauf hielte sie für erledigt und endete. Im Aussetzer die zuletzt gelesene Liste behalten und nichts austragen.
    private bool _qShared;
    private readonly HashSet<string> _qRemoveLater = [];
    private DateTime _qRemoveRetryAt = DateTime.MinValue;

    // Im Aussetzer nicht austragen (das träfe die lokale Kopie), sondern sobald die Ablage wieder da ist. Scheitert es (Sperre eines
    // abgestürzten PCs), nach einer Minute erneut: jeder Versuch wartet bis zu 8 s auf die Sperre. Spätestens am Ende des Laufs.
    private void RemoveQueueEntries(IEnumerable<string> ids)
    {
        var outage = QueueOutage();
        List<string> all;
        lock (_qLock)
        {
            _qRemoveLater.UnionWith(ids);
            if (outage || _qRemoveLater.Count == 0 || DateTime.UtcNow < _qRemoveRetryAt) return;
            all = [.. _qRemoveLater];
        }
        var ok = WorkQueue.Remove(_p.OutputDir, all);
        lock (_qLock)
        {
            if (ok) _qRemoveLater.ExceptWith(all);
            else _qRemoveRetryAt = DateTime.UtcNow.AddMinutes(1);
        }
    }

    private bool QueueOutage()
    {
        var shared = DataStore.State(_p.OutputDir) == SharingState.Shared;
        if (shared) _qShared = true;
        return _qShared && !shared;
    }

    private (string File, string Id, bool Again)? NextQueueFile(bool forceRead)
    {
        bool read;
        lock (_qLock)
        {
            read = forceRead || (DateTime.UtcNow - _qReadAt).TotalSeconds >= 5;
            if (read) _qReadAt = DateTime.UtcNow;
        }
        if (read && !QueueOutage())
        {
            RemoveQueueEntries([]);
            var stamp = WorkQueue.Stamp(_p.OutputDir);
            List<QueueEntry>? fresh = null;
            // forceRead: auch bei gleicher Kennung lesen, die Änderung kann im selben Zeitstempel liegen.
            lock (_qLock) if (forceRead || stamp != _qStamp) _qStamp = stamp; else stamp = default;
            if (stamp != default && WorkQueue.TryRead(_p.OutputDir, out var list))
                // Einträge einer anderen Quelle mit demselben Ziel gehören dem Lauf jenes Profils: weder bearbeiten noch austragen.
                fresh = [.. list.Where(e => DataStore.IsSource(_p.OutputDir, _p.InputDir, e.Source))];
            else if (stamp != default) lock (_qLock) _qStamp = default;
            if (fresh is not null)
                lock (_qLock)
                {
                    _qEntries = fresh;
                    bool Gone(string id) => _qEntries.All(e => e.Id != id);
                    _qExhausted.RemoveWhere(Gone);
                    // Von einem anderen PC erledigt oder von Hand entfernt: nicht weiter darauf warten.
                    _qWaitFor.RemoveWhere(Gone);
                    foreach (var id in _qRetryAt.Keys.Where(Gone).ToList()) _qRetryAt.Remove(id);
                    var now = DateTime.UtcNow;
                    foreach (var e in _qEntries) _qSeenAt.TryAdd(e.Id, now);
                }
        }

        while (true)
        {
            QueueEntry? toExpand = null;
            var busy = false;
            var toRemove = new List<string>();
            (string, string, bool)? result = null;
            lock (_qLock)
            {
                // Einträge, die zurückgestellt wurden (zu neu, Quelle kurz weg), nach ihrer Wartezeit neu auflösen.
                var due = DateTime.UtcNow;
                foreach (var id in _qRetryAt.Where(r => r.Value <= due).Select(r => r.Key).ToList())
                {
                    _qRetryAt.Remove(id);
                    _qFiles.Remove(id);
                    _qExhausted.Remove(id);
                    _qKeep.Remove(id);
                }
                foreach (var e in _qEntries)
                {
                    if (_qExhausted.Contains(e.Id)) continue;
                    // Löst ein anderer Platz ihn gerade auf (bei einem ganzen Ordner auf dem NAS lange): erst die übrigen Einträge.
                    if (_qExpanding.Contains(e.Id))
                    {
                        busy = true;
                        continue;
                    }
                    if (!_qFiles.TryGetValue(e.Id, out var fs))
                    {
                        toExpand = e;
                        _qExpanding.Add(e.Id);
                        break;
                    }
                    foreach (var f in fs)
                    {
                        var again = false;
                        if (!_claimed.Add(f))
                        {
                            if (CoveredByRun(e, f)) continue;
                            _finishedAt.Remove(f);
                            again = true;
                        }
                        var pr = _qProgress.GetValueOrDefault(e.Id);
                        _qProgress[e.Id] = (pr.Claimed + 1, pr.Done);
                        _qClaimedFiles.Add(f);
                        _qFileEntry[f] = e.Id;
                        result = (f, e.Id, again);
                        // Es geht weiter: die Höchstdauer des Wartens auf zu neue Einträge beginnt beim nächsten Warten neu.
                        _qWaitSince = null;
                        break;
                    }
                    if (result is not null) break;
                    _qExhausted.Add(e.Id);
                    if (ShouldRemoveQueueEntry(e.Id)) toRemove.Add(e.Id);
                }
            }
            if (toRemove.Count > 0) RemoveQueueEntries(toRemove);
            if (result is not null) return result;
            if (toExpand is null)
            {
                if (!busy) return null;
                // Sonst nichts zu tun: auf das Ergebnis des anderen Platzes warten, statt diesen Platz zu beenden.
                lock (_qLock) if (_qExpanding.Count > 0) Monitor.Wait(_qLock);
                continue;
            }
            QueueExpansion x;
            try { x = ExpandQueueEntry(toExpand); }
            catch
            {
                lock (_qLock) { _qExpanding.Remove(toExpand.Id); Monitor.PulseAll(_qLock); }
                throw;
            }
            string? note = null;
            lock (_qLock)
            {
                _qExpanding.Remove(toExpand.Id);
                Monitor.PulseAll(_qLock);
                // Ein leeres Ergebnis mit Keep (zu neu, Quelle kurz weg) gilt nicht dauerhaft: nach der Wartezeit neu auflösen,
                // sonst käme eine vorgezogene, noch zu neue Datei in diesem Lauf nie mehr dran.
                _qFiles[toExpand.Id] = x.Files;
                // Alle noch offenen Dateien des Eintrags gleich in die Gesamtzahl (läuft eine schon, zählt sie dort).
                foreach (var f in x.Files)
                    if (!_claimed.Contains(f) && _counted.Add(f)) Counters.Total++;
                if (x.Keep)
                {
                    _qKeep.Add(toExpand.Id);
                    _qRetryAt[toExpand.Id] = RetryAt(x.ReadyUtc);
                }
                if (x.Fresh)
                {
                    _qWaitFor.Add(toExpand.Id);
                    if (_qNoted.Add(toExpand.Id)) note = FreshText(toExpand, x);
                }
                else
                {
                    _qWaitFor.Remove(toExpand.Id);
                }
            }
            if (note is not null) _obs.Status(note);
        }
    }

    // Wie lange ein zurückgestellter Eintrag ruht, bevor er neu aufgelöst wird (Tests verkürzen das).
    public TimeSpan QueueRetryInterval { get; init; } = TimeSpan.FromSeconds(60);

    // Höchstens so lange wartet ein Lauf nur mit der Warteschlange auf Einträge, die noch zu neu sind (null: zwei Stunden,
    // mindestens aber das Zeitfenster "zu neu" des Profils plus eine halbe Stunde). Danach bleiben sie für den nächsten Lauf stehen.
    public TimeSpan? QueueWaitLimit { get; init; }

    private TimeSpan WaitLimit => QueueWaitLimit
        ?? TimeSpan.FromMinutes(Math.Max(120, Math.Max(0, _p.SkipNewerThanMinutes) + 30));

    // Zurückgestellt (Keep): wann der Eintrag neu aufgelöst wird; Fresh: zu neu, ein Lauf nur mit der Warteschlange wartet darauf.
    private readonly Dictionary<string, DateTime> _qRetryAt = [];
    private readonly HashSet<string> _qWaitFor = [];
    private readonly HashSet<string> _qNoted = [];
    private DateTime? _qWaitSince;
    private bool _qWaitGaveUp;

    private DateTime RetryAt(DateTime? readyUtc)
    {
        var next = DateTime.UtcNow + QueueRetryInterval;
        // Ist bekannt, wann die erste zu neue Datei alt genug ist, erst dann neu suchen (eine ganze Quelle nicht jede Minute).
        return readyUtc is { } r && r > next ? r.AddSeconds(1) : next;
    }

    private string FreshText(QueueEntry e, QueueExpansion x)
    {
        var at = Around((x.LastReadyUtc ?? RetryAt(x.ReadyUtc)).ToLocalTime());
        return x.FreshCount <= 1 && x.Files.Count == 0
            ? L.T($"{e.Name} ist noch zu neu (wird vielleicht noch geschrieben), kommt {at.De} dran.",
                  $"{e.Name} is still too new (may still be being written), comes up {at.En}.")
            : L.T($"{e.Name}: {x.FreshCount} Dateien sind noch zu neu (werden vielleicht noch geschrieben), kommen {at.De} dran.",
                  $"{e.Name}: {x.FreshCount} files are still too new (may still be being written), come up {at.En}.");
    }

    // "gegen 14:30", an einem anderen Tag "am 09.12. gegen 14:30": sonst sähe eine Zeit von morgen aus wie eine von heute.
    public static (string De, string En) Around(DateTime local, DateTime? nowLocal = null) =>
        local.Date == (nowLocal ?? DateTime.Now).Date
            ? ($"gegen {local:HH:mm}", $"around {local:HH:mm}")
            : ($"am {local:dd.MM.} gegen {local:HH:mm}", $"on {local:dd.MM.} around {local:HH:mm}");

    // Lauf nur mit der Warteschlange: nichts mehr zu tun, aber Einträge sind noch zu neu. true: weiter (kurz gewartet),
    // false: nichts offen, Höchstdauer erreicht oder abgebrochen. Mehrere Arbeiter warten gemeinsam, gemeldet wird einmal.
    private async Task<bool> WaitForFreshQueueAsync(CancellationToken ct)
    {
        DateTime next;
        string? say = null;
        lock (_qLock)
        {
            if (_qWaitGaveUp) return false;
            var open = _qWaitFor.Where(id => _qRetryAt.ContainsKey(id) && _qEntries.Any(e => e.Id == id)).ToList();
            if (open.Count == 0) return false;
            var now = DateTime.UtcNow;
            if (_qWaitSince is null)
            {
                _qWaitSince = now;
                var untilLocal = (now + WaitLimit).ToLocalTime();
                var until = untilLocal.Date == DateTime.Now.Date ? untilLocal.ToString("HH:mm") : untilLocal.ToString("dd.MM. HH:mm");
                say = L.T($"Warte auf {open.Count} Eintrag/Einträge der Warteschlange, die noch zu neu sind (höchstens bis {until}).",
                          $"Waiting for {open.Count} queue entry/entries that are still too new (at most until {until}).");
            }
            else if (now - _qWaitSince.Value > WaitLimit)
            {
                _qWaitGaveUp = true;
                var names = string.Join(", ", _qEntries.Where(e => open.Contains(e.Id)).Take(3).Select(e => e.Name));
                say = L.T($"Nicht länger gewartet: {names} noch zu neu. Bleibt in der Warteschlange und kommt beim nächsten Lauf dran.",
                          $"Stopped waiting: {names} still too new. Stays in the queue and comes up in the next run.");
            }
            next = open.Select(id => _qRetryAt[id]).Min();
        }
        if (say is not null) _obs.Status(say);
        if (_qWaitGaveUp) return false;
        // In kurzen Schritten: die Warteschlange wird dabei neu gelesen (neue Einträge, von einem anderen PC erledigte).
        var step = TimeSpan.FromMilliseconds(Math.Clamp((next - DateTime.UtcNow).TotalMilliseconds, 50, 5000));
        try { await Task.Delay(step, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { return false; }
        return !StopAfterCurrent && !_halt;
    }

    private const string TooNewReason = "zu neu";

    private const string SourceChangedReason = "Quelle geändert";

    /// <summary>Übersprungen, aber beim nächsten Lauf wieder dran.</summary>
    internal static bool ComesAgain(string reason) => reason is TooNewReason or SourceChangedReason or ManualSkipReason;

    // Quelle weg, ihr Ordner aber erreichbar: gelöscht oder ersetzt. Ist auch der Ordner weg (NAS kurz aus), dulden.
    private static bool SourceGone(string source) => !File.Exists(source) && Directory.Exists(Path.GetDirectoryName(source));

    private const string GoneReason = "nicht mehr vorhanden";

    // Beim Bearbeiten stellte sich heraus, dass die Quelle noch geschrieben wird: nicht als erledigt austragen, sondern
    // zurückstellen; die Datei ist für diesen Lauf wieder frei und kommt nach der Wartezeit erneut dran.
    private void QueueFileTooNew(string id, string file)
    {
        string? note = null;
        lock (_qLock)
        {
            var pr = _qProgress.GetValueOrDefault(id);
            _qProgress[id] = (pr.Claimed, pr.Done + 1);
            _claimed.Remove(file);
            _qClaimedFiles.Remove(file);
            _finishedAt.Remove(file);
            // Der Versuch zählte schon als verarbeitet: kommt die Datei wieder dran, zählt sie auch in der Gesamtzahl noch einmal,
            // sonst stünde „Verarbeitet“ über „Gesamt“.
            _counted.Remove(file);
            // Aus der aufgelösten Liste nehmen: sonst holte der nächste Aufruf sie sofort wieder, ohne die Wartezeit.
            if (_qFiles.TryGetValue(id, out var files)) files.Remove(file);
            _qKeep.Add(id);
            _qRetryAt[id] = RetryAt(null);
            _qWaitFor.Add(id);
            if (_qNoted.Add(id) && _qEntries.FirstOrDefault(e => e.Id == id) is { } e)
                note = FreshText(e, new QueueExpansion([], true, true, 1, null, null));
        }
        if (note is not null) _obs.Status(note);
    }

    private sealed record QueueExpansion(List<string> Files, bool Keep, bool Fresh = false, int FreshCount = 0, DateTime? ReadyUtc = null, DateTime? LastReadyUtc = null);

    // Wie lange ein Eintrag, dessen Datei oder Ordner fehlt, auf ihr Wiederauftauchen wartet (umbenannt, NAS kurz weg).
    private static readonly TimeSpan MissingGrace = TimeSpan.FromMinutes(10);

    private QueueExpansion ExpandQueueEntry(QueueEntry e)
    {
        try
        {
            if (!Directory.Exists(_p.InputDir)) return new([], true);
            var filter = _queueFilter ?? ScanFilter.FromProfile(_p);
            // Nur Einträge unterhalb der Quelle: ein gewurzelter Pfad oder ".." ergäbe sonst ein Ziel im Quellordner.
            if (!QueueEntry.IsSafeRelative(e.Relative)) return new([], false);
            var path = e.Relative.Length == 0 ? _p.InputDir : Path.Combine(_p.InputDir, e.Relative);
            if (!Scanner.IsInside(path, _p.InputDir)) return new([], false);
            if (filter.ExcludeDir is { } ex && Scanner.IsInside(path, ex)) return new([], false);
            if (Directory.Exists(path))
            {
                var r = Scanner.Find(path, filter);
                return new(r.Files, r.TooNew > 0, r.TooNew > 0, r.TooNew, r.FreshFirstReadyUtc, r.FreshLastReadyUtc);
            }
            if (File.Exists(path))
            {
                var exts = VideoExtensions();
                if (!exts.Contains(Path.GetExtension(path)) || Scanner.IsTemp(path)) return new([], false);
                // Gezielt gewählt: nicht das ganze Zeitfenster abwarten, nur bis die Datei nicht mehr geschrieben wird.
                if (Scanner.StillBeingWritten(path)) return new([], true, true, 1);
                var single = Path.GetFullPath(path);
                var (twin, twinHeld) = LargerTwin(single, exts, filter);
                // Ein gleichnamiger Zwilling entsteht gerade: zurückstellen wie eine noch zu neue Datei.
                if (twinHeld) return new([], true, true, 1);
                if (twin is not null)
                {
                    _obs.Status(TwinText(single, twin));
                    return new([], false);
                }
                lock (_qLock) _chosen.Add(single);
                return new([single], false);
            }
            // Kurzer NAS-Aussetzer: Datei und Ordner fehlen scheinbar, obwohl sie da sind. Dann nicht austragen.
            // Die Uhr eines anderen PCs kann nachgehen: dessen Einträge zählen erst ab dem ersten Lesen auf diesem PC.
            DateTime added;
            lock (_qLock)
                added = e.AddedBy.Equals(FileLock.ComputerName, StringComparison.OrdinalIgnoreCase) ? e.AddedUtc : _qSeenAt.GetValueOrDefault(e.Id, DateTime.UtcNow);
            if (DateTime.UtcNow - added < MissingGrace || !NetPath.DirReachable(_p.InputDir, RootTimeout)) return new([], true);
            // Die Quelle ist da: war sie nur beim Nachsehen oben kurz weg, ist es auch die Datei wieder.
            if (File.Exists(path) || Directory.Exists(path)) return new([], true);
            // Nach der Wartezeit verfällt der Eintrag, aber nicht still.
            _obs.Status(L.T($"{e.Name} ist nicht mehr da (umbenannt, verschoben oder gelöscht?) und wurde aus der Warteschlange genommen.",
                            $"{e.Name} no longer exists (renamed, moved or deleted?) and was removed from the queue."));
            return new([], false);
        }
        catch
        {
            return new([], true);
        }
    }

    // Deckt dieser Lauf eine Datei, die er schon übernommen hat, auch für diesen Eintrag ab? Unter _qLock aufrufen.
    private bool CoveredByRun(QueueEntry e, string f)
    {
        // Noch in Arbeit: der Eintrag bleibt für den nächsten Lauf stehen. Endet die Datei übersprungen oder am NAS,
        // ginge der Vorrang sonst verloren; gelingt sie, trägt der nächste Lauf ihn als „vorhanden“ aus.
        // Nur, wenn der Eintrag selbst nichts übernommen hat: seine eigenen Dateien trägt QueueFileDone aus.
        if (!_finishedAt.TryGetValue(f, out var done))
        {
            if (!_qClaimedFiles.Contains(f) || (_qFileEntry.TryGetValue(f, out var via) && via != e.Id && _qEntries.All(x => x.Id != via)))
                _qKeep.Add(e.Id);
            return true;
        }
        // Eingereiht ist der Eintrag spätestens beim ersten Lesen, oft schon früher (AddedUtc): sonst gälte ein Eintrag,
        // der während des Kodierens dazukam und erst danach gelesen wurde, als später und die Datei käme doppelt dran.
        // AddedUtc nur von diesem PC: die Uhr eines anderen kann nachgehen, dann fiele ein echter neuer Auftrag weg.
        var seen = _qSeenAt.GetValueOrDefault(e.Id, DateTime.UtcNow);
        if (_qArrived.TryGetValue(e.Id, out var arrived) && arrived < seen) seen = arrived;
        if (e.AddedUtc > DateTime.MinValue && e.AddedUtc < seen && e.AddedBy.Equals(FileLock.ComputerName, StringComparison.OrdinalIgnoreCase))
            seen = e.AddedUtc;
        return done >= seen;
    }

    // Wann ein Eintrag zum ersten Mal in der Warteschlange stand, auch ohne ihn schon zu übernehmen (dafür _qSeenAt).
    private readonly Dictionary<string, DateTime> _qArrived = [];

    // Vor dem Ende einer Datei: nur so ist ein Eintrag eines anderen PCs aus dieser Zeit von einem späteren, neuen Auftrag zu unterscheiden.
    private void NoteArrivals()
    {
        if (!UseQueue && !QueueOnly || QueueOutage() || !WorkQueue.TryRead(_p.OutputDir, out var list)) return;
        var now = DateTime.UtcNow;
        lock (_qLock) foreach (var e in list) _qArrived.TryAdd(e.Id, now);
    }

    // Noch nicht aufgelöste Ordner für QueueFinished: null = hat noch Offenes. Gemerkt, damit das Warten den Ordner nicht dauernd durchsucht.
    private readonly Dictionary<string, List<string>?> _qPeek = [];

    private List<string>? FinishedFolder(QueueEntry e)
    {
        bool AllFinished(List<string>? files) => files is not null && files.All(_finishedAt.ContainsKey);
        lock (_qLock) if (_qPeek.TryGetValue(e.Id, out var known) && !AllFinished(known)) return null;
        if (!QueueEntry.IsSafeRelative(e.Relative) || !Directory.Exists(Path.Combine(_p.InputDir, e.Relative))) return null;
        var x = ExpandQueueEntry(e);
        var files = x.Keep || x.Fresh ? null : x.Files;
        lock (_qLock)
        {
            _qPeek[e.Id] = files;
            return AllFinished(files) ? files : null;
        }
    }

    // Kein Eintrag dieser Quelle mehr offen. Fertige werden dabei ausgetragen: das geschähe sonst erst beim nächsten Griff in die Warteschlange.
    private bool QueueFinished()
    {
        // Im Aussetzer der gemeinsamen Ablage ist die lokale Liste leer, die echte nicht.
        if (QueueOutage() || !WorkQueue.TryRead(_p.OutputDir, out var list) || QueueOutage()) return false;
        var mine = list.Where(e => DataStore.IsSource(_p.OutputDir, _p.InputDir, e.Source)).ToList();
        List<QueueEntry> open;
        lock (_qLock)
            open = mine.Where(e => e.IsFile != true && !_qFiles.ContainsKey(e.Id) && !_qRemoveLater.Contains(e.Id) && !_qExhausted.Contains(e.Id)
                                   && !_qRetryAt.ContainsKey(e.Id) && !_qWaitFor.Contains(e.Id)).ToList();
        var folders = new Dictionary<string, List<string>>();
        foreach (var e in open) if (FinishedFolder(e) is { } files) folders[e.Id] = files;
        var done = new List<string>();
        lock (_qLock)
        {
            foreach (var e in mine)
            {
                if (_qRemoveLater.Contains(e.Id)) continue;
                if (_qRetryAt.ContainsKey(e.Id) || _qWaitFor.Contains(e.Id)) return false;
                if (_qExhausted.Contains(e.Id)) continue;
                if (!_qFiles.TryGetValue(e.Id, out var files) && !folders.TryGetValue(e.Id, out files))
                {
                    // Noch nicht aufgelöst: nur dann erledigt, wenn er genau eine Datei nennt, die dieser Lauf seither fertig hat.
                    if (!QueueEntry.IsSafeRelative(e.Relative) || e.Relative.Length == 0) return false;
                    var single = Path.GetFullPath(Path.Combine(_p.InputDir, e.Relative));
                    if (!_finishedAt.ContainsKey(single)) return false;
                    files = [single];
                }
                foreach (var f in files)
                {
                    if (!_claimed.Contains(f)) return false;
                    if (_qFileEntry.GetValueOrDefault(f) != e.Id && !CoveredByRun(e, f)) return false;
                }
                _qExhausted.Add(e.Id);
                if (ShouldRemoveQueueEntry(e.Id)) done.Add(e.Id);
            }
        }
        if (done.Count > 0) RemoveQueueEntries(done);
        return true;
    }

    private void QueueFileDone(string id)
    {
        bool remove;
        lock (_qLock)
        {
            var pr = _qProgress.GetValueOrDefault(id);
            _qProgress[id] = (pr.Claimed, pr.Done + 1);
            remove = ShouldRemoveQueueEntry(id);
        }
        if (remove) RemoveQueueEntries([id]);
    }

    private bool ShouldRemoveQueueEntry(string id)
    {
        if (!_qExhausted.Contains(id) || _qKeep.Contains(id)) return false;
        var pr = _qProgress.GetValueOrDefault(id);
        if (pr.Done < pr.Claimed) return false;
        _qProgress.Remove(id);
        _qKeep.Add(id);
        return true;
    }

    public bool WriteStatsLog { get; init; } = true;

    private void WriteStats(FileStart start, FileEnd end, string? reason, FileFacts f)
    {
        if (!WriteStatsLog || end.Outcome is not (Outcome.Encoded or Outcome.Replaced or Outcome.Skipped or Outcome.Error) || reason == ManualSkipReason) return;
        if (end.Outcome == Outcome.Skipped && f.EncodeSeconds <= 0) return;
        var parts = start.RelativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        StatsLog.Append(_p.OutputDir, new StatsRecord
        {
            TimeUtc = DateTime.UtcNow,
            Machine = FileLock.ComputerName,
            Profile = _p.Name,
            Encoder = f.AudioOnly ? "copy" : FfmpegTools.EncoderName(_p),
            File = start.RelativePath,
            Group = parts.Length > 1 ? parts[0] : Path.GetFileNameWithoutExtension(start.RelativePath),
            Outcome = end.Outcome.ToString(),
            Reason = end.Outcome is Outcome.Encoded or Outcome.Replaced ? "" : reason ?? end.Message,
            SourceBytes = start.SourceBytes,
            OutputBytes = end.Outcome is Outcome.Encoded or Outcome.Replaced ? f.OutputBytes : 0,
            GainBytes = end.GainBytes,
            DurationSeconds = f.DurationSeconds,
            EncodeSeconds = f.EncodeSeconds,
            SourceCodec = f.SourceCodec,
            SourceHeight = f.SourceHeight,
            OutputHeight = f.OutputHeight,
            AudioOnly = f.AudioOnly,
            Ssim = f.Ssim is { } q ? Math.Round(q.Average, 4) : null,
            SsimLow = f.SsimLow,
        });
    }

    private ScanResult BuildList(CancellationToken ct)
    {
        var cache = Cache;
        Func<string, long, DateTime, double?>? rate = cache is null ? null : (path, size, mtime) =>
            cache.Get(path, size, mtime) is { DurationSeconds: > 0 } m ? size / m.DurationSeconds : null;
        var filter = ScanFilter.FromProfile(_p, rate, ct);
        return Scanner.Find(_p.InputDir, filter);
    }

    private HashSet<string> VideoExtensions() =>
        new(_p.Extensions.Select(e => e.StartsWith('.') ? e : "." + e), StringComparer.OrdinalIgnoreCase);

    // Gegenstück zu Scanner.Find: von gleichnamigen Quellen im selben Ordner zählt nur die größte (sie teilen sich die Zieldatei).
    // Mit denselben Filtern wie der Scanner: ein per Muster ausgeschlossener oder zu kleiner Zwilling zählt nicht. Ist ein
    // Zwilling noch zu neu oder entsteht gerade (Held), wartet die gewählte Datei: sonst würde sie kodiert und belegte das Ziel,
    // bevor die vielleicht größere fertig ist.
    private static (string? Twin, bool Held) LargerTwin(string file, HashSet<string> exts, ScanFilter filter)
    {
        try
        {
            var dir = Path.GetDirectoryName(file);
            if (dir is null) return (null, false);
            var stem = Path.GetFileNameWithoutExtension(file);
            var patterns = Scanner.ParsePatterns(filter.ExcludePatterns);
            var held = false;
            bool Counts(FileInfo f)
            {
                if (PathComparer.Equals(f.FullName, file)) return true;
                if (patterns.Count > 0 && patterns.Any(p => Scanner.WildcardMatch(f.Name, p))) return false;
                try
                {
                    var tooSmall = filter.MinBytes > 0 && f.Length < filter.MinBytes;
                    if (Scanner.IsFresh(f, filter.SkipNewerThan) || Scanner.Arriving(f) || (tooSmall && Scanner.Young(f)))
                    {
                        held = true;
                        return false;
                    }
                    return !tooSmall;
                }
                catch
                {
                    return false;
                }
            }
            var keep = new DirectoryInfo(dir).EnumerateFiles()
                .Where(f => exts.Contains(f.Extension) && !Scanner.IsTemp(f.FullName)
                            && Path.GetFileNameWithoutExtension(f.Name).Equals(stem, StringComparison.OrdinalIgnoreCase))
                .ToList()
                .Where(Counts)
                .OrderByDescending(f => f.Length).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (held) return (null, true);
            return (keep is null || PathComparer.Equals(keep.FullName, file) ? null : keep.FullName, false);
        }
        catch
        {
            return (null, false);
        }
    }

    private static string TwinText(string file, string twin) =>
        L.T($"{Path.GetFileName(file)} ausgelassen: {Path.GetFileName(twin)} heißt gleich und ist größer (nur die größte Quelle zählt).",
            $"{Path.GetFileName(file)} skipped: {Path.GetFileName(twin)} has the same name and is larger (only the largest source counts).");

    private async Task<bool> WaitWhilePausedAsync(CancellationToken ct)
    {
        while (_paused)
        {
            if (StopAfterCurrent || _halt) return false;
            try { await Task.Delay(500, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return false; }
        }
        return true;
    }

    public const int MaxNetworkRetries = 10;

    /// <summary>Wiederholungen bei einem kurzen Aussetzer (Quelle und Ziel erreichbar, z. B. Sperre nicht prüfbar, Quelle nicht lesbar).</summary>
    public const int MaxTransientRetries = 2;

    public TimeSpan RootRetryInterval { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan RootTimeout { get; init; } = NetPath.DefaultTimeout;

    // Schlechteste SSIM-Stichprobe darunter: sichtbarer Bildfehler (Blöcke, grüne Flächen), auch wenn der Schnitt gut aussieht.
    public const double WorstSsimFloor = 0.80;

    private readonly SemaphoreSlim _rootGate = new(1, 1);

    // Der erste nicht erreichbare Wurzelordner (Quelle, dann Ziel) oder null, wenn beide da sind.
    private async Task<string?> MissingRootAsync(CancellationToken ct)
    {
        foreach (var root in new[] { _p.InputDir, _p.OutputDir })
            if (!await NetPath.DirReachableAsync(root, RootTimeout, ct).ConfigureAwait(false)) return root;
        return null;
    }

    // Sind Quelle oder Ziel weg, wird im Minutentakt neu geprüft, statt jede weitere Datei als Fehler zu werten.
    // false: abgebrochen oder "nach der aktuellen Datei anhalten". Mehrere Arbeiter warten gemeinsam, nur einer meldet.
    private async Task<bool> WaitForRootsAsync(CancellationToken ct)
    {
        try
        {
            if (await MissingRootAsync(ct).ConfigureAwait(false) is null) return true;
            await _rootGate.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return false; }
        try
        {
            var missing = await MissingRootAsync(ct).ConfigureAwait(false);
            if (missing is null) return true;
            var since = DateTime.Now;
            var which = missing == _p.InputDir ? L.T("Quelle", "source") : L.T("Ziel", "target");
            _obs.Status(L.T($"Warte auf {missing} (seit {since:HH:mm}): {which} nicht erreichbar (NAS aus, Standby, Netz?). Neuer Versuch jede Minute.",
                            $"Waiting for {missing} (since {since:HH:mm}): {which} not reachable (NAS off, standby, network?). Trying again every minute."));
            while (true)
            {
                var next = DateTime.UtcNow + RootRetryInterval;
                while (DateTime.UtcNow < next || _paused)
                {
                    if (StopAfterCurrent || _halt) return false;
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, Math.Max(10, RootRetryInterval.TotalMilliseconds))), ct).ConfigureAwait(false);
                }
                if (StopAfterCurrent || _halt) return false;
                missing = await MissingRootAsync(ct).ConfigureAwait(false);
                if (missing is null)
                {
                    _obs.Status(L.T($"Quelle und Ziel wieder erreichbar (gewartet seit {since:HH:mm}), es geht weiter.", $"Source and target reachable again (waited since {since:HH:mm}), continuing."));
                    return true;
                }
            }
        }
        catch (OperationCanceledException) { return false; }
        finally
        {
            _rootGate.Release();
        }
    }

    private bool WindowOpen() => Window is not { } w || w.IsOpen(DateTime.Now);

    // Wie oft beim Warten auf das Zeitfenster nachgesehen wird (auch, ob der Lauf inzwischen angehalten wurde).
    public TimeSpan WindowPollInterval { get; init; } = TimeSpan.FromSeconds(20);

    private int _windowWaiters;

    // over: während des Wartens hat ein anderer Platz den letzten Auftrag beendet.
    private async Task<bool> WaitForWindowAsync(CancellationToken ct, Func<bool>? over = null)
    {
        if (Window is not { } w || w.IsOpen(DateTime.Now)) return true;
        if (_halt) return false;
        // Der erste wartende Platz meldet es, egal welcher: Platz 0 kann noch kodieren, während die anderen schon warten.
        if (Interlocked.Increment(ref _windowWaiters) == 1)
            _obs.Status(L.T($"Wartet auf das Zeitfenster {w} (Beginn {w.NextOpen(DateTime.Now):dd.MM. HH:mm}).", $"Waiting for the time window {w} (starts {w.NextOpen(DateTime.Now):dd.MM. HH:mm})."));
        var opened = false;
        try
        {
            // Jedes Mal neu gelesen: wird das Fenster abgeschaltet oder geändert, geht es gleich weiter.
            while (Window is { } now && !now.IsOpen(DateTime.Now))
            {
                if (StopAfterCurrent || _halt) return false;
                try { await Task.Delay(WindowPollInterval, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return false; }
                if (over?.Invoke() == true) return false;
            }
            opened = true;
            return true;
        }
        finally
        {
            if (Interlocked.Decrement(ref _windowWaiters) == 0 && opened) _obs.Status(L.T("Zeitfenster offen, es geht weiter.", "Time window open, continuing."));
        }
    }

    private async Task<RunResult> RunFfmpegAsync(int slot, FfmpegRun run, string stage, bool report, CancellationToken ct)
    {
        lock (_pauseLock)
        {
            _active[slot] = run;
            if (SlotHeld(slot)) run.Pause();
        }
        try
        {
            return await run.RunAsync(report ? new SyncProgress<ProgressInfo>(pi => _obs.Progress(slot, stage, pi)) : null, ct).ConfigureAwait(false);
        }
        finally
        {
            lock (_pauseLock) _active.TryRemove(slot, out _);
        }
    }

    // SSIM-Messläufe wie jedes andere ffmpeg dieses Laufs: angemeldet (Pause hält sie an) und mit der eingestellten Priorität.
    private QualityCheck.FfmpegRunner MeasureRunner(int slot) => async (args, token) =>
    {
        // Mit trim, aber ohne -ss vor der Quelle: ffmpeg dekodiert bis zum Ausschnitt durch, der Fortschritt steht so lange still.
        var fromStart = args.Any(a => a.Contains("trim=start=", StringComparison.Ordinal)) && !args.TakeWhile(a => a != "-i").Contains("-ss");
        // Hänger-Schutz um die Zeit bis zum Ausschnitt verlängert (mindestens halbe Echtzeit): ohne ihn hinge der Platz bei einem NAS-Hänger für immer.
        var stall = fromStart ? StallTimeout + TimeSpan.FromSeconds(2 * TrimStart(args)) : StallTimeout;
        var res = await RunFfmpegAsync(slot, new FfmpegRun(_tools.FfmpegPath, args, new RunOptions { Priority = Priority, StallTimeout = stall }), "SSIM", false, token).ConfigureAwait(false);
        if (res.Cancelled) throw new OperationCanceledException(token);
        return string.Join('\n', res.ErrorLines);
    };

    // Zweimal mit Abstand: nach einem Treiber-Reset (den die Datei selbst ausgelöst haben kann) läuft der Encoder ein paar Sekunden nicht.
    private async Task<bool> GpuEncoderWorksAsync(string encoder, CancellationToken ct)
    {
        if ((await _tools.TestCodecAsync(encoder, ct).ConfigureAwait(false)).Ok) return true;
        await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
        return (await _tools.TestCodecAsync(encoder, ct).ConfigureAwait(false)).Ok;
    }

    /// <summary>Größter Wert von „trim=start=…“ in den Argumenten (Sekunden), 0 wenn keiner.</summary>
    public static double TrimStart(IEnumerable<string> args) =>
        System.Text.RegularExpressions.Regex.Matches(string.Join(' ', args), @"trim=start=([0-9]+(?:\.[0-9]+)?)")
            .Select(m => double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
            .DefaultIfEmpty(0).Max();

    public Func<string, long> FreeSpace { get; init; } = Native.FreeBytes;

    public TimeSpan SpaceWaitInterval { get; init; } = TimeSpan.FromSeconds(30);

    // Je Platz: was die laufende Kodierung höchstens schreibt (Frühabbruch-Anteil der Quelle) und ihre Temp-Datei.
    private readonly ConcurrentDictionary<int, (long Expected, string Temp)> _writing = new();
    private readonly object _spaceLock = new();

    // Bei mehreren Dateien gleichzeitig gilt die Reserve nach dem, was die anderen noch schreiben: sonst starteten bei knappem
    // Platz alle und liefen gemeinsam voll. Dieser Platz wartet dann, bis sie fertig sind.
    private async Task<bool> ReserveSpaceAsync(int slot, long srcBytes, int abortPercent, string temp, CancellationToken ct)
    {
        _spaceWait[slot] = 0;
        try { return await ReserveSpaceLoopAsync(slot, srcBytes, abortPercent, temp, ct).ConfigureAwait(false); }
        finally { _spaceWait.TryRemove(slot, out _); }
    }

    // Plätze, die selbst auf Platz warten, geben keinen frei: sonst warteten zwei aufeinander.
    private readonly ConcurrentDictionary<int, byte> _spaceWait = new();

    // Ein anderer Platz schreibt noch oder hat seine Datei noch offen (Prüfung, Ersetzen) und gibt danach vielleicht Platz frei.
    private bool OthersBusy(int slot) =>
        !_writing.IsEmpty || _fileCts.Keys.Any(k => k != slot && !_spaceWait.ContainsKey(k));

    private async Task<bool> ReserveSpaceLoopAsync(int slot, long srcBytes, int abortPercent, string temp, CancellationToken ct)
    {
        var expected = abortPercent is > 0 and < 100 ? srcBytes * abortPercent / 100 : srcBytes;
        var noted = false;
        while (true)
        {
            // Das Warten auf die anderen Plätze kann Stunden dauern: außerhalb des Zeitfensters nichts Neues beginnen.
            if (noted && !WindowOpen() && !await WaitForWindowAsync(ct).ConfigureAwait(false)) return false;
            long need;
            lock (_spaceLock)
            {
                need = _writing.Values.Sum(w => Math.Max(0, w.Expected - SafeLength(w.Temp)));
                var free = _p.MinFreeSpaceGb > 0 ? FreeSpace(_p.OutputDir) : -1;
                if (free < 0 || free - need >= _p.MinFreeSpaceGb * 1024L * 1024L * 1024L)
                {
                    _writing[slot] = (expected, temp);
                    return true;
                }
            }
            // Arbeitet kein anderer Platz mehr, hilft Warten nicht: anhalten wie beim Start einer Datei.
            if (need == 0 && !OthersBusy(slot))
            {
                if (EnoughSpace(out var low) || CleanLeftTemps() && EnoughSpace(out low)) continue;
                if (!_halt)
                {
                    _halt = true;
                    Counters.DiskFull = true;
                    _obs.Status(low);
                }
                return false;
            }
            if (!noted)
            {
                noted = true;
                Info(L.T("Platz", "Space"), L.T($"Wartet, bis die anderen Dateien fertig sind: sie schreiben noch bis zu {Fmt.Size(need)}, die Reserve im Ziel bliebe sonst nicht frei.",
                    $"Waiting for the other files to finish: they still write up to {Fmt.Size(need)}, otherwise the reserve in the target would not stay free."), LineKind.Warn, slot);
            }
            if (_halt) return false;
            try { await Task.Delay(SpaceWaitInterval, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return false; }
        }

        static long SafeLength(string f)
        {
            try { return new FileInfo(f).Length; }
            catch { return 0; }
        }
    }

    private bool EnoughSpace(out string text)
    {
        text = "";
        if (_p.MinFreeSpaceGb <= 0) return true;
        var free = FreeSpace(_p.OutputDir);
        if (free < 0 || free >= _p.MinFreeSpaceGb * 1024L * 1024L * 1024L) return true;
        text = L.T($"Im Ziel sind nur noch {Fmt.Size(free)} frei (Grenze {_p.MinFreeSpaceGb} GB). Lauf angehalten.", $"Only {Fmt.Size(free)} free in the target (limit {_p.MinFreeSpaceGb} GB). Run stopped.");
        return false;
    }

    private static readonly AsyncLocal<int> CurrentSlot = new();

    private void Info(string label, string text, LineKind kind = LineKind.Info) => _obs.Line(CurrentSlot.Value, new InfoLine(label, text, kind));

    private void Info(string label, string text, LineKind kind, int slot) => _obs.Line(slot, new InfoLine(label, text, kind));

    private sealed class FileState
    {
        public FileLock? Lock;
        public long SourceBytes = -1;
        public bool NotTheFile;
        // Von diesem Versuch angelegte Zielordner, der tiefste zuerst.
        public List<string> MadeDirs = [];
        // Kurzer Aussetzer: auch dann erneut versuchen, wenn Quelle und Ziel beim Nachsehen schon wieder erreichbar sind.
        public bool Transient;
        public bool Hung;
        // Lesefehler: erst ein Neuversuch; sind Quelle und Ziel danach erreichbar, zählt er doch als Fehlversuch,
        // sonst käme eine dauerhaft unlesbare Datei in jedem Durchgang wieder.
        public bool ReadError;
        // Fehlversuch vermerkt: auch ein Lesefehler gilt dann als erledigt für die Warteschlange.
        public bool Marked;
    }

    public async Task<(FileEnd End, string? SkipReason)> ProcessFileAsync(string source, CancellationToken ct, int slot = 0, FileFacts? facts = null, bool chosen = false)
    {
        var attempt = await ProcessOnceAsync(source, ct, slot, facts, chosen).ConfigureAwait(false);
        try
        {
            return (Remember(source, attempt.Paths, attempt.State, attempt.End, slot), attempt.Reason);
        }
        finally
        {
            attempt.Release();
        }
    }

    // Ein Versuch ohne Fehlversuch-Vermerk; die Sperre bleibt bis Release gehalten.
    private sealed record Attempt(FileEnd End, string? Reason, LibraryPaths Paths, FileState State)
    {
        public void Release()
        {
            State.Lock?.Dispose();
            State.Lock = null;
            // Für eine übersprungene Datei angelegte Zielordner wieder entfernen, solange sie leer sind (Medienserver zeigen sie sonst).
            // Nur leere Ordner (nicht rekursiv); legt ein anderer PC gerade dort seine Sperre an, scheitert sie und kommt später dran.
            foreach (var d in State.MadeDirs)
                try { Directory.Delete(d); } catch { break; }
            State.MadeDirs.Clear();
        }
    }

    private async Task<Attempt> ProcessOnceAsync(string source, CancellationToken ct, int slot, FileFacts? facts, bool chosen)
    {
        facts ??= new FileFacts();
        CurrentSlot.Value = slot;
        var paths = new LibraryPaths(_p.InputDir, _p.OutputDir, source);
        var state = new FileState();
        try
        {
            var (end, reason) = await ProcessCoreAsync(source, paths, ct, slot, facts, chosen, state).ConfigureAwait(false);
            return new Attempt(end, reason, paths, state);
        }
        catch
        {
            state.Lock?.Dispose();
            throw;
        }
    }

    private FileEnd Remember(string source, LibraryPaths paths, FileState state, FileEnd end, int slot)
    {
        if (end.Outcome is Outcome.Encoded or Outcome.Replaced)
        {
            ErrorMarks.Clear(paths);
            return end;
        }
        if (end.Outcome != Outcome.Error || state.SourceBytes < 0 || state.NotTheFile && !state.ReadError) return end;
        // Mit Zeitlimit: auf einer weggefallenen Freigabe hängt File.Exists sonst lange. Nicht erreichbar heißt: lag nicht an der Datei.
        var reachable = NetPath.FileReachable(source, RootTimeout) && NetPath.DirReachable(paths.TargetDir, RootTimeout);
        if (!reachable) return end;
        // Ein anderer PC hat die Sperre übernommen und die Temp-Datei weggeräumt: das lag nicht an der Datei.
        if (state.Lock?.Check() == LockState.Lost) return end;
        if (ErrorMarks.Add(paths, state.SourceBytes, end.Message) <= 0) return end;
        state.Marked = true;
        var n = ErrorMarks.Get(paths, state.SourceBytes)?.OwnCount ?? 1;
        if (n < ErrorMarks.MaxFailures)
        {
            Info(L.T("Fehlversuch", "Failed attempt"), L.T($"{n} von {ErrorMarks.MaxFailures} vermerkt, der nächste Lauf versucht es noch einmal.", $"{n} of {ErrorMarks.MaxFailures} noted, the next run tries once more."), LineKind.Warn, slot);
            return end;
        }
        return end with
        {
            Message = end.Message + L.T($" {FailedText(n)}: wird nicht mehr von selbst versucht, steht unter Bibliothek → Probleme.", $" {FailedText(n)}: no longer tried automatically, listed under Library → Problems."),
        };
    }

    private static string FailedText(int n) => n == 2 ? L.T("Zweimal fehlgeschlagen", "Failed twice") : L.T($"{n}-mal fehlgeschlagen", $"Failed {n} times");

    private async Task<(FileEnd End, string? SkipReason)> ProcessCoreAsync(string source, LibraryPaths paths, CancellationToken ct, int slot, FileFacts facts, bool chosen, FileState state)
    {
        var tag = _p.MarkTag;
        FileLock? fileLock = null;
        string? coverDir = null;
        try
        {
            // Ungültige Pfade (Ziel außerhalb des Zielordners, Ausgabe gleich Quelle): nichts schreiben, auch keinen Vermerk.
            if (paths.Problem is { } bad)
            {
                state.NotTheFile = true;
                return (new FileEnd(Outcome.Error, bad), null);
            }
            if (!File.Exists(source))
            {
                // Während des Laufs verschwunden (z. B. von Radarr abgeholt, umbenannt): ist die Quelle erreichbar, lag es nicht an
                // einem Aussetzer. Übersprungen statt Fehler, ohne Fehlversuch und ohne Eintrag in der Statistik.
                if (NetPath.DirReachable(_p.InputDir, RootTimeout) && !File.Exists(source))
                    return (new FileEnd(Outcome.Skipped, L.T("Nicht mehr vorhanden: während des Laufs verschoben, umbenannt oder gelöscht.",
                        "No longer there: moved, renamed or deleted during the run.")), GoneReason);
                return (new FileEnd(Outcome.Error, L.T("Datei nicht gefunden - während des Laufs umbenannt oder verschoben?", "File not found - renamed or moved during the run?")), null);
            }
            var srcBytes = new FileInfo(source).Length;
            state.SourceBytes = srcBytes;

            var rootLength = PathText.TrimEnd(paths.OutputRoot).Length;
            for (var d = paths.TargetDir; d.Length > rootLength && !Directory.Exists(d); d = Path.GetDirectoryName(d) ?? "")
                state.MadeDirs.Add(d);
            try { Directory.CreateDirectory(paths.TargetDir); }
            catch (Exception ex)
            {
                state.NotTheFile = true;
                return (new FileEnd(Outcome.Error, L.T("Zielordner nicht erreichbar: ", "Target folder not reachable: ") + ex.Message), null);
            }

            if (chosen && ErrorMarks.Clear(paths) > 0)
                Info(L.T("Hinweis", "Note"), L.T("Gezielt gewählt: frühere Fehlversuche zählen nicht mehr.", "Chosen explicitly: earlier failed attempts no longer count."), LineKind.Dim);
            (FileEnd, string?)? FailedTooOften() => ErrorMarks.Get(paths, srcBytes) is { Blocks: true } mark
                ? (new FileEnd(Outcome.Skipped, L.T($"{FailedText(mark.OwnCount)}, steht unter Bibliothek → Probleme. Zuletzt: {mark.Reason}", $"{FailedText(mark.OwnCount)}, listed under Library → Problems. Last: {mark.Reason}")), "fehlgeschlagen")
                : null;

            var outputExists = File.Exists(paths.Output);
            if (outputExists)
            {
                // Liegt noch eine Temp-Datei (Absturz beim Ersetzen), erst Sperre holen und aufräumen: sonst bliebe sie für immer.
                if (!_p.CheckExisting && !File.Exists(paths.Temp))
                    return (new FileEnd(Outcome.AlreadyOk, L.T("Zieldatei existiert bereits.", "Target file already exists.")), null);
                var outBytesFast = new FileInfo(paths.Output).Length;
                if (MarkList.IsOk(paths, tag, srcBytes, outBytesFast) && !File.Exists(paths.Temp))
                {
                    CopySidecars(source, paths);
                    return (new FileEnd(Outcome.AlreadyOk, L.T("Vorhandene Datei erfüllt die Vorgaben.", "Existing file meets the requirements.")), null);
                }
            }

            // Liegt noch eine Temp-Datei, erst die Sperre holen: dann wird sie unten weggeräumt, sonst bliebe sie für immer.
            if (!outputExists && !File.Exists(paths.Temp) && FailedTooOften() is { } blockedEarly) return blockedEarly;

            string owner;
            try { fileLock = state.Lock = FileLock.TryAcquire(paths.Lock, _p.LockStaleHours, out owner); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Sperrdatei nicht anlegbar (Rechte, Virenscanner): liegt nicht an der Videodatei.
                state.NotTheFile = true;
                // Ein anderer Platz hat den eben angelegten Zielordner wieder entfernt: gleich noch einmal.
                if (!Directory.Exists(paths.TargetDir)) state.Transient = true;
                throw;
            }
            if (fileLock is null)
                return (new FileEnd(Outcome.OtherPc, L.T($"bei {owner} in Arbeit", $"in progress on {owner}")), null);
            // Eine liegende .part.mkv stammt von einem abgebrochenen Versuch: gleich wegräumen, sonst bliebe sie bei jedem späteren
            // Überspringen liegen, und Umbenennen und Reparieren hielten die Datei für „wird gerade kodiert“.
            if (File.Exists(paths.Temp)) DeleteTempIfOwned(fileLock, paths);

            outputExists = File.Exists(paths.Output);
            var outputBefore = FileReplace.Stamp(paths.Output);
            if (outputExists && !_p.CheckExisting)
                return (new FileEnd(Outcome.AlreadyOk, L.T("Zieldatei existiert bereits.", "Target file already exists.")), null);
            if (outputExists && MarkList.IsOk(paths, tag, srcBytes, new FileInfo(paths.Output).Length))
            {
                CopySidecars(source, paths);
                return (new FileEnd(Outcome.AlreadyOk, L.T("Vorhandene Datei erfüllt die Vorgaben.", "Existing file meets the requirements.")), null);
            }

            var marked = _p.UseMarkList && MarkList.IsMarked(paths, tag);
            var replace = false;
            var existingBroken = false;
            var existingNoVideo = false;
            long oldBytes = 0;

            if (outputExists)
            {
                oldBytes = new FileInfo(paths.Output).Length;
                var existing = await CheckExistingAsync(source, paths.Output, oldBytes, srcBytes, ct).ConfigureAwait(false);
                var (ok, text, unreadable, noVideo, offline) = existing;
                Info(L.T("Vorhanden", "Existing"), text, ok ? LineKind.Ok : LineKind.Warn);
                if (offline)
                {
                    // Wie ein Netzproblem: kein Fehlversuch, der Lauf wartet auf das Ziel und versucht die Datei erneut.
                    state.NotTheFile = true;
                    return (new FileEnd(Outcome.Error, L.T("Vorhandene Zieldatei nicht erreichbar (Netzwerk?).", "Existing target file not reachable (network?).")), null);
                }
                if (existing.SourceUnknown)
                {
                    // Ohne lesbare Quelle ist die Laufzeit nicht prüfbar: eine abgeschnittene Ausgabe bekäme sonst "erfüllt die Vorgaben".
                    // Wie ein Aussetzer behandeln: kein Vermerk (weder ok noch Fehlversuch), später erneut.
                    state.NotTheFile = true;
                    state.Transient = true;
                    return (new FileEnd(Outcome.Error, L.T("Quelle gerade nicht lesbar: Laufzeit der vorhandenen Zieldatei nicht prüfbar. Kein Vermerk, später erneut.",
                        "Source not readable right now: duration of the existing target file cannot be checked. Nothing noted, tried again later.")), null);
                }
                existingBroken = unreadable;
                existingNoVideo = noVideo;
                if (ok)
                {
                    MarkList.MarkOk(paths, tag, srcBytes, oldBytes);
                    ErrorMarks.Clear(paths);
                    CopySidecars(source, paths);
                    return (new FileEnd(Outcome.AlreadyOk, L.T("Vorhandene Datei erfüllt die Vorgaben.", "Existing file meets the requirements.")), null);
                }
                // Die Ausnahmeliste schützt nur eine lesbare, vollständige Datei, eine kaputte wird trotzdem ersetzt.
                if (marked && !unreadable)
                    return (new FileEnd(Outcome.AlreadyOk, L.T("Vorhanden. Neukodierung schon versucht, steht auf der Ausnahmeliste.", "Exists. Re-encoding already tried, on the skip list.")), null);
                replace = true;
            }
            else if (marked)
            {
                return (new FileEnd(Outcome.Skipped, L.T("Ausnahmeliste: schon versucht, nicht klein genug.", "Skip list: already tried, not small enough.")), "Merkliste");
            }

            if (FailedTooOften() is { } blocked) return blocked;

            var (probeSize, probeTime) = FileReplace.Stamp(source);
            // Gleich groß, aber neu geschrieben (vorab in voller Größe angelegter Download). Nur „neuer“ zählt: Radarr/Sonarr setzen
            // das Datum nachträglich auf die Ausstrahlung zurück, das ist keine andere Fassung.
            bool SourceRewritten() => probeSize >= 0 && FileReplace.Stamp(source) is { Bytes: >= 0 } now && now.WrittenUtc > probeTime;
            var media = await _tools.ProbeAsync(source, ct).ConfigureAwait(false);
            if (media is null && !Scanner.StillBeingWritten(source))
            {
                // Kurzer NAS-Aussetzer: noch einmal lesen, bevor es als Fehlversuch zählt.
                await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
                media = await _tools.ProbeAsync(source, ct).ConfigureAwait(false);
                if (media is null && !NetPath.FileReachable(source, RootTimeout))
                {
                    state.NotTheFile = state.Transient = true;
                    return (new FileEnd(Outcome.Error, L.T("Quelle gerade nicht erreichbar (Netzwerk?). Kein Fehlversuch, die Datei wird erneut versucht.",
                        "Source not reachable right now (network?). No failed attempt, the file is tried again.")), null);
                }
            }
            if (media is not null)
            {
                if (probeSize >= 0) Cache?.Put(source, media, probeSize, probeTime);
                facts.DurationSeconds = media.DurationSeconds;
                facts.SourceCodec = media.Video?.CodecName ?? "";
                facts.SourceHeight = media.Video is { } sv0 ? Profile.ClassHeight(sv0.DisplayWidth, sv0.DisplayHeight) : 0;
            }
            if (media is null)
            {
                // Eine gerade kopierte Datei (MP4 mit dem Inhaltsverzeichnis am Ende) ist noch nicht lesbar: "zu neu", kein Fehlversuch.
                if (Scanner.StillBeingWritten(source) || FileReplace.Stamp(source) != (probeSize, probeTime))
                {
                    state.NotTheFile = true;
                    return (new FileEnd(Outcome.Skipped, L.T("Zu neu: die Quelle wird gerade noch geschrieben oder kopiert. Beim nächsten Lauf.", "Too new: the source is still being written or copied. Next run.")), TooNewReason);
                }
                return (new FileEnd(Outcome.Error, L.T("Quelle nicht lesbar (ffprobe).", "Source not readable (ffprobe).")), null);
            }
            Info(L.T("Quelle", "Source"), FileCard.Source(media, srcBytes));
            if (FileCard.Rate(media) is { Length: > 0 } rate) Info(L.T("Datenrate", "Bitrate"), rate, LineKind.Dim);

            var caps = await _tools.EncodeCapsAsync(_p, ct).ConfigureAwait(false);
            var decision = Planner.Decide(media, _p, caps);
            if (!decision.Encode)
            {
                if (decision.Skip == SkipReason.NoVideo) return (new FileEnd(Outcome.Error, decision.Message), null);
                return (new FileEnd(Outcome.Skipped, decision.Message), SkipText(decision.Skip));
            }
            var plan = decision.Plan!;
            if (!plan.VideoCopy && plan.Video.HasDolbyVision && !_tools.CanStripDolbyVision)
                return (new FileEnd(Outcome.Skipped, L.T($"Dolby Vision: mit ffmpeg {_tools.Version} nicht sauber umwandelbar (die DV-Kennung bliebe ohne DV-Daten stehen). Das integrierte ffmpeg kann es.",
                    $"Dolby Vision: cannot be converted cleanly with ffmpeg {_tools.Version} (the DV flag would remain without DV data). The bundled ffmpeg can do it.")), "Dolby Vision");
            facts.AudioOnly = plan.VideoCopy;
            if (!plan.VideoCopy && media.Hdr is HdrKind.Pq or HdrKind.DolbyVision && _tools.Major is > 0 and < 8)
                Info("HDR", L.T($"ffmpeg {_tools.Version} übernimmt die HDR-Helligkeitsangaben (Mastering, MaxCLL) nicht zuverlässig ins neue Video: das Bild bleibt HDR, der Fernseher stellt die Helligkeit dann aber nach eigenen Annahmen ein. Das integrierte ffmpeg übernimmt sie.",
                    $"ffmpeg {_tools.Version} does not reliably carry the HDR brightness metadata (mastering, MaxCLL) into the new video: the picture stays HDR, but the TV then sets brightness by its own assumptions. The bundled ffmpeg carries it over."), LineKind.Warn, slot);
            var ep = _p.AdjustedFor(plan.Video.DisplayWidth, plan.Video.DisplayHeight);
            var resClass = LibraryAnalyzer.ResolutionClass(Profile.ClassHeight(plan.Video.DisplayWidth, plan.Video.DisplayHeight));
            if (plan.VideoCopy)
                Info(L.T("Ziel", "Target"), L.T($"nur Ton · {decision.Message} Video wird unverändert kopiert.", $"audio only · {decision.Message} Video is copied unchanged."));
            else
            {
                var (ow, oh) = plan.OutputSize(ep);
                var target = FileCard.Target(plan.CodecProfile, plan.BitDepth,
                    ep.QualityText + (ep != _p ? L.T($" (angepasst für {resClass})", $" (adjusted for {resClass})") : ""),
                    plan.Video.DisplayWidth, plan.Video.DisplayHeight, ow, oh);
                if (_p.IsAv1 && target.StartsWith("HEVC ", StringComparison.Ordinal)) target = "AV1 " + target[5..];
                Info(L.T("Ziel", "Target"), target);
                if (plan.HwFrames is not null) Info(L.T("Bild", "Picture"), plan.ScaleText, LineKind.Dim);
            }
            Info(L.T("Ton", "Audio"), FileCard.Audio(plan.Audio), plan.Audio.Changed ? LineKind.Info : LineKind.Dim);
            if (FileCard.Subtitles(plan.Subs) is { Length: > 0 } subs) Info(L.T("Untertitel", "Subtitles"), subs, plan.Subs.Changed ? LineKind.Info : LineKind.Dim);
            if (plan.AttachmentIndexes.Count > 0) Info(L.T("Anhänge", "Attachments"), L.T($"{plan.AttachmentIndexes.Count} übernommen (Schriftarten, Bilder)", $"{plan.AttachmentIndexes.Count} kept (fonts, images)"), LineKind.Dim);
            // Spuren, die ffprobe nicht einordnen kann (z. B. LATM-Ton bei sehr hoher Video-Datenrate), fehlen in der Ausgabe.
            if (UnknownTracks(media) is > 0 and var unknown)
                Info(L.T("Hinweis", "Note"), L.T($"Die Quelle hat {unknown} Spur(en) unbekannter Art (von ffprobe nicht erkannt, z. B. Ton): sie fehlen in der neuen Datei.",
                    $"The source has {unknown} track(s) of unknown type (not recognized by ffprobe, e.g. audio): they will be missing from the new file."), LineKind.Warn);
            if (media.Streams.Count(s => s.CodecType == "data") is > 0 and var data)
                Info(L.T("Hinweis", "Note"), L.T($"Die Quelle hat {data} Datenspur(en) (z. B. Zeitcode, GPS): MKV kann sie nicht aufnehmen, sie fehlen in der neuen Datei.",
                    $"The source has {data} data track(s) (e.g. timecode, GPS): MKV cannot hold them, they will be missing from the new file."), LineKind.Warn);

            if (Scanner.StillBeingWritten(source))
                return (new FileEnd(Outcome.Skipped, L.T("Zu neu: die Quelle wird gerade noch geschrieben oder kopiert. Beim nächsten Lauf.", "Too new: the source is still being written or copied. Next run.")), TooNewReason);

            // Titelbilder (MKV-Bildanhang, MP4-Cover) kommen als Anhang in die neue Datei, statt still zu entfallen.
            if (plan.Covers.Count == 0 && media.Streams.Any(s => s.CodecType == "video" && s.AttachedPic))
            {
                coverDir = Path.Combine(Path.GetTempPath(), "gimbo-titelbild-" + Guid.NewGuid().ToString("N")[..10]);
                var covers = await ExtractCoversAsync(source, media, coverDir, ct).ConfigureAwait(false);
                if (covers.Count > 0)
                {
                    plan = plan with { Covers = covers };
                    Info(L.T("Titelbild", "Cover"), L.T($"{covers.Count} übernommen", $"{covers.Count} kept"), LineKind.Dim);
                }
            }

            if (_p.TargetQualityMode && !plan.VideoCopy)
                ep = await ChooseTargetQualityAsync(source, media, plan, ep, caps, slot, ct).ConfigureAwait(false);

            // Die Zielqualitätssuche kann Minuten dauern, und "-y" überschreibt die für alle PCs gleiche Temp-Datei.
            if (await LockGoneAsync(fileLock, paths, state, false, ct).ConfigureAwait(false) is { } notStarted) return notStarted;
            DeleteTempIfOwned(fileLock, paths);
            if (TempStillThere(paths, state, fileLock) is { } tempBusy) return tempBusy;
            // Eine kaputte Zieldatei wird in jedem Fall ersetzt, also kein Frühabbruch. Ebenso bei TS/MPEG: deren Laufzeit
            // ist oft ein Vielfaches der echten (Zeitsprünge), die Größenprognose dann viel zu hoch, und der Abbruch käme
            // dauerhaft auf die Ausnahmeliste. Die Größenprüfung nach dem Kodieren gilt weiter.
            var abortPercent = plan.VideoCopy || existingBroken || media.DurationFromTimestamps ? 0 : _p.EarlyAbortPercent;
            if (!await ReserveSpaceAsync(slot, srcBytes, abortPercent, paths.Temp, ct).ConfigureAwait(false))
                return (new FileEnd(Outcome.Cancelled, ct.IsCancellationRequested ? L.T("Abgebrochen.", "Cancelled.") : L.T("Lauf angehalten, bevor die Datei beginnen konnte.", "Run stopped before the file could start.")), null);
            RunResult res;
            facts.EncodeSeconds = 0;
            var hwRetried = false;
            while (true)
            {
                var args = ArgsBuilder.BuildEncode(ep, plan, source, paths.Temp);
                var run = new FfmpegRun(_tools.FfmpegPath, args, new RunOptions
                {
                    DurationSeconds = media.PlaySeconds,
                    SourceFps = plan.OutputFps > 0 ? plan.OutputFps : media.Fps,
                    SourceBytes = srcBytes,
                    FixedBytes = plan.AttachmentBytes,
                    EarlyAbortPercent = abortPercent,
                    EarlyAbortFromPercent = _p.EarlyAbortFromPercent,
                    Priority = Priority,
                    StallTimeout = StallTimeout,
                    StallWatchFile = paths.Temp,
                });
                res = await RunFfmpegAsync(slot, run, "Encoding", true, ct).ConfigureAwait(false);
                Counters.AddEncodeSeconds(run.ActiveSeconds);
                facts.EncodeSeconds += run.ActiveSeconds;
                // Die Grafikkarte konnte Bilder nicht dekodieren, ffmpeg lief trotzdem durch: im Ergebnis fehlen Bilder oder sind grau,
                // der Prüftest mit dem Prozessor sieht das nicht. Einmal ganz ohne Hardware-Dekodierung.
                if (!hwRetried && res.Started && !res.Cancelled && res.ExitCode == 0 && (plan.HwFrames is not null || ep.HardwareDecode)
                    && res.ErrorLines.Any(l => l.Contains("hardware accelerator failed", StringComparison.OrdinalIgnoreCase)))
                {
                    hwRetried = true;
                    if (await LockGoneAsync(fileLock, paths, state, false, ct).ConfigureAwait(false) is { } hwGone) return hwGone;
                    DeleteTempIfOwned(fileLock, paths);
                    if (TempStillThere(paths, state, fileLock) is { } hwBusy) return hwBusy;
                    ShowErrors(res.ErrorLines, false);
                    Info("GPU", L.T("Hardware-Dekodierung lieferte fehlerhafte Bilder, erneut mit dem Prozessor.", "Hardware decoding produced broken frames, again with the CPU."), LineKind.Warn);
                    if (plan.HwFrames is not null && Planner.DecideWithoutGpu(media, _p, caps).Plan is { } noGpu)
                        plan = noGpu.Covers.Count == 0 ? noGpu with { Covers = plan.Covers } : noGpu;
                    ep = ep.Clone();
                    ep.HardwareDecode = false;
                    continue;
                }
                // GPU-Kette gescheitert (nicht an Platz, Lesefehler oder geänderter Quelle): einmal mit der normalen Kette.
                if (plan.HwFrames is null || !GpuChainFailed(res, source, srcBytes)) break;
                if (Planner.DecideWithoutGpu(media, _p, caps).Plan is not { } cpuPlan) break;
                if (await LockGoneAsync(fileLock, paths, state, false, ct).ConfigureAwait(false) is { } gone) return gone;
                DeleteTempIfOwned(fileLock, paths);
                if (TempStillThere(paths, state, fileLock) is { } gpuBusy) return gpuBusy;
                ShowErrors(res.ErrorLines, false);
                Info("GPU", L.T("GPU-Kette nicht möglich, normale Kette.", "GPU pipeline not possible, normal pipeline."), LineKind.Warn);
                plan = cpuPlan.Covers.Count == 0 ? cpuPlan with { Covers = plan.Covers } : cpuPlan;
            }
            _writing.TryRemove(slot, out _);

            if (res.Cancelled) { DeleteTempIfOwned(fileLock, paths); return (new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")), null); }
            if (!res.Started) return FfmpegNotStarted(res, state);
            if (res.Stalled)
            {
                // Erst gleich noch einmal (Transient): ein NAS, das kurz hing, sperrt die Datei so nicht. Hängt sie wieder, zählt es als
                // Fehlversuch, wenn Quelle und Ziel danach erreichbar sind (Remember); sonst käme sie in jedem Lauf wieder.
                ShowErrors(res.ErrorLines, true);
                DeleteTempIfOwned(fileLock, paths);
                state.Transient = state.Hung = true;
                return (new FileEnd(Outcome.Error, L.T("ffmpeg hing beim Kodieren (Netzwerk oder Datenträger?). Verworfen.", "ffmpeg hung while encoding (network or disk?). Discarded.")), null);
            }
            long nowBytes;
            try { nowBytes = new FileInfo(source).Length; } catch { nowBytes = SourceGone(source) ? -1 : srcBytes; }
            if (nowBytes != srcBytes || SourceRewritten())
            {
                DeleteTempIfOwned(fileLock, paths);
                return (new FileEnd(Outcome.Skipped, L.T("Quelle hat sich während der Umwandlung geändert (wird wohl noch kopiert). Beim nächsten Lauf.", "Source changed during conversion (probably still being copied). Next run.")), SourceChangedReason);
            }
            if (res.Aborted)
            {
                DeleteTempIfOwned(fileLock, paths);
                Info(L.T("Abbruch", "Aborted"), res.AbortMessage, LineKind.Warn);
                if (_p.UseMarkList) MarkList.Mark(paths, tag, "Fruehabbruch", ep.QualityText, Limit);
                return (new FileEnd(Outcome.Skipped, replace ? L.T("Früh abgebrochen. Vorhandene Datei bleibt erhalten.", "Aborted early. The existing file is kept.") : L.T("Früh abgebrochen. Wäre nicht klein genug geworden.", "Aborted early. Would not be small enough.")), "Frühabbruch");
            }
            if (res.ExitCode != 0)
            {
                // Vor dem Löschen der Temp-Datei messen: danach ist wieder Platz, und die Prüfung griffe nie.
                var full = FfmpegErrors.IsDiskFull(res.ErrorLines) || TargetFull();
                DeleteTempIfOwned(fileLock, paths);
                ShowErrors(res.ErrorLines, true);
                if (full)
                {
                    state.NotTheFile = true;
                    HaltDiskFull();
                    return (new FileEnd(Outcome.Error, L.T("Kodieren abgebrochen: im Ziel ist kein Platz mehr.", "Encoding stopped: no space left in the target.")), null);
                }
                // Schreiben ins Ziel gescheitert (Netzaussetzer am NAS): sagt nichts über die Quelle, kein Fehlversuch.
                if (FfmpegErrors.IsWriteError(res.ErrorLines))
                {
                    state.NotTheFile = true;
                    return (new FileEnd(Outcome.Error, L.T("Schreibfehler im Ziel (Netzwerk oder Datenträger?). Verworfen, beim nächsten Lauf erneut.", "Write error in the target (network or disk?). Discarded, tried again next run.")), null);
                }
                if (!plan.VideoCopy && ep.Encoder != EncoderKind.Cpu && !await GpuEncoderWorksAsync(FfmpegTools.EncoderName(ep), ct).ConfigureAwait(false))
                {
                    state.NotTheFile = true;
                    Halt(L.T("Der GPU-Encoder ist gerade nicht verfügbar (belegt oder Treiberproblem). Lauf angehalten.", "The GPU encoder is not available right now (busy or driver problem). Run stopped."));
                    return (new FileEnd(Outcome.Error, L.T("Kodieren fehlgeschlagen: der GPU-Encoder ist gerade nicht verfügbar.", "Encoding failed: the GPU encoder is not available right now.")), null);
                }
                if (IsIoReadError(FfmpegErrors.ReadErrors(res.ErrorLines))) state.NotTheFile = state.ReadError = state.Transient = true;
                return (new FileEnd(Outcome.Error, L.T($"Kodieren fehlgeschlagen (Exit-Code {res.ExitCode}).", $"Encoding failed (exit code {res.ExitCode}).")), null);
            }
            if (FfmpegErrors.ReadErrors(res.ErrorLines) is { Count: > 0 } encodeReadErrors)
            {
                DeleteTempIfOwned(fileLock, paths);
                ShowErrors(res.ErrorLines, true);
                // Nur echte Ein-/Ausgabe- oder Netzfehler zählen nicht als Fehlversuch; eine kaputte Quelle meldet ähnliche Zeilen.
                // Ist Quelle oder Ziel danach weg, sorgen die Erreichbarkeitsprüfungen (Wiederholung, Remember) dafür, dass nichts vermerkt wird.
                if (IsIoReadError(encodeReadErrors))
                {
                    state.NotTheFile = state.ReadError = state.Transient = true;
                    return (new FileEnd(Outcome.Error, L.T("Lesefehler beim Kodieren (Netzwerk oder Datenträger?): das Ergebnis wäre unvollständig. Verworfen.", "Read error while encoding (network or disk?): the result would be incomplete. Discarded.")), null);
                }
                return (new FileEnd(Outcome.Error, L.T("Lesefehler beim Kodieren: die Quelle ist wohl beschädigt oder unvollständig, das Ergebnis wäre unvollständig. Verworfen.", "Read error while encoding: the source is probably damaged or incomplete, the result would be incomplete. Discarded.")), null);
            }
            ShowErrors(res.ErrorLines, false);
            if (!await TempThereAsync(paths, ct).ConfigureAwait(false))
            {
                // Kam das NAS erst während dieser Prüfung zurück, liegt die Datei wieder da.
                if (NetPath.DirReachable(paths.TargetDir, RootTimeout) && !File.Exists(paths.Temp)) return (new FileEnd(Outcome.Error, L.T("Temp-Datei fehlt.", "Temp file missing.")), null);
                if (TempUnreachable(state, paths) is { } tempGone) return tempGone;
            }

            // Ein hängendes ffprobe (zähes NAS) eigens behandeln: sonst landete es in der allgemeinen Fehlerbehandlung.
            var probeHung = false;
            async Task<MediaInfo?> ProbeTemp()
            {
                try { return await _tools.ProbeAsync(paths.Temp, ct).ConfigureAwait(false); }
                catch (TimeoutException) { probeHung = true; return null; }
            }
            var outInfo = await ProbeTemp().ConfigureAwait(false);
            if (outInfo is null)
            {
                // Ein paar Sekunden NAS-Aussetzer: einmal nachsehen, bevor Stunden an Arbeit als kaputt verworfen werden.
                await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
                probeHung = false;
                outInfo = await ProbeTemp().ConfigureAwait(false);
            }
            if (outInfo is null && TempUnreachable(state, paths) is { } probeGone) return probeGone;
            if (outInfo is null && probeHung)
            {
                // Erreichbar, aber ffprobe hing (zähes NAS): in diesem Lauf erneut versuchen. Hängt es jedes Mal (kaputte Ausgabe),
                // zählt es am Ende als Fehlversuch, sonst kodierte der Dauerbetrieb dieselbe Datei ewig neu.
                state.Transient = state.Hung = true;
                DeleteTempIfOwned(fileLock, paths);
                return (new FileEnd(Outcome.Error, L.T("ffprobe hing beim Prüfen der neuen Datei (Netzwerk oder kaputte Ausgabe?).",
                    "ffprobe hung while checking the new file (network or broken output?).")), null);
            }
            bool? realTimeOk = outInfo is not null && OutputDurationMismatch(media, outInfo, plan) is not null
                ? await DurationCheck.MatchesRealTimeAsync(_tools, source, media, outInfo, Priority, ct).ConfigureAwait(false) : false;
            if (realTimeOk is null)
            {
                DeleteTempIfOwned(fileLock, paths);
                state.NotTheFile = state.ReadError = state.Transient = true;
                return (new FileEnd(Outcome.Error, L.T("Quelle gerade nicht lesbar (Netzwerk oder Datenträger?): Laufzeit der neuen Datei nicht prüfbar. Verworfen.",
                    "Source not readable right now (network or disk?): duration of the new file cannot be checked. Discarded.")), null);
            }
            var check = CheckOutput(outInfo, plan, media, realTimeOk.Value);
            if (outInfo?.Video is { } ov)
            {
                Info(L.T("Ausgabe", "Output"), FileCard.Output(outInfo, 0));
                facts.OutputHeight = ov.DisplayHeight;
            }
            if (check is not null) { DeleteTempIfOwned(fileLock, paths); return (new FileEnd(Outcome.Error, check), null); }
            if (!plan.VideoCopy && media.Hdr != HdrKind.None) await CheckHdrMetadataAsync(source, paths.Temp, ct).ConfigureAwait(false);

            // Mit Hänger-Schutz wie das Kodieren: hängt ffmpeg beim Lesen der .part.mkv (NAS), stünde der Platz sonst für immer.
            // Der Dekodier-Test liest nur das Bild: dessen Laufzeit, nicht die der Untertitel dahinter.
            var decodeOptions = new RunOptions { DurationSeconds = media.PlaySeconds, SourceFps = plan.OutputFps > 0 ? plan.OutputFps : media.Fps, Priority = Priority, StallTimeout = StallTimeout };
            if (!await WaitWhilePausedAsync(ct).ConfigureAwait(false) && ct.IsCancellationRequested) { DeleteTempIfOwned(fileLock, paths); return (new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")), null); }
            // Die Prüfung dekodiert bewusst mit dem Prozessor: NVDEC war zwar rund 1,6- bis 3,7-mal schneller, hat aber in Tests
            // manche Fehler mitten in den Bilddaten nicht gemeldet (z. B. 0 statt 4). Vor dem Übernehmen zählt Sicherheit.
            int? sourceDamaged = null;
            // Kopiertes Video immer ganz: ein Schaden der Quelle weiter hinten bekäme sonst keinen Vermerk, und jeder Prüflauf
            // meldete die Datei als defekt und ließe sie neu bauen.
            // Liegt eine frühere Fassung in _Defekt, wird trotzdem geprüft: sonst verschöbe jeder Prüflauf die Datei und jeder Lauf baute sie ungeprüft neu.
            var unverified = _p.SkipDecodeTest && !File.Exists(Path.Combine(paths.OutputRoot, LibraryPaths.BrokenFolder, paths.RelativeOutput));
            // Dann ganz, wie der Prüflauf: der Schaden kann hinter dem Anfang liegen.
            var fullDecode = !unverified && (_p.FullDecodeTest || _p.SkipDecodeTest || plan.VideoCopy);
            using var checkCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            bool CheckSkipped() => checkCts.IsCancellationRequested && !ct.IsCancellationRequested;
            _checkCts[slot] = checkCts;
            var dres = unverified ? new RunResult(0, false, "", false, []) : await RunFfmpegAsync(slot, new FfmpegRun(_tools.FfmpegPath,
                ArgsBuilder.BuildDecodeTest(paths.Temp, fullDecode, FfmpegTools.NullTarget), decodeOptions),
                "Decode", fullDecode, checkCts.Token).ConfigureAwait(false);
            // Von Hand übersprungen: was bis dahin gemeldet wurde, zählt trotzdem.
            if (dres.Cancelled && CheckSkipped())
            {
                unverified = true;
                dres = dres with { Cancelled = false, ExitCode = 0 };
            }
            if (dres.Cancelled) { DeleteTempIfOwned(fileLock, paths); return (new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")), null); }
            if (!dres.Started) { DeleteTempIfOwned(fileLock, paths); return FfmpegNotStarted(dres, state); }
            if (dres.Stalled)
            {
                // Wie beim Kodieren: erst erneut, dann Fehlversuch nur, wenn Quelle und Ziel danach erreichbar sind.
                ShowErrors(dres.ErrorLines, true);
                DeleteTempIfOwned(fileLock, paths);
                state.Transient = state.Hung = true;
                return (new FileEnd(Outcome.Error, L.T("ffmpeg hing beim Prüfen (Netzwerk oder Datenträger?). Verworfen.", "ffmpeg hung while checking (network or disk?). Discarded.")), null);
            }
            if (FfmpegErrors.ReadErrors(dres.ErrorLines) is { Count: > 0 } readErrors)
            {
                ShowErrors(readErrors, true);
                DeleteTempIfOwned(fileLock, paths);
                if (IsIoReadError(readErrors))
                {
                    state.NotTheFile = state.ReadError = state.Transient = true;
                    return (new FileEnd(Outcome.Error, L.T("Lesefehler beim Prüfen (Netzwerk oder Datenträger?). Verworfen, beim nächsten Lauf erneut.", "Read error while checking (network or disk?). Discarded, tried again next run.")), null);
                }
                return (new FileEnd(Outcome.Error, L.T("Lesefehler beim Prüfen: die neue Datei ist nicht vollständig lesbar. Verworfen.", "Read error while checking: the new file cannot be read completely. Discarded.")), null);
            }
            var decodeErrors = ArgsBuilder.DecodeErrors(dres.ErrorLines);
            if (dres.ExitCode != 0 || decodeErrors.Count > 0)
            {
                ShowErrors(dres.ExitCode != 0 && decodeErrors.Count == 0 ? dres.ErrorLines : decodeErrors, true);
                var notWorse = false;
                // Auch mit Fehlercode: über der Fehlerquote bricht ffmpeg ab, bei Quelle und Kopie gleich.
                if (plan.VideoCopy && decodeErrors.Count > 0)
                {
                    bool? same = null;
                    var hung = false;
                    try
                    {
                        if (!unverified) (same, hung) = await CopiedVideoNotWorseAsync(slot, source, paths.Temp, decodeOptions, dres.ExitCode != 0, checkCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (CheckSkipped()) { }
                    if (unverified || CheckSkipped()) (unverified, same, hung) = (true, true, false);
                    if (ct.IsCancellationRequested) { DeleteTempIfOwned(fileLock, paths); return (new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")), null); }
                    if (hung)
                    {
                        DeleteTempIfOwned(fileLock, paths);
                        state.Transient = state.Hung = true;
                        return (new FileEnd(Outcome.Error, L.T("ffmpeg hing beim Prüfen der Quelle (Netzwerk oder Datenträger?). Verworfen.", "ffmpeg hung while checking the source (network or disk?). Discarded.")), null);
                    }
                    if (same is null)
                    {
                        // Lesefehler oder Zählung ohne Ergebnis: liegt am Netz, nicht an der Datei.
                        DeleteTempIfOwned(fileLock, paths);
                        state.NotTheFile = state.ReadError = state.Transient = true;
                        return (new FileEnd(Outcome.Error, L.T("Lesefehler beim Prüfen (Netzwerk oder Datenträger?). Verworfen, beim nächsten Lauf erneut.", "Read error while checking (network or disk?). Discarded, tried again next run.")), null);
                    }
                    notWorse = same.Value;
                }
                if (!notWorse)
                {
                    if (TempUnreachable(state, paths) is { } decodeGone) return decodeGone;
                    DeleteTempIfOwned(fileLock, paths);
                    return (new FileEnd(Outcome.Error, L.T("Prüfung: Datei ist beschädigt (Fehler beim Dekodieren).", "Check: file is damaged (decoding errors).")), null);
                }
                if (unverified)
                {
                    Info(L.T("Hinweis", "Note"), L.T("Fehler im unverändert übernommenen Video gefunden, der Vergleich mit dem Original wurde übersprungen.", "Errors found in the video copied unchanged, the comparison with the original was skipped."), LineKind.Warn);
                }
                else
                {
                    Info(L.T("Hinweis", "Note"), L.T("Das Video ist unverändert übernommen und war im Original schon so beschädigt, das Ergebnis ist nicht schlechter.", "The video is copied unchanged and was already damaged like this in the original, the result is not worse."), LineKind.Warn);
                    sourceDamaged = Math.Max(decodeErrors.Count, dres.DecodeErrorCount);
                }
            }
            else if (unverified) Info("Test", _p.SkipDecodeTest ? L.T("laut Profil übersprungen, Datei ist nicht geprüft", "skipped as set in the profile, file is not checked") : L.T("von Hand übersprungen, Datei ist nicht vollständig geprüft", "skipped by hand, file is not fully checked"), LineKind.Warn);
            else Info("Test", fullDecode ? L.T("vollständig dekodiert, keine Fehler", "fully decoded, no errors") : L.T("Anfang dekodiert, keine Fehler", "beginning decoded, no errors"), LineKind.Ok);

            if (_p.SsimCheck && !plan.VideoCopy && !CheckSkipped() && outInfo?.Video is { } sv)
            {
                SsimResult? q = null;
                try
                {
                    q = await QualityCheck.MeasureAsync(_tools, source, paths.Temp, plan, sv.Width, sv.Height, 0, outInfo.DurationSeconds > 0 ? outInfo.PlaySeconds : media.PlaySeconds, _p.SsimSamples, checkCts.Token,
                        run: MeasureRunner(slot), sourceSeeksByTimestamps: media.DurationFromTimestamps).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Info(L.T("Qualität", "Quality"), ex.Message, LineKind.Dim);
                }
                catch (OperationCanceledException) when (CheckSkipped()) { }
                if (q is null && CheckSkipped()) Info(L.T("Qualität", "Quality"), L.T("Messung von Hand übersprungen", "measurement skipped by hand"), LineKind.Dim);
                else if (q is null) Info(L.T("Qualität", "Quality"), L.T("SSIM nicht messbar", "SSIM not measurable"), LineKind.Dim);
                else
                {
                    facts.Ssim = q;
                    // Auch eine einzelne sehr schlechte Stelle (Blockfehler) zählt, der Schnitt verdeckt sie sonst.
                    facts.SsimLow = q.Average < _p.SsimMin || q.Worst < WorstSsimFloor;
                    var low = !facts.SsimLow ? ""
                        : q.Average < _p.SsimMin ? L.T($" · unter {_p.SsimMin.ToString("0.00", Fmt.De)}, bitte ansehen", $" · below {_p.SsimMin.ToString("0.00", Fmt.De)}, please check")
                        : L.T($" · schlechteste Stelle unter {WorstSsimFloor.ToString("0.00", Fmt.De)}, bitte ansehen", $" · worst spot below {WorstSsimFloor.ToString("0.00", Fmt.De)}, please check");
                    Info(L.T("Qualität", "Quality"), q.Text + low, facts.SsimLow ? LineKind.Warn : LineKind.Ok);
                }
            }

            _checkCts.TryRemove(slot, out _);
            _obs.CheckEnded(slot);

            // Galt die vorhandene Datei als unlesbar, vor dem Ersetzen noch einmal nachsehen: war es nur ein Aussetzer,
            // gelten die Schutzregeln (Grenze, nicht kleiner als vorhanden) wieder.
            if (existingNoVideo && File.Exists(paths.Output))
            {
                var again = await CheckExistingAsync(source, paths.Output, oldBytes, srcBytes, ct).ConfigureAwait(false);
                if (again.Offline)
                {
                    DeleteTempIfOwned(fileLock, paths);
                    state.NotTheFile = true;
                    return (new FileEnd(Outcome.Error, L.T("Vorhandene Zieldatei nicht erreichbar (Netzwerk?).", "Existing target file not reachable (network?).")), null);
                }
                if (!again.NoVideo)
                {
                    Info(L.T("Vorhanden", "Existing"), L.T("doch lesbar: ", "readable after all: ") + again.Text, again.Ok ? LineKind.Ok : LineKind.Warn);
                    existingBroken = again.Unreadable;
                    if (again.Ok)
                    {
                        DeleteTempIfOwned(fileLock, paths);
                        MarkList.MarkOk(paths, tag, srcBytes, oldBytes);
                        ErrorMarks.Clear(paths);
                        CopySidecars(source, paths);
                        return (new FileEnd(Outcome.AlreadyOk, L.T("Vorhandene Datei erfüllt die Vorgaben.", "Existing file meets the requirements.")), null);
                    }
                    if (marked && !again.Unreadable)
                    {
                        DeleteTempIfOwned(fileLock, paths);
                        return (new FileEnd(Outcome.AlreadyOk, L.T("Vorhanden. Neukodierung schon versucht, steht auf der Ausnahmeliste.", "Exists. Re-encoding already tried, on the skip list.")), null);
                    }
                }
            }

            if (!await TempThereAsync(paths, ct).ConfigureAwait(false) && TempUnreachable(state, paths) is { } sizeGone) return sizeGone;
            var newBytes = new FileInfo(paths.Temp).Length;
            var change = (newBytes - srcBytes) * 100d / srcBytes;
            var sizeText = FileCard.Size(srcBytes, newBytes, replace ? oldBytes : null);
            Info(L.T("Größe", "Size"), sizeText, change < 0 ? LineKind.Ok : LineKind.Warn);

            if (plan.VideoCopy && newBytes >= srcBytes)
                Info(L.T("Hinweis", "Note"), L.T("Nicht kleiner als die Quelle, wird trotzdem übernommen: hier geht es um Ton, den Fernseher direkt abspielen, nicht um Platz.",
                                                   "Not smaller than the source, kept anyway: this is about audio TVs play directly, not about space."), LineKind.Dim);
            if (existingBroken && newBytes >= srcBytes && !plan.VideoCopy)
                Info(L.T("Hinweis", "Note"), L.T("Nicht kleiner als die Quelle, ersetzt trotzdem die kaputte Zieldatei.", "Not smaller than the source, replaces the broken target file anyway."), LineKind.Dim);
            if (srcBytes <= newBytes && !existingBroken && !plan.VideoCopy)
            {
                DeleteTempIfOwned(fileLock, paths);
                if (_p.UseMarkList) MarkList.Mark(paths, tag, "nicht kleiner als Quelle", ep.QualityText, Limit);
                return (new FileEnd(Outcome.Skipped, L.T("Neue Datei gleich groß oder größer als die Quelle.", "New file is as large as or larger than the source.")), "nicht kleiner");
            }
            if (Limit < 100 && newBytes * 100d / srcBytes > Limit && !existingBroken && !plan.VideoCopy)
            {
                DeleteTempIfOwned(fileLock, paths);
                if (_p.UseMarkList) MarkList.Mark(paths, tag, "ueber der Grenze", ep.QualityText, Limit);
                return (new FileEnd(Outcome.Skipped, replace ? L.T("Über der Grenze. Vorhandene Datei bleibt erhalten.", "Above the limit. The existing file is kept.") : L.T($"Neue Datei über {Limit} % der Quelle, verworfen.", $"New file above {Limit} % of the source, discarded.")), "über Grenze");
            }
            if (replace && !existingBroken && newBytes >= oldBytes && !plan.VideoCopy)
            {
                DeleteTempIfOwned(fileLock, paths);
                if (_p.UseMarkList) MarkList.Mark(paths, tag, "nicht kleiner als vorhandene Datei", ep.QualityText, Limit);
                return (new FileEnd(Outcome.Skipped, L.T("Neue Datei nicht kleiner als die vorhandene. Vorhandene bleibt erhalten.", "New file not smaller than the existing one. The existing file is kept.")), "nicht kleiner");
            }

            if (replace && !existingBroken && facts.SsimLow)
            {
                DeleteTempIfOwned(fileLock, paths);
                if (_p.UseMarkList) MarkList.Mark(paths, tag, "SSIM auffaellig", ep.QualityText, Limit);
                return (new FileEnd(Outcome.Skipped, L.T("Bildqualität auffällig (SSIM). Vorhandene Datei bleibt erhalten.", "Picture quality looks low (SSIM). The existing file is kept.")), "SSIM");
            }

            // Fertiges Ergebnis: ist die Sperre gerade nicht prüfbar (Ziel kurz weg), erst auf das Ziel warten, statt es zu verwerfen.
            if (await LockGoneAsync(fileLock, paths, state, true, ct).ConfigureAwait(false) is { } lost) return lost;
            if (FileReplace.IsReadOnly(paths.Output))
                Info(L.T("Hinweis", "Note"), L.T("Die vorhandene Zieldatei ist schreibgeschützt: sie wird ersetzt, die neue Datei bleibt schreibgeschützt.",
                    "The existing target file is read-only: it is replaced, the new file stays read-only."), LineKind.Dim);
            // Nach Dekodier-Test und SSIM (oft viele Minuten) noch einmal: hat Radarr/Sonarr die Quelle inzwischen ersetzt, gehört das
            // Ergebnis zu einer Fassung, die es nicht mehr gibt, und die neue würde später als „schon erledigt“ übergangen.
            (FileEnd, string?)? SourceChanged()
            {
                long? bytesNow = null;
                try { bytesNow = new FileInfo(source).Length; } catch { }
                if (!SourceGone(source) && !(bytesNow is long nb && nb != srcBytes) && !SourceRewritten()) return null;
                DeleteTempIfOwned(fileLock, paths);
                return (new FileEnd(Outcome.Skipped, L.T("Quelle wurde während der Umwandlung gelöscht oder ersetzt. Ergebnis verworfen, beim nächsten Lauf.",
                    "Source was deleted or replaced during conversion. Result discarded, next run.")), SourceChangedReason);
            }
            if (SourceChanged() is { } changed) return changed;
            // Seit dem Start der Datei von außen abgelegt oder neu geschrieben: die Sperre gilt nur unter Gimbo-Programmen.
            bool TargetChanged() => FileReplace.Stamp(paths.Output) is { Bytes: >= 0 } now && outputBefore.Bytes != -2 && now != outputBefore;
            (FileEnd, string?) KeepNewTarget()
            {
                DeleteTempIfOwned(fileLock, paths);
                return (new FileEnd(Outcome.Skipped, L.T("Zieldatei kam während der Umwandlung von außen dazu oder wurde geändert. Sie bleibt, Ergebnis verworfen.",
                    "The target file was added or changed from outside during conversion. It stays, result discarded.")), "Ziel geändert");
            }
            if (TargetChanged()) return KeepNewTarget();
            // Die Zieldatei ist eine Ausgabe dieses Programms; ein Schreibschutz-Attribut daran wird beim Ersetzen beibehalten.
            var openSince = DateTime.UtcNow;
            var waitedOpen = false;
            while (true)
            {
                try { await FileReplace.MoveAsync(paths.Temp, paths.Output, MoveRetryDelay, ct, keepReadOnly: true, unchanged: () => !TargetChanged()).ConfigureAwait(false); break; }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (TargetChanged()) return KeepNewTarget();
                    // Auch die fertige Zwischendatei kann offen sein: Medienserver lesen neue Videos im Ordner sofort ein.
                    var held = FileReplace.HeldOpen(paths.Output) || FileReplace.HeldOpen(paths.Temp);
                    // Ein Medienserver hält die Datei bei einer Wiedergabe oft lange offen: mit fertigem Ergebnis warten, statt Stunden Arbeit zu verwerfen.
                    if (FileReplace.IsInUse(ex) && held && DateTime.UtcNow - openSince < HeldOpenWait)
                    {
                        if (!waitedOpen)
                            Info(L.T("Warten", "Waiting"), L.T($"Datei ist gerade geöffnet: warte bis zu {HeldOpenWait.TotalMinutes:0} min.", $"File is open right now: waiting up to {HeldOpenWait.TotalMinutes:0} min."), LineKind.Dim, slot);
                        waitedOpen = true;
                        await Task.Delay(HeldOpenRetry, ct).ConfigureAwait(false);
                        if (await LockGoneAsync(fileLock, paths, state, true, ct).ConfigureAwait(false) is { } gone) return gone;
                        // Bis zu 15 min: Radarr/Sonarr kann die Quelle inzwischen ersetzt haben.
                        if (SourceChanged() is { } changedMeanwhile) return changedMeanwhile;
                        if (TargetChanged()) return KeepNewTarget();
                        continue;
                    }
                    // Die Temp-Datei taugt beim nächsten Versuch nicht als Ergebnis (keine Gewähr, dass Quelle und Profil noch passen), also weg damit.
                    DeleteTempIfOwned(fileLock, paths);
                    // Nur eine Sperr- oder Freigabeverletzung heißt „geöffnet“. Fehlende Rechte (Datei eines anderen NAS-Benutzers) bessern sich
                    // nicht von selbst: zählt als Fehlversuch, sonst würde jeder Lauf stundenlang kodieren und das Ergebnis verwerfen.
                    if (FileReplace.IsInUse(ex) && (FileReplace.IsLocked(ex) || held))
                    {
                        // Ein Player oder Medienserver hält die alte Zieldatei offen: das liegt nicht an der Datei, kein Fehlversuch.
                        state.NotTheFile = true;
                        return (new FileEnd(Outcome.Error, L.T($"Zieldatei ist gerade geöffnet (Player, Medienserver, Virenscanner?) und ließ sich nicht ersetzen. Vorhandene Datei bleibt, kein Fehlversuch, beim nächsten Lauf erneut. ({ex.Message})",
                            $"Target file is open right now (player, media server, virus scanner?) and could not be replaced. The existing file stays, no failed attempt, tried again next run. ({ex.Message})")), null);
                    }
                    var full = FfmpegErrors.IsDiskFull([ex.Message]);
                    if (full) HaltDiskFull();
                    state.NotTheFile = full || NetPath.IsNetworkError(ex);
                    return (new FileEnd(Outcome.Error, L.T("Verschieben fehlgeschlagen: ", "Moving failed: ") + ex.Message), null);
                }
            }

            if (_p.PreserveDates)
            {
                try { File.SetLastWriteTimeUtc(paths.Output, File.GetLastWriteTimeUtc(source)); } catch { }
            }
            CopySidecars(source, paths);
            // Ohne vollständige Prüfung ist die Fehlerzahl der ganzen Datei unbekannt: die legt der erste Prüflauf fest.
            if (sourceDamaged is { } found) MarkList.MarkSourceDamaged(paths.OutputRoot, paths.Output, newBytes, fullDecode ? found : null);
            if (fullDecode && !unverified) MarkList.MarkVerified(paths.OutputRoot, paths.Output, newBytes, "beim Kodieren");
            // Der Vermerk einer früheren Fassung gleicher Größe gilt nicht für diese.
            else MarkList.ForgetVerified(paths.OutputRoot, paths.Output, newBytes);
            if (newBytes * 100d / srcBytes <= Limit || plan.VideoCopy || existingBroken) MarkList.MarkOk(paths, tag, srcBytes, newBytes);

            // Wird eine kaputte Zieldatei (oder nur der Ton) durch eine größere ersetzt, ist nichts gespart: nie negativ zählen.
            var gain = Math.Max(0, (replace ? oldBytes : srcBytes) - newBytes);
            facts.OutputBytes = newBytes;
            var msg = paths.RelativeOutput + (facts.SsimLow ? L.T(" · Qualität auffällig (SSIM)", " · quality looks low (SSIM)") : plan.VideoCopy ? L.T(" · nur Ton", " · audio only") : "")
                + (unverified ? L.T(" · nicht geprüft", " · not checked") : "");
            return replace
                ? (new FileEnd(Outcome.Replaced, msg, gain), null)
                : (new FileEnd(Outcome.Encoded, msg, gain), null);
        }
        catch (OperationCanceledException)
        {
            DeleteTempIfOwned(fileLock, paths);
            return (new FileEnd(Outcome.Cancelled, L.T("Abgebrochen.", "Cancelled.")), null);
        }
        catch (Exception ex)
        {
            DeleteTempIfOwned(fileLock, paths);
            if (FfmpegErrors.IsDiskFull([ex.Message]))
            {
                state.NotTheFile = true;
                HaltDiskFull();
            }
            // ffprobe fehlt oder hängt (Netzwerk): das liegt nicht an der Datei.
            if (ex is Win32Exception or TimeoutException || NetPath.IsNetworkError(ex)) state.NotTheFile = true;
            if (ex is Win32Exception) Halt(L.T($"Werkzeug nicht startbar ({ex.Message}). Lauf angehalten.", $"Tool could not be started ({ex.Message}). Run stopped."));
            return (new FileEnd(Outcome.Error, ex.Message), null);
        }
        finally
        {
            _checkCts.TryRemove(slot, out _);
            _writing.TryRemove(slot, out _);
            if (coverDir is not null) try { if (Directory.Exists(coverDir)) Directory.Delete(coverDir, true); } catch { }
        }
    }

    // null: die Sperre gehört noch diesem Lauf. Sonst das Ende der Datei: nachweislich verloren (anderer PC) oder nicht
    // prüfbar (Ziel gerade nicht erreichbar). Nicht prüfbar ist kein anderer PC: kein Fehlversuch, Warten und erneuter Versuch.
    // resultReady: ein fertiges Ergebnis wartet aufs Verschieben, dann vorher einige Male auf das Ziel warten.
    private async Task<(FileEnd, string?)?> LockGoneAsync(FileLock? fileLock, LibraryPaths paths, FileState state, bool resultReady, CancellationToken ct)
    {
        if (fileLock is null) return null;
        var s = fileLock.Check();
        for (var i = 0; resultReady && s == LockState.Unknown && i < LockWaitAttempts; i++)
        {
            await Task.Delay(RootRetryInterval, ct).ConfigureAwait(false);
            s = fileLock.Check();
        }
        if (s == LockState.Owned) return null;
        if (s == LockState.Lost)
            return (new FileEnd(Outcome.OtherPc, resultReady
                ? L.T("Sperre wurde inzwischen von einem anderen PC übernommen. Ergebnis verworfen.", "The lock was taken over by another PC meanwhile. Result discarded.")
                : L.T("Sperre wurde inzwischen von einem anderen PC übernommen. Nicht gestartet.", "The lock was taken over by another PC meanwhile. Not started.")), null);
        state.NotTheFile = true;
        state.Transient = true;
        LeftTemps[paths.Temp] = paths.Lock;
        return (new FileEnd(Outcome.Error, resultReady
            ? L.T("Sperre nicht prüfbar: das Ziel ist gerade nicht erreichbar (Netzwerk?). Ergebnis verworfen, kein Fehlversuch, die Datei wird erneut versucht.",
                  "Lock cannot be checked: the target is not reachable right now (network?). Result discarded, no failed attempt, the file is tried again.")
            : L.T("Sperre nicht prüfbar: das Ziel ist gerade nicht erreichbar (Netzwerk?). Nicht gestartet, kein Fehlversuch, die Datei wird erneut versucht.",
                  "Lock cannot be checked: the target is not reachable right now (network?). Not started, no failed attempt, the file is tried again.")), null);
    }

    // Wie oft vor dem Verschieben eines fertigen Ergebnisses auf ein kurz weggefallenes Ziel gewartet wird (je RootRetryInterval).
    public int LockWaitAttempts { get; init; } = 5;

    private static int UnknownTracks(MediaInfo media) =>
        media.Streams.Count(s => string.IsNullOrEmpty(s.CodecType) || s.CodecType.Equals("unknown", StringComparison.OrdinalIgnoreCase));

    private async Task<List<CoverFile>> ExtractCoversAsync(string source, MediaInfo media, string dir, CancellationToken ct)
    {
        var covers = new List<CoverFile>();
        var label = L.T("Titelbild", "Cover");
        try
        {
            Directory.CreateDirectory(dir);
            foreach (var pic in media.Streams.Where(s => s.CodecType == "video" && s.AttachedPic))
            {
                var cover = await CleanupRun.ExtractCoverAsync(_tools, source, pic, Path.Combine(dir, covers.Count.ToString(Fmt.Inv) + ".bin"), ct).ConfigureAwait(false);
                if (cover is null) Info(label, L.T($"Titelbild (Spur {pic.Index}) ließ sich nicht übernehmen, es fehlt in der neuen Datei.", $"Cover (track {pic.Index}) could not be carried over, it is missing from the new file."), LineKind.Warn);
                else covers.Add(cover);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Info(label, L.T($"Titelbilder ließen sich nicht übernehmen ({ex.Message}), sie fehlen in der neuen Datei.", $"Covers could not be carried over ({ex.Message}), they are missing from the new file."), LineKind.Warn);
        }
        return covers;
    }

    public static string TargetQualityTempRoot => Path.Combine(Path.GetTempPath(), "GimboZielqualitaet");

    // Ablage der Proben, je Datei ein eigener Unterordner. Austauschbar, damit Tests nur ihren eigenen Ordner sehen
    // (der gemeinsame Ordner gehört allen Läufen und Programmen gleichzeitig).
    public string TargetQualityTempDir { get; init; } = TargetQualityTempRoot;

    // Ohne Lebenszeichen (Fortschrittszeile oder wachsende Temp-Datei) gilt ffmpeg als hängend und wird beendet; null = nie.
    public TimeSpan? StallTimeout { get; init; } = TimeSpan.FromMinutes(15);

    // Kodiert kurze Ausschnitte mit derselben Kette wie der echte Plan (nur Video) und sucht den sparsamsten Wert,
    // der die Ziel-SSIM noch erreicht. Jeder Fehler hier führt zum Profilwert, nie zu einem Fehler der Datei.
    private async Task<Profile> ChooseTargetQualityAsync(string source, MediaInfo media, EncodePlan plan, Profile ep, EncodeCaps caps, int slot, CancellationToken ct)
    {
        var label = L.T("Zielqualität", "Target quality");
        var clips = TargetQuality.Clips(media.PlaySeconds);
        if (clips.Count == 0)
        {
            Info(label, L.T($"Datei zu kurz für Proben, bleibt bei {ep.QualityValueText}", $"File too short for probes, stays at {ep.QualityValueText}"), LineKind.Dim, slot);
            return ep;
        }
        var target = _p.TargetSsim;
        var dir = Path.Combine(TargetQualityTempDir, Guid.NewGuid().ToString("N")[..12]);
        var watch = Stopwatch.StartNew();
        CleanOldTargetQualityFolders(TargetQualityTempDir);
        try
        {
            Directory.CreateDirectory(dir);
            var probePlan = VideoOnly(plan);
            var cpuFallbackTried = false;
            var (outW, outH) = (0, 0);
            // Schnitt je Ausschnitt einmal ermitteln: bei TS/M2TS kostet die Suche nach dem Sprungpunkt eigene ffmpeg-Läufe.
            var cuts = new (string[] PreInput, string[] Output)?[clips.Count];
            var secs = clips[0].Length.ToString("0", Fmt.De);
            Info(label, L.T($"Suche ab {ep.QualityValueText} (bis +{Profile.TargetQualityRange}), Ziel SSIM {target.ToString("0.000", Fmt.De)} · " + (clips.Count == 1 ? $"1 Ausschnitt von {secs} s" : $"{clips.Count} Ausschnitte à {secs} s"),
                            $"Searching from {ep.QualityValueText} (up to +{Profile.TargetQualityRange}), target SSIM {target.ToString("0.000", Fmt.De)} · " + (clips.Count == 1 ? $"1 clip of {secs} s" : $"{clips.Count} clips of {secs} s")), LineKind.Dim, slot);

            async Task<double?> Measure(int offset, CancellationToken token)
            {
                var prof = ep.WithQualityOffset(offset);
                var values = new List<double>();
                for (var i = 0; i < clips.Count; i++)
                {
                    var clip = clips[i];
                    if (!await WaitWhilePausedAsync(token).ConfigureAwait(false) && token.IsCancellationRequested) throw new OperationCanceledException(token);
                    token.ThrowIfCancellationRequested();
                    var output = Path.Combine(dir, $"q{offset}_{i}.mkv");
                    var stage = L.T($"Zielqualität {prof.QualityValueText} · {i + 1}/{clips.Count}", $"Target quality {prof.QualityValueText} · {i + 1}/{clips.Count}");
                    var cut = cuts[i] ??= await ProbeCutAsync(_tools, source, media, probePlan.Video.Index, clip, token).ConfigureAwait(false);
                    var res = await EncodeProbeAsync(prof, probePlan, source, output, clip, cut, media, slot, stage, token).ConfigureAwait(false);
                    if (!res.Success && !res.Cancelled && !res.Stalled && res.Started && probePlan.HwFrames is not null && !cpuFallbackTried)
                    {
                        cpuFallbackTried = true;
                        if (Planner.DecideWithoutGpu(media, _p, caps).Plan is { } cpu)
                        {
                            probePlan = VideoOnly(cpu);
                            FileReplace.TryDelete(output);
                            res = await EncodeProbeAsync(prof, probePlan, source, output, clip, cut, media, slot, stage, token).ConfigureAwait(false);
                        }
                    }
                    if (res.Cancelled) throw new OperationCanceledException(token);
                    if (!res.Success || !File.Exists(output))
                    {
                        Info(label, L.T($"Probe mit {prof.QualityValueText} fehlgeschlagen (Exit-Code {res.ExitCode})", $"Probe with {prof.QualityValueText} failed (exit code {res.ExitCode})") + (res.ErrorLines.LastOrDefault() is { } e ? ": " + e : ""), LineKind.Dim, slot);
                        return null;
                    }
                    if (outW <= 0 && (await _tools.ProbeAsync(output, token).ConfigureAwait(false))?.Video is { } v) (outW, outH) = (v.Width, v.Height);
                    if (outW <= 0)
                    {
                        Info(label, L.T($"Probe mit {prof.QualityValueText} nicht lesbar (Bildgröße fehlt)", $"Probe with {prof.QualityValueText} not readable (picture size missing)"), LineKind.Dim, slot);
                        return null;
                    }
                    if (!await WaitWhilePausedAsync(token).ConfigureAwait(false) && token.IsCancellationRequested) throw new OperationCanceledException(token);
                    var q = await QualityCheck.MeasureAsync(_tools, source, output, probePlan, outW, outH, clip.Start, clip.Length, 1, token, clip.Length, MeasureRunner(slot), media.DurationFromTimestamps,
                        CutOrigin(cut)).ConfigureAwait(false);
                    FileReplace.TryDelete(output);
                    if (q is null)
                    {
                        Info(label, L.T("SSIM eines Ausschnitts nicht messbar", "SSIM of a clip not measurable"), LineKind.Dim, slot);
                        return null;
                    }
                    values.Add(q.Average);
                }
                var avg = values.Average();
                Info(label, $"{prof.QualityValueText}: SSIM {avg.ToString("0.0000", Fmt.De)}" + (avg >= target ? " ✓" : ""), LineKind.Dim, slot);
                return avg;
            }

            var r = await TargetQuality.SearchAsync(Profile.TargetQualityRange, target, Measure, TargetQuality.MaxProbes, ct).ConfigureAwait(false);
            var chosen = r.Outcome == TargetQualityOutcome.Found ? ep.WithQualityOffset(r.Offset) : ep;
            Info(label, TargetQuality.Text(chosen, r, target, watch.Elapsed.TotalSeconds),
                r.Outcome == TargetQualityOutcome.Found ? LineKind.Ok : r.Outcome == TargetQualityOutcome.NotReached ? LineKind.Warn : LineKind.Dim, slot);
            return chosen;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Info(label, L.T($"Suche nicht möglich ({ex.Message}), bleibt bei {ep.QualityValueText}", $"Search not possible ({ex.Message}), stays at {ep.QualityValueText}"), LineKind.Dim, slot);
            return ep;
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    // Nur das Video: Ton, Untertitel und Anhänge kosten bei den Proben nur Zeit.
    private static EncodePlan VideoOnly(EncodePlan plan) => plan with
    {
        Audio = new AudioPlan([]) { AllMapped = false },
        Subtitles = new SubtitlePlan([]) { AllMapped = false },
        Attachments = [],
        Covers = [],
        ExtraVideo = [],
    };

    /// <summary>
    /// <paramref name="timestampSeek"/>: Sprungpunkt bei TS/M2TS, sonst null. Dort landet -ss vor -i erst auf dem nächsten Schlüsselbild,
    /// bei langen GOPs hinter dem Ausschnitt: daher nur bis zum Punkt davor springen und den Rest mit -ss nach -i genau abschneiden.
    /// </summary>
    public static (string[] PreInput, string[] Output) ProbeCut(ProbeClip clip, double? timestampSeek)
    {
        static string S(double v) => v.ToString("0.###", Fmt.Inv);
        if (timestampSeek is not double seek) return (["-ss", S(clip.Start), "-t", S(clip.Length)], []);
        seek = Math.Clamp(Math.Round(seek, 3), 0, clip.Start);
        return (seek > 0 ? ["-ss", S(seek)] : [], ["-ss", S(clip.Start - seek), "-t", S(clip.Length)]);
    }

    /// <summary>Wo das Raster der Probe-Kodierung beginnt: am -ss vor der Eingabe (TS: der Sprungpunkt vor dem Ausschnitt).</summary>
    public static double CutOrigin((string[] PreInput, string[] Output) cut)
    {
        var i = Array.IndexOf(cut.PreInput, "-ss");
        return i >= 0 && double.TryParse(cut.PreInput[i + 1], System.Globalization.NumberStyles.Float, Fmt.Inv, out var v) ? v : 0;
    }

    /// <summary>Wie <see cref="ProbeCut"/>, ermittelt bei TS/M2TS-Quellen den Sprungpunkt selbst.</summary>
    public static async Task<(string[] PreInput, string[] Output)> ProbeCutAsync(FfmpegTools tools, string source, MediaInfo media, int videoIndex, ProbeClip clip, CancellationToken ct) =>
        ProbeCut(clip, media.DurationFromTimestamps ? await QualityCheck.TimestampSeekPointAsync(tools, source, videoIndex, clip.Start, ct).ConfigureAwait(false) : null);

    private async Task<RunResult> EncodeProbeAsync(Profile prof, EncodePlan plan, string source, string output, ProbeClip clip, (string[] PreInput, string[] Output) cut, MediaInfo media, int slot, string stage, CancellationToken ct)
    {
        var (preInput, outCut) = cut;
        var args = ArgsBuilder.BuildEncode(prof, plan, source, output, preInput);
        if (outCut.Length > 0) args.InsertRange(args.Count - 1, outCut);
        var run = new FfmpegRun(_tools.FfmpegPath, args, new RunOptions
        {
            DurationSeconds = clip.Length,
            SourceFps = plan.OutputFps > 0 ? plan.OutputFps : media.Fps,
            Priority = Priority,
            // Ohne Sprungpunkt (TS-Rückfall) dekodiert ffmpeg bis zum Ausschnitt durch, ohne dass sich der Fortschritt bewegt.
            StallTimeout = preInput.Length == 0 && outCut.Length > 0 && clip.Start > 0 ? StallTimeout + TimeSpan.FromSeconds(2 * clip.Start) : StallTimeout,
        });
        return await RunFfmpegAsync(slot, run, stage, true, ct).ConfigureAwait(false);
    }

    private static void CleanOldTargetQualityFolders(string tempDir)
    {
        try
        {
            var root = new DirectoryInfo(tempDir);
            if (!root.Exists) return;
            foreach (var d in root.EnumerateDirectories())
                if (DateTime.UtcNow - d.LastWriteTimeUtc > TimeSpan.FromDays(1))
                    try { d.Delete(true); } catch { }
        }
        catch
        {
        }
    }

    // Der Temp-Name ist für alle PCs gleich: nach einer Sperrübernahme gehört die Datei dem neuen Besitzer.
    private static void DeleteTempIfOwned(FileLock? fileLock, LibraryPaths paths)
    {
        if (fileLock is null) return;
        var state = fileLock.Check();
        if (state == LockState.Owned) FileReplace.TryDelete(paths.Temp);
        else if (state == LockState.Unknown) LeftTemps[paths.Temp] = paths.Lock;
    }

    // Zwischendateien, die ein Aussetzer liegen ließ (Sperre nicht prüfbar): sie belegen Platz, bis sie weg sind.
    // Statisch, damit auch ein neuer Lauf im selben Programmstart sie wegräumt, bevor er wegen Platzmangels anhält.
    private static readonly ConcurrentDictionary<string, string> LeftTemps = new(StringComparer.OrdinalIgnoreCase);

    // Dateien, an denen ein Platz dieses Laufs gerade ist (auch zwischen zwei Versuchen): deren Rest räumt der Versuch selbst weg,
    // fremdes Sperren dazwischen ließe ihn „in Arbeit auf diesem PC“ melden.
    private readonly ConcurrentDictionary<string, byte> _inWork = new(StringComparer.OrdinalIgnoreCase);

    // Nur mit eigener Sperre löschen: inzwischen kann ein anderer PC die Datei übernommen haben und unter demselben Namen schreiben.
    private bool CleanLeftTemps()
    {
        var freed = false;
        foreach (var (temp, lockPath) in LeftTemps)
        {
            if (_inWork.ContainsKey(temp)) continue;
            try
            {
                if (!File.Exists(temp))
                {
                    if (Directory.Exists(Path.GetDirectoryName(temp))) LeftTemps.TryRemove(temp, out _);
                    continue;
                }
                using var lk = FileLock.TryAcquire(lockPath, _p.LockStaleHours, out _);
                if (lk is null || !lk.StillOwned()) continue;
                FileReplace.TryDelete(temp);
                if (!File.Exists(temp)) { LeftTemps.TryRemove(temp, out _); freed = true; }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return freed;
    }

    // Ließ sich die Temp-Datei vor dem Kodieren nicht löschen, hält sie noch jemand offen: nach einer Sperrübernahme womöglich das
    // ffmpeg des alten Besitzers. "-y" schriebe dann mit ihm zusammen in dieselbe Datei.
    private static (FileEnd, string?)? TempStillThere(LibraryPaths paths, FileState state, FileLock? fileLock)
    {
        // Gerade vom eigenen ffmpeg geschlossen (GPU→CPU-Wiederholung): Virenscanner oder NAS halten sie oft noch einen Moment.
        // Nur mit eigener Sperre: sonst kann die Datei schon dem PC gehören, der die Sperre übernommen hat.
        for (var i = 0; i < 3 && File.Exists(paths.Temp) && fileLock?.StillOwned() != false; i++)
        {
            Thread.Sleep(1000);
            FileReplace.TryDelete(paths.Temp);
        }
        if (!File.Exists(paths.Temp)) return null;
        state.NotTheFile = true;
        return (new FileEnd(Outcome.OtherPc, L.T("Temp-Datei noch in Benutzung (anderer PC?), später erneut.", "Temp file still in use (another PC?), tried again later.")), null);
    }

    private void Halt(string text)
    {
        if (_halt) return;
        _halt = true;
        Counters.HaltText = text;
        _obs.Status(text);
    }

    // Wie EnoughSpace beim Start einer Datei: ohne Halt kodierte der Lauf weiter und liefe immer wieder voll.
    private void HaltDiskFull()
    {
        Counters.DiskFull = true;
        Halt(L.T("Im Ziel ist kein Platz mehr frei. Lauf angehalten.", "No space left in the target. Run stopped."));
    }

    // Pause zwischen den Versuchen, eine gerade geöffnete Zieldatei zu ersetzen (Tests verkürzen sie).
    public TimeSpan MoveRetryDelay { get; init; } = FileReplace.DefaultDelay;
    public TimeSpan HeldOpenWait { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan HeldOpenRetry { get; init; } = TimeSpan.FromSeconds(30);

    // Lesefehler-Zeilen, die auf ein weggefallenes Netz oder einen Datenträgerfehler deuten, nicht auf eine kaputte Datei.
    private static readonly string[] IoReadPatterns =
    [
        "Input/output error",
        // Windows meldet einen abgerissenen Netzzugriff auch so (ERROR_NETWORK_ACCESS_DENIED, BAD_NETPATH).
        "Permission denied",
        "No such file or directory",
        "I/O error",
        "network",
        "Connection reset",
        "Connection timed out",
        "unreachable",
        "semaphore timeout",
        // Windows: ein abgerissener SMB-Zugriff kommt bei ffmpeg oft als errno EINVAL an. Nur in Lesefehler-Zeilen geprüft
        // ("Error during demuxing: Invalid argument"); eine kaputte Datei meldet "Invalid data found".
        "Invalid argument",
    ];

    public static bool IsIoReadError(IEnumerable<string> lines) =>
        lines.Any(l => IoReadPatterns.Any(p => l.Contains(p, StringComparison.OrdinalIgnoreCase)));

    private (FileEnd, string?) FfmpegNotStarted(RunResult res, FileState state)
    {
        state.NotTheFile = true;
        var why = res.ErrorLines.FirstOrDefault() ?? L.T("ffmpeg konnte nicht gestartet werden.", "ffmpeg could not be started.");
        Halt(why + L.T(" Lauf angehalten.", " Run stopped."));
        return (new FileEnd(Outcome.Error, why), null);
    }

    // Nur-Ton-Umbau: das Video ist unverändert kopiert. Meldet die Prüfung Fehler, die schon in der Quelle stecken (z. B.
    // DVB-Aufnahme mit offenem GOP am Anfang), wäre ein Verwerfen falsch: Quelle genauso prüfen und, wenn auch sie Fehler hat,
    // die Videobilder zählen. Hung: ffmpeg hing, sagt nichts über die Datei.
    // null: nicht zu entscheiden, weil eine Zählung nichts lieferte (ffprobe brach ab, NAS weg).
    public static bool? CopyNotWorse(long sourcePackets, long outputPackets) =>
        sourcePackets <= 0 || outputPackets < 0 ? null : FfmpegTools.NotWorse(sourcePackets, outputPackets);

    private async Task<(bool? NotWorse, bool Hung)> CopiedVideoNotWorseAsync(int slot, string source, string temp, RunOptions options, bool copyAborted, CancellationToken ct)
    {
        var sres = await RunFfmpegAsync(slot, new FfmpegRun(_tools.FfmpegPath, ArgsBuilder.BuildDecodeTest(source, true, FfmpegTools.NullTarget), options),
            "Decode", true, ct).ConfigureAwait(false);
        if (sres.Cancelled || !sres.Started) return (false, false);
        if (sres.Stalled) return (false, true);
        // Quelle sauber: dann hat der Umbau etwas kaputt gemacht.
        if (sres.ExitCode == 0 && ArgsBuilder.DecodeErrors(sres.ErrorLines).Count == 0) return (false, false);
        // Kopie bricht über der Fehlerquote ab, die Quelle nicht: die Pakete zählen gleich, lesbar sind sie trotzdem nicht.
        if (copyAborted && sres.ExitCode == 0) return (false, false);
        if (VerifyRun.CouldNotRead(sres.ErrorLines)) return (null, false);
        if (!await WaitWhilePausedAsync(ct).ConfigureAwait(false) && ct.IsCancellationRequested) return (false, false);
        var src = await _tools.CountVideoPacketsAsync(source, Priority, ct).ConfigureAwait(false);
        // Jede Zählung liest die ganze Datei: zwischendurch auf „Anhalten“ und das Ende des Zeitfensters hören.
        if (!await WaitWhilePausedAsync(ct).ConfigureAwait(false) && ct.IsCancellationRequested) return (false, false);
        var outp = await _tools.CountVideoPacketsAsync(temp, Priority, ct).ConfigureAwait(false);
        return (CopyNotWorse(src, outp), false);
    }

    // Fehlt die fertige Zwischendatei, einmal kurz warten: bei einem Aussetzer von Sekunden wären sonst Stunden an Arbeit verloren.
    private static async Task<bool> TempThereAsync(LibraryPaths paths, CancellationToken ct)
    {
        if (File.Exists(paths.Temp)) return true;
        await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
        return File.Exists(paths.Temp);
    }

    // Temp-Datei gerade nicht erreichbar (NAS weg): liegt nicht an der Datei. Kein Fehlversuch, nichts gelöscht.
    private (FileEnd, string?)? TempUnreachable(FileState state, LibraryPaths paths)
    {
        if (NetPath.FileReachable(paths.Temp, RootTimeout)) return null;
        // Bleibt die fertige Zwischendatei liegen, räumt sie die Platzprüfung des nächsten Versuchs weg.
        LeftTemps[paths.Temp] = paths.Lock;
        state.NotTheFile = true;
        state.Transient = true;
        return (new FileEnd(Outcome.Error, L.T("Neue Datei beim Prüfen nicht erreichbar (Netzwerk?). Kein Fehlversuch, die Datei wird erneut versucht.",
            "New file not reachable while checking (network?). No failed attempt, the file is tried again.")), null);
    }

    private bool GpuChainFailed(RunResult res, string source, long srcBytes)
    {
        if (!res.Started || res.Cancelled || res.Aborted || res.Stalled || res.ExitCode == 0) return false;
        if (FfmpegErrors.IsDiskFull(res.ErrorLines) || TargetFull() || FfmpegErrors.ReadErrors(res.ErrorLines).Count > 0 || FfmpegErrors.IsWriteError(res.ErrorLines)) return false;
        try { return new FileInfo(source).Length == srcBytes; } catch { return false; }
    }

    // HDR10: Mastering Display und MaxCLL/MaxFALL der Quelle sollen auch in der Ausgabe stehen. Fehlen sie, nur ein Hinweis.
    private async Task CheckHdrMetadataAsync(string source, string output, CancellationToken ct)
    {
        var src = await _tools.ProbeHdrMetadataAsync(source, ct).ConfigureAwait(false);
        if (src is null || (!src.Mastering && !src.ContentLight && !src.Dynamic)) return;
        var o = await _tools.ProbeHdrMetadataAsync(output, ct).ConfigureAwait(false);
        var missing = new List<string>();
        if (src.Mastering && o?.Mastering != true) missing.Add("Mastering Display");
        // Die Hardware-Encoder und SVT-AV1 geben dynamische HDR10+-Daten nicht weiter: übrig bleibt HDR10.
        if (src.Dynamic && o?.Dynamic != true) missing.Add("HDR10+");
        if (src.ContentLight && o?.ContentLight != true) missing.Add("MaxCLL/MaxFALL");
        if (missing.Count == 0)
            Info("HDR", L.T("Helligkeitsangaben der Quelle übernommen", "brightness metadata of the source carried over"), LineKind.Dim);
        else
            Info("HDR", L.T($"In der Ausgabe fehlt: {string.Join(", ", missing)}. Das Bild bleibt HDR, der Fernseher stellt die Helligkeit dann aber nach eigenen Annahmen ein.",
                            $"Missing in the output: {string.Join(", ", missing)}. The picture stays HDR, but the TV then sets brightness by its own assumptions."), LineKind.Warn);
    }

    private bool TargetFull()
    {
        var free = Native.FreeBytes(_p.OutputDir);
        return free >= 0 && free < 64L * 1024 * 1024;
    }

    private void CopySidecars(string source, LibraryPaths paths)
    {
        if (!_p.CopySidecars) return;
        int n;
        try { n = Sidecars.Copy(source, paths.TargetDir); }
        catch (Exception ex) { Info(L.T("Begleitdateien", "Companion files"), ex.Message, LineKind.Warn); return; }
        if (n > 0) Info(L.T("Begleitdateien", "Companion files"), L.T($"{n} kopiert (Untertitel, NFO, Bilder)", $"{n} copied (subtitles, NFO, images)"), LineKind.Ok);
    }

    // Unreadable: kaputt oder abgeschnitten, wird in jedem Fall ersetzt. NoVideo: der Grund war, dass ffprobe kein Video las.
    // Offline: ffprobe las nichts, und die Zieldatei ist gerade nicht erreichbar (SMB-Aussetzer) - das ist ein Netzproblem, kein Defekt.
    // SourceUnknown: die Quelle liess sich nicht lesen, die Laufzeit der Zieldatei ist ungeprueft (dann nie Ok).
    private sealed record ExistingCheck(bool Ok, string Text, bool Unreadable, bool NoVideo = false, bool Offline = false)
    {
        public bool SourceUnknown { get; init; }
    }

    private static bool Readable(MediaInfo? info) => info?.Video is { Width: > 0, Height: > 0 };

    private async Task<ExistingCheck> CheckExistingAsync(string source, string output, long outBytes, long srcBytes, CancellationToken ct)
    {
        var why = new List<string>();
        var pct = srcBytes > 0 ? outBytes * 100d / srcBytes : 0;
        var text = L.T($"{Fmt.Size(outBytes)} = {pct.ToString("N0", Fmt.De)} % der Quelle", $"{Fmt.Size(outBytes)} = {pct.ToString("N0", Fmt.De)} % of the source");
        if (pct > Limit || (Limit >= 100 && pct >= 100)) why.Add(L.T($"über {Limit} %", $"above {Limit} %"));
        var info = await _tools.ProbeAsync(output, ct).ConfigureAwait(false);
        if (!Readable(info))
        {
            await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
            info = await _tools.ProbeAsync(output, ct).ConfigureAwait(false);
        }
        var v = info?.Video;
        if (v is null || v.Width <= 0 || v.Height <= 0)
        {
            // Nur als kaputt werten, wenn die Datei selbst erreichbar ist; sonst fielen bei einem kurzen Aussetzer alle Schutzregeln weg.
            if (!NetPath.FileReachable(output, RootTimeout))
                return new ExistingCheck(false, text + L.T("   » nicht erreichbar (Netzwerk?)", "   » not reachable (network?)"), false, Offline: true);
            why.Add(L.T("Video nicht lesbar", "video not readable"));
            return new ExistingCheck(false, text + L.T("   » neu kodieren: ", "   » re-encode: ") + string.Join(", ", why), true, NoVideo: true);
        }
        var unreadable = false;
        var sourceChecked = false;
        {
            text += $" · {v.Width}x{v.Height}";
            var (maxW, maxH) = Planner.MaxSize(v, _p);
            if (_p.LimitsResolution && (v.DisplayWidth > maxW || v.DisplayHeight > maxH)) why.Add(L.T($"größer als {maxW}x{maxH}", $"larger than {maxW}x{maxH}"));
            try
            {
                var srcInfo = Cache is not null ? await Cache.GetOrProbeAsync(_tools, source, ct).ConfigureAwait(false) : await _tools.ProbeAsync(source, ct).ConfigureAwait(false);
                if (Cache is not null && srcInfo is not null && DurationMismatch(srcInfo, info!) is not null)
                {
                    var (size, time) = FileReplace.Stamp(source);
                    if (await _tools.ProbeAsync(source, ct).ConfigureAwait(false) is { } fresh)
                    {
                        if (size >= 0) Cache.Put(source, fresh, size, time);
                        srcInfo = fresh;
                    }
                }
                var fits = srcInfo is null || DurationMismatch(srcInfo, info!) is null ? true
                    : await DurationCheck.MatchesRealTimeAsync(_tools, source, srcInfo, info!, Priority, ct).ConfigureAwait(false);
                if (srcInfo is not null && fits == false)
                {
                    // Abgeschnitten gilt als kaputt: wird ersetzt, auch wenn die neue Datei größer wird.
                    unreadable = true;
                    why.Add(L.T($"Laufzeit {Fmt.Time(info!.DurationSeconds)} statt {Fmt.Time(srcInfo.DurationSeconds)}", $"duration {Fmt.Time(info.DurationSeconds)} instead of {Fmt.Time(srcInfo.DurationSeconds)}"));
                }
                sourceChecked = srcInfo is not null && fits is not null;
                // Kleinere Auflösungsklasse, als die Quelle (mit Profilgrenze) hergibt: die Quelle wurde z. B. von 1080p gegen 2160p getauscht.
                // Wie kaputt behandeln, sonst bliebe das alte Ergebnis stehen (das neue ist größer und gälte als „nicht kleiner“).
                if (srcInfo?.Video is { DisplayWidth: > 0, DisplayHeight: > 0 } sv)
                {
                    var (mw, mh) = Planner.MaxSize(sv, _p);
                    var f = _p.LimitsResolution ? Math.Min(1, Math.Min(mw / (double)sv.DisplayWidth, mh / (double)sv.DisplayHeight)) : 1;
                    var want = Profile.ClassHeight((int)(sv.DisplayWidth * f), (int)(sv.DisplayHeight * f));
                    var have = Profile.ClassHeight(v.DisplayWidth, v.DisplayHeight);
                    // Mit Spielraum: 1920x1088 (Füllzeilen) gegen ein beschnittenes 1920x1080 ist dieselbe Fassung, sonst endlos neu kodiert.
                    if (have < want * 0.85)
                    {
                        unreadable = true;
                        why.Add(L.T($"kleiner als die Quelle ({LibraryAnalyzer.ResolutionClass(have)} statt {LibraryAnalyzer.ResolutionClass(want)})",
                                    $"smaller than the source ({LibraryAnalyzer.ResolutionClass(have)} instead of {LibraryAnalyzer.ResolutionClass(want)})"));
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }
        if (why.Count == 0 && !sourceChecked)
            return new ExistingCheck(false, text + L.T("   » Quelle nicht lesbar, Laufzeit nicht prüfbar", "   » source not readable, duration cannot be checked"), false) { SourceUnknown = true };
        return why.Count == 0 ? new ExistingCheck(true, text + "   » ok", false) : new ExistingCheck(false, text + L.T("   » neu kodieren: ", "   » re-encode: ") + string.Join(", ", why), unreadable);
    }

    public static string? DurationMismatch(MediaInfo source, MediaInfo output, double? tolerance = null)
    {
        if (source.DurationSeconds <= 0 || output.DurationSeconds <= 0) return null;
        return DurationCheck.Matches(source, output, tolerance ?? DurationCheck.EncodeTolerance(source)) ? null : MismatchText(source.DurationSeconds, output.DurationSeconds);
    }

    // Bei "nur Ton" bleibt das Video unverändert, nur der Ton wird neu kodiert.
    public const double AudioOnlyTolerance = 1.0;

    // Bei mpegts/m2ts ist die Laufzeit nur aus Zeitstempeln geschätzt: dort die großzügigere Kodier-Toleranz.
    public static double AudioOnlyToleranceFor(MediaInfo source) =>
        source.DurationFromTimestamps ? DurationCheck.EncodeTolerance(source) : AudioOnlyTolerance;

    private static string MismatchText(double source, double output) =>
        L.T($"Laufzeit passt nicht: Quelle {Fmt.Time(source)}, Ausgabe {Fmt.Time(output)} (abgeschnitten?).", $"Duration does not match: source {Fmt.Time(source)}, output {Fmt.Time(output)} (truncated?).");

    private static string? OutputDurationMismatch(MediaInfo src, MediaInfo o, EncodePlan plan) =>
        DurationMismatch(src, o, plan.VideoCopy ? AudioOnlyToleranceFor(src) : null);

    private string? CheckOutput(MediaInfo? o, EncodePlan plan, MediaInfo src, bool realTimeOk)
    {
        var v = o?.Video;
        if (o is null || v is null) return L.T("Ausgabe nicht lesbar.", "Output not readable.");
        if (plan.VideoCopy)
        {
            if (!v.CodecName.Equals(src.Video?.CodecName, StringComparison.OrdinalIgnoreCase)) return L.T($"Video wurde verändert ({v.CodecName}).", $"Video was changed ({v.CodecName}).");
            if (v.Width != src.Video!.Width || v.Height != src.Video.Height) return L.T("Videoauflösung hat sich geändert.", "Video resolution changed.");
        }
        else if (!v.CodecName.Equals(_p.IsAv1 ? "av1" : "hevc", StringComparison.OrdinalIgnoreCase))
            return _p.IsAv1 ? L.T($"Ausgabe ist nicht AV1 ({v.CodecName}).", $"Output is not AV1 ({v.CodecName}).") : L.T($"Ausgabe ist nicht HEVC ({v.CodecName}).", $"Output is not HEVC ({v.CodecName}).");
        if (v.Width <= 0 || v.Height <= 0) return L.T("Ausgabeauflösung fehlt.", "Output resolution missing.");
        if (plan.VideoCopy) goto Tracks;
        var (maxW, maxH) = Planner.MaxSize(v, _p);
        if (_p.LimitsResolution && v.DisplayWidth > maxW) return L.T($"Ausgabe breiter als {maxW}.", $"Output wider than {maxW}.");
        if (_p.LimitsResolution && v.DisplayHeight > maxH) return L.T($"Ausgabe höher als {maxH}.", $"Output taller than {maxH}.");
        var pix = v.PixFmt.ToLowerInvariant();
        var okPix = OutputPixFmtOk(pix, plan.BitDepth);
        if (!okPix) return L.T($"Falsches Pixelformat in der Ausgabe: {v.PixFmt}.", $"Wrong pixel format in the output: {v.PixFmt}.");
        Tracks:
        if (!realTimeOk && OutputDurationMismatch(src, o, plan) is { } dm) return dm;
        if (o.Audio.Count() < plan.Audio.Tracks.Count) return L.T($"Tonspuren fehlen in der Ausgabe ({o.Audio.Count()} statt {plan.Audio.Tracks.Count}).", $"Audio tracks missing in the output ({o.Audio.Count()} instead of {plan.Audio.Tracks.Count}).");
        if (o.Subtitles.Count() < plan.Subs.Tracks.Count) return L.T($"Untertitel fehlen in der Ausgabe ({o.Subtitles.Count()} statt {plan.Subs.Tracks.Count}).", $"Subtitles missing in the output ({o.Subtitles.Count()} instead of {plan.Subs.Tracks.Count}).");
        var pictures = o.Streams.Count(s => s.CodecType == "video" && s.AttachedPic);
        if (pictures < plan.Covers.Count) return L.T($"Titelbild fehlt in der Ausgabe ({pictures} statt {plan.Covers.Count}).", $"Cover missing in the output ({pictures} instead of {plan.Covers.Count}).");
        return null;
    }

    // Vollbereich-Quellen (yuvj420p, color_range=pc, z. B. Handy-Videos) behalten bei 8 Bit ihr yuvj-Format: das ist richtig.
    // Für 10 Bit gibt es kein yuvj-Gegenstück, der Bereich steht dort nur in color_range.
    public static bool OutputPixFmtOk(string pixFmt, int bitDepth)
    {
        var pix = (pixFmt ?? "").ToLowerInvariant();
        return bitDepth == 10 ? pix is "yuv420p10le" or "p010le" : pix is "yuv420p" or "yuvj420p" or "nv12";
    }

    private void ShowErrors(IReadOnlyList<string> lines, bool red)
    {
        // SVT-AV1 schreibt seine Startinfo immer auf stderr, das ist kein Fehler.
        lines = lines.Where(l => !l.StartsWith("Svt[info]", StringComparison.Ordinal)).ToList();
        if (lines.Count == 0) return;
        var kind = red ? LineKind.Error : LineKind.Warn;
        if (lines.Count > 15) Info("ffmpeg", L.T($"... {lines.Count - 15} weitere Zeilen ausgeblendet", $"... {lines.Count - 15} more lines hidden"), LineKind.Dim);
        foreach (var l in lines.TakeLast(15)) Info("ffmpeg", l, kind);
    }

    private static string SkipText(SkipReason r) => r switch
    {
        SkipReason.Av1 => "bereits AV1",
        SkipReason.Hevc => "bereits HEVC",
        SkipReason.Hdr => "HDR",
        SkipReason.PixelFormat => "Pixelformat",
        SkipReason.DolbyVision => "Dolby Vision 5",
        SkipReason.MultiVideo => "mehrere Videospuren",
        SkipReason.AudioFormat => "Tonformat",
        SkipReason.RateTooLow or SkipReason.RateUnknown => "Datenrate",
        _ => r.ToString(),
    };
}

public sealed class FileFacts
{
    public long OutputBytes { get; set; }
    public double DurationSeconds { get; set; }
    public double EncodeSeconds { get; set; }
    public string SourceCodec { get; set; } = "";
    public int SourceHeight { get; set; }
    public int OutputHeight { get; set; }
    public bool AudioOnly { get; set; }
    public SsimResult? Ssim { get; set; }
    public bool SsimLow { get; set; }
}
