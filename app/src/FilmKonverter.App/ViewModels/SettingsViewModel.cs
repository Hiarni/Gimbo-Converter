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
        new(ThemeMode.Dark, L.T("Dunkel", "Dark")),
        new(ThemeMode.Light, L.T("Hell", "Light")),
        new(ThemeMode.System, L.T("Wie Windows", "Like Windows")),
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

    /// <summary>Für begrenzte Zahlen: meldet immer eine Änderung, damit das Feld den begrenzten Wert zeigt
    /// (Eingabe 0 → 1 bei schon gespeicherter 1 sähe Set sonst nicht als Änderung, im Feld bliebe 0 stehen).</summary>
    private void SetClamped(int current, int value, Action<int> apply, [CallerMemberName] string? name = null)
    {
        Set(current, value, apply, name);
        OnPropertyChanged(name);
    }

    // ---------------- Darstellung ----------------

    public ThemeMode Theme
    {
        get => S.Theme;
        set => Set(S.Theme, value, v => { S.Theme = v; ThemeHelper.Apply(v); });
    }

    public bool SidebarExpanded
    {
        get => S.SidebarExpanded;
        set => Set(S.SidebarExpanded, value, v =>
        {
            S.SidebarExpanded = v;
            if (System.Windows.Application.Current?.MainWindow is MainWindow mw && mw.RootNavigation.IsPaneOpen != v) mw.RootNavigation.IsPaneOpen = v;
        });
    }

    // ---------------- Start und Hintergrund ----------------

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
            var err = Autostart.Set(v);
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

    // ---------------- Arbeitsweise ----------------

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
            FilmKonverter.Core.Library.DataStore.Share = v;
            FilmKonverter.Core.Library.DataStore.ResetUsable();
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

    // ---------------- Hinweise ----------------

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

    private static string PushHint => L.T("ntfy-Adresse (z. B. https://ntfy.sh/ein-langes-geheimes-thema, App „ntfy“ aufs Handy) oder Discord-Webhook. Gesendet wird, was auch als Windows-Hinweis kommt.",
        "ntfy address (e.g. https://ntfy.sh/a-long-secret-topic, app “ntfy” on the phone) or a Discord webhook. Sent is what also appears as a Windows notification.");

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
        set => SetClamped(S.LogRetentionDays, Math.Max(0, value), v => S.LogRetentionDays = v);
    }

    // ---------------- Daten ----------------

    public string DataFolder => App.ScreenshotFolder is null ? app.Store.Folder : @"C:\Users\Gimbo\AppData\Roaming\GimboKonverter";
    public string ComputerName => App.ScreenshotFolder is null ? Environment.MachineName : "PC-1";
    public string AppVersion => typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "";

    public string TotalSaved => app.Stats.BytesSaved > 0 ? Fmt.Size(app.Stats.BytesSaved) : "0 GB";
    public string TotalFiles => (app.Stats.FilesEncoded + app.Stats.FilesReplaced).ToString("N0", Fmt.De);
    public string TotalReplaced => app.Stats.FilesReplaced.ToString("N0", Fmt.De);
    public string TotalTime => TimeSpan.FromSeconds(app.Stats.EncodeSeconds).TotalHours.ToString("N1", Fmt.De) + " h";
    public string Since => app.Stats.FirstRun?.ToString(L.German ? "dd.MM.yyyy" : "d", L.Culture) ?? "-";

    public void RefreshStats()
    {
        OnPropertyChanged(nameof(TotalSaved));
        OnPropertyChanged(nameof(TotalFiles));
        OnPropertyChanged(nameof(TotalReplaced));
        OnPropertyChanged(nameof(TotalTime));
        OnPropertyChanged(nameof(Since));
        OnPropertyChanged(nameof(ScheduleText));
    }

    // ---------------- Programm-Update ----------------

    private AppRelease? _appOffer;

    [ObservableProperty] private string _appUpdateText = L.T("Noch nicht gesucht.", "Not checked yet.");
    [ObservableProperty] private bool _appUpdateAvailable;
    [ObservableProperty] private bool _appUpdating;
    [ObservableProperty] private double _appUpdateProgress;

    public bool CheckForAppUpdates { get => S.CheckForAppUpdates; set => Set(S.CheckForAppUpdates, value, v => S.CheckForAppUpdates = v); }

    public bool AutoInstallUpdates { get => S.AutoInstallUpdates; set => Set(S.AutoInstallUpdates, value, v => S.AutoInstallUpdates = v); }

    public string AppUpdateFolder
    {
        get => S.AppUpdateFolder;
        set => Set(S.AppUpdateFolder, (value ?? "").Trim().Trim('"'), v => S.AppUpdateFolder = v);
    }

    private static Version CurrentVersion => AppUpdate.Norm(typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0));

    /// <summary>Über winget installiert: Update über winget, der Update-Ordner wird nicht genutzt und ausgeblendet.</summary>
    public bool ShowAppUpdateFolder => !App.InstalledByWinget;

    private async Task<(AppRelease? Offer, string Text)> FindAppUpdateAsync() =>
        App.InstalledByWinget ? await FindWingetUpdateAsync() : await FindOwnUpdateAsync();

    /// <summary>winget-Installation: angeboten wird, was winget schon kennt. Ein neueres GitHub-Release, das Microsoft noch prüft,
    /// wird nur genannt; scheitert die winget-Abfrage, zählt GitHub (das Hilfsskript meldet dann, falls winget noch nichts hat).</summary>
    private async Task<(AppRelease? Offer, string Text)> FindWingetUpdateAsync()
    {
        AppRelease? fromGitHub = null;
        Version? inWinget = null;
        var wingetOk = false;
        using var http = AppUpdate.CreateClient();
        try
        {
            inWinget = await WingetPackage.CheckAsync(http);
            wingetOk = true;
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
        }
        try
        {
            fromGitHub = await AppUpdate.CheckGitHubAsync(http);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
        }
        var current = CurrentVersion;
        if (inWinget is { } w && w > current)
        {
            var offer = new AppRelease(w, "winget");
            return (offer, L.T($"Neue Version {offer.VersionText} verfügbar (winget).", $"New version {offer.VersionText} available (winget)."));
        }
        if (fromGitHub is { } g && g.Version > current)
        {
            if (!wingetOk)
                return (new AppRelease(g.Version, "winget"), L.T($"Neue Version {g.VersionText} verfügbar (winget).", $"New version {g.VersionText} available (winget)."));
            return (null, L.T($"Version {g.VersionText} ist erschienen und kommt in den nächsten Tagen über winget (Microsoft prüft neue Versionen vor der Freigabe). Installiert ist {current.ToString(3)}.",
                              $"Version {g.VersionText} has been released and arrives via winget in the next days (Microsoft reviews new versions first). Installed: {current.ToString(3)}."));
        }
        if (!wingetOk && fromGitHub is null)
            return (null, L.T("GitHub nicht erreichbar.", "GitHub not reachable."));
        return (null, L.T($"Aktuell (Version {current.ToString(3)}, installiert über winget).", $"Up to date (version {current.ToString(3)}, installed via winget)."));
    }

    private async Task<(AppRelease? Offer, string Text)> FindOwnUpdateAsync()
    {
        AppRelease? fromGitHub = null, fromFolder = null;
        string? githubError = null;
        try
        {
            using var http = AppUpdate.CreateClient();
            fromGitHub = await AppUpdate.CheckGitHubAsync(http);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            githubError = ex is InvalidOperationException ? ex.Message : L.T("GitHub nicht erreichbar.", "GitHub not reachable.");
        }
        var folder = S.AppUpdateFolder;
        if (folder.Length > 0) fromFolder = await Task.Run(() => AppUpdate.CheckFolder(folder));
        var offer = AppUpdate.NewerThan(CurrentVersion, fromGitHub, fromFolder);
        if (offer is not null)
            return (offer, L.T($"Neue Version {offer.VersionText} verfügbar ({SourceText(offer)}).", $"New version {offer.VersionText} available ({SourceText(offer)})."));
        var newest = new[] { fromGitHub, fromFolder }.Where(r => r is not null).Select(r => r!.VersionText).FirstOrDefault();
        if (newest is not null || githubError is null)
            return (null, L.T($"Aktuell (Version {CurrentVersion.ToString(3)}).", $"Up to date (version {CurrentVersion.ToString(3)})."));
        return (null, folder.Length > 0 ? L.T($"{githubError} Im Update-Ordner liegt keine neuere Version.", $"{githubError} The update folder holds no newer version.") : githubError);
    }

    private static string SourceText(AppRelease r) => r.Source == "winget" ? "winget" : r.LocalFile is null ? "GitHub" : L.T("Update-Ordner", "update folder");

    [RelayCommand]
    private async Task CheckAppUpdateAsync()
    {
        if (AppUpdating) return;
        AppUpdateText = L.T("Suche …", "Checking …");
        S.LastAppUpdateCheckUtc = DateTime.UtcNow;
        (_appOffer, AppUpdateText) = await FindAppUpdateAsync();
        AppUpdateAvailable = _appOffer is not null;
    }

    private bool _dailyBusy;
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
            var notes = new List<string>();

            try
            {
                (_appOffer, AppUpdateText) = await FindAppUpdateAsync();
                AppUpdateAvailable = _appOffer is not null;
                if (_appOffer is { } o)
                    notes.Add(L.T($"Gimbo {o.VersionText} (Einstellungen → Daten und Info → Jetzt aktualisieren)", $"Gimbo {o.VersionText} (Settings → Data and info → Update now)"));
            }
            catch (Exception ex)
            {
                app.WriteLog("Programm-Update: Suche fehlgeschlagen: " + ex.Message);
            }

            if (await app.Ffmpeg.CheckQuietAsync() is { } ff)
                notes.Add(L.T($"ffmpeg {ff} (Seite ffmpeg → Aktualisieren)", $"ffmpeg {ff} (page ffmpeg → Update)"));

            if (notes.Count == 0) return;
            app.Run.UpdateNotice = L.T("Neue Version verfügbar: ", "New version available: ") + string.Join(L.T(" · ", " · "), notes)
                                   + (S.AutoInstallUpdates && !(_appOffer is { } failed && FailedRecently(failed.VersionText))
                                       ? L.T(". Wird automatisch installiert, sobald gerade nichts bearbeitet wird.", ". Installed automatically as soon as nothing is being processed.")
                                       : L.T(". Installiert wird erst auf Knopfdruck.", ". Nothing is installed until you press the button."));
            var key = string.Join("|", notes);
            if (_notified.Add(key))
                (System.Windows.Application.Current as App)?.Tray?.Notify(App.Title, L.T("Neue Version verfügbar: ", "New version available: ") + string.Join(", ", notes.Select(n => n.Split(" (")[0])));
        }
        finally
        {
            _dailyBusy = false;
        }
        await AutoInstallAsync();
    }

    private bool _autoBusy;

    /// <summary>Einstellung „Updates automatisch installieren“: spielt gefundene Updates ein, sobald nichts bearbeitet wird
    /// (nach der täglichen Suche und alle paar Minuten). ffmpeg zuerst, es braucht keinen Neustart. Dieselbe Version wird
    /// höchstens alle 6 Stunden versucht (gespeichert, damit z. B. ein winget, das die Version noch nicht hat, keine
    /// Neustart-Schleife auslöst).</summary>
    public async Task AutoInstallAsync()
    {
        // Ohne tägliche Suche ist der Schalter in den Einstellungen ausgegraut: dann auch nichts von selbst einspielen.
        if (App.ScreenshotFolder is not null || !S.AutoInstallUpdates || !S.CheckForAppUpdates || _autoBusy || !app.MayAutoUpdate()) return;
        _autoBusy = true;
        try
        {
            if (app.Ffmpeg.UpdateAvailable && TryAttempt("ffmpeg"))
            {
                if (await app.Ffmpeg.InstallAutomaticallyAsync())
                    app.Run.UpdateNotice = L.T("ffmpeg wurde automatisch aktualisiert. ", "ffmpeg was updated automatically. ") + app.Ffmpeg.UpdateText;
                else
                    app.WriteLog("ffmpeg-Update: automatisch nicht moeglich: " + app.Ffmpeg.UpdateText);
            }
            if (_appOffer is { } offer && AppUpdateAvailable && app.MayAutoUpdate() && !FailedRecently(offer.VersionText) && TryAttempt("gimbo-" + offer.VersionText))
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

    // Startete diese Version zuletzt nicht: eine Woche nur auf Knopfdruck. Danach wieder automatisch (es kann ein kurzer
    // Virenscanner-Zugriff gewesen sein, oder dieselbe Nummer wurde neu veröffentlicht).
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

    /// <summary>Neustart nach einem automatischen Update: ein verstecktes Fenster bleibt versteckt, ein wartender Dauerbetrieb
    /// wird ohne Rückfrage beendet und nach dem Neustart fortgesetzt.</summary>
    private string AutoRestartArgs()
    {
        var args = "";
        // Versteckt (Infobereich) und in der Taskleiste minimiert getrennt: sonst verschwände ein minimiertes Fenster nach dem
        // Neustart im Infobereich, auch wenn Minimieren dort nicht hinführt.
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
            if (app.Run.RunProfile is { } rp
                && (S.FindProfile(rp.Name) ?? S.Profiles.FirstOrDefault(x => PathText.Same(x.InputDir, rp.InputDir) && PathText.Same(x.OutputDir, rp.OutputDir))) is { } now
                && S.SelectedProfile != now.Name)
            {
                S.SelectedProfile = now.Name;
                app.Save();
            }
            app.Run.CancelAndWait(TimeSpan.FromSeconds(10));
            args += " --lauf-fortsetzen";
        }
        return args.Trim();
    }

    // Ein laufendes ffmpeg-Update zählt immer: der Neustart bräche es mitten im Entpacken ab (das eigene Programm-Update nimmt
    // ignoreUpdateBusy beim automatischen Update aus, nicht das von ffmpeg).
    private bool AppBlocked(bool auto) => (auto ? !app.MayAutoUpdate(ignoreUpdateBusy: true) : app.WorkInProgress) || app.Ffmpeg.Updating;

    private CancellationTokenSource? _appUpdateCts;

    /// <summary>Das Programm-Update wird geladen und geprüft (noch nicht eingesetzt). Beim Beenden in dieser Zeit fragt das Fenster nach;
    /// danach wird ohne Rückfrage getauscht und neu gestartet.</summary>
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

    /// <summary>Knopf „Jetzt aktualisieren“ in der Benachrichtigung. Die bleibt Tage im Infocenter; nach einem Neustart (oder wenn
    /// Windows Gimbo erst für den Klick startet) ist das gefundene Update nicht mehr im Speicher: dann erst suchen.</summary>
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
        if (App.InstalledByWinget)
        {
            UpdateWithWinget(offer, auto);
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
            // Im Hintergrund: aus dem Update-Ordner (ohne .sha256) gäbe es sonst kein echtes await, und Kopieren bzw. Entpacken
            // der großen EXE vom Netzlaufwerk liefe auf dem UI-Thread (Fenster hängt, „Abbrechen“ geht nicht).
            newExe = await Task.Run(() => AppUpdate.PrepareAsync(http, offer, exe, progress, cts.Token, detail));
            // Ist gerade die Beenden-Rückfrage offen („Gerade wird ein Update geladen …“), deren Antwort abwarten: „Ja“ bricht das
            // Update ab (nichts geändert), „Nein“ lässt es weiterlaufen. Ein Neustart jetzt würde scheitern und das Update verwerfen.
            while (System.Windows.Application.Current?.MainWindow is MainWindow { IsClosing: true } && !cts.IsCancellationRequested)
                await Task.Delay(200);
            // Wie bei Defragger und Backup: geladen und geprüft wird ohne weitere Rückfrage eingesetzt und neu gestartet
            // (der Klick auf „Jetzt aktualisieren“ war die Zustimmung). Hat inzwischen eine Arbeit begonnen, bleibt alles beim Alten.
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

    /// <summary>winget tauscht die EXE nur, wenn Gimbo beendet ist: Ein Hilfsskript wartet darauf, ruft „winget upgrade“ auf
    /// und startet Gimbo danach mit dem Ergebnis neu. Das Konsolenfenster zeigt den Fortschritt (beim automatischen Update unsichtbar).</summary>
    private void UpdateWithWinget(AppRelease offer, bool auto)
    {
        if (App.ExePath is not { } exe) return;
        if (!auto && !Dialog.OkCancel(L.T($"Gimbo wird jetzt beendet und mit winget auf Version {offer.VersionText} aktualisiert. Ein Konsolenfenster zeigt den Fortschritt, danach startet Gimbo neu.",
                                 $"Gimbo now closes and is updated to version {offer.VersionText} with winget. A console window shows the progress, then Gimbo restarts.")))
            return;
        if (AppBlocked(auto)) return;
        // Beenden-Rückfrage offen: der Neustart schlüge fehl, nachdem der Dauerbetrieb schon gestoppt wäre. Beim nächsten Mal erneut.
        if (System.Windows.Application.Current?.MainWindow is MainWindow { IsClosing: true }) return;
        string script;
        try
        {
            script = Path.Combine(Path.GetTempPath(), $"gimbo-winget-update-{Guid.NewGuid().ToString("N")[..6]}.cmd");
            File.WriteAllText(script, WingetPackage.UpgradeScript(), new System.Text.UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppUpdateText = L.T("Update fehlgeschlagen: ", "Update failed: ") + ex.Message;
            return;
        }
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c \"\"{script}\"\"") { UseShellExecute = false, CreateNoWindow = auto };
        psi.Environment["GIMBO_EXE"] = exe;
        psi.Environment["GIMBO_PID"] = Environment.ProcessId.ToString();
        psi.Environment["GIMBO_ARGS"] = auto ? AutoRestartArgs() : "";
        app.WriteLog($"Programm-Update über winget: {CurrentVersion.ToString(3)} -> {offer.VersionText}");
        if ((System.Windows.Application.Current as App)?.ExitAndStart(psi, quiet: auto) == false)
        {
            try { File.Delete(script); } catch { }
            AppUpdateText = L.T("Update abgebrochen, es wurde nichts geändert.", "Update cancelled, nothing was changed.");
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

    private static void OpenUrl(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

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
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true });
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
                "Replace all settings and profiles with the backup? Gimbo restarts for this. The previous state stays as “settings.vor-wiederherstellung.json” in the data folder.")))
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

    [RelayCommand]
    private void ResetStats()
    {
        var answer = Dialog.Ask(L.T("Gesamtstatistik auf null setzen?", "Reset the overall statistics to zero?"));
        if (!answer) return;
        app.Stats.BytesSaved = 0;
        app.Stats.FilesEncoded = 0;
        app.Stats.FilesReplaced = 0;
        app.Stats.EncodeSeconds = 0;
        app.Stats.FirstRun = null;
        app.SaveStats();
        RefreshStats();
    }
}

