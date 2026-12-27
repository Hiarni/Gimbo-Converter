using FilmKonverter.App.ViewModels;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.App;

public sealed class AppState
{
    public static AppState Instance { get; } = new();

    public SettingsStore Store { get; } = new(App.ScreenshotFolder is null ? null : Path.Combine(Path.GetTempPath(), "GimboKonverter-Screenshots-" + Guid.NewGuid().ToString("N")));
    public AppSettings Settings { get; private set; } = AppSettings.CreateDefault();
    public TotalStats Stats { get; private set; } = new();
    public FfmpegTools? Tools { get; set; }

    public RunViewModel Run { get; }
    public HomeViewModel Home { get; }
    public ProfilesViewModel Profiles { get; }
    public FfmpegViewModel Ffmpeg { get; }
    public ToolsViewModel ToolsPage { get; }
    public SettingsViewModel SettingsPage { get; }
    public RenameViewModel Rename { get; }
    public LibraryViewModel Library { get; }
    public StatsViewModel Statistics { get; }
    public ConvertViewModel Convert { get; }
    public RepairViewModel Repair { get; }

    public Dictionary<string, Core.Library.AnalysisSnapshot> Snapshots { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public void SaveSnapshot(Core.Library.AnalysisSnapshot snap)
    {
        Snapshots[snap.Profile] = snap;
        Core.Library.SpaceForecast.Save(Store.SnapshotsFile, Snapshots);
    }

    /// <summary>Profil umbenannt: der Stand der letzten Analyse zieht mit, sonst fehlte die Warnung „Speicherplatz wird knapp“ bis zur nächsten Analyse.</summary>
    public void RenameSnapshot(string oldName, string newName)
    {
        if (string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase) || !Snapshots.Remove(oldName, out var snap)) return;
        snap.Profile = newName;
        SaveSnapshot(snap);
    }

    // Sonst erbte ein späteres Profil gleichen Namens die alte Analyse samt Platzwarnung.
    public void RemoveSnapshot(string name)
    {
        if (Snapshots.Remove(name)) Core.Library.SpaceForecast.Save(Store.SnapshotsFile, Snapshots);
    }

