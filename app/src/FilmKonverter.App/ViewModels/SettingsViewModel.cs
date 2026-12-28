using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FilmKonverter.App.Services;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.ViewModels;

public sealed record ThemeOption(ThemeMode Mode, string Text);
public sealed record PriorityOption(WorkPriority Value, string Text);
public sealed record AfterRunOption(AfterRunAction Value, string Text);
public sealed record LanguageOption(UiLanguage Value, string Text);

/// <summary>Eine Funktion im Rechtsklickmenü, einzeln ein- und ausschaltbar.</summary>
public sealed partial class ShellMenuToggle(ShellAction action, bool on, Action<ShellMenuToggle> changed) : ObservableObject
{
    public ShellAction Action { get; } = action;
    public string Text => Action.Label;
    public string Tip => (Action.Files, Action.Folders) switch
    {
        (true, true) => L.T("An Videodateien und Ordnern", "On video files and folders"),
        (true, false) => L.T("An Videodateien", "On video files"),
        _ => L.T("An Ordnern", "On folders"),
    };

    [ObservableProperty] private bool _isOn = on;

    private bool _quiet;

    partial void OnIsOnChanged(bool value)
    {
        if (!_quiet) changed(this);
    }

    /// <summary>Schalter zurückstellen, ohne das Menü erneut zu schreiben (Eintragen ist gescheitert).</summary>
    public void Revert(bool value)
    {
        _quiet = true;
        try { IsOn = value; }
        finally { _quiet = false; }
    }
}

public sealed partial class SettingsViewModel(AppState app) : ObservableObject
{
    private AppSettings S => app.Settings;

    public IReadOnlyList<ThemeOption> Themes { get; } =
    [
        new(ThemeMode.System, L.T("Automatisch", "Automatic")),
        new(ThemeMode.Light, L.T("Hell", "Light")),
        new(ThemeMode.Warm, "Warm"),
        new(ThemeMode.Dark, L.T("Dunkel", "Dark")),
    ];

    public IReadOnlyList<PriorityOption> Priorities { get; } =
    [
        new(WorkPriority.Normal, "Normal"),
        new(WorkPriority.BelowNormal, L.T("Niedriger als normal (empfohlen)", "Below normal (recommended)")),
        new(WorkPriority.Idle, L.T("Nur im Leerlauf", "Idle only")),
    ];

    public IReadOnlyList<AfterRunOption> AfterRunOptions { get; } =
    [
        new(AfterRunAction.Nothing, L.T("Nichts", "Nothing")),
        new(AfterRunAction.CloseApp, L.T("Programm beenden", "Exit program")),
        new(AfterRunAction.Sleep, L.T("Energie sparen (Standby)", "Sleep")),
        new(AfterRunAction.Hibernate, L.T("Ruhezustand", "Hibernate")),
        new(AfterRunAction.Shutdown, L.T("Herunterfahren", "Shut down")),
    ];

    public IReadOnlyList<LanguageOption> Languages { get; } =
    [
        new(UiLanguage.Auto, L.T("Automatisch (wie Windows)", "Automatic (like Windows)")),
        new(UiLanguage.German, "Deutsch"),
        new(UiLanguage.English, "English"),
    ];

    public IReadOnlyList<IntOption> ParallelOptions { get; } =
    [
        new(1, L.T("1 Datei (Standard)", "1 file (default)")),
        new(2, L.T("2 Dateien gleichzeitig", "2 files at once")),
        new(3, L.T("3 Dateien gleichzeitig", "3 files at once")),
    ];

    [ObservableProperty] private string _message = "";

    [ObservableProperty] private bool _restartNeeded;

    public UiLanguage Language
    {
        get => S.Language;
        set => Set(S.Language, value, v =>
        {
            S.Language = v;
            var german = v switch { UiLanguage.German => true, UiLanguage.English => false, _ => L.Detect() };
            RestartNeeded = german != L.German;
        });
    }

    [RelayCommand]
    private void RestartNow() => (System.Windows.Application.Current as App)?.Restart();