public static class ThemeHelper
{
    public static void Apply(ThemeMode mode)
    {
        // Eigene Farben (Controls.ThemeBrushes) hängen am Designwechsel von WPF-UI und stellen sich danach selbst um.
        Controls.ThemeBrushes.Ensure();
        var window = System.Windows.Application.Current?.MainWindow;
        if (mode == ThemeMode.System)
        {
            if (window is not null) Wpf.Ui.Appearance.SystemThemeWatcher.Watch(window);
            var sys = Wpf.Ui.Appearance.ApplicationThemeManager.GetSystemTheme();
            var dark = sys == Wpf.Ui.Appearance.SystemTheme.Dark;
            ApplyTheme(dark ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light);
            return;
        }
        if (window is not null) Wpf.Ui.Appearance.SystemThemeWatcher.UnWatch(window);
        ApplyTheme(mode == ThemeMode.Light
            ? Wpf.Ui.Appearance.ApplicationTheme.Light
            : Wpf.Ui.Appearance.ApplicationTheme.Dark);
    }

    /// <summary>
    /// Sonst Windows-Akzent. Im Screenshot-Modus immer das Gimbo-Türkis (Windows-Akzent #00B7C3, Abstufungen wie beim Systemakzent),
    /// damit die README-Bilder überall gleich aussehen; der GitHub-Build hätte sonst das Windows-Blau. Der Akzent wird vor dem
    /// Designwechsel gesetzt, weil ThemeBrushes beim Wechsel die Akzentflächen nachbessert.
    /// </summary>
    private static void ApplyTheme(Wpf.Ui.Appearance.ApplicationTheme theme)
    {
        if (App.ScreenshotFolder is null)
        {
            Wpf.Ui.Appearance.ApplicationThemeManager.Apply(theme);
            return;
        }
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(System.Windows.Media.Color.FromRgb(0x00, 0xB7, 0xC3), theme);
        Wpf.Ui.Appearance.ApplicationThemeManager.Apply(theme, updateAccent: false);
    }
}
