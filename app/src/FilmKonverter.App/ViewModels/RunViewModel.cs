using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;
using FilmKonverter.App.Services;

namespace FilmKonverter.App.ViewModels;

public sealed record LineItem(string Label, string Text, LineKind Kind);

public sealed record HistoryItem(DateTime Time, string Badge, Outcome Outcome, string Name, string Message, string? Tip = null)
{
    public string TimeText => Time.ToString("HH:mm:ss");

    public string ToolTipText => Tip ?? Message;

    /// <summary>Statt des Zielpfads (steht schon links) das Ergebnis: „2,42 GB → 0,95 GB · −61 %“, Zusätze wie „nur Ton“ bleiben.</summary>
    public static (string Text, string? Tip) Result(Outcome outcome, long sourceBytes, long gainBytes, string message)
    {
        var cut = message.IndexOf(" · ", StringComparison.Ordinal);
        var extra = cut >= 0 ? message[cut..] : "";
        // Ersetzt: die Ersparnis bezieht sich auf das bisherige Ziel, nicht auf die Quelle.
        if (outcome == Outcome.Replaced && message.Length > 0)
            return (L.T("Bisheriges Ziel ersetzt", "Previous target replaced") + (gainBytes > 0 ? L.T($" · {Fmt.Size(gainBytes)} kleiner", $" · {Fmt.Size(gainBytes)} smaller") : "") + extra, message);
        if (outcome != Outcome.Encoded || sourceBytes <= 0 || gainBytes <= 0 || gainBytes >= sourceBytes) return (message, null);
        var pct = -gainBytes * 100d / sourceBytes;
        return ($"{Fmt.Size(sourceBytes)} → {Fmt.Size(sourceBytes - gainBytes)} · {pct.ToString("0", Fmt.De)} %{extra}", message);
    }
}

public sealed record PeerItem(string Machine, string Headline, string Detail, bool Active, bool Fresh);

public sealed record QueueItem(QueueEntry Entry, string Name, string Detail, string Target = "", bool IsFile = false)
{
    // Einzelne Datei: vorn der Dateiname (sonst schneidet die Kürzung gerade die Folge ab), dahinter gedämpft der Ordner.
    public string Title => IsFile ? Path.GetFileName(Entry.Relative) : Name;

    public string Where => IsFile && Path.GetDirectoryName(Entry.Relative) is { Length: > 0 } d ? d : "";

    public string FullName => Entry.Relative.Length == 0 ? Name : Entry.Relative;

    public string RemoveTip => IsFile
        ? L.T("Aus der Warteschlange nehmen (die Datei bleibt unberührt)", "Remove from the queue (the file stays untouched)")
        : L.T("Aus der Warteschlange nehmen (der Ordner bleibt unberührt)", "Remove from the queue (the folder stays untouched)");
}

public sealed partial class RunViewModel : ObservableObject, IRunObserver
{
    private readonly AppState _app;
    private CancellationTokenSource? _cts;
    private LibraryRun? _library;
    private VerifyRun? _verify;
    private CleanupRun? _cleanup;
    private TestRun? _test;
    private Profile? _runProfile;
    // Profil des Laufs schon in der Startphase (Encoder-Test, Abgleich), bevor _runProfile gesetzt ist.
    private Profile? _startProfile;

    /// <summary>Profil des laufenden (oder gerade startenden) Laufs, so wie der Lauf es verwendet; null ohne Lauf.</summary>
    public Profile? RunProfile => _runProfile ?? _startProfile;

    /// <summary>Art des laufenden oder letzten Laufs.</summary>
    public RunKind Kind => _kind;
    private readonly DispatcherTimer _timer;
    // Millisekunden seit dem Windows-Start: eine zurückgestellte Uhr hielte die Takte sonst an.
    private static long Now => Environment.TickCount64;
    private long _lastStatusWrite = long.MinValue / 2, _lastPeerRead = long.MinValue / 2, _lastQueueRead = long.MinValue / 2, _lastSpaceCheck = long.MinValue / 2;

    public RunViewModel(AppState app)
    {
        _app = app;
        Slots.Add(new SlotViewModel(0));
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += (_, _) => OnTimer();
        History.CollectionChanged += (_, _) => { if (History.Count <= 1) RefreshWelcome(); };
        if (Application.Current is not null) _timer.Start();
    }

    public ObservableCollection<SlotViewModel> Slots { get; } = [];

    public ObservableCollection<HistoryItem> History { get; } = [];

    public ObservableCollection<QueueItem> Queue { get; } = [];
    [ObservableProperty] private bool _hasQueue;

    [ObservableProperty] private string _spaceWarning = "";

    public ObservableCollection<PeerItem> Peers { get; } = [];
    [ObservableProperty] private bool _hasPeers;