    private void Set<T>(T current, T value, Action<T> apply, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(current, value)) return;
        apply(value);
        app.Save();
        OnPropertyChanged(name);
    }

    /// <summary>Für begrenzte Zahlen: meldet immer eine Änderung, damit das Feld den begrenzten Wert zeigt (Eingabe 0 → 1 bei gespeicherter 1 bliebe sonst als 0 stehen).</summary>
    private void SetClamped(int current, int value, Action<int> apply, [CallerMemberName] string? name = null)
    {
        Set(current, value, apply, name);
        OnPropertyChanged(name);
    }

    public ThemeMode Theme
    {
        get => S.Theme;
        set => Set(S.Theme, value, v => { S.Theme = v; ThemeHelper.Apply(v); });
    }

    /// <summary>Seitenleiste mit Namen unter den Symbolen; aus = nur Symbole, schmaler.</summary>
    public bool SidebarLabels
    {
        get => S.SidebarLabels;
        set => Set(S.SidebarLabels, value, v =>
        {
            S.SidebarLabels = v;
            (System.Windows.Application.Current?.MainWindow as MainWindow)?.ApplySidebar(v);
        });
    }

    public bool ShowTrayIcon
    {
        get => S.ShowTrayIcon;
        set => Set(S.ShowTrayIcon, value, v =>
        {
            S.ShowTrayIcon = v;
            if (System.Windows.Application.Current is App a && a.Tray is not null) a.Tray.Visible = v;
            OnPropertyChanged(nameof(TrayNote));
        });
    }

    public string TrayNote => S.ShowTrayIcon ? "" : L.T("Ohne Symbol im Infobereich wird in die Taskleiste minimiert und normal geschlossen.", "Without the notification area icon the window minimizes to the taskbar and closes normally.");

    public bool StartWithWindows
    {
        get => S.StartWithWindows;
        set => Set(S.StartWithWindows, value, v =>
        {
            var err = Autostart.Set(v, byUser: true);
            if (err is not null) { Message = L.T("Autostart konnte nicht geändert werden: ", "Could not change autostart: ") + err; return; }
            S.StartWithWindows = v;
            Message = v ? L.T("Startet ab jetzt mit Windows.", "Starts with Windows from now on.") : L.T("Autostart entfernt.", "Autostart removed.");
        });
    }

    private IReadOnlyList<ShellMenuToggle>? _shellMenuItems;

    /// <summary>Rechtsklickmenü im Explorer: je Funktion ein Schalter, wirkt sofort.</summary>
    public IReadOnlyList<ShellMenuToggle> ShellMenuItems => _shellMenuItems ??= ShellMenu.Actions
        .Select(a => new ShellMenuToggle(a, S.ShellMenu.Contains(a.Id, StringComparer.OrdinalIgnoreCase), OnShellMenuChanged)).ToList();

    private void OnShellMenuChanged(ShellMenuToggle t)
    {
        var on = ShellMenuItems.Where(x => x.IsOn).Select(x => x.Action.Id).ToList();
        var err = ExplorerMenu.Apply(on);
        if (err is not null)
        {
            // Schalter wieder so zeigen, wie es gespeichert ist: sonst stünde er auf „an“, ohne dass ein Menü da ist.
            t.Revert(!t.IsOn);
            // Apply hat das Menü zuerst entfernt: den gespeicherten Stand wiederherstellen.
            ExplorerMenu.Apply(S.ShellMenu);
            Message = L.T("Rechtsklickmenü konnte nicht geändert werden: ", "Could not change the context menu: ") + err;
            return;
        }
        S.ShellMenu = on;
        app.Save();
        Message = on.Count == 0
            ? L.T("Rechtsklickmenü entfernt.", "Context menu removed.")
            : L.T("Rechtsklickmenü geändert. Unter Windows 11: Rechtsklick → „Weitere Optionen anzeigen“ → Gimbo Konverter.", "Context menu changed. On Windows 11: right-click → “Show more options” → Gimbo Converter.");
    }

    public bool AutostartMinimized { get => S.AutostartMinimized; set => Set(S.AutostartMinimized, value, v => S.AutostartMinimized = v); }
    public bool StartMinimized { get => S.StartMinimized; set => Set(S.StartMinimized, value, v => S.StartMinimized = v); }
    public bool MinimizeToTray { get => S.MinimizeToTray; set => Set(S.MinimizeToTray, value, v => S.MinimizeToTray = v); }
    public bool CloseToTray { get => S.CloseToTray; set => Set(S.CloseToTray, value, v => S.CloseToTray = v); }
    public bool AutoStartRun { get => S.AutoStartRun; set => Set(S.AutoStartRun, value, v => S.AutoStartRun = v); }

    public WorkPriority Priority { get => S.Priority; set => Set(S.Priority, value, v => S.Priority = v); }
    public bool PreventSleep { get => S.PreventSleep; set => Set(S.PreventSleep, value, v => S.PreventSleep = v); }
    public bool ContinuousMode { get => S.ContinuousMode; set => Set(S.ContinuousMode, value, v => S.ContinuousMode = v); }
    public int ParallelFiles { get => S.ParallelFiles; set => SetClamped(S.ParallelFiles, Math.Clamp(value, 1, 3), v => S.ParallelFiles = v); }
    public bool PauseWhenFullscreen { get => S.PauseWhenFullscreen; set => Set(S.PauseWhenFullscreen, value, v => S.PauseWhenFullscreen = v); }
    public string FullscreenIgnore
    {
        get => S.FullscreenIgnore;
        set
        {
            Set(S.FullscreenIgnore, FullscreenRules.Clean(value), v => S.FullscreenIgnore = v);
            OnPropertyChanged();
        }
    }

    public bool PauseWhenUserActive { get => S.PauseWhenUserActive; set => Set(S.PauseWhenUserActive, value, v => S.PauseWhenUserActive = v); }
    public int UserIdleMinutes { get => S.UserIdleMinutes; set => SetClamped(S.UserIdleMinutes, Math.Clamp(value, 1, 240), v => S.UserIdleMinutes = v); }
    public bool ShareStatus { get => S.ShareStatus; set => Set(S.ShareStatus, value, v => S.ShareStatus = v); }

    public bool ShareData
    {
        get => S.ShareData;
        set => Set(S.ShareData, value, v =>
        {
            S.ShareData = v;
            // Ein laufender Lauf behält seine Ablage; RunViewModel übernimmt die Änderung, sobald er endet.
            if (!app.Run.IsBusy) app.Run.ApplyShare();
        });
    }

    public int RescanMinutes
    {
        get => S.RescanMinutes;
        set => SetClamped(S.RescanMinutes, Math.Clamp(value, 1, 24 * 60), v => S.RescanMinutes = v);
    }

    public bool ScheduleEnabled
    {
        get => S.ScheduleEnabled;
        set => Set(S.ScheduleEnabled, value, v => { S.ScheduleEnabled = v; OnPropertyChanged(nameof(ScheduleText)); });
    }

    public string ScheduleFrom
    {
        get => S.ScheduleFrom;
        set => SetTime(value, true);
    }

    public string ScheduleTo
    {
        get => S.ScheduleTo;
        set => SetTime(value, false);
    }

    private void SetTime(string value, bool from)
    {
        if (!TimeWindow.TryParseTime(value, out var t))
        {
            Message = L.T($"\"{value}\" ist keine Uhrzeit (z.B. 22:00).", $"\"{value}\" is not a time (e.g. 22:00).");
            OnPropertyChanged(from ? nameof(ScheduleFrom) : nameof(ScheduleTo));
            return;
        }
        var text = t.ToString(@"hh\:mm");
        if (from) S.ScheduleFrom = text; else S.ScheduleTo = text;
        app.Save();
        Message = "";
        OnPropertyChanged(from ? nameof(ScheduleFrom) : nameof(ScheduleTo));
        OnPropertyChanged(nameof(ScheduleText));
    }

    public string ScheduleText
    {
        get
        {
            var w = TimeWindow.Parse(S.ScheduleFrom, S.ScheduleTo);
            if (w is null) return L.T("Uhrzeiten prüfen.", "Check the times.");
            if (!S.ScheduleEnabled) return L.T($"Aus: es wird rund um die Uhr gearbeitet. Eingeschaltet gilt {w}.", $"Off: work runs around the clock. When switched on, {w} applies.");
            if (w.From == w.To) return L.T("Gleiche Zeiten = ganzer Tag.", "Same times = whole day.");
            var open = w.IsOpen(DateTime.Now);
            return open ? L.T($"Jetzt offen. Neue Dateien werden nur zwischen {w} begonnen, eine laufende Datei wird fertig gemacht.", $"Open now. New files are only started between {w}, a file in progress is finished.")
                        : L.T($"Jetzt geschlossen, nächster Beginn {w.NextOpen(DateTime.Now):dd.MM. HH:mm}. Eine laufende Datei wird fertig gemacht.", $"Closed now, next start {w.NextOpen(DateTime.Now):dd.MM. HH:mm}. A file in progress is finished.");
        }
    }

    public AfterRunAction AfterRun { get => S.AfterRun; set => Set(S.AfterRun, value, v => S.AfterRun = v); }

    public bool Notifications { get => S.Notifications; set => Set(S.Notifications, value, v => S.Notifications = v); }
    public bool NotifyEachFile { get => S.NotifyEachFile; set => Set(S.NotifyEachFile, value, v => S.NotifyEachFile = v); }
    public bool TaskbarProgress
    {
        get => S.TaskbarProgress;
        set => Set(S.TaskbarProgress, value, v =>
        {
            S.TaskbarProgress = v;
            (System.Windows.Application.Current?.MainWindow as MainWindow)?.UpdateTaskbar();
        });
    }
    public bool ConfirmExit { get => S.ConfirmExit; set => Set(S.ConfirmExit, value, v => S.ConfirmExit = v); }

    public string PushUrl
    {
        get => S.PushUrl;
        set
        {
            var v = (value ?? "").Trim();
            Set(S.PushUrl, v, x => S.PushUrl = x);
            PushText = v.Length == 0 ? PushHint : PushNotify.IsValid(v) ? L.T("Adresse erkannt.", "Address recognised.") : L.T("Adresse nicht erkannt (ntfy: https://ntfy.sh/thema, oder Discord-Webhook).", "Address not recognised (ntfy: https://ntfy.sh/topic, or a Discord webhook).");
        }
    }

    private static string PushHint => L.T("ntfy-Adresse (z. B. https://ntfy.sh/ein-langes-geheimes-thema, App „ntfy“ aufs Handy) oder Discord-Webhook. Gesendet wird, was auch als Benachrichtigung am PC kommt, außer Hinweisen auf neue Versionen.",
        "ntfy address (e.g. https://ntfy.sh/a-long-secret-topic, app “ntfy” on the phone) or a Discord webhook. Sent is what also appears as a notification on the PC, except notices about new versions.");

    [ObservableProperty]
    private string _pushText = PushHint;

    [RelayCommand]
    private async Task TestPushAsync()
    {
        if (!PushNotify.IsValid(S.PushUrl)) { PushText = L.T("Bitte zuerst eine gültige Adresse eintragen.", "Please enter a valid address first."); return; }
        PushText = L.T("Sende …", "Sending …");
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            await PushNotify.SendAsync(http, S.PushUrl, App.Title, L.T("Test: Benachrichtigungen kommen an.", "Test: notifications arrive."), false);
            PushText = L.T("Gesendet. Kommt am Handy nichts an, Thema in der ntfy-App abonnieren.", "Sent. If nothing arrives on the phone, subscribe to the topic in the ntfy app.");
        }
        catch (Exception ex)
        {
            PushText = L.T("Senden fehlgeschlagen: ", "Sending failed: ") + ex.Message;
        }
    }

    public int LogRetentionDays
    {
        get => S.LogRetentionDays;
        set => SetClamped(S.LogRetentionDays, Math.Clamp(value, 0, 36500), v => S.LogRetentionDays = v);
    }

    public string DataFolder => App.ScreenshotFolder is null ? app.Store.Folder : @"C:\Users\Gimbo\AppData\Roaming\GimboKonverter";
    public string ComputerName => App.ScreenshotFolder is null ? Environment.MachineName : "PC-1";
    public string AppVersion => App.VersionText;

    public void RefreshStats() => OnPropertyChanged(nameof(ScheduleText));

    private AppRelease? _appOffer;

    [ObservableProperty] private string _appUpdateText = L.T("Noch nicht gesucht.", "Not checked yet.");
    [ObservableProperty] private bool _appUpdateAvailable;
    /// <summary>Hauptpunkte der angebotenen Version aus den Release-Notizen (leer ohne Angebot oder ohne Notizen, etwa aus dem Update-Ordner).</summary>
    [ObservableProperty] private string _appUpdateNotes = "";
    [ObservableProperty] private string _appUpdateNotesTitle = "";

    /// <summary>Neuerungen des angebotenen Updates aus den Release-Notizen.</summary>
    public void ShowUpdateNotes()
    {
        AppUpdateNotesTitle = L.T($"Neuerungen in {_appOffer?.VersionText}", $"What's new in {_appOffer?.VersionText}");
        AppUpdateNotes = ReleaseNotes.Summary(_appOffer?.Notes);
    }

    private IReadOnlyList<ChangelogEntry>? _changelog;

    /// <summary>Der eingebaute Changelog (GitHub behält nur das neueste Release), neueste Version zuerst.</summary>
    public IReadOnlyList<ChangelogEntry> Changelog => _changelog ??= LoadChangelog();
    public ChangelogEntry? CurrentChangelog => Changelog.Count > 0 ? Changelog[0] : null;
    public IEnumerable<ChangelogEntry> EarlierChangelog => Changelog.Skip(1);
    public string CurrentChangelogTitle => L.T($"Neuerungen in {CurrentChangelog?.Version}", $"What's new in {CurrentChangelog?.Version}");
    public string EarlierChangelogTitle => L.T($"Frühere Versionen · {Math.Max(0, Changelog.Count - 1)}", $"Earlier versions · {Math.Max(0, Changelog.Count - 1)}");

    private static IReadOnlyList<ChangelogEntry> LoadChangelog()
    {
        using var stream = typeof(SettingsViewModel).Assembly.GetManifestResourceStream(L.German ? "Changelog.de.md" : "Changelog.en.md");
        return stream is null ? [] : ReleaseNotes.ParseChangelog(new StreamReader(stream).ReadToEnd());
    }
    [ObservableProperty] private bool _appUpdating;
    [ObservableProperty] private double _appUpdateProgress;

    public sealed record UpdateModeChoice(UpdateMode Value, string Text);

    public IReadOnlyList<UpdateModeChoice> UpdateModes { get; } =
    [
        new(Core.Settings.UpdateMode.Automatic, L.T("Automatisch installieren", "Install automatically")),
        new(Core.Settings.UpdateMode.Notify, L.T("Nur Bescheid geben", "Only notify me")),
        new(Core.Settings.UpdateMode.Manual, L.T("Nur von Hand", "Only by hand")),
    ];

    public UpdateMode UpdateMode
    {
        get => S.UpdateMode;
        set
        {
            if (S.UpdateMode == value) return;
            S.UpdateMode = value;
            app.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(UpdateModeHint));
            RefreshOfferNotice();
        }
    }

    public string UpdateModeHint => UpdateMode switch
    {
        UpdateMode.Automatic => L.T("Einmal am Tag gesucht und installiert, sobald nichts bearbeitet wird und keine Liste mehr offen ist. ffmpeg fragt immer vorher.",
                                    "Checked once a day and installed as soon as nothing is being processed and no list is open. ffmpeg always asks first."),
        UpdateMode.Notify => L.T("Einmal am Tag gesucht; Hinweis auf der Startseite und unten rechts. Installiert wird erst auf Knopfdruck.",
                                 "Checked once a day; a note on the start page and at the bottom right. Nothing is installed until you press the button."),
        _ => L.T("Gesucht wird nur mit „Suchen“ und auf der Seite ffmpeg.", "Only checked with “Check” and on the ffmpeg page."),
    };

    public string AppUpdateFolder
    {
        get => S.AppUpdateFolder;
        set => Set(S.AppUpdateFolder, (value ?? "").Trim().Trim('"'), v => S.AppUpdateFolder = v);
    }

    private static Version CurrentVersion => AppUpdate.Norm(typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0));

    private async Task<(AppRelease? Offer, string Text)> FindOwnUpdateAsync()
    {
        AppRelease? fromGitHub = null, fromFolder = null;
        string? githubError = null;
        _gitHubFailed = false;
        try
        {
            using var http = AppUpdate.CreateClient();
            fromGitHub = await AppUpdate.CheckGitHubAsync(http);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            githubError = ex is InvalidOperationException ? ex.Message : L.T("GitHub nicht erreichbar.", "GitHub not reachable.");
            _gitHubFailed = ex is not InvalidOperationException;
        }
        var folder = S.AppUpdateFolder;
        if (folder.Length > 0) fromFolder = await Task.Run(() => AppUpdate.CheckFolder(folder));
        var offer = AppUpdate.NewerThan(CurrentVersion, fromGitHub, fromFolder);
        if (offer is not null)
            return (offer, OfferText(offer));
        // Nur ohne GitHub-Fehler „aktuell“: eine ältere Fassung im Update-Ordner verdeckte sonst ein unerreichbares oder unsigniertes Release.
        if (githubError is null)
            return (null, L.T($"Aktuell (Version {CurrentVersion.ToString(3)}).", $"Up to date (version {CurrentVersion.ToString(3)})."));
        app.WriteLog("Update-Suche: " + githubError);
        return (null, folder.Length > 0 ? L.T($"{githubError} Im Update-Ordner liegt keine neuere Version.", $"{githubError} The update folder holds no newer version.") : githubError);
    }

    private static string OfferText(AppRelease r) =>
        L.T($"Neue Version {r.VersionText} verfügbar ({SourceText(r)}).", $"New version {r.VersionText} available ({SourceText(r)}).");

    private static string SourceText(AppRelease r) => r.LocalFile is null ? "GitHub" : L.T("Update-Ordner", "update folder");

    [RelayCommand]
    private async Task CheckAppUpdateAsync()
    {
        if (AppUpdating) return;
        AppUpdateText = L.T("Suche …", "Checking …");
        S.LastAppUpdateCheckUtc = DateTime.UtcNow;
        await RefreshOfferAsync();
        RetrySoonIfOffline();
    }

    private async Task RefreshOfferAsync()
    {
        var (offer, text) = await FindOwnUpdateAsync();
        // Ohne Netz sagt die Suche nichts über die schon gefundene Version: das Angebot bleibt, auch vor einer älteren im Update-Ordner.
        if (_gitHubFailed && _appOffer is { } known && (offer is null || known.Version > offer.Version))
        {
            if (offer is not null) text = OfferText(known);
            offer = known;
        }
        AppUpdateText = text;
        _appOffer = offer;
        AppUpdateAvailable = _appOffer is not null;
        ShowUpdateNotes();
    }

    // Netz beim Start oder nach dem Aufwachen noch nicht da: in einer Stunde erneut, nicht erst morgen. 5 min Luft, weil der
    // stündliche Takt schon vor dem Fehlschlag lief und sonst knapp unter 20 h träfe (dann erst nach zwei Stunden).
    private void RetrySoonIfOffline()
    {
        if (!_gitHubFailed && !app.Ffmpeg.QuietCheckFailed) return;
        S.LastAppUpdateCheckUtc = DateTime.UtcNow - TimeSpan.FromHours(19) - TimeSpan.FromMinutes(5);
        app.Save();
    }

    private bool _dailyBusy;
    private bool _gitHubFailed;
    private readonly HashSet<string> _notified = [];

    public async Task CheckUpdatesDailyAsync(bool atStart = false)
    {
        if (App.ScreenshotFolder is not null || !S.CheckForAppUpdates || _dailyBusy) return;
        // Lief die Uhr einmal in der Zukunft, wäre die Differenz bis dahin negativ und die Suche unbemerkt aus.
        if (S.LastAppUpdateCheckUtc <= DateTime.UtcNow && DateTime.UtcNow - S.LastAppUpdateCheckUtc < TimeSpan.FromHours(20)) return;
        _dailyBusy = true;
        try
        {
            if (atStart) await Task.Delay(TimeSpan.FromSeconds(20));
            S.LastAppUpdateCheckUtc = DateTime.UtcNow;
            app.Save();
            try
            {
                await RefreshOfferAsync();
            }
            catch (Exception ex)
            {
                app.WriteLog("Programm-Update: Suche fehlgeschlagen: " + ex.Message);
                _gitHubFailed = true;
            }
            await app.Ffmpeg.CheckQuietAsync();
            RetrySoonIfOffline();

            if (app.Ffmpeg.Offer is { } ff && _notified.Add("ffmpeg " + ff.Version)) Tray?.Notify(Services.Notice.Ffmpeg(ff.Version, ff.Installed));
            app.Ffmpeg.RefreshOffer();
            if (_appOffer is null)
            {
                RefreshOfferNotice();
                return;
            }
            ShowOfferNotice();
            if (_notified.Add("Gimbo " + _appOffer.VersionText))
                Tray?.Notify(App.Title, L.T("Neue Version verfügbar: ", "New version available: ") + "Gimbo " + _appOffer.VersionText);
        }
        finally
        {
            _dailyBusy = false;
        }
        await AutoInstallAsync();
    }

    private static Services.TrayIcon? Tray => (System.Windows.Application.Current as App)?.Tray;

    private string _offerNotice = "";

    private void ShowOfferNotice() =>
        app.Run.UpdateNotice = _offerNotice = _appOffer is not { } o ? "" : L.T("Neue Version verfügbar: ", "New version available: ")
            + L.T($"Gimbo {o.VersionText} (Einstellungen → Daten und Info → Jetzt aktualisieren)", $"Gimbo {o.VersionText} (Settings → Data and info → Update now)")
            + (S.AutoInstallUpdates && !FailedRecently(o.VersionText)
                ? L.T(". Wird automatisch installiert, sobald nichts bearbeitet wird und keine Liste mehr offen ist.", ". Installed automatically as soon as nothing is being processed and no list is open.")
                : L.T(". Installiert wird erst auf Knopfdruck.", ". Nothing is installed until you press the button."));

    /// <summary>Steht auf der Startseite noch ein Update-Angebot, auf den jetzigen Stand bringen; andere Hinweise dort bleiben.</summary>
    public void RefreshOfferNotice()
    {
        if (_offerNotice.Length > 0 && app.Run.UpdateNotice == _offerNotice) ShowOfferNotice();
    }

    private bool _autoBusy;

    /// <summary>Spielt Updates ein, sobald nichts bearbeitet wird: ffmpeg nach deiner Zustimmung (zuerst, ohne Neustart), Gimbo bei „Automatisch installieren“. Dieselbe Version höchstens alle 6 Stunden, damit ein scheiterndes Update keine Neustart-Schleife auslöst.</summary>
    public async Task AutoInstallAsync()
    {
        if (App.ScreenshotFolder is not null || _autoBusy) return;
        _autoBusy = true;
        try
        {
            await app.Ffmpeg.InstallAgreedAsync();
            app.Ffmpeg.RefreshOffer();
            if (S.AutoInstallUpdates && S.CheckForAppUpdates && _appOffer is { } offer && AppUpdateAvailable && app.MayAutoUpdate() && !app.RestartLosesWork && !FailedRecently(offer.VersionText) && TryAttempt("gimbo-" + offer.VersionText))
            {
                app.WriteLog($"Programm-Update: automatisch auf {offer.VersionText}");
                await InstallAppCoreAsync(auto: true);
            }
        }
        finally
        {
            _autoBusy = false;
        }
    }

    // Startete diese Version zuletzt nicht: eine Woche nur auf Knopfdruck, danach wieder automatisch (vielleicht nur ein kurzer Virenscanner-Zugriff).
    private bool FailedRecently(string version) => version == S.FailedAppVersion
        && S.FailedAppVersionUtc <= DateTime.UtcNow && DateTime.UtcNow - S.FailedAppVersionUtc < TimeSpan.FromDays(7);

    private bool TryAttempt(string what)
    {
        var now = DateTime.UtcNow;
        foreach (var k in S.AutoUpdateAttempts.Where(a => a.Value > now || now - a.Value >= TimeSpan.FromHours(6)).Select(a => a.Key).ToList())
            S.AutoUpdateAttempts.Remove(k);
        if (S.AutoUpdateAttempts.ContainsKey(what)) return false;
        S.AutoUpdateAttempts[what] = now;
        app.Save();
        return true;
    }

    /// <summary>Neustart nach einem automatischen Update: ein verstecktes Fenster bleibt versteckt, ein wartender Dauerbetrieb wird ohne Rückfrage beendet und danach fortgesetzt.</summary>
    private string AutoRestartArgs()
    {
        var args = "";
        // Versteckt und minimiert getrennt: sonst verschwände ein minimiertes Fenster nach dem Neustart im Infobereich, auch wenn Minimieren dort nicht hinführt.
        if (System.Windows.Application.Current?.MainWindow is { } w)
        {
            if (!w.IsVisible) args += " --versteckt";
            else if (w.WindowState == System.Windows.WindowState.Minimized) args += " --minimiert";
        }
        if (app.Run.IsRunning)
        {
            app.WriteLog("Programm-Update: Dauerbetrieb wird fuer den Neustart beendet und danach fortgesetzt");
            // Fortgesetzt wird mit dem ausgewählten Profil; das kann inzwischen ein nur angesehenes sein.
            // Umbenannt, während der Dauerbetrieb wartet: über die Ordner wiederfinden (wie der Lauf selbst).
            var now = app.Run.RunProfile is not { } rp ? null
                : S.FindProfile(rp.Name) ?? S.Profiles.FirstOrDefault(x => PathText.Same(x.InputDir, rp.InputDir) && PathText.Same(x.OutputDir, rp.OutputDir));
            if (now is not null && S.SelectedProfile != now.Name)
            {
                S.SelectedProfile = now.Name;
                app.Save();
            }
            app.Run.CancelAndWait(TimeSpan.FromSeconds(10));
            // Profil weg: nicht mit einem anderen weitermachen, das niemand gestartet hat.
            if (now is not null) args += " --lauf-fortsetzen";
        }
        return args.Trim();
    }

    // Ein laufendes ffmpeg-Update zählt immer, der Neustart bräche es mitten im Entpacken ab (ignoreUpdateBusy gilt nur für das eigene Programm-Update).
    private bool AppBlocked(bool auto) => (auto ? !app.MayAutoUpdate(ignoreUpdateBusy: true) || app.RestartLosesWork : app.WorkInProgress) || app.Ffmpeg.Updating;

    private CancellationTokenSource? _appUpdateCts;

    /// <summary>Das Programm-Update wird geladen und geprüft: beim Beenden fragt das Fenster nach, danach wird ohne Rückfrage getauscht und neu gestartet.</summary>
    public bool AppUpdateLoading { get; private set; }

    /// <summary>Bricht ein laufendes Laden des Programm-Updates ab (beim Beenden).</summary>
    public void CancelAppUpdateLoading() => _appUpdateCts?.Cancel();

    [RelayCommand]
    private void CancelAppUpdate() => _appUpdateCts?.Cancel();

    /// <summary>Fenster auf die ursprüngliche Größe, mittig auf dem aktuellen Bildschirm (siehe <see cref="MainWindow.ResetPlace"/>).</summary>
    [RelayCommand]
    private void ResetWindow()
    {
        if (System.Windows.Application.Current?.MainWindow is not MainWindow w) return;
        w.ResetPlace();
        Message = L.T("Das Fenster hat wieder seine ursprüngliche Größe.", "The window is back to its original size.");
    }

    [RelayCommand]
    private Task InstallAppUpdateAsync() => InstallAppCoreAsync(auto: false);

    /// <summary>Knopf „Jetzt aktualisieren“ der Benachrichtigung: die bleibt Tage im Infocenter, nach einem Neustart ist das Update nicht mehr im Speicher, dann erst suchen.</summary>
    public async Task InstallFromNoticeAsync()
    {
        try
        {
            if (AppUpdating) return;
            if (_appOffer is null) await CheckAppUpdateAsync();
            if (_appOffer is not null && InstallAppUpdateCommand.CanExecute(null)) await InstallAppUpdateCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            app.WriteLog("Programm-Update aus der Benachrichtigung: " + ex.Message);
        }
    }

    private async Task InstallAppCoreAsync(bool auto)
    {
        if (_appOffer is not { } offer || AppUpdating) return;
        var exe = Environment.ProcessPath;
        if (exe is null) return;
        if (AppBlocked(auto))
        {
            AppUpdateText = L.T("Gerade wird gearbeitet. Bitte nach dem laufenden Vorgang aktualisieren.", "Work is in progress. Please update after the current task.");
            return;
        }
        if (!AppUpdate.CanWrite(exe))
        {
            AppUpdateText = L.T($"In den Programmordner darf nicht geschrieben werden ({Path.GetDirectoryName(exe)}). Bitte die neue Version von Hand entpacken.",
                                $"The program folder is not writable ({Path.GetDirectoryName(exe)}). Please unpack the new version by hand.");
            return;
        }
        AppUpdating = true;
        AppUpdateLoading = true;
        AppUpdateProgress = 0;
        AppUpdateText = L.T($"Lade Version {offer.VersionText} …", $"Downloading version {offer.VersionText} …");
        string? newExe = null;
        var swapped = false;
        using var cts = new CancellationTokenSource();
        _appUpdateCts = cts;
        try
        {
            using var http = AppUpdate.CreateClient();
            var loading = AppUpdateText;
            var progress = new Progress<double>(p => AppUpdateProgress = p * 100);
            var detail = new Progress<string>(d => AppUpdateText = loading + " " + d);
            // Im Hintergrund: aus dem Update-Ordner (ohne .sha256) gäbe es kein echtes await, und Kopieren der großen EXE vom Netzlaufwerk liefe auf dem UI-Thread.
            newExe = await Task.Run(() => AppUpdate.PrepareAsync(http, offer, exe, progress, cts.Token, detail));
            // Ist die Beenden-Rückfrage offen, deren Antwort abwarten („Ja“ bricht das Update ab); ein Neustart jetzt würde scheitern und das Update verwerfen.
            while (System.Windows.Application.Current?.MainWindow is MainWindow { IsClosing: true } && !cts.IsCancellationRequested)
                await Task.Delay(200);
            // Geladen und geprüft wird ohne weitere Rückfrage eingesetzt und neu gestartet (der Klick war die Zustimmung); hat inzwischen eine Arbeit begonnen, bleibt alles beim Alten.
            if (cts.IsCancellationRequested)
            {
                AppUpdateText = L.T("Update abgebrochen, es wurde nichts geändert.", "Update cancelled, nothing was changed.");
                AppUpdate.CleanupOld(exe);
                return;
            }
            if (AppBlocked(auto))
            {
                AppUpdateText = L.T("Während des Ladens hat eine Arbeit begonnen. Es wurde nichts geändert; bitte nach dem laufenden Vorgang aktualisieren.",
                                    "Work started while downloading. Nothing was changed; please update after the current task.");
                AppUpdate.CleanupOld(exe);
                return;
            }
            AppUpdateLoading = false;
            AppUpdate.Swap(exe, newExe);
            swapped = true;
            app.WriteLog($"Programm-Update: {CurrentVersion.ToString(3)} -> {offer.VersionText} ({SourceText(offer)})");
            var extra = auto ? AutoRestartArgs() : "";
            if ((System.Windows.Application.Current as App)?.Restart(($"--nach-update {App.TargetArg} {offer.VersionText} " + extra).Trim(), quiet: auto) == false)
            {
                // Beenden wurde abgelehnt: alte Version zurücklegen, damit der nächste Versuch sauber startet.
                AppUpdate.Unswap(exe);
                swapped = false;
                app.WriteLog("Programm-Update: Beenden abgebrochen, alte Version zurückgelegt");
                AppUpdateText = L.T("Update abgebrochen, es wurde nichts geändert.", "Update cancelled, nothing was changed.");
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            AppUpdateText = L.T("Update abgebrochen, es wurde nichts geändert.", "Update cancelled, nothing was changed.");
            if (!swapped) AppUpdate.CleanupOld(exe);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (swapped)
            {
                // Der Tausch ist schon geschehen (nur das Zurücklegen ist gescheitert): nichts aufräumen, sonst fehlt am Ende die EXE.
                var exeThere = File.Exists(exe);
                AppUpdateText = exeThere
                    ? L.T($"Die alte Version konnte nicht zurückgelegt werden ({ex.Message}). Version {offer.VersionText} ist schon eingesetzt und startet beim nächsten Programmstart.",
                          $"The old version could not be put back ({ex.Message}). Version {offer.VersionText} is already in place and starts with the next program start.")
                    : L.T($"Die alte Version konnte nicht zurückgelegt werden ({ex.Message}). Im Programmordner fehlt jetzt \"{Path.GetFileName(exe)}\": bitte vor dem Beenden \"{Path.GetFileName(exe)}.new\" (neu) oder \"{Path.GetFileName(exe)}.old\" (alt) von Hand in \"{Path.GetFileName(exe)}\" umbenennen.",
                          $"The old version could not be put back ({ex.Message}). \"{Path.GetFileName(exe)}\" is now missing in the program folder: before closing, please rename \"{Path.GetFileName(exe)}.new\" (new) or \"{Path.GetFileName(exe)}.old\" (old) to \"{Path.GetFileName(exe)}\" by hand.");
                app.WriteLog("Programm-Update: Zurücklegen der alten Version fehlgeschlagen: " + ex.Message + (exeThere ? " (neue Version bleibt eingesetzt)" : " (EXE fehlt)"));
            }
            else
            {
                AppUpdateText = ex is InvalidOperationException ? ex.Message : L.T("Update fehlgeschlagen: ", "Update failed: ") + ex.Message;
                if (!File.Exists(exe))
                    AppUpdateText += L.T($" Im Programmordner fehlt jetzt \"{Path.GetFileName(exe)}\": bitte vor dem Beenden \"{Path.GetFileName(exe)}.new\" (neu) oder \"{Path.GetFileName(exe)}.old\" (alt) von Hand in \"{Path.GetFileName(exe)}\" umbenennen.",
                                         $" \"{Path.GetFileName(exe)}\" is now missing in the program folder: before closing, please rename \"{Path.GetFileName(exe)}.new\" (new) or \"{Path.GetFileName(exe)}.old\" (old) to \"{Path.GetFileName(exe)}\" by hand.");
                app.WriteLog("Programm-Update fehlgeschlagen: " + ex.Message + (File.Exists(exe) ? "" : " (EXE fehlt)"));
                // Fehlt die EXE (Tausch und Zurücklegen gescheitert), nichts löschen: .new ist dann die einzige startbare Fassung.
                if (File.Exists(exe)) AppUpdate.CleanupOld(exe);
            }
        }
        finally
        {
            _appUpdateCts = null;
            AppUpdateLoading = false;
            AppUpdating = false;
        }
    }

    [RelayCommand]
    private void PickAppUpdateFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Ordner wählen, in den neue Versionen gelegt werden", "Choose the folder new versions are put into") };
        if (Io.DirExistsQuick(AppUpdateFolder)) dlg.InitialDirectory = AppUpdateFolder;
        if (dlg.ShowDialog() == true) AppUpdateFolder = dlg.FolderName;
    }

    public string RepoUrl => "https://github.com/" + FilmKonverter.Core.Util.AppUpdate.Repo;

    private void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Message = L.T($"Link ließ sich nicht öffnen ({url}): {ex.Message}", $"Link could not be opened ({url}): {ex.Message}"); }
    }

    [RelayCommand]
    private void OpenGitHub() => OpenUrl(RepoUrl);

    [RelayCommand]
    private void OpenChangelog() => OpenUrl(RepoUrl + (L.German ? "/blob/main/CHANGELOG.md" : "/blob/main/CHANGELOG.en.md"));

    [RelayCommand]
    private void OpenReleases() => OpenUrl(RepoUrl + "/releases");

    [RelayCommand]
    private void OpenDataFolder() =>
        Services.AppTrayHost.OpenFolder(DataFolder);

    [RelayCommand]
    private void OpenTodayLog()
    {
        var f = Path.Combine(app.Store.LogFolder, $"{DateTime.Now:yyyy-MM-dd}.log");
        if (!File.Exists(f)) { Message = L.T("Heute wurde noch nichts protokolliert.", "Nothing has been logged today."); return; }
        // Ohne Programm für .log-Dateien: den Ordner zeigen.
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true }); }
        catch { Services.AppTrayHost.OpenFolder(app.Store.LogFolder); }
    }

    private static string BackupFilter => L.T("Einstellungen (*.json)|*.json|Alle Dateien|*.*", "Settings (*.json)|*.json|All files|*.*");

    [RelayCommand]
    private void BackupSettings()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = L.T("Einstellungen sichern", "Back up settings"),
            FileName = L.T("Gimbo-Konverter-Einstellungen", "Gimbo-Converter-Settings") + $"-{DateTime.Now:yyyy-MM-dd}.json",
            Filter = BackupFilter,
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            app.Save();
            if (app.Store.ReadOnlyFallback) { Message = L.T("Sichern fehlgeschlagen: ", "Backup failed: ") + app.Store.LastSaveError; return; }
            SettingsStore.ExportSettings(dlg.FileName, app.Settings);
            Message = L.T($"Einstellungen und {app.Settings.Profiles.Count} Profile gesichert.", $"Settings and {app.Settings.Profiles.Count} profiles backed up.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or ArgumentException)
        {
            Message = L.T("Sichern fehlgeschlagen: ", "Backup failed: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void RestoreSettings()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = L.T("Einstellungen wiederherstellen", "Restore settings"), Filter = BackupFilter };
        if (dlg.ShowDialog() != true) return;
        string text;
        try
        {
            text = SettingsStore.ReadBackup(dlg.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException or NotSupportedException or ArgumentException)
        {
            Message = L.T("Wiederherstellen fehlgeschlagen: ", "Restore failed: ") + ex.Message;
            return;
        }
        if (!Dialog.Ask(L.T("Alle Einstellungen und Profile durch die Sicherung ersetzen? Gimbo startet dafür neu. Der bisherige Stand bleibt als „settings.vor-wiederherstellung.json“ im Datenordner.",
                "Replace all settings and profiles with the backup? Gimbo restarts for this. The previous state stays as “settings.vor-wiederherstellung.json” in the data folder."), defaultNo: true))
        {
            // Auch eine früher bereitgelegte, noch nicht übernommene Sicherung verwerfen: Nein heißt nichts ersetzen.
            app.Store.CancelRestore();
            return;
        }
        // Erst nach dem Ja ablegen: ein Neustart während der offenen Frage (Auto-Update, Abmelden) darf nichts ersetzen.
        try
        {
            app.Store.StageRestore(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = L.T("Wiederherstellen fehlgeschlagen: ", "Restore failed: ") + ex.Message;
            return;
        }
        if ((System.Windows.Application.Current as App)?.Restart(null) != true) app.Store.CancelRestore();
    }
}

public static class ThemeHelper
{
    private static ThemeMode _mode;
    private static bool _watching;

    public static void Apply(ThemeMode mode)
    {
        _mode = mode;
        if (!_watching)
        {
            _watching = true;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category != Microsoft.Win32.UserPreferenceCategory.General || _mode != ThemeMode.System) return;
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (_mode == ThemeMode.System && Controls.Design.Current != SystemLook()) Controls.Design.Apply(SystemLook());
                });
            };
        }
        Controls.Design.Apply(mode switch
        {
            ThemeMode.Light => Controls.Look.Light,
            ThemeMode.Warm => Controls.Look.Warm,
            ThemeMode.Dark => Controls.Look.Dark,
            _ => SystemLook(),
        });
    }

    private static Controls.Look SystemLook()
    {
        try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is 1 ? Controls.Look.Light : Controls.Look.Dark; }
        catch { return Controls.Look.Dark; }
    }
}