    public void ApplyDataStore()
    {
        Core.Library.DataStore.Configure(
            Path.Combine(Store.Folder, "Daten"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GimboKonverter", "Test"),
            // Ein laufender Lauf behält seine Ablage; RunViewModel.ApplyShare übernimmt die Einstellung an seinem Ende.
            Run is { IsBusy: true } ? Core.Library.DataStore.Share : Settings.ShareData);
        Core.Library.DataStore.Relink(Settings.Profiles.Select(p => (p.OutputDir, p.InputDir)));
    }

    private AppState()
    {
        Settings = Store.LoadSettings();
        ApplyDataStore();
        Snapshots = Core.Library.SpaceForecast.Load(Store.SnapshotsFile);
        Stats = Store.LoadStats();
        Core.Util.L.Set(App.LanguageOverride ?? Settings.Language);
        var culture = Core.Util.L.Culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
        System.Globalization.CultureInfo.CurrentCulture = culture;
        System.Globalization.CultureInfo.CurrentUICulture = culture;
        try
        {
            System.Windows.FrameworkElement.LanguageProperty.OverrideMetadata(typeof(System.Windows.FrameworkElement),
                new System.Windows.FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
        }
        catch
        {
        }
        Run = new RunViewModel(this);
        Profiles = new ProfilesViewModel(this);
        Home = new HomeViewModel(this);
        Ffmpeg = new FfmpegViewModel(this);
        ToolsPage = new ToolsViewModel(this);
        SettingsPage = new SettingsViewModel(this);
        Rename = new RenameViewModel(this);
        Library = new LibraryViewModel(this);
        Statistics = new StatsViewModel(this);
        Convert = new ConvertViewModel(this);
        Repair = new RepairViewModel(this);
    }

    private Task? _cacheLoad;

    public Task LoadProbeCacheAsync() => _cacheLoad ??= Task.Run(() =>
    {
        ProbeCache.Shared = ProbeCache.Load(Store.ProbeCacheFile);
    });

    private string _lastSavedJson = "";

    public void Save()
    {
        if (TrySave()) _lastSavedJson = SettingsJson();
        ApplyDataStore();
    }

    private string _saveWarning = "";

    /// <summary>Speichert die Einstellungen; scheitert es auch nach den Wiederholungen, erscheint ein Hinweis auf der Übersicht statt einer Fehlerbox.</summary>
    private bool TrySave()
    {
        var ok = Store.TrySaveSettings(Settings);
        ShowSaveResult();
        if (!ok) WriteLog("Einstellungen speichern fehlgeschlagen: " + Store.LastSaveError);
        return ok;
    }

    public void ShowSaveResult()
    {
        var warning = Store.LastSaveError is { } err
            ? Core.Util.L.T($"Die Einstellungen konnten nicht gespeichert werden ({err}). Änderungen gelten nur bis zum Beenden. Bitte prüfen, ob settings.json im Datenordner schreibgeschützt oder von einem anderen Programm gesperrt ist.",
                            $"The settings could not be saved ({err}). Changes only last until exit. Please check whether settings.json in the data folder is read-only or locked by another program.")
            : "";
        // Während des Aufbaus (Run noch nicht da) nur merken; MainWindow zeigt den Stand beim Laden.
        if (warning == _saveWarning || Run is not { } run) return;
        // Nur den eigenen Hinweis ersetzen oder entfernen, nicht z. B. den des Nur-Lesen-Modus.
        if (warning.Length > 0 ? run.SettingsWarning.Length == 0 || run.SettingsWarning == _saveWarning : run.SettingsWarning == _saveWarning)
            run.SettingsWarning = warning;
        _saveWarning = warning;
    }

    private string SettingsJson()
    {
        try { return System.Text.Json.JsonSerializer.Serialize(Settings, JsonOptions.Default); }
        catch { return ""; }
    }

    public void SaveIfChanged()
    {
        var json = SettingsJson();
        if (json.Length == 0 || json == _lastSavedJson) return;
        if (_lastSavedJson.Length == 0) { _lastSavedJson = json; return; }
        // Gescheitert: _lastSavedJson bleibt, der nächste Durchlauf versucht es wieder.
        if (TrySave()) _lastSavedJson = json;
        ApplyDataStore();
    }

    // Hält ein Virenscanner oder eine Sicherung stats.json fest, nur protokollieren: eine Ausnahme ließe am Lauf-Ende die Merker für Abbruch und vollen Datenträger ungesetzt.
    public void SaveStats(bool replace = false)
    {
        try { Store.SaveStats(Stats, replace); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { WriteLog("Statistik nicht gespeichert: " + ex.Message); }
    }

    public string? BundledFolder { get; private set; }

    public List<FfmpegCandidate> Candidates { get; private set; } = [];

    private readonly SemaphoreSlim _toolsLock = new(1, 1);

    public string? EmbeddedFolder { get; private set; }

    public static string FfmpegRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GimboKonverter", "ffmpeg");

    public static string FfmpegUpdateRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GimboKonverter", "ffmpeg-update");

    private readonly SemaphoreSlim _bundledLock = new(1, 1);

    /// <summary>Nur einmal gleichzeitig: ein zweites Entpacken löschte sonst den Ordner, den das erste gerade lädt.</summary>
    public async Task<string?> EnsureBundledAsync()
    {
        if (BundledFolder is not null) return BundledFolder;
        await _bundledLock.WaitAsync();
        try
        {
            return await EnsureBundledCoreAsync();
        }
        finally
        {
            _bundledLock.Release();
        }
    }

    private bool _updateLeftoversCleaned;

    private async Task<string?> EnsureBundledCoreAsync()
    {
        if (BundledFolder is not null) return BundledFolder;
        if (EmbeddedFolder is null)
        {
            // Reste abgebrochener ffmpeg-Updates (Download-ZIP, halb entpackte Ordner) vom letzten Mal wegräumen. Beim ersten Mal auch
            // junge (Abmelden oder Setup mitten im Update): da läuft noch kein Update. Später nur alte, sonst träfe es ein laufendes.
            var young = !_updateLeftoversCleaned;
            _updateLeftoversCleaned = true;
            if (App.ScreenshotFolder is null)
                _ = Task.Run(() => FfmpegUpdate.CleanupDownloads(FfmpegUpdateRoot, young ? TimeSpan.Zero : TimeSpan.FromHours(1), TimeSpan.FromHours(1)));
            try
            {
                EmbeddedFolder = await Task.Run(() => BundledFfmpeg.EnsureExtracted(
                    () => typeof(AppState).Assembly.GetManifestResourceStream(BundledFfmpeg.ResourceName), FfmpegRoot, prune: App.ScreenshotFolder is null));
            }
            catch (Exception ex)
            {
                WriteLog("Integriertes ffmpeg nicht entpackbar: " + ex.Message);
            }
        }
        BundledFolder = await ChooseBundledAsync();
        return BundledFolder;
    }

    private async Task<string?> ChooseBundledAsync()
    {
        var upd = Settings.FfmpegUpdateDir;
        if (string.IsNullOrWhiteSpace(upd)) return EmbeddedFolder;
        var tools = await FfmpegTools.TryLoadAsync(upd);
        var updName = Path.GetFileName(upd.TrimEnd('\\', '/'));
        var embName = EmbeddedFolder is null ? "" : Path.GetFileName(EmbeddedFolder.TrimEnd('\\', '/'));
        if (tools is null)
        {
            WriteLog($"Aktualisiertes ffmpeg nicht mehr nutzbar ({upd}), verwende das integrierte");
            return EmbeddedFolder;
        }
        if (EmbeddedFolder is not null && FfmpegUpdate.EmbeddedSupersedes(embName, updName))
        {
            WriteLog($"Integriertes ffmpeg {embName} ist so neu wie der Download {updName}: Download wird entfernt");
            Settings.FfmpegUpdateDir = "";
            Settings.FfmpegPreviousDir = "";
            Save();
            FfmpegUpdate.Prune(FfmpegUpdateRoot);
            return EmbeddedFolder;
        }
        return upd;
    }

    public bool WorkInProgress => Run.IsBusy || Convert.IsRunning || Repair.IsRunning || Rename.IsExecuting || Library.IsBusy;

    /// <summary>Ein ffmpeg- oder Programm-Update läuft (nicht in <see cref="WorkInProgress"/>, sonst sperrte ein Update sich selbst).</summary>
    public bool UpdateInProgress => Ffmpeg.Updating || SettingsPage.AppUpdateLoading;

    /// <summary>Arbeit außer dem Komprimier-Lauf (der Lauf selbst wird über <see cref="RunViewModel.BetweenPasses"/> beurteilt).</summary>
    public bool OtherWorkInProgress => Convert.IsRunning || Repair.IsRunning || Rename.IsExecuting || Library.IsBusy;

    /// <summary>Listen, die ein Neustart von selbst verwerfen würde: getippte Namen beim Umbenennen, vorbereitete Dateien beim Umwandeln und Reparieren.</summary>
    public bool RestartLosesWork => Rename.IsBusy || Rename.Rows.Any(r => r.Item.Edited) || Convert.HasOpenRows || Repair.HasOpenRows;

    /// <summary>Darf jetzt ein Update eingespielt werden, ohne Arbeit zu stören? <paramref name="ignoreUpdateBusy"/>: das laufende Update ist das eigene; <paramref name="agreed"/>: du hast zugestimmt (ffmpeg), sonst nur bei automatischen Updates.</summary>
    public bool MayAutoUpdate(bool ignoreUpdateBusy = false, bool agreed = false) =>
        Core.Util.AutoUpdatePolicy.MayInstall(agreed || Settings.AutoInstallUpdates, !ignoreUpdateBusy && UpdateInProgress, OtherWorkInProgress || Run.AfterRunPending, Run.IsBusy, Run.BetweenPasses);

    public async Task SwitchBundledAsync(string updateDir, string previousDir)
    {
        Settings.FfmpegUpdateDir = updateDir;
        Settings.FfmpegPreviousDir = previousDir;
        Save();
        BundledFolder = null;
        await EnsureToolsAsync(reload: true);
        FfmpegUpdate.Prune(FfmpegUpdateRoot, Settings.FfmpegUpdateDir, Settings.FfmpegPreviousDir, UpdateFolderOf(Run.RunningFfmpeg));
    }

    // Ordner direkt unter dem ffmpeg-Update-Ordner, in dem die Datei liegt (sonst null).
    private static string? UpdateFolderOf(string? file)
    {
        if (string.IsNullOrEmpty(file)) return null;
        try
        {
            var root = Path.GetFullPath(FfmpegUpdateRoot).TrimEnd('\\', '/');
            for (var d = Path.GetDirectoryName(Path.GetFullPath(file)); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
                if (string.Equals(Path.GetDirectoryName(d)?.TrimEnd('\\', '/'), root, StringComparison.OrdinalIgnoreCase)) return d;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
        }
        return null;
    }

    private bool _toolsPickedAutomatically;

    public async Task<FfmpegTools?> EnsureToolsAsync(bool reload = false, EncoderKind? encoder = null)
    {
        await _toolsLock.WaitAsync();
        try
        {
            if (Tools is not null && !reload)
            {
                if (_toolsPickedAutomatically && encoder is { } needed && !Tools.HasEncoder(needed)
                    && FfmpegLocator.PickAuto(Candidates, needed) is { } better && better.Tools.HasEncoder(needed))
                {
                    WriteLog($"ffmpeg {Tools.Version} kennt {FfmpegTools.EncoderName(needed)} nicht, verwende {better.Tools.Version} ({better.Tools.Folder})");
                    Tools = better.Tools;
                    Ffmpeg.Refresh();
                }
                return Tools;
            }
            var bundled = await EnsureBundledAsync();
            Tools = null;
            switch (Settings.FfmpegMode)
            {
                case FfmpegMode.Custom:
                    var dir = Settings.FfmpegDir;
                    Tools = await Task.Run(() => FfmpegTools.TryLoadAsync(dir));
                    break;
                case FfmpegMode.Bundled when bundled is not null:
                    Tools = await FfmpegTools.TryLoadAsync(bundled);
                    break;
            }
            // Im Hintergrund: ein PATH-Eintrag auf einem getrennten Netzlaufwerk hält File.Exists sonst Dutzende Sekunden fest.
            Candidates = await Task.Run(() => FfmpegLocator.FindAllAsync(bundled));
            _toolsPickedAutomatically = Tools is null;
            Tools ??= FfmpegLocator.PickAuto(Candidates, encoder ?? Settings.FindProfile(Settings.SelectedProfile)?.Encoder)?.Tools;
            Ffmpeg.Refresh();
            return Tools;
        }
        finally
        {
            _toolsLock.Release();
        }
    }

    public bool ToolsAreBundled => Tools is not null && BundledFolder is not null
                                   && string.Equals(Path.GetFullPath(Tools.Folder), Path.GetFullPath(BundledFolder), StringComparison.OrdinalIgnoreCase);

    public System.Diagnostics.ProcessPriorityClass FfmpegPriority => Settings.Priority switch
    {
        WorkPriority.Idle => System.Diagnostics.ProcessPriorityClass.Idle,
        WorkPriority.BelowNormal => System.Diagnostics.ProcessPriorityClass.BelowNormal,
        _ => System.Diagnostics.ProcessPriorityClass.Normal,
    };

    public Core.Util.TimeWindow? Window =>
        Settings.ScheduleEnabled ? Core.Util.TimeWindow.Parse(Settings.ScheduleFrom, Settings.ScheduleTo) : null;

    private readonly object _logLock = new();

    /// <summary>Hängt eine Zeile ans Tagesprotokoll; Threads schreiben nacheinander, sonst fehlt eine Zeile an der gesperrten Datei.</summary>
    public void WriteLog(string line)
    {
        var now = DateTime.Now;
        var text = $"{now:HH:mm:ss}  {line}{Environment.NewLine}";
        lock (_logLock)
        {
            for (var attempt = 1; attempt <= 4; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(Store.LogFolder);
                    File.AppendAllText(Path.Combine(Store.LogFolder, $"{now:yyyy-MM-dd}.log"), text);
                    return;
                }
                catch (IOException) when (attempt < 4)
                {
                    Thread.Sleep(20 * attempt);
                }
                catch
                {
                    return;
                }
            }
        }
    }
}