    // Andere aktive PCs mit anderer ffmpeg-Hauptversion (Hinweis auf der Startseite).
    [ObservableProperty] private string _ffmpegNotice = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsBusy)), NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(PauseCommand), nameof(StopAfterCurrentCommand), nameof(CancelCommand))]
    private bool _isRunning;

    public bool IsIdle => !IsRunning;

    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private bool _stopRequested;
    [ObservableProperty] private string _runTitle = L.T("Bereit", "Ready");
    [ObservableProperty] private string _statusText = L.T("Profil wählen und Start drücken.", "Choose a profile and press Start.");
    [ObservableProperty] private string _errorText = "";

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(CancelPendingCommand))] private string _bannerText = "";
    [ObservableProperty] private bool _bannerCancelable;

    public event Action<string, string, bool>? Notify;

    /// <summary>Warnung, die auch bei Vollbild sofort erscheinen muss (Titel, Text).</summary>
    public event Action<string, string>? NotifyUrgent;

    /// <summary>Meldung je fertiger Datei (nur bei "Für jede fertige Datei"), unabhängig von "Wenn ein Lauf fertig ist".</summary>
    public event Action<string, string>? NotifyFile;

    [ObservableProperty] private string _currentName = "";
    [ObservableProperty] private string _currentPosition = "";
    [ObservableProperty] private string _stageName = "";
    [ObservableProperty] private double _stagePercent;
    [ObservableProperty] private string _percentText = "";
    [ObservableProperty] private bool _hasStage;
    [ObservableProperty] private double _activeFraction;
    [ObservableProperty] private bool _autoPaused;

    /// <summary>Gerade wird wirklich eine Datei bearbeitet: Lauf aktiv, nicht pausiert und eine nicht einzeln angehaltene Datei läuft (nicht beim Warten, Suchen und zwischen Durchläufen).</summary>
    [ObservableProperty] private bool _working;

    private void UpdateWorking()
    {
        var busy = Slots.Where(x => x.Busy).ToList();
        Working = TrayState.PhaseOf(IsBusy, IsRunning, IsPaused, busy.Count, busy.Count(x => x.Paused)) == TrayPhase.Running;
    }

    private readonly RunTally _tally = new();
    public int Pass => _tally.Pass;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(DoneText))] private int _total;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DoneText))] private int _done;

    public string DoneText => $"{Done.ToString("N0", Fmt.De)} / {Total.ToString("N0", Fmt.De)}";
    [ObservableProperty] private double _listPercent;
    [ObservableProperty] private int _countNew;
    [ObservableProperty] private int _countOk;
    [ObservableProperty] private int _countSkipped;
    [ObservableProperty] private int _countOther;
    [ObservableProperty] private int _countErrors;
    [ObservableProperty] private string _gainText = "0 MB";
    [ObservableProperty] private string _elapsedText = "";

    [ObservableProperty] private string _sinceStartText = "";

    /// <summary>Kein Lauf und noch nichts gelaufen: die Startseite zeigt eine Begrüßung statt leerer Zähler.</summary>
    [ObservableProperty] private bool _showWelcome = true;
    [ObservableProperty] private string _totalSavedText = "–";
    [ObservableProperty] private string _totalFilesText = "–";
    [ObservableProperty] private string _lastRunText = "–";
    [ObservableProperty] private string _overallEtaText = "";

    // Beschriftung der Kennzahlkarten je Laufart: ein Prüflauf „komprimiert“ nichts, ein Probelauf zählt „würde ändern“ als übersprungen.
    [ObservableProperty] private string _captionNew = L.T("komprimiert", "compressed");
    [ObservableProperty] private string _captionOk = L.T("bereits vorhanden", "already done");
    [ObservableProperty] private string _captionSkipped = L.T("übersprungen", "skipped");
    [ObservableProperty] private string _tipOk = L.T("Zieldatei existiert schon und erfüllt die Vorgaben", "Target file already exists and meets the requirements");

    private void SetCaptions(RunKind kind)
    {
        (CaptionNew, CaptionOk, CaptionSkipped, TipOk) = kind switch
        {
            RunKind.Verify => (L.T("in Ordnung", "fine"), L.T("schon geprüft", "checked earlier"), L.T("übersprungen", "skipped"),
                L.T("Schon früher geprüft und seitdem unverändert", "Checked earlier and unchanged since")),
            RunKind.TouchUp => (L.T("nachgebessert", "touched up"), L.T("ohne Änderung", "unchanged"), L.T("übersprungen", "skipped"),
                L.T("Nichts nachzubessern", "Nothing to touch up")),
            RunKind.TouchUpDryRun => (L.T("nachgebessert", "touched up"), L.T("ohne Änderung", "unchanged"), L.T("würde ändern", "would change"),
                L.T("Nichts nachzubessern", "Nothing to touch up")),
            _ => (L.T("komprimiert", "compressed"), L.T("bereits vorhanden", "already done"), L.T("übersprungen", "skipped"),
                L.T("Zieldatei existiert schon und erfüllt die Vorgaben", "Target file already exists and meets the requirements")),
        };
    }
    [ObservableProperty] private string _listPercentText = "0 %";
    [ObservableProperty] private double _shareNew = double.NaN;
    [ObservableProperty] private double _shareOk = double.NaN;
    [ObservableProperty] private double _shareSkipped = double.NaN;
    [ObservableProperty] private double _shareOther = double.NaN;
    [ObservableProperty] private double _shareErrors = double.NaN;

    partial void OnIsRunningChanged(bool value)
    {
        RefreshWelcome();
        UpdateWorking();
        if (!value && !IsBusy) ApplyShare();
    }

    // „Mit anderen PCs abstimmen“ wirkt erst, wenn kein Lauf mehr seine Ablage hält.
    public void ApplyShare()
    {
        if (FilmKonverter.Core.Library.DataStore.Share == _app.Settings.ShareData) return;
        FilmKonverter.Core.Library.DataStore.Share = _app.Settings.ShareData;
        FilmKonverter.Core.Library.DataStore.ResetUsable();
    }

    partial void OnStartingChanged(bool value)
    {
        RefreshWelcome();
        if (!value && !IsBusy) ApplyShare();
    }
    partial void OnTotalChanged(int value) => RefreshWelcome();

    /// <summary>Statuszeile für die leere Startseite: Ergebnis eines leeren Laufs oder worauf gerade gewartet wird; ohne Neues leer.</summary>
    public string WelcomeNote => StatusText == ChooseText || StatusText == L.T("Bereit", "Ready") ? "" : StatusText;
    private static string ChooseText => L.T("Profil wählen und Start drücken.", "Choose a profile and press Start.");
    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(WelcomeNote));

    // Abrunden wie Karte und Menü am Infobereich: gerundet stand bei 99,5 % schon „100 %“, obwohl noch eine Datei lief.
    partial void OnListPercentChanged(double value) =>
        ListPercentText = Fmt.Percent(Math.Floor(double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 100)) / 100, 0);

    /// <summary>Begrüßung und Gesamtzahlen dieses PCs auffrischen (auch beim Öffnen der Startseite).</summary>
    public void RefreshWelcome()
    {
        ShowWelcome = !IsBusy && Total == 0 && History.Count == 0;
        if (!IsRunning) OverallEtaText = "";
        var st = _app.Stats;
        if (st is null) return;
        TotalSavedText = st.BytesSaved > 0 ? Fmt.Size(st.BytesSaved) : "–";
        var files = st.FilesEncoded + st.FilesReplaced;
        TotalFilesText = files > 0 ? files.ToString("N0", Fmt.De) : "–";
        LastRunText = st.LastRun is { } d ? d.ToString(L.German ? "dd.MM.yyyy, HH:mm" : "g", L.Culture) : L.T("noch keiner", "none yet");
    }

    private void UpdateShares()
    {
        double Share(int n) => Done > 0 ? n * 100d / Done : double.NaN;
        ShareNew = Share(CountNew);
        ShareOk = Share(CountOk);
        ShareSkipped = Share(CountSkipped);
        ShareOther = Share(CountOther);
        ShareErrors = Share(CountErrors);
    }

    private Profile? SelectedProfile => _app.Settings.FindProfile(_app.Settings.SelectedProfile) ?? _app.Settings.Profiles.FirstOrDefault();

    private bool CanStart() => !IsBusy;

    [ObservableProperty] private string _settingsWarning = "";

    [ObservableProperty] private string _updateNotice = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBusy)), NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(CancelCommand))]
    private bool _starting;

    public bool IsBusy => IsRunning || Starting;

    public IReadOnlyList<string> ActiveFolders => IsBusy ? _activeFolders : [];
    private IReadOnlyList<string> _activeFolders = [];

    private RunKind _kind;

    private RunCounters? _lastCounters;

    private volatile TimeWindow? _passWindow;

    private bool _waitingIdle;

    private volatile bool _betweenPasses;

    // Dauerbetrieb zwischen zwei Durchläufen ausgeschaltet: Lauf endet ohne neue Arbeit.
    private volatile bool _endedWhileWaiting;

    /// <summary>Dauerbetrieb wartet auf die nächste Suche: Es wird gerade nichts bearbeitet (z. B. für automatische Updates).</summary>
    // Von Hand angehalten zählt nicht: nach dem Neustart liefe der Dauerbetrieb ohne die Pause weiter.
    public bool BetweenPasses => IsRunning && _betweenPasses && (!IsPaused || AutoPaused);

    private volatile int _queueLeft;

    private int _doneBase;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() => RunGuardedAsync(RunKind.Library, L.T("Komprimieren", "Compressing"), async (p, tools, ct) =>
    {
        var pass = 1;
        var failures = 0;
        var everRan = false;
        var woken = new HashSet<string>();
        while (true)
        {
            _passWindow = _app.Window;
            _library = new LibraryRun(p, tools, this) { Priority = _app.FfmpegPriority, Window = _passWindow, Parallel = Parallel, UseQueue = true, StopAfterCurrent = StopRequested };
            if (IsPaused) _library.Pause();
            string? failed = null;
            Exception? error = null;
            try
            {
                await _library.RunAsync(ct);
                everRan = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                error = ex;
            }
            // Abgebrochen: nicht mehr auf den UI-Thread warten, der wartet beim Beenden in CancelAndWait auf diese Arbeit, und das Fenster hinge.
            if (ct.IsCancellationRequested)
            {
                if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
                break;
            }
            // Einstellungen nur auf dem UI-Thread lesen, wo sie geändert werden: sonst liefe das Klonen des Profils in „Collection was modified“ und beendete den Dauerbetrieb.
            var (continuous, rescanSetting) = await OnUiAsync(() => (_app.Settings.ContinuousMode, _app.Settings.RescanMinutes));
            if (error is not null)
            {
                if (continuous && !ct.IsCancellationRequested && !StopRequested && (everRan || error is IOException or UnauthorizedAccessException))
                    failed = error.Message;
                else
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
            }
            var counters = _library.Counters;
            if (!continuous && error is null && !ct.IsCancellationRequested && !StopRequested && !counters.DiskFull && counters.HaltText is null)
            {
                // Während des Abschlusses eingereiht: der Lauf hat es nicht mehr gelesen, gemeldet wurde aber „kommt als Nächstes dran“.
                var seen = _library.SeenQueueIds;
                if (WorkQueue.ReadFor(p.OutputDir, p.InputDir).Any(e => !seen.Contains(e.Id)))
                {
                    NextQueuePass();
                    await RunQueueAsync(p, tools, ct, seen);
                    // Die Abschlussmeldung soll nennen, was der Hauptlauf ausgelassen hat.
                    if (!_library.Counters.DiskFull && _library.Counters.HaltText is null) Ui(() => _lastCounters = counters);
                }
                break;
            }
            if (!continuous || ct.IsCancellationRequested || StopRequested || counters.DiskFull) break;
            // Angehalten (ffmpeg startet nicht): wie ein gescheiterter Durchlauf melden und mit Abstand erneut versuchen.
            failed ??= counters.HaltText?.Replace(L.T(" Lauf angehalten.", " Run stopped."), "");

            failures = failed is null ? 0 : failures + 1;
            var rescan = Math.Max(1, rescanSetting);
            // Wartezeit in UTC: eine Zeitumstellung verschiebt die nächste Suche sonst um eine Stunde. Angezeigt wird Ortszeit.
            var nextUtc = DateTime.UtcNow.AddMinutes(failed is null ? rescan : RunPolicy.RetryMinutes(failures, rescan));
            var next = nextUtc.ToLocalTime();
            var (donePass, firstFailure) = (pass, failures == 1);
            Ui(() => PassFinished(donePass, counters, failed, next, firstFailure));
            var lastQueueCheck = DateTime.UtcNow;
            var (inDirNow, outDir) = (p.InputDir, p.OutputDir);
            // Was der Durchlauf nicht mehr gelesen hat, gilt als neu. Jeder Eintrag verkürzt die Wartezeit nur einmal, nach einem gescheiterten Durchlauf keiner.
            woken.UnionWith(failed is null ? _library.SeenQueueIds : (await Task.Run(() => WorkQueue.ReadFor(outDir, inDirNow))).Select(e => e.Id));
            (DateTime, long) queueStamp = (DateTime.MinValue, -1);
            while (DateTime.UtcNow < nextUtc && !StopRequested && !ct.IsCancellationRequested && await OnUiAsync(() => _app.Settings.ContinuousMode))
            {
                try { await Task.Delay(1000, ct); }
                catch (OperationCanceledException) { break; }
                if ((DateTime.UtcNow - lastQueueCheck).TotalSeconds >= 10)
                {
                    lastQueueCheck = DateTime.UtcNow;
                    // Nur das Änderungsdatum der Warteschlange abfragen; gelesen wird sie erst, wenn sie sich geändert hat.
                    var stamp = await Task.Run(() => WorkQueue.Stamp(outDir));
                    if (stamp == queueStamp) continue;
                    queueStamp = stamp;
                    var now = await Task.Run(() => WorkQueue.ReadFor(outDir, inDirNow));
                    if (now.Where(e => woken.Add(e.Id)).ToList().Count > 0) break;
                }
            }
            // Lädt gerade ein Update (oft länger als die Pause): abwarten, sonst verwürfe es sich und käme erst nach 6 h wieder.
            var updateSince = DateTime.UtcNow;
            while (!ct.IsCancellationRequested && !StopRequested && DateTime.UtcNow - updateSince < TimeSpan.FromMinutes(30) && await OnUiAsync(() => _app.UpdateInProgress))
            {
                try { await Task.Delay(1000, ct); }
                catch (OperationCanceledException) { break; }
            }
            if (ct.IsCancellationRequested || StopRequested) break;
            if (!await OnUiAsync(() => _app.Settings.ContinuousMode))
            {
                // Dauerbetrieb beim Warten ausgeschaltet: der letzte Durchlauf ist schon gemeldet, kein zweites „fertig“ und keine Aktion danach (siehe FinishRun).
                _endedWhileWaiting = true;
                break;
            }
            pass++;
            var (name, inDir, outDirNow) = (p.Name, p.InputDir, p.OutputDir);
            // Umbenannt, während der Lauf wartet: über die Ordner wiederfinden, sonst kämen Änderungen nie mehr an.
            var changed = await OnUiAsync(() => (_app.Settings.FindProfile(name)
                ?? _app.Settings.Profiles.FirstOrDefault(x => PathText.Same(x.InputDir, inDir) && PathText.Same(x.OutputDir, outDirNow)))?.Clone());
            string? notice = null;
            if (changed is not null && changed.Encoder != p.Encoder && !(tools.HasEncoder(changed.Encoder) && (await TestEncoderAsync(changed, tools, ct)).Ok))
            {
                _app.WriteLog($"Dauerbetrieb: Encoder {changed.Encoder} laeuft hier nicht, bleibe bei {p.Encoder}");
                notice = L.T($"Das Profil steht jetzt auf {FfmpegTools.EncoderName(changed.Encoder)}. Dieser Encoder läuft auf diesem PC nicht: der Lauf arbeitet mit {FfmpegTools.EncoderName(p.Encoder)} und den bisherigen Einstellungen weiter.",
                             $"The profile now uses {FfmpegTools.EncoderName(changed.Encoder)}. This encoder does not work on this PC: the run continues with {FfmpegTools.EncoderName(p.Encoder)} and the previous settings.");
                changed = null;
            }
            if (ct.IsCancellationRequested || StopRequested) break;
            p = changed ?? p;
            var (current, newPass) = (p, pass);
            Ui(() => BeginPass(current, newPass, notice));
        }
    }, afterRun: true, slots: Parallel);

    private void PassFinished(int pass, RunCounters counters, string? failed, DateTime next, bool firstFailure)
    {
        HasStage = false;
        BannerCancelable = false;
        _betweenPasses = true;
        _waitingIdle = failed is not null || counters.Encoded + counters.Replaced == 0;
        var maySleep = _waitingIdle && _app.Settings.PreventSleep
            ? L.T(" Bis dahin darf der PC schlafen, nach dem Aufwachen geht es von selbst weiter.", " Until then the PC may sleep, the run continues on its own after waking up.")
            : "";
        if (failed is null)
        {
            BannerText = L.T($"Dauerbetrieb: Durchlauf {pass} beendet. Nächste Suche um {next:HH:mm} Uhr.", $"Continuous mode: pass {pass} finished. Next scan at {next:HH:mm}.") + maySleep;
            StatusText = L.T("Wartet auf die nächste Suche.", "Waiting for the next scan.") + RunTexts.FinishHint(RunKind.Library, false, _tally, counters);
            _app.WriteLog($"=== Durchlauf {pass} beendet: {RunTexts.SummaryLine(RunKind.Library, _tally, counters)}, gewonnen {RunTexts.Gain(_tally.GainBytes)}");
            if (_app.Settings.Notifications && counters.Encoded + counters.Replaced + counters.Errors > 0)
                Notify?.Invoke(L.T("Gimbo Konverter – Durchlauf beendet", "Gimbo Converter – pass finished"), RunTexts.Summary(RunKind.Library, _tally, counters), _tally.Errors > 0);
        }
        else
        {
            var why = failed.TrimEnd('.', ' ');
            BannerText = L.T($"Dauerbetrieb: Durchlauf {pass} war nicht möglich ({why}). Nächster Versuch um {next:HH:mm} Uhr.",
                             $"Continuous mode: pass {pass} was not possible ({why}). Next attempt at {next:HH:mm}.") + maySleep;
            StatusText = L.T($"{why}. Der Lauf bleibt aktiv und versucht es von selbst wieder.", $"{why}. The run stays active and tries again on its own.");
            _app.WriteLog($"=== Durchlauf {pass} nicht moeglich: {why}. Naechster Versuch {next:HH:mm}");
            if (firstFailure) Notify?.Invoke(L.T("Gimbo Konverter – wartet", "Gimbo Converter – waiting"), StatusText, true);
        }
        UpdateKeepAwake();
        WriteOwnStatus();
    }

    private void BeginPass(Profile profile, int pass, string? notice)
    {
        // Ein angehaltener früherer Durchlauf gilt nicht für den ganzen Lauf (sonst bliebe die Aktion danach für immer aus).
        _lastCancelled = _cts?.IsCancellationRequested == true;
        _betweenPasses = false;
        _waitingIdle = false;
        _runProfile = profile;
        _activeFolders = [profile.InputDir, profile.OutputDir];
        _runName = L.T($"Komprimieren · {profile.Name} · Durchlauf {pass}", $"Compressing · {profile.Name} · pass {pass}");
        RunTitle = _runName;
        _tally.NextPass();
        ShowTally();
        foreach (var sl in Slots) sl.Reset();
        BannerText = notice ?? "";
        BannerCancelable = false;
        UpdateKeepAwake();
    }

    private int Parallel => Math.Clamp(_app.Settings.ParallelFiles, 1, 3);

    /// <summary>Profil, in dessen Quellordner die Auswahl liegt (das gewählte zuerst), auch bei anderer Schreibweise (Laufwerksbuchstabe gegen UNC); null: gehört nicht zur Bibliothek.</summary>
    public async Task<Profile?> ProfileForAsync(IReadOnlyList<string> sources) => (await MatchAsync(sources))?.Profile;

    // Nachsehen bei anderer Schreibweise legt Markierungsdateien im Quellordner an (Netz): nicht auf dem UI-Thread.
    private async Task<(Profile Profile, List<string> Sources, List<string> InOutput)?> MatchAsync(IReadOnlyList<string> sources, string? prefer = null)
    {
        if (sources.Count == 0) return null;
        // prefer: das Profil der Analyse, sonst landete die Auswahl bei verschachtelten Quellordnern im falschen Ziel.
        var sel = (prefer is null ? null : _app.Settings.FindProfile(prefer)) ?? SelectedProfile;
        var profiles = _app.Settings.Profiles.Where(p => p != sel).Prepend(sel).OfType<Profile>().ToList();
        var roots = profiles.Select(p => (p.InputDir, p.OutputDir)).ToList();
        var list = sources.ToList();
        var m = await Task.Run(() => QueueSelection.Match(list, roots));
        return m is null ? null : (profiles[m.Index], m.Sources, m.InOutput);
    }

    public async Task<bool> StartSelectionAsync(IReadOnlyList<string> sources, bool fullRun = false, string? prefer = null)
    {
        if (sources.Count == 0) return false;
        ErrorText = "";
        if (await MatchAsync(sources, prefer) is not { } match)
        {
            ErrorText = L.T("Die Auswahl liegt in keinem Quellordner eines Profils. Gezielt kodiert werden kann nur, was zur Bibliothek gehört (Ziel und Sperren müssen passen).",
                            "The selection is not inside any profile's source folder. Only items belonging to the library can be encoded (target and locks must match).");
            return false;
        }
        var (profile, inSource, inOutput) = match;
        if (inOutput.Count > 0)
        {
            // Liegt im Zielordner (im Quellordner): schon ein Ergebnis; der Scanner lässt es aus, eingereiht verschwände es still aus der Warteschlange.
            var what = inOutput.Count == 1 ? $"„{Path.GetFileName(PathText.TrimEnd(inOutput[0]))}“" : L.T($"{inOutput.Count.ToString("N0", Fmt.De)} Einträge", $"{inOutput.Count.ToString("N0", Fmt.De)} entries");
            var whatEn = inOutput.Count == 1 ? $"“{Path.GetFileName(PathText.TrimEnd(inOutput[0]))}”" : what;
            ErrorText = L.T($"{what} {(inOutput.Count == 1 ? "liegt" : "liegen")} im Zielordner {profile.OutputDir} und {(inOutput.Count == 1 ? "ist" : "sind")} schon fertig komprimiert: nicht in die Warteschlange aufgenommen.",
                            $"{whatEn} {(inOutput.Count == 1 ? "is" : "are")} in the target folder {profile.OutputDir} and already compressed: not added to the queue.");
            _app.WriteLog("Nicht eingereiht (liegt im Zielordner): " + string.Join(", ", inOutput));
            if (inSource.Count == 0) return false;
        }
        var odd = inSource.Where(p => !WorkQueue.CanQueue(p)).ToList();
        if (odd.Count > 0)
        {
            ErrorText = (ErrorText.Length > 0 ? ErrorText + "\n" : "") + L.T($"Nicht eingereiht: {Scanner.OddNamesText(odd.Count)}. Bitte zuerst umbenennen.", $"Not added: {Scanner.OddNamesText(odd.Count)}. Please rename first.");
            _app.WriteLog("Nicht eingereiht (Punkt oder Leerzeichen am Namensende): " + string.Join(", ", odd));
            inSource = [.. inSource.Except(odd)];
            if (inSource.Count == 0) return false;
        }
        var added = await Task.Run(() => WorkQueue.Add(profile.OutputDir, profile.InputDir, inSource, FileLock.ComputerName));
        if (added < 0)
        {
            ErrorText = L.T("Die Warteschlange im Zielordner ist gerade nicht erreichbar. Bitte gleich noch einmal versuchen.", "The queue in the target folder is not reachable right now. Please try again shortly.");
            return false;
        }
        ReadQueue();
        if (IsBusy)
        {
            // RunProfile gilt auch schon während des Starts (der Lauf liest die Warteschlange dann gleich mit).
            var sameTarget = _kind is RunKind.Library or RunKind.Queue && string.Equals(RunProfile?.OutputDir, profile.OutputDir, StringComparison.OrdinalIgnoreCase)
                && PathText.Same(RunProfile?.InputDir ?? "", profile.InputDir);
            StatusText = StopRequested
                ? L.T("In die Warteschlange aufgenommen: wird beim nächsten Lauf zuerst bearbeitet.", "Added to the queue: processed first in the next run.")
                : sameTarget
                ? L.T("In die Warteschlange aufgenommen: kommt als Nächstes dran.", "Added to the queue: comes next.")
                : _kind == RunKind.Library && _app.Settings.ContinuousMode
                    ? L.T("In die Warteschlange aufgenommen: gehört zu einem anderen Profil und wartet, bis der Dauerbetrieb beendet wird.", "Added to the queue: belongs to another profile and waits until the continuous run is stopped.")
                    : L.T("In die Warteschlange aufgenommen: wird beim nächsten Lauf zuerst bearbeitet.", "Added to the queue: processed first in the next run.");
            return true;
        }
        if (fullRun && profile == SelectedProfile && StartCommand.CanExecute(null)) StartCommand.Execute(null);
        else _ = StartQueueRunAsync(profile);
        return true;
    }

    private Task StartQueueRunAsync(Profile profile) => RunGuardedAsync(RunKind.Queue, L.T("Warteschlange", "Queue"), (p, tools, ct) => RunQueueAsync(p, tools, ct, []),
        profileOverride: profile, slots: Parallel);

    private void NextQueuePass() => Ui(() =>
    {
        _doneBase = _tally.Done;
        foreach (var sl in Slots) sl.Reset();
    });

    private async Task RunQueueAsync(Profile p, FfmpegTools tools, CancellationToken ct, HashSet<string> seen)
    {
        while (true)
        {
            foreach (var e in WorkQueue.ReadFor(p.OutputDir, p.InputDir)) seen.Add(e.Id);
            _library = new LibraryRun(p, tools, this) { Priority = _app.FfmpegPriority, Window = _passWindow, Parallel = Parallel, QueueOnly = true, StopAfterCurrent = StopRequested };
            if (IsPaused) _library.Pause();
            await _library.RunAsync(ct);
            var left = WorkQueue.ReadFor(p.OutputDir, p.InputDir);
            _queueLeft = left.Count;
            if (ct.IsCancellationRequested || StopRequested || _library.Counters.DiskFull) break;
            if (!left.Any(e => !seen.Contains(e.Id))) break;
            NextQueuePass();
        }
    }

    public Task StartCleanupAsync(CleanupOptions opt) => RunGuardedAsync(opt.DryRun ? RunKind.TouchUpDryRun : RunKind.TouchUp,
        opt.DryRun ? L.T("Nachbessern prüfen", "Check touch-up") : L.T("Fertige Dateien nachbessern", "Touch up finished files"), async (p, tools, ct) =>
    {
        _cleanup = new CleanupRun(p, tools, this) { Priority = _app.FfmpegPriority };
        await _cleanup.RunAsync(opt, ct);
    }, needsInput: false, needsEncoder: false, folders: p => opt.Files is { Count: > 0 } files
        ? FoldersOf(files)
        : [string.IsNullOrWhiteSpace(opt.Folder) ? p.OutputDir : opt.Folder.Trim()]);

    private static List<string> FoldersOf(IEnumerable<string> files) =>
        [.. files.Select(Path.GetDirectoryName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    public Task StartVerifyAsync(VerifyOptions opt) => RunGuardedAsync(RunKind.Verify, L.T("Prüflauf", "Verification"), async (p, tools, ct) =>
    {
        _verify = new VerifyRun(p, tools, this) { Priority = _app.FfmpegPriority };
        await _verify.RunAsync(opt, ct);
    }, needsInput: false, needsEncoder: false, folders: p => opt.Files is { Count: > 0 } files ? [p.OutputDir, .. FoldersOf(files)] : [p.OutputDir]);

    public (double Start, double Length) LastTestClip { get; private set; }

    public string LastTestFolder { get; private set; } = "";

    public Task<List<TestRow>> StartTestAsync(string file)
    {
        var result = new List<TestRow>();
        var task = RunGuardedAsync(RunKind.Test, L.T("Testmodus", "Test mode"), async (p, tools, ct) =>
        {
            _test = new TestRun(p, tools, this) { Priority = _app.FfmpegPriority };
            LastTestFolder = _test.TestFolder(file);
            result.AddRange(await _test.RunAsync(file, ct));
            LastTestClip = (_test.ClipStart, _test.ClipLength);
        }, needsInput: false, folders: _ => [file]);
        return task.ContinueWith(_ => result, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private async Task RunGuardedAsync(RunKind kind, string title, Func<Profile, FfmpegTools, CancellationToken, Task> work, bool needsInput = true, bool afterRun = false,
        bool needsEncoder = true, Profile? profileOverride = null, int slots = 1, Func<Profile, IReadOnlyList<string>>? folders = null)
    {
        if (IsBusy) return;
        // Ein Abbruch-Token schon fuer die Startphase, damit "Abbrechen" auch dann greift; derselbe Token gilt danach fuer den Lauf.
        var cts = new CancellationTokenSource();
        _cts = cts;
        _kindBeforeStart = _kind;
        Starting = true;
        try
        {
            await RunGuardedCoreAsync(kind, title, work, needsInput, afterRun, needsEncoder, profileOverride, slots, folders, cts);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested && !IsRunning)
        {
            _kind = _kindBeforeStart;
            StatusText = L.T("Start abgebrochen.", "Start cancelled.");
        }
        catch (Exception ex)
        {
            // Fehler in der Startphase melden, statt sie in der Task verschwinden und „Prüfe den Encoder …“ stehen zu lassen.
            _app.WriteLog("FEHLER beim Start: " + ex);
            StartFailed(L.T("Der Lauf konnte nicht starten: ", "The run could not start: ") + ex.Message);
        }
        finally
        {
            Starting = false;
            if (!IsRunning) RunningFfmpeg = null;
            _startProfile = null;
            _activeFolders = [];
            if (_cts == cts) _cts = null;
            cts.Dispose();
        }
    }

    private async Task RunGuardedCoreAsync(RunKind kind, string title, Func<Profile, FfmpegTools, CancellationToken, Task> work, bool needsInput, bool afterRun,
        bool needsEncoder, Profile? profileOverride, int slots, Func<Profile, IReadOnlyList<string>>? folders, CancellationTokenSource cts)
    {
        var startCt = cts.Token;
        if (_app.Rename.IsExecuting)
        {
            StartFailed(L.T("Gerade wird umbenannt. Der Lauf startet danach von Hand oder beim nächsten automatischen Start.", "Renaming is in progress. Start the run afterwards manually or at the next automatic start."));
            return;
        }
        if (_app.Library.IsDeletingDuplicates)
        {
            StartFailed(L.T("Gerade werden Doppelte gelöscht. Der Lauf startet danach von Hand oder beim nächsten automatischen Start.", "Duplicates are being deleted. Start the run afterwards manually or at the next automatic start."));
            return;
        }
        CancelPending();
        ErrorText = "";
        StopRequested = false; // vom vorigen Lauf: Meldungen für neue Aufträge in der Startphase sonst „beim nächsten Lauf“
        _lastCancelled = false;
        _lastDiskFull = false;
        _endedWhileWaiting = false;
        _lastCounters = null;
        _queueLeft = 0;
        _passWindow = null;
        _waitingIdle = false;
        _autoPause.Reset();
        AutoPaused = false;
        var profile = (profileOverride ?? SelectedProfile)?.Clone();
        if (profile is null) { StartFailed(L.T("Kein Profil vorhanden.", "No profile available.")); return; }
        // Karte und Menü am Infobereich zeigen schon in der Startphase das Profil des neuen Laufs, nicht den alten Status.
        _startProfile = profile;
        _kind = kind; // schon im Start: Meldungen für neue Aufträge richten sich nach diesem Lauf, nicht nach dem vorigen
        StatusText = L.T("Bereite den Lauf vor …", "Preparing the run …");
        _activeFolders = folders?.Invoke(profile) ?? [profile.InputDir, profile.OutputDir];
        var tools = await _app.EnsureToolsAsync(encoder: needsEncoder ? profile.Encoder : null).WaitAsync(startCt);
        if (tools is null) { StartFailed(L.T("ffmpeg nicht gefunden. Auf der Seite \"ffmpeg\" den Ordner wählen.", "ffmpeg not found. Choose the folder on the \"ffmpeg\" page.")); return; }
        // Schon ab hier: „Zur Vorversion“ löscht sonst in der Startphase den Ordner dieses ffmpeg.
        RunningFfmpeg = tools.FfmpegPath;
        if (needsEncoder && !tools.HasEncoder(profile.Encoder))
        {
            StartFailed(L.T($"Dieses ffmpeg kennt den Encoder {FfmpegTools.EncoderName(profile.Encoder)} nicht. Profil oder ffmpeg prüfen.", $"This ffmpeg does not know the encoder {FfmpegTools.EncoderName(profile.Encoder)}. Check the profile or ffmpeg."));
            return;
        }
        if (needsInput && !await Io.DirExistsAsync(profile.InputDir, 8000).WaitAsync(startCt)) { StartFailed(L.T($"Quellordner nicht erreichbar: {profile.InputDir}", $"Source folder not reachable: {profile.InputDir}")); return; }
        if (needsEncoder)
        {
            StatusText = L.T("Prüfe den Encoder …", "Checking the encoder …");
            var (works, msg) = await TestEncoderAsync(profile, tools, startCt);
            startCt.ThrowIfCancellationRequested();
            if (!works)
            {
                StartFailed(L.T($"Der Encoder lässt sich mit diesem Profil nicht starten: {msg}", $"The encoder cannot be started with this profile: {msg}"));
                return;
            }
        }

        await SyncDataAsync(profile, startCt);
        startCt.ThrowIfCancellationRequested();
        ResetCounters();
        _kind = kind;
        SetCaptions(kind);
        _runProfile = profile;
        while (Slots.Count > slots) Slots.RemoveAt(Slots.Count - 1);
        while (Slots.Count < slots) Slots.Add(new SlotViewModel(Slots.Count));
        _runName = $"{title} · {profile.Name}";
        RunTitle = _runName;
        StatusText = L.T("Starte ...", "Starting ...");
        IsRunning = true;
        IsPaused = false;
        StopRequested = false;
        _runFfmpegVersion = tools.Version;
        var started = DateTime.UtcNow;
        string? error = null;
        try
        {
            // Im try: scheitert schon das, setzt finally IsRunning zurück (sonst bliebe der Lauf scheinbar aktiv).
            UpdateKeepAwake();
            RefreshTargetViews();
            _app.WriteLog($"=== {RunTitle} gestartet ({tools.FfmpegPath}, {profile.QualityText})");
            _work = Task.Run(() => work(profile, tools, cts.Token));
            await _work;
        }
        catch (OperationCanceledException)
        {
            _lastCancelled = true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            ErrorText = ex.Message;
            _app.WriteLog("FEHLER " + ex.Message);
        }
        finally
        {
            IsRunning = false;
            IsPaused = false;
            HasStage = false;
            // Kam für eine Datei kein „fertig“ mehr (Abbruch in ffprobe, ffmpeg startet nicht), stünde ihre Karte sonst bis zum nächsten Lauf da.
            foreach (var s in Slots) if (s.Busy) s.Finish();
            // Ohne die eben beendeten Dateien neu rechnen: sonst blieb ihr Anteil im Ring stehen.
            UpdateListPercent();
            ElapsedText = Fmt.Time((DateTime.UtcNow - started).TotalSeconds);
            _library = null;
            _verify = null;
            _cleanup = null;
            _test = null;
            if (_cts == cts) _cts = null;
            BannerText = "";
            AutoPaused = false;
            _autoPause.Reset();
            ActiveFraction = 0;
            _passWindow = null;
            _waitingIdle = false;
            try { FinishRun(error); }
            catch (Exception ex) { _app.WriteLog("FEHLER beim Abschluss des Laufs: " + ex.Message); }
            WriteOwnStatus();
            _betweenPasses = false;
            _runProfile = null;
            RunningFfmpeg = null;
            UpdateKeepAwake();
            RefreshTargetViews();
        }
        // Dauerbetrieb beim Warten ausgeschaltet: keine Aktion danach, Herunterfahren o. Ä. gehört zum Ende der Arbeit, nicht zum Abschalten des Wartens.
        if (afterRun && error is null && !_lastCancelled && !StopRequested && !_endedWhileWaiting) StartAfterRunAction();
    }

    /// <summary>Lauf konnte nicht starten: melden wie ein Fehler im Lauf (Hinweis, Karte am Infobereich) statt nur im Fenster.</summary>
    // Laufart vor dem Start: scheitert er, gehören die Zahlen weiter zum vorigen Lauf (Karte, Status beim Beenden).
    private RunKind _kindBeforeStart;

    private void StartFailed(string message)
    {
        if (Starting) _kind = _kindBeforeStart;
        ErrorText = message;
        // „Prüfe den Encoder …“ oder der Status des vorigen Laufs stünden sonst weiter da.
        StatusText = L.T("Bereit", "Ready");
        _app.WriteLog("Start nicht moeglich: " + message);
        Notify?.Invoke(L.T("Gimbo Konverter – Fehler", "Gimbo Converter – error"), message, true);
    }

    private void FinishRun(string? error)
    {
        var stopped = _lastCancelled || StopRequested;
        var c = _lastCounters;
        if (error is not null)
        {
            StatusText = L.T("Mit einem Fehler beendet, siehe Meldung.", "Ended with an error, see the message.");
            RunTitle = L.T("Fehler", "Error") + " · " + _runName;
        }
        else if (_endedWhileWaiting && !stopped)
        {
            // Der letzte Durchlauf ist schon mit „Durchlauf beendet“ gemeldet; seine Zahlen stehen noch da. Kein zweites „fertig“.
            StatusText = L.T("Dauerbetrieb ausgeschaltet, der Lauf ist beendet.", "Continuous mode switched off, the run has ended.");
            RunTitle = L.T("Beendet", "Ended") + " · " + _runName;
            _app.WriteLog($"=== Ende ({StatusText})");
            return;
        }
        else
        {
            // Angehalten mit Grund (Speicher voll, ffmpeg startet nicht): der Grund bleibt stehen.
            if (!_lastDiskFull && Halt(c) is null) StatusText = RunTexts.FinishStatus(_kind, stopped, _tally, c, _queueLeft);
            RunTitle = (stopped ? L.T("Angehalten", "Stopped") : L.T("Fertig", "Done")) + " · " + _runName;
        }
        var since = RunTexts.SinceStart(_tally);
        _app.WriteLog($"=== Ende ({StatusText}) {RunTexts.SummaryLine(_kind, _tally, c)}, gewonnen {RunTexts.Gain(_tally.GainBytes)}" + (since.Length > 0 ? " | " + since : ""));
        if (error is not null) Notify?.Invoke(L.T("Gimbo Konverter – Fehler", "Gimbo Converter – error"), error, true);
        else if (_lastDiskFull) Notify?.Invoke(L.T("Gimbo Konverter – Speicher voll", "Gimbo Converter – disk full"), StatusText, true);
        else if (Halt(c) is { } halt) Notify?.Invoke(L.T("Gimbo Konverter – angehalten", "Gimbo Converter – stopped"), halt, true);
        else if (_app.Settings.Notifications && !stopped)
        {
            var hint = _tally.Done == 0 ? RunTexts.FinishHint(_kind, false, _tally, c, _queueLeft).Trim() : "";
            var text = hint.Length > 0 ? hint : RunTexts.Summary(_kind, _tally, c) + (since.Length > 0 ? "\n" + since : "");
            Notify?.Invoke(L.T("Gimbo Konverter – fertig", "Gimbo Converter – done"), text, _tally.Errors > 0);
        }
    }

    private async Task<(bool Ok, string Message)> TestEncoderAsync(Profile profile, FfmpegTools tools, CancellationToken ct = default)
    {
        if (App.ScreenshotFolder is not null) return (true, "");
        var (ok, msg) = await tools.TestProfileAsync(profile, ct);
        if (!ok && profile.Encoder == EncoderKind.Nvenc && !profile.NvencLegacy && !ct.IsCancellationRequested)
        {
            profile.NvencLegacy = true;
            var (ok2, _) = await tools.TestProfileAsync(profile, ct);
            if (ok2)
            {
                await RememberNvencLegacyAsync(profile.Name, true);
                _app.WriteLog("NVENC ohne B-Frames (aeltere Grafikkarte): " + msg);
                return (true, "");
            }
            profile.NvencLegacy = false;
        }
        else if (ok && profile.Encoder == EncoderKind.Nvenc && profile.NvencLegacy)
        {
            var full = profile.Clone();
            full.NvencLegacy = false;
            if ((await tools.TestProfileAsync(full, ct)).Ok)
            {
                profile.NvencLegacy = false;
                await RememberNvencLegacyAsync(profile.Name, false);
            }
        }
        return (ok, msg);
    }

    private Task RememberNvencLegacyAsync(string profileName, bool legacy) => OnUiAsync(() =>
    {
        if (_app.Settings.FindProfile(profileName) is not { } stored || stored.NvencLegacy == legacy) return;
        stored.NvencLegacy = legacy;
        _app.Save();
    });

    private bool _lastCancelled;

    /// <summary>ffmpeg, mit dem der laufende Lauf arbeitet (auch über alle Durchläufe); ein ffmpeg-Update darf diesen Ordner nicht wegräumen.</summary>
    public string? RunningFfmpeg { get; private set; }
    private string _runName = "";
    private bool _lastDiskFull;

    // Zwischen zwei Durchläufen ist ein Anhalten schon als „nächster Versuch um …“ gemeldet; ein Stopp dann ist ein normaler Stopp.
    private string? Halt(RunCounters? c) => _betweenPasses ? null : c?.HaltText;
    private string? _runFfmpegVersion;

    private CancellationTokenSource? _pendingCts;

    /// <summary>Die Aktion nach dem Lauf (Herunterfahren, Standby …) wartet gerade: ein Update darf sie nicht abbrechen.</summary>
    public bool AfterRunPending => _pendingCts is not null;

    private string? OtherWork() =>
        _app.Convert.IsRunning ? L.T("das Konvertieren", "the conversion")
        : _app.Repair.IsRunning ? L.T("das Reparieren", "the repair")
        : _app.Rename.IsExecuting ? L.T("das Umbenennen", "the renaming")
        : _app.Library.IsBusy ? L.T("die Arbeit auf der Seite „Bibliothek“", "the work on the “Library” page")
        : _app.UpdateInProgress ? L.T("das Update", "the update")
        : null;

    private async void StartAfterRunAction()
    {
        // async void: eine Ausnahme hier beendete sonst das Programm (oder bliebe als Fehlerbox ohne Zusammenhang).
        try
        {
            await AfterRunActionAsync();
        }
        catch (Exception ex)
        {
            BannerText = "";
            BannerCancelable = false;
            ErrorText = L.T("Die Aktion nach dem Lauf ist fehlgeschlagen: ", "The action after the run failed: ") + ex.Message;
            _app.WriteLog("FEHLER bei der Aktion nach dem Lauf: " + ex.Message);
        }
    }

    private async Task AfterRunActionAsync()
    {
        var action = _app.Settings.AfterRun;
        if (action == AfterRunAction.Nothing || App.ScreenshotFolder is not null) return;
        static string What(AfterRunAction a) => a switch
        {
            AfterRunAction.Sleep => L.T("Energie sparen (Standby)", "Sleep"),
            AfterRunAction.Hibernate => L.T("Ruhezustand", "Hibernate"),
            AfterRunAction.Shutdown => L.T("Herunterfahren", "Shut down"),
            _ => L.T("Programm beenden", "Exit program"),
        };
        // Im Menü des Infobereichs umgestellt: „Nichts“ bricht ab, eine andere Aktion gilt ab sofort.
        bool Current()
        {
            action = _app.Settings.AfterRun;
            return action != AfterRunAction.Nothing;
        }
        var what = What(action);
        var cts = new CancellationTokenSource();
        _pendingCts = cts;
        var ct = cts.Token;
        BannerCancelable = true;
        UpdateKeepAwake(); // während der Wartezeit wach bleiben, sonst zählte sie nach dem Aufwecken am Morgen weiter
        // Geht der PC trotzdem schlafen (Deckel zu), nach dem Aufwecken nicht mitten in der Arbeit herunterfahren.
        var slept = false;
        void OnPower(object? s, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode != Microsoft.Win32.PowerModes.Suspend) return;
            slept = true;
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
        }
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;
        try
        {
            do
            {
                while (OtherWork() is { } other)
                {
                    if (!Current()) return;
                    what = What(action);
                    BannerText = L.T($"Fertig. {what} folgt, sobald {other} abgeschlossen ist.", $"Done. {what} follows once {other} has finished.");
                    await Task.Delay(5000, ct);
                }
                if (!Current()) return;
                what = What(action);
                // Immer zeigen (auch ohne Benachrichtigungen) und erst, wenn die 60 Sekunden wirklich beginnen: Standby kommt sonst ohne Vorwarnung.
                NotifyUrgent?.Invoke(App.Title, L.T($"Fertig. {what} in 60 Sekunden, im Programm abbrechbar.", $"Done. {what} in 60 seconds, can be cancelled in the program."));
                for (var s = 60; s > 0; s--)
                {
                    if (!Current()) return;
                    what = What(action);
                    BannerText = L.T($"Fertig. {what} in {s} Sekunden.", $"Done. {what} in {s} seconds.");
                    await Task.Delay(1000, ct);
                }
            }
            while (OtherWork() is not null);
        }
        catch (OperationCanceledException)
        {
            if (slept) _app.WriteLog("Nach dem Lauf: PC ging in den Standby, Aktion abgebrochen");
            return;
        }
        finally
        {
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
            BannerText = "";
            BannerCancelable = false;
            if (_pendingCts == cts) _pendingCts = null;
            cts.Dispose();
            UpdateKeepAwake();
        }
        if (!Current()) return;
        what = What(action);
        _app.WriteLog("Nach dem Lauf: " + what);
        var ok = action switch
        {
            AfterRunAction.Sleep => Power.Sleep(),
            AfterRunAction.Hibernate => Power.Hibernate(),
            AfterRunAction.Shutdown => await Task.Run(Power.Shutdown),
            _ => true,
        };
        if (action == AfterRunAction.CloseApp) (Application.Current as App)?.ExitApp();
        if (!ok)
        {
            // Z. B. Ruhezustand in Windows abgeschaltet: sonst glaubte man, der PC sei aus.
            ErrorText = L.T($"„{what}“ hat Windows abgelehnt (in Windows abgeschaltet?). Der PC läuft weiter.", $"Windows refused “{what}” (turned off in Windows?). The PC keeps running.");
            _app.WriteLog("Nach dem Lauf: " + what + " von Windows abgelehnt");
        }
    }

    private bool CanCancelPending() => BannerText.Length > 0 && BannerCancelable;

    [RelayCommand(CanExecute = nameof(CanCancelPending))]
    private void CancelPending()
    {
        if (_pendingCts is null) return;
        _pendingCts.Cancel();
        _pendingCts = null;
        StatusText = L.T("Aktion nach dem Lauf abgebrochen.", "Action after the run cancelled.");
    }

    private bool CanControl() => IsRunning;

    // Der Testmodus kennt kein "nach der laufenden Datei stoppen" (eine Datei, mehrere Proben).
    private bool CanStopAfterCurrent() => IsRunning && _kind != RunKind.Test;

    // Abbrechen geht auch in der Startphase (Quellordner, Encoder-Test, Abgleich).
    private bool CanCancel() => IsBusy;

    private IFileSkip? Skipper => _library as IFileSkip ?? _verify as IFileSkip ?? _cleanup;

    /// <summary>Nur diese Datei überspringen: sie wird abgebrochen (nichts verändert, kein Fehler) und der Lauf macht mit der nächsten weiter.</summary>
    [RelayCommand]
    private void SkipFile(SlotViewModel? slot)
    {
        if (slot is not { Busy: true, Skipping: false, Current: not null } || Skipper is not { } skipper) return;
        var number = slot.RunNumber;
        var name = Path.GetFileName(slot.CurrentName);
        var lost = slot.Fraction > 0.02 ? L.T($" Der bisherige Fortschritt ({Fmt.Percent(slot.Fraction)}) geht verloren.", $" The progress so far ({Fmt.Percent(slot.Fraction)}) is lost.") : "";
        if (!Dialog.Ask(L.T($"„{name}“ überspringen?{lost} Die Datei bleibt unverändert und kommt im nächsten Lauf wieder dran, der Lauf geht mit der nächsten Datei weiter.",
                             $"Skip “{name}”?{lost} The file stays unchanged and comes up again in the next run; the run carries on with the next file."))) return;
        // Nur die Datei, nach der gefragt wurde: während der Rückfrage kann sie fertig geworden und die nächste nachgerückt sein.
        if (!slot.Busy || !skipper.SkipFile(slot.Slot, number)) return;
        slot.Skipping = true;
        StatusText = L.T($"Überspringe {name} …", $"Skipping {name} …");
        _app.WriteLog("Von Hand uebersprungen: " + slot.CurrentName);
    }

    /// <summary>Nur die Prüfung der fertigen Datei überspringen: sie wird ungeprüft übernommen.</summary>
    [RelayCommand]
    private void SkipCheck(SlotViewModel? slot)
    {
        if (slot is not { Busy: true, CanSkipCheck: true, Current: not null } || _library is not { } run) return;
        var number = slot.RunNumber;
        var name = Path.GetFileName(slot.CurrentName);
        if (!Dialog.Ask(L.T($"Prüfung von „{name}“ überspringen? Die neue Datei wird auf eigene Gefahr ungeprüft übernommen und ersetzt auch eine schon vorhandene Zieldatei, ein Schaden darin bliebe unbemerkt. Das Original bleibt erhalten, und der Prüflauf unter „Werkzeuge“ kann die Prüfung nachholen.",
                             $"Skip the check of “{name}”? The new file is kept unchecked at your own risk and also replaces an existing target file, damage in it would go unnoticed. The original is kept, and the verification under “Tools” can catch up on the check."))) return;
        // Während der Rückfrage kann die Prüfung fertig geworden und die nächste Datei nachgerückt sein.
        if (!slot.Busy || slot.RunNumber != number || !run.SkipCheck(slot.Slot, number))
        {
            StatusText = L.T($"Prüfung war schon fertig: {name}", $"Check had already finished: {name}");
            return;
        }
        slot.CheckSkipped();
        // Eine einzeln angehaltene Datei läuft damit weiter.
        if (!IsPaused && slot.Paused)
        {
            slot.Paused = false;
            UpdateSummary();
        }
        StatusText = L.T($"Prüfung übersprungen: {name}", $"Check skipped: {name}");
        _app.WriteLog("Pruefung von Hand uebersprungen: " + slot.CurrentName);
    }

    /// <summary>Nur diese Datei anhalten oder fortsetzen. Läuft nur eine Datei, ist das dasselbe wie Pause für den ganzen Lauf.</summary>
    [RelayCommand]
    private void PauseFile(SlotViewModel? slot)
    {
        if (slot is not { Busy: true }) return;
        // Eine angehaltene Karte setzt immer fort: steht der ganze Lauf, über „Fortsetzen“, ist nur diese Datei angehalten, nur sie.
        if (slot.Paused)
        {
            if (IsPaused)
            {
                if (PauseCommand.CanExecute(null)) PauseCommand.Execute(null);
            }
            else
            {
                // Lauf steht nicht: hält die Bibliothek die Datei nicht (mehr) an, war die Anzeige nur veraltet.
                _library?.ResumeFile(slot.Slot);
                slot.Paused = false;
                UpdateSummary();
            }
            return;
        }
        if (_library is null || Slots.Count(x => x.Busy) <= 1)
        {
            if (PauseCommand.CanExecute(null)) PauseCommand.Execute(null);
            return;
        }
        if (_library.PauseFile(slot.Slot))
        {
            slot.Paused = true;
            UpdateSummary();
            StatusText = L.T($"{Path.GetFileName(slot.CurrentName)} angehalten, die anderen Dateien laufen weiter.", $"{Path.GetFileName(slot.CurrentName)} paused, the other files carry on.");
        }
    }

    partial void OnIsPausedChanged(bool value)
    {
        foreach (var s in Slots) s.Paused = value && s.Busy;
        if (IsRunning) UpdateSummary();
        else UpdateWorking();
    }

    private bool PauseWork() => (_library?.Pause() ?? false) | (_verify?.Pause() ?? false) | (_test?.Pause() ?? false) | (_cleanup?.Pause() ?? false);

    private bool ResumeWork(bool keepFilePauses = false) => (_library?.Resume(keepFilePauses) ?? false) | (_verify?.Resume() ?? false) | (_test?.Resume() ?? false) | (_cleanup?.Resume() ?? false);

    [RelayCommand(CanExecute = nameof(CanControl))]
    private void Pause()
    {
        if (IsPaused)
        {
            if (ResumeWork() | (_library is not null))
            {
                _autoPause.UserToggled();
                AutoPaused = false;
                IsPaused = false;
                StatusText = L.T("Fortgesetzt.", "Resumed.");
            }
        }
        else if (PauseWork())
        {
            _autoPause.UserToggled();
            IsPaused = true;
            StatusText = L.T("Pausiert - ffmpeg ist angehalten, keine neue Datei beginnt.", "Paused - ffmpeg is suspended, no new file starts.");
        }
        else
        {
            StatusText = L.T("Pause ist nur während des Kodierens oder Prüfens möglich.", "Pause is only possible while encoding or verifying.");
        }
    }

    [RelayCommand(CanExecute = nameof(CanStopAfterCurrent))]
    private void StopAfterCurrent()
    {
        StopRequested = true;
        if (_library is not null) _library.StopAfterCurrent = true;
        if (_verify is not null) _verify.StopAfterCurrent = true;
        if (_cleanup is not null) _cleanup.StopAfterCurrent = true;
        StatusText = Slots.Count > 1 ? L.T("Hält nach den aktuellen Dateien an.", "Stops after the current files.") : L.T("Hält nach der aktuellen Datei an.", "Stops after the current file.");
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        if (IsPaused) Pause();
        // Im Hintergrund: sonst liefen wartende Fortsetzungen des Laufs (NAS-Zugriffe, Abschluss) auf dem UI-Thread.
        _ = _cts?.CancelAsync();
        _lastCancelled = true;
        StatusText = L.T("Wird abgebrochen ...", "Cancelling ...");
    }

    private Task? _work;

    public void CancelNow()
    {
        if (IsPaused) Pause();
        // Wie Cancel(): sonst gälte ein zwischen zwei Durchläufen abgebrochener Dauerbetrieb als normal fertig („fertig“-Hinweis, Aktion danach), sobald der Abschluss nachläuft.
        if (_cts is not null) _lastCancelled = true;
        try { _cts?.Cancel(); } catch { }
    }

    public void CancelAndWait(TimeSpan wait)
    {
        CancelNow();
        try { _work?.Wait(wait); } catch { }
        // Die Ablage des Laufs zählt, nicht ein während des Laufs geänderter Schalter.
        if (!FilmKonverter.Core.Library.DataStore.Share || !_app.Settings.ShareStatus || App.ScreenshotFolder is not null || StatusTarget is not { } target) return;
        var idle = BuildStatus(running: false, L.T("Programm beendet.", "Program closed."));
        var number = Interlocked.Increment(ref _statusNumber);
        try
        {
            Task.Run(() =>
            {
                lock (_statusWriteLock)
                    if (StatusBoard.Write(target, idle)) _lastWritten = number;
            }).Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
        }
    }

    private readonly AutoPauseState _autoPause = new();

    private void OnTimer()
    {
        if (App.ScreenshotFolder is not null) return;
        foreach (var s in Slots) s.Tick();
        // Geänderte Einstellungen wirken im laufenden Durchlauf, nicht erst im nächsten (der kann Wochen dauern).
        if (_library is { } lib)
        {
            if (_kind == RunKind.Library) lib.Window = _passWindow = _app.Window;
            lib.Priority = _app.FfmpegPriority;
        }
        CheckAutoPause();
        UpdateKeepAwake();
        // Netzzugriffe sparsam: dicht nur, solange eine Datei läuft und jemand zusieht, sonst ein Lebenszeichen pro Minute (bei anderen PCs 2 min frisch); Zustandsänderungen schreiben sofort.
        var shown = Application.Current?.MainWindow is MainWindow { IsShownToUser: true };
        var working = Slots.Any(x => x.Busy);
        if (IsRunning && Now - _lastStatusWrite >= (working ? 5_000 : 60_000)) WriteOwnStatus();
        if (!SameTarget(StatusTarget, _shownTarget)) { RefreshTargetViews(); return; }
        if (Now - _lastPeerRead >= (!shown ? 60_000 : IsRunning && working ? 10_000 : 30_000)) ReadPeers();
        if (Now - _lastQueueRead >= (shown ? 10_000 : 30_000)) ReadQueue();
        if (Now - _lastSpaceCheck >= 600_000) CheckSpace();
    }

    private void CheckAutoPause()
    {
        var s = _app.Settings;
        var conv = _app.Convert;
        var enabled = s.PauseWhenFullscreen || s.PauseWhenUserActive;
        var reason = enabled && (IsRunning || conv.IsRunning || _app.Repair.IsRunning)
            ? UserPresence.BusyReason(s.PauseWhenFullscreen, s.PauseWhenUserActive, s.UserIdleMinutes, s.FullscreenIgnore)
            : null;
        // Nur für die Wartezeit vor dem Fortsetzen: unabhängig von der Uhr, die gestellt werden kann.
        var now = new DateTime(Now * TimeSpan.TicksPerMillisecond);
        switch (_autoPause.Decide(enabled, IsRunning, IsPaused, reason is not null, now))
        {
            case AutoPauseAction.Pause:
                if (PauseWork())
                {
                    _autoPause.MarkPaused();
                    IsPaused = true;
                    AutoPaused = true;
                    StatusText = L.T($"Automatisch pausiert: {reason}. Geht danach von selbst weiter.", $"Paused automatically: {reason}. Continues on its own afterwards.");
                    _app.WriteLog(StatusText);
                }
                break;
            case AutoPauseAction.Resume:
                // Was der User einzeln angehalten hat, bleibt angehalten: die automatische Pause hat es nicht ausgelöst.
                ResumeWork(keepFilePauses: true);
                _autoPause.MarkResumed();
                IsPaused = false;
                AutoPaused = false;
                if (_library is { } lib)
                {
                    foreach (var card in Slots) card.Paused = card.Busy && lib.IsFilePaused(card.Slot);
                    UpdateSummary();
                }
                StatusText = L.T("Automatische Pause beendet, es geht weiter.", "Automatic pause ended, continuing.");
                _app.WriteLog(StatusText);
                break;
        }
        conv.AutoPauseTick(enabled, reason, now);
        _app.Repair.AutoPauseTick(enabled, reason, now);
    }

    private bool _awake;

    public void UpdateKeepAwake()
    {
        if (App.ScreenshotFolder is not null) return;
        var windowClosed = _passWindow is { } w && !w.IsOpen(DateTime.Now);
        var want = _app.Settings.PreventSleep
                   && (RunPolicy.NeedsAwake(IsRunning, Slots.Any(x => x.Busy), windowClosed, _waitingIdle) || _app.Convert.IsRunning || _app.Repair.IsRunning)
                   || _pendingCts is not null;
        if (want == _awake) return;
        _awake = want;
        Power.KeepAwake(want);
    }

    private string? StatusTarget => (_runProfile ?? SelectedProfile)?.OutputDir is { Length: > 0 } o ? o : null;

    private static bool SameTarget(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private PeerStatus BuildStatus(bool running, string idleNote) => new()
    {
        Machine = FileLock.ComputerName,
        UpdatedUtc = DateTime.UtcNow,
        State = !running ? PeerState.Idle
            : TrayState.PhaseOf(true, true, IsPaused, Slots.Count(x => x.Busy), Slots.Count(x => x.Busy && x.Paused)) switch
            {
                TrayPhase.Paused => PeerState.Paused,
                TrayPhase.Running => PeerState.Running,
                _ => PeerState.Waiting,
            },
        Profile = _runProfile?.Name ?? "",
        Note = !running ? idleNote : AutoPaused ? StatusText : BannerText,
        Done = Done,
        Total = Total,
        Encoded = _kind is RunKind.Library or RunKind.Queue ? _tally.TotalNew : 0,
        Errors = CountErrors,
        GainBytes = _kind is RunKind.Library or RunKind.Queue ? _tally.TotalGainBytes : 0,
        Version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "",
        Ffmpeg = (IsRunning ? _runFfmpegVersion : null) ?? _app.Tools?.Version ?? "",
        Files = running ? Slots.Where(x => x.Busy).Select(x => x.ToPeer()).ToList() : [],
    };

    private void WriteOwnStatus()
    {
        if (!FilmKonverter.Core.Library.DataStore.Share || !_app.Settings.ShareStatus || App.ScreenshotFolder is not null) return;
        var target = StatusTarget;
        if (target is null) return;
        _lastStatusWrite = Now;
        var status = BuildStatus(IsRunning, StatusText);
        Interlocked.Exchange(ref _pendingStatus, new PendingStatus(target, status, Interlocked.Increment(ref _statusNumber)));
        if (!_statusBusy.TryEnter()) return;
        _ = Task.Run(() =>
        {
            while (true)
            {
                while (Interlocked.Exchange(ref _pendingStatus, null) is { } next)
                {
                    lock (_statusWriteLock)
                    {
                        if (next.Number < _lastWritten) continue;
                        if (StatusBoard.Write(next.Target, next.Status)) _lastWritten = next.Number;
                    }
                }
                _statusBusy.Exit();
                if (Volatile.Read(ref _pendingStatus) is null || !_statusBusy.TryEnter()) return;
            }
        });
    }

    private sealed record PendingStatus(string Target, PeerStatus Status, long Number);
    private PendingStatus? _pendingStatus;
    private readonly BusyFlag _statusBusy = new(), _queueBusy = new(), _spaceBusy = new(), _peersBusy = new();

    private static readonly object _statusWriteLock = new();
    private static long _statusNumber, _lastWritten;

    private string? _shownTarget;

    public void RefreshTargetViews()
    {
        if (App.ScreenshotFolder is not null) return;
        var target = StatusTarget;
        if (!SameTarget(target, _shownTarget))
        {
            _shownTarget = target;
            ShowQueue(null, []);
            Peers.Clear();
            HasPeers = false;
            FfmpegNotice = "";
            SpaceWarning = "";
        }
        ReadQueue();
        ReadPeers();
        CheckSpace();
    }

    private string? _queueTarget;

    public void ReadQueue()
    {
        _lastQueueRead = Now;
        if (App.ScreenshotFolder is not null) return;
        var target = StatusTarget;
        if (target is null) { ShowQueue(null, []); return; }
        _queueBusy.Run(() =>
        {
            var ok = WorkQueue.TryRead(target, out var list);
            Ui(() =>
            {
                if (!SameTarget(target, StatusTarget)) return;
                if (ok || !SameTarget(target, _queueTarget)) ShowQueue(target, list);
            });
        });
    }

    private void ShowQueue(string? target, List<QueueEntry> list)
    {
        var exts = QueueExtensions();
        var items = list.Select(e => new QueueItem(e, e.Name, QueueDetail(e.AddedBy, e.AddedUtc.ToLocalTime()), target ?? "", e.LooksLikeFile(exts))).ToList();
        // Unverändert (der Normalfall alle 10 s): Liste stehen lassen statt alle Einträge neu aufzubauen.
        var same = SameTarget(target, _queueTarget) && Queue.Count == items.Count
            && Queue.Zip(items).All(z => z.First.Entry.Id == z.Second.Entry.Id && z.First.Name == z.Second.Name && z.First.Detail == z.Second.Detail
                                         && z.First.Target == z.Second.Target && z.First.IsFile == z.Second.IsFile);
        _queueTarget = target;
        if (!same)
        {
            Queue.Clear();
            foreach (var i in items) Queue.Add(i);
        }
        HasQueue = Queue.Count > 0;
    }

    private List<string> QueueExtensions() =>
        [.. ((_runProfile ?? SelectedProfile)?.Extensions ?? []).Concat(Profile.DefaultExtensions)];

    private static string QueueDetail(string addedBy, DateTime added) =>
        L.T($"von {addedBy} · {added:dd.MM. HH:mm}", $"by {addedBy} · {added:g}");

    private async Task ChangeQueueAsync(string? target, Func<string, bool> change)
    {
        if (string.IsNullOrEmpty(target)) return;
        if (!await Task.Run(() => change(target)))
            ErrorText = L.T("Die Warteschlange im Zielordner ist gerade nicht erreichbar.", "The queue in the target folder is not reachable right now.");
        ReadQueue();
    }

    [RelayCommand]
    private Task QueueUp(QueueItem? item) => item is null ? Task.CompletedTask : ChangeQueueAsync(item.Target, t => WorkQueue.Move(t, item.Entry.Id, -1));

    [RelayCommand]
    private Task QueueDown(QueueItem? item) => item is null ? Task.CompletedTask : ChangeQueueAsync(item.Target, t => WorkQueue.Move(t, item.Entry.Id, 1));

    [RelayCommand]
    private Task QueueRemove(QueueItem? item) => item is null ? Task.CompletedTask : ChangeQueueAsync(item.Target, t => WorkQueue.Remove(t, item.Entry.Id));

    [RelayCommand]
    private Task QueueClear()
    {
        var target = _queueTarget;
        if (string.IsNullOrEmpty(target)) return Task.CompletedTask;
        var ok = Dialog.Ask(L.T($"Die Warteschlange im Zielordner {target} gilt für alle PCs, die dorthin arbeiten. Wirklich alle Einträge entfernen?",
                $"The queue in the target folder {target} applies to all PCs working into it. Really remove all entries?"), defaultNo: true);
        return ok ? ChangeQueueAsync(target, WorkQueue.Clear) : Task.CompletedTask;
    }

    public void CheckSpace()
    {
        _lastSpaceCheck = Now;
        var p = _runProfile ?? SelectedProfile;
        if (p is null || App.ScreenshotFolder is not null) return;
        if (!_app.Snapshots.TryGetValue(p.Name, out var snap) || !string.Equals(snap.OutputDir, p.OutputDir, StringComparison.OrdinalIgnoreCase))
        {
            SpaceWarning = "";
            return;
        }
        var reserve = Math.Max(0, p.MinFreeSpaceGb) * 1024L * 1024L * 1024L;
        var target = p.OutputDir;
        _spaceBusy.Run(() =>
        {
            var free = Native.FreeBytes(target);
            // Nur was seit der Analyse geschrieben wurde (ältere Protokolle werden gar nicht erst geöffnet).
            var warn = SpaceForecast.Evaluate(snap, free, reserve, StatsLog.ReadAll([target], after: snap.CreatedUtc)) is { Warn: true } v ? v.Text : "";
            Ui(() =>
            {
                if (SameTarget(target, StatusTarget)) SpaceWarning = warn;
            });
        });
    }

    private async Task SyncDataAsync(Profile profile, CancellationToken ct)
    {
        if (App.ScreenshotFolder is not null || string.IsNullOrWhiteSpace(profile.OutputDir)) return;
        Core.Library.DataStore.Link(profile.OutputDir, profile.InputDir);
        // Abbrechbar: ein hängendes NAS hielte „Abbrechen“ sonst minutenlang auf. Der Abgleich selbst läuft im Hintergrund zu Ende.
        var (r, state) = await Task.Run(() => (Core.Library.DataStore.Sync(profile.OutputDir), Core.Library.DataStore.State(profile.OutputDir))).WaitAsync(ct);
        if (r.Imported > 0) _app.WriteLog($"Listen frueherer Versionen aus dem Zielordner uebernommen: {r.Imported} Dateien");
        if (r.Restored) _app.WriteLog($"Gemeinsamer Ordner war leer: {r.MarksRestored} Vermerke und {r.LogsRestored} Protokolle aus der Sicherung zurueckgespielt");
        if (state == Core.Library.SharingState.NotWritable)
            _app.WriteLog("Quellordner nicht beschreibbar oder nicht erreichbar: Listen bleiben vorerst auf diesem PC, keine Abstimmung mit anderen PCs");
    }

    public void ReadPeers()
    {
        _lastPeerRead = Now;
        var target = StatusTarget;
        if (target is null || App.ScreenshotFolder is not null) return;
        _peersBusy.Run(() =>
        {
            var list = StatusBoard.ReadOthers(target, FileLock.ComputerName);
            Ui(() =>
            {
                if (SameTarget(target, StatusTarget)) ShowPeers(list);
            });
        });
    }

    private void ShowPeers(List<PeerStatus> list)
    {
        var items = new List<PeerItem>();
        var now = DateTime.UtcNow;
        foreach (var p in list.Where(p => p.IsWorthShowing(now)))
        {
            var fresh = p.IsFresh(now);
            var active = p.IsActive(now);
            var at = p.UpdatedUtc.ToLocalTime();
            var head = p.State switch
            {
                PeerState.Idle => L.T($"beendet um {at:HH:mm}", $"finished at {at:HH:mm}"),
                _ when !fresh => L.T($"keine Meldung seit {at:HH:mm}", $"no update since {at:HH:mm}"),
                PeerState.Running => L.T($"arbeitet · {p.Profile}", $"working · {p.Profile}"),
                PeerState.Paused => L.T("pausiert", "paused"),
                _ => L.T("wartet", "waiting"),
            };
            var parts = new List<string>();
            if (p.Total > 0) parts.Add($"{p.Done.ToString("N0", Fmt.De)} / {RunTexts.Files(p.Total)}");
            // Geschütztes Leerzeichen vor % und GB/MB: bricht die Zeile um, bleiben Zahl und Einheit zusammen (wie in SpaceForecast).
            var gain = Fmt.Size(p.GainBytes).Replace(' ', '\u00A0');
            if (p.Encoded > 0) parts.Add(L.T($"{p.Encoded.ToString("N0", Fmt.De)} komprimiert, {gain} gewonnen", $"{p.Encoded.ToString("N0", Fmt.De)} compressed, {gain} saved"));
            foreach (var f in active ? p.Files : [])
                parts.Add($"{Path.GetFileName(f.Name)} {f.Percent.ToString("0", Fmt.De)}\u00A0%" + (f.EtaSeconds > 0 ? " · " + RunTexts.Eta(f.EtaSeconds) : ""));
            if (parts.Count == 0 && p.Note.Length > 0) parts.Add(p.Note);
            items.Add(new PeerItem(p.Machine, head, string.Join("\n", parts), active, fresh));
        }
        if (!Peers.SequenceEqual(items))
        {
            Peers.Clear();
            foreach (var i in items) Peers.Add(i);
        }
        HasPeers = Peers.Count > 0;
        var own = (IsRunning ? _runFfmpegVersion : null) ?? _app.Tools?.Version ?? "";
        FfmpegNotice = StatusBoard.FfmpegNotice(StatusBoard.FfmpegMismatches(list, own, now), own);
    }

    public void FillDemo()
    {
        const long gb = 1024L * 1024 * 1024;
        var day = new DateTime(2026, 11, 13);
        RunTitle = L.T("Komprimieren · NVIDIA", "Compressing · NVIDIA");
        IsRunning = true;
        StatusText = L.T("2 Dateien gleichzeitig in Arbeit.", "2 files in progress at once.");
        Total = 618; Done = 182; ListPercent = Done * 100d / Total;
        CountNew = 57; CountOk = 91; CountSkipped = 22; CountOther = 11; CountErrors = 1;
        GainText = Fmt.Size(83.71 * gb);
        while (Slots.Count < 2) Slots.Add(new SlotViewModel(Slots.Count));
        var a = Slots[0];
        a.Start(new FileStart(183, 618, DemoText.T(@"Serie C\Staffel 1\Serie.C.S01E02.GERMAN.DL.HDR.2160p.WEB.h265.mkv"), "", 2_600_000_000, 60));
        a.Lines.Add(new LineItem(L.T("Quelle", "Source"), L.T("HEVC · 3840×2160 (2160p) · 10 Bit · HDR10 (PQ) · 23,976 fps · 00:48:17 · 2,42 GB", "HEVC · 3840×2160 (2160p) · 10 Bit · HDR10 (PQ) · 23.976 fps · 00:48:17 · 2.42 GB"), LineKind.Info));
        a.Lines.Add(new LineItem(L.T("Datenrate", "Bitrate"), L.T("Video 6,4 Mbit/s · gesamt 7,2 Mbit/s", "video 6.4 Mbit/s · total 7.2 Mbit/s"), LineKind.Dim));
        a.Lines.Add(new LineItem(L.T("Ziel", "Target"), L.T("HEVC main10 · 10 Bit · NVENC CQ 27 · 3840×2160 → 1920×1080", "HEVC main10 · 10 Bit · NVENC CQ 27 · 3840×2160 → 1920×1080"), LineKind.Info));
        a.Lines.Add(new LineItem(L.T("Ton", "Audio"), L.T("Deutsch E-AC3 5.1 | Englisch E-AC3 5.1 · unverändert", "German E-AC3 5.1 | English E-AC3 5.1 · unchanged"), LineKind.Dim));
        a.Lines.Add(new LineItem(L.T("Untertitel", "Subtitles"), L.T("Deutsch SRT (erzwungen) | Deutsch SRT | Englisch SRT · unverändert", "German SRT (forced) | German SRT | English SRT · unchanged"), LineKind.Dim));
        a.Progress("Encoding", new ProgressInfo(0.384, 1113, 2897, 93, 3.89, 393_000_000, 2820, 286, 457, 1_022_000_000, false));
        a.CanSkip = a.CanPause = true;
        a.StartedAgo(TimeSpan.FromSeconds(291));
        var b = Slots[1];
        b.Start(new FileStart(184, 618, DemoText.T(@"Serie A\Staffel 3\Serie.A.S03E01.German.DL.1080p.BluRay.x264.mkv"), "", 4_100_000_000, 60));
        b.Lines.Add(new LineItem(L.T("Quelle", "Source"), L.T("H.264 · 1920×1080 (1080p) · 8 Bit · 23,976 fps · 00:47:02 · 3,82 GB", "H.264 · 1920×1080 (1080p) · 8 Bit · 23.976 fps · 00:47:02 · 3.82 GB"), LineKind.Info));
        b.Lines.Add(new LineItem(L.T("Datenrate", "Bitrate"), L.T("Video 9,7 Mbit/s · gesamt 11,6 Mbit/s", "video 9.7 Mbit/s · total 11.6 Mbit/s"), LineKind.Dim));
        b.Lines.Add(new LineItem(L.T("Ziel", "Target"), L.T("HEVC main · 8 Bit · NVENC CQ 27 · 1920×1080, Größe bleibt", "HEVC main · 8 Bit · NVENC CQ 27 · 1920×1080, size kept"), LineKind.Info));
        b.Lines.Add(new LineItem(L.T("Ton", "Audio"), L.T("Deutsch DTS-HD MA 5.1 → E-AC3 5.1 640k (Standard) | Englisch AC3 5.1 kopiert", "German DTS-HD MA 5.1 → E-AC3 5.1 640k (default) | English AC3 5.1 copied"), LineKind.Info));
        b.Lines.Add(new LineItem(L.T("Untertitel", "Subtitles"), L.T("12 Spuren: Deutsch, Englisch, Französisch, Spanisch (1 erzwungen) · unverändert", "12 tracks: German, English, French, Spanish (1 forced) · unchanged"), LineKind.Dim));
        b.Progress("Encoding", new ProgressInfo(0.712, 2009, 2822, 141, 5.88, 610_000_000, 2430, 341, 138, 857_000_000, false));
        b.CanSkip = b.CanPause = true;
        b.StartedAgo(TimeSpan.FromSeconds(348));
        Queue.Clear();
        Queue.Add(new QueueItem(new QueueEntry { Relative = DemoText.T(@"Serie F") }, DemoText.T("Serie F"), QueueDetail("PC-1", day.AddHours(8).AddMinutes(12))));
        Queue.Add(new QueueItem(new QueueEntry { Relative = DemoText.T(@"Serie G\Staffel 2") }, DemoText.T(@"Serie G\Staffel 2"), QueueDetail("PC-2", day.AddHours(8).AddMinutes(40))));
        var episode = DemoText.T(@"Serie H\Staffel 1\Serie.H.S01E04.German.DL.1080p.WEB.h264.mkv");
        Queue.Add(new QueueItem(new QueueEntry { Relative = episode }, episode, QueueDetail("PC-1", day.AddHours(9).AddMinutes(5)), IsFile: true));
        HasQueue = true;
        SpaceWarning = SpaceForecast.Evaluate(
            new AnalysisSnapshot { Profile = "NVIDIA", CreatedUtc = day.AddDays(-1).AddHours(12).ToUniversalTime(), OpenFiles = 448, EstimatedOutputBytes = (long)(300.21 * gb) },
            252 * gb, 50 * gb, []).Text;
        ShowPeers(
        [
            new PeerStatus
            {
                Machine = "PC-2", UpdatedUtc = DateTime.UtcNow, State = PeerState.Running, Profile = "AMD", Done = 311, Total = 618,
                Encoded = 91, GainBytes = (long)(133.31 * gb),
                Files = [new PeerFile { Name = DemoText.T(@"Serie D\Staffel 2\Serie.D.S02E07.German.DL.720p.mkv"), Percent = 54, EtaSeconds = 680 }],
            },
        ]);
        History.Clear();
        var t = day.AddHours(14).AddMinutes(32);
        void Add(DateTime time, Outcome outcome, string name, string message) => History.Add(new HistoryItem(time, new FileEnd(outcome, message).Badge, outcome, name, message));
        History.Add(new HistoryItem(t, new FileEnd(Outcome.Encoded, "").Badge, Outcome.Encoded, DemoText.T(@"Serie C\Staffel 1\Serie.C.S01E01.GERMAN.DL.HDR.2160p.WEB.h265.mkv"),
            HistoryItem.Result(Outcome.Encoded, 2_710_000_000, 1_650_000_000, "x").Text));
        Add(t.AddMinutes(-14), Outcome.AlreadyOk, DemoText.T(@"Serie C\Staffel 8\Serie C.S08E12.German.DL.1080p.BluRay.x264.mkv"), L.T("Vorhandene Datei erfüllt die Vorgaben.", "Existing file meets the requirements."));
        Add(t.AddMinutes(-14), Outcome.OtherPc, DemoText.T(@"Serie C\Staffel 8\Serie C.S08E11.German.DL.1080p.BluRay.x264.mkv"), L.T("bei PC-2 in Arbeit", "in progress on PC-2"));
        Add(t.AddMinutes(-15), Outcome.Skipped, DemoText.T(@"Serie C\Staffel 8\Serie C.S08E10.German.DL.1080p.AMZN.WEB.H265.mkv"), L.T("Früh abgebrochen. Wäre nicht klein genug geworden.", "Aborted early. Would not be small enough."));
        var replaced = HistoryItem.Result(Outcome.Replaced, 0, 412_000_000, DemoText.T(@"Serie A\Staffel 2\Serie.A.S02E09.Der.Anruf.German.DL.AC3.5.1.1080p.Bluray.x264-iND.mkv"));
        History.Add(new HistoryItem(t.AddMinutes(-21), new FileEnd(Outcome.Replaced, "").Badge, Outcome.Replaced, DemoText.T(@"Serie A\Staffel 2\Serie.A.S02E09.Der.Anruf.German.DL.AC3.5.1.1080p.Bluray.x264-iND.mkv"), replaced.Text, replaced.Tip));
        Add(t.AddMinutes(-35), Outcome.Error, DemoText.T(@"Serie D\Staffel 1\Serie.D.S01E04.German.DL.720p.mkv"), L.T("Prüfung: Datei ist beschädigt (Fehler beim Dekodieren).", "Check: file is damaged (decoding errors)."));
        UpdateShares();
        UpdateSummary();
        RefreshWelcome();
    }

    /// <summary>Nur Screenshot-Modus: Startseite ohne Lauf (Begrüßung) mit Beispielzahlen. Danach FillDemo für den Lauf.</summary>
    public void FillWelcomeDemo()
    {
        IsRunning = false;
        foreach (var sl in Slots) sl.Reset();
        while (Slots.Count > 1) Slots.RemoveAt(Slots.Count - 1);
        History.Clear();
        Queue.Clear();
        HasQueue = false;
        Peers.Clear();
        HasPeers = false;
        SpaceWarning = "";
        Total = 0; Done = 0; ListPercent = 0;
        CountNew = CountOk = CountSkipped = CountOther = CountErrors = 0;
        RunTitle = L.T("Bereit", "Ready");
        StatusText = L.T("Profil wählen und Start drücken.", "Choose a profile and press Start.");
        RefreshWelcome();
        TotalSavedText = Fmt.Size(1.62 * 1024 * 1024 * 1024 * 1024);
        TotalFilesText = 3184.ToString("N0", Fmt.De);
        LastRunText = new DateTime(2026, 11, 13, 22, 47, 0).ToString(L.German ? "dd.MM.yyyy, HH:mm" : "g", L.Culture);
    }

    private void ResetCounters()
    {
        foreach (var sl in Slots) sl.Reset();
        _tally.Reset();
        _doneBase = 0;
        Total = 0;
        ShowTally();
        ElapsedText = "";
        CurrentName = "";
        CurrentPosition = "";
        HasStage = false;
    }

    private void ShowTally()
    {
        Done = _tally.Done;
        CountNew = _tally.New;
        CountOk = _tally.Ok;
        CountSkipped = _tally.Skipped;
        CountOther = _tally.Other;
        CountErrors = _tally.Errors;
        GainText = RunTexts.Gain(_tally.GainBytes);
        UpdateListPercent();
        SinceStartText = RunTexts.PassNote(_tally);
        UpdateShares();
    }

    private static void Ui(Action a)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) a();
        else d.BeginInvoke(a);
    }

    private static Task OnUiAsync(Action a)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess())
        {
            a();
            return Task.CompletedTask;
        }
        return d.InvokeAsync(a).Task;
    }

    private static Task<T> OnUiAsync<T>(Func<T> f)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) return Task.FromResult(f());
        return d.InvokeAsync(f).Task;
    }

    public void Status(string text) => Ui(() =>
    {
        StatusText = text;
        _app.WriteLog(text);
    });

    public void ScanStarted(string folder) => Ui(() => StatusText = _kind == RunKind.Queue
        ? L.T("Lese die Warteschlange ...", "Reading the queue ...")
        : L.T($"Suche Videodateien in {folder} ...", $"Searching for video files in {folder} ..."));

    public void ScanDone(int total) => Ui(() =>
    {
        Total = _doneBase + total;
        if (_kind == RunKind.Queue) StatusText = L.T("Arbeite die Warteschlange ab ...", "Working through the queue ...");
        else StatusText = L.T($"{RunTexts.Files(total)} gefunden.", $"{RunTexts.Files(total)} found.");
    });

    private SlotViewModel SlotFor(int slot)
    {
        while (Slots.Count <= slot) Slots.Add(new SlotViewModel(Slots.Count));
        return Slots[slot];
    }

    public void FileStarted(FileStart start) => Ui(() =>
    {
        if (_doneBase + start.Total > Total) Total = _doneBase + start.Total;
        var slotVm = SlotFor(start.Slot);
        slotVm.Start(_doneBase > 0 ? start with { Number = _doneBase + start.Number, Total = Total } : start, start.Number);
        slotVm.CanSkip = Skipper is not null;
        slotVm.CanPause = _library is not null || _verify is not null || _cleanup is not null || _test is not null;
        slotVm.Paused = IsPaused;
        StatusText = Slots.Count(x => x.Busy) > 1
            ? L.T($"{Slots.Count(x => x.Busy)} Dateien gleichzeitig in Arbeit.", $"{Slots.Count(x => x.Busy)} files in progress at once.")
            : start.FullPath;
        if (AutoPaused) StatusText = L.T("Automatisch pausiert.", "Paused automatically.");
        UpdateSummary();
        UpdateKeepAwake();
    });

    public void Line(InfoLine line) => Line(0, line);

    public void Line(int slot, InfoLine line) => Ui(() => SlotFor(slot).Lines.Add(new LineItem(line.Label, line.Text, line.Kind)));

    public void Progress(string stage, ProgressInfo pi) => Progress(0, stage, pi);

    public void Progress(int slot, string stage, ProgressInfo pi) => Ui(() =>
    {
        if (!IsRunning) return;
        SlotFor(slot).Progress(stage, pi, _kind);
        UpdateSummary();
    });

    public void CheckEnded(int slot) => Ui(() => SlotFor(slot).CanSkipCheck = false);

    // Fortschritt der ganzen Liste mit dem Anteil der laufenden Dateien: nur fertige zu zählen ließ eine einzelne Datei bis zum Schluss auf 0 % stehen.
    private void UpdateListPercent() =>
        ListPercent = RunTexts.ListPercent(Done, Slots.Where(x => x.Busy).Sum(x => x.Fraction), Total);

    private void UpdateSummary()
    {
        var busy = Slots.Where(x => x.Busy).ToList();
        if (busy.Count <= 1)
        {
            var one = busy.FirstOrDefault() ?? Slots[0];
            CurrentName = one.CurrentName;
            CurrentPosition = one.CurrentPosition;
            StageName = one.StageName;
            PercentText = one.PercentText;
            HasStage = one.HasStage;
            StagePercent = one.StagePercent;
        }
        else
        {
            CurrentName = string.Join(" | ", busy.Select(x => Path.GetFileName(x.CurrentName)));
            CurrentPosition = L.T($"{DoneText} erledigt, {busy.Count} gleichzeitig", $"{DoneText} done, {busy.Count} at once");
            StageName = busy[0].StageName;
            PercentText = string.Join(" · ", busy.Where(x => x.HasStage).Select(x => x.PercentText));
            HasStage = busy.Any(x => x.HasStage);
            StagePercent = busy.Average(x => x.StagePercent);
        }
        ActiveFraction = busy.Sum(x => x.Fraction);
        UpdateListPercent();
        UpdateWorking();
        // Angehaltene Dateien haben keine Restzeit: „gegen 21:40 Uhr“ bliebe sonst in der Pause stehen und stimmte danach nicht mehr.
        var eta = IsPaused ? -1 : busy.Where(x => !x.Paused && x.HasStage && x.EtaSeconds > 0 && !double.IsNaN(x.EtaSeconds)).Select(x => x.EtaSeconds).DefaultIfEmpty(-1).Max();
        OverallEtaText = eta <= 0 || eta > 359999 ? ""
            : (busy.Count > 1 ? L.T("Laufende Dateien fertig in ", "Current files done in ") : L.T("Aktuelle Datei fertig in ", "Current file done in "))
              + Fmt.Time(eta) + L.T($" · gegen {DateTime.Now.AddSeconds(eta):HH:mm} Uhr", $" · around {DateTime.Now.AddSeconds(eta).ToString("t", L.Culture)}");
    }

    public void FileFinished(FileStart start, FileEnd end) => Ui(() =>
    {
        _tally.Count(end);
        ShowTally();
        SlotFor(start.Slot).Finish();
        if (end.GainBytes > 0)
        {
            _app.Stats.BytesSaved += end.GainBytes;
            // Nachbessern komprimiert nichts: nur der gewonnene Platz zählt.
            if (_kind is RunKind.Library or RunKind.Queue) { if (end.Outcome == Outcome.Replaced) _app.Stats.FilesReplaced++; else _app.Stats.FilesEncoded++; }
            _app.Stats.LastRun = DateTime.Now;
            _app.Stats.FirstRun ??= DateTime.Now;
            _app.SaveStats();
        }
        UpdateSummary();
        if (_app.Settings.NotifyEachFile && _kind is not (RunKind.Verify or RunKind.Test) && end.Outcome is Outcome.Encoded or Outcome.Replaced)
            NotifyFile?.Invoke(_kind == RunKind.TouchUp ? L.T("Nachgebessert", "Touched up") : end.Outcome == Outcome.Replaced ? L.T("Ersetzt", "Replaced") : L.T("Fertig", "Done"),
                L.T($"{Path.GetFileName(start.RelativePath)}\n{RunTexts.Gain(end.GainBytes)} gespart", $"{Path.GetFileName(start.RelativePath)}\n{RunTexts.Gain(end.GainBytes)} saved"));
        if (!_tally.ShowInHistory(start.RelativePath, end)) return;
        var (text, tip) = HistoryItem.Result(end.Outcome, start.SourceBytes, end.GainBytes, end.Message);
        History.Insert(0, new HistoryItem(DateTime.Now, end.Badge, end.Outcome, start.RelativePath, text, tip));
        while (History.Count > 1000) History.RemoveAt(History.Count - 1);
        _app.WriteLog($"[{end.Badge}] {start.RelativePath} - {end.Message}");
    });

    public void RunFinished(RunCounters counters, bool cancelled) => Ui(() =>
    {
        _lastCounters = counters;
        _lastCancelled |= cancelled;
        _lastDiskFull = counters.DiskFull;
        _app.Stats.EncodeSeconds += counters.EncodeSeconds;
        if (_kind is RunKind.Library or RunKind.Queue) _app.Stats.LastRun = DateTime.Now;
        _app.SaveStats();
    });
}
