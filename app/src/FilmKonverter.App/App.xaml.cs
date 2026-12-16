using System.Windows;
using System.Windows.Threading;
using FilmKonverter.App.Services;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App;

public partial class App : Application
{
    public static string Title => L.T("Gimbo Konverter", "Gimbo Converter");

    public static string? ScreenshotFolder { get; private set; }

    public static Core.Util.UiLanguage? LanguageOverride { get; private set; }

    public static bool StartedByAutostart { get; private set; }

    /// <summary>Neustart nach einem automatischen Update: der vorher wartende Dauerbetrieb läuft weiter.</summary>
    public static bool ResumeRun { get; private set; }

    /// <summary>Pfad der laufenden EXE.</summary>
    public static string? ExePath { get; } = Environment.ProcessPath;

    private SingleInstance? _instance;
    public TrayIcon? Tray { get; private set; }

    public bool ExitRequested { get; private set; }

    public bool SessionIsEnding { get; private set; }

    static App()
    {
        EventManager.RegisterClassHandler(typeof(FrameworkElement), System.Windows.Input.Keyboard.PreviewGotKeyboardFocusEvent,
            new System.Windows.Input.KeyboardFocusChangedEventHandler(OnPreviewFocus), handledEventsToo: true);
    }

    private static void OnPreviewFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is FrameworkElement fe && fe.FocusVisualStyle is not null && !WantsFocusFrame(fe)) fe.FocusVisualStyle = null;
    }

    private static bool WantsFocusFrame(FrameworkElement fe) => fe is
        System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Controls.PasswordBox or
        System.Windows.Controls.ComboBox or System.Windows.Controls.ComboBoxItem or System.Windows.Controls.ListBoxItem or
        System.Windows.Controls.TabItem or System.Windows.Controls.TreeViewItem or System.Windows.Controls.MenuItem or System.Windows.Controls.Slider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains(InstallInfo.UninstallArg))
        {
            // Vom Setup beim Entfernen gestartet: ohne Fenster und ohne Einstellungen zu laden aufräumen. Läuft diese Installation
            // noch, zuerst sanft beenden (eine portable Kopie an anderem Ort läuft weiter).
            InstallInfo.CloseRunning(ExePath);
            InstallInfo.Cleanup(ExePath);
            Shutdown(0);
            return;
        }
        var i = Array.IndexOf(e.Args, "--screenshots");
        if (i >= 0 && i + 1 < e.Args.Length) ScreenshotFolder = e.Args[i + 1];
        StartedByAutostart = e.Args.Contains(Autostart.Argument);
        ResumeRun = e.Args.Contains("--lauf-fortsetzen");
        var li = Array.IndexOf(e.Args, "--lang");
        if (li >= 0 && li + 1 < e.Args.Length)
            LanguageOverride = e.Args[li + 1].StartsWith("de", StringComparison.OrdinalIgnoreCase) ? Core.Util.UiLanguage.German : Core.Util.UiLanguage.English;
        var restarted = e.Args.Contains("--restart");

        DispatcherUnhandledException += OnUnhandled;
        SessionEnding += (_, _) =>
        {
            if (!_ranAsMain) return;
            SessionIsEnding = true;
            try { AppState.Instance.Save(); } catch { }
            if (AppState.Instance.Run.IsBusy) AppState.Instance.Run.CancelAndWait(TimeSpan.FromSeconds(6));
            if (AppState.Instance.Convert.IsRunning) AppState.Instance.Convert.CancelAndWait(TimeSpan.FromSeconds(4));
            if (AppState.Instance.Repair.IsRunning) AppState.Instance.Repair.CancelAndWait(TimeSpan.FromSeconds(4));
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            try { AppState.Instance.WriteLog("ABSTURZ " + args.ExceptionObject); } catch { }
            // Der Prozess endet gleich: kurz nach einem Update die alte Version zurücklegen und starten.
            if (args.IsTerminating) StartOldVersion(late: true);
        };

        _args = e.Args;
        try
        {
            StartUp(e, restarted);
        }
        catch (Exception ex)
        {
            // Ohne Fenster würde der Prozess unsichtbar weiterlaufen und den Mutex halten.
            try { AppState.Instance.WriteLog("STARTFEHLER " + ex); } catch { }
            if (TryRollback()) return;
            if (ScreenshotFolder is not null)
            {
                try { File.WriteAllText(Path.Combine(ScreenshotFolder, "FEHLER.txt"), ex.ToString()); } catch { }
            }
            else
            {
                MessageBox.Show(L.T("Das Programm konnte nicht starten:\n\n", "The program could not start:\n\n") + ex.Message,
                    Title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            Tray?.Dispose();
            Tray = null;
            _instance?.Dispose();
            _instance = null;
            Shutdown(1);
        }
    }

    private void StartUp(StartupEventArgs e, bool restarted)
    {
        _rollbackUntil = DateTime.UtcNow.AddMinutes(3);
        // Aufruf aus dem Rechtsklickmenü: Auftrag ablegen. Läuft das Programm schon, holt die laufende Instanz ihn ab
        // (der Explorer startet je gewählter Datei einen Prozess, so landen alle in einer Auswahl).
        var shellRequest = ScreenshotFolder is null ? ShellRequests.Parse(e.Args) : null;
        string? requestFile = null;
        if (shellRequest is not null)
        {
            try { requestFile = ShellRequests.Write(ShellRequests.DefaultFolder, shellRequest); }
            catch { }
        }
        if (ScreenshotFolder is null)
        {
            _instance = new SingleInstance(restarted ? TimeSpan.FromSeconds(30) : TimeSpan.Zero);
            if (!_instance.IsFirst)
            {
                // Mehrfachauswahl startet je Datei einen Prozess: nur der erste zeigt den Hinweis.
                var firstHint = false;
                using var hint = _instance.OtherIsElevated ? new Mutex(true, @"Local\GimboKonverter.Hinweis", out firstHint) : null;
                if (_instance.OtherIsElevated && firstHint)
                    MessageBox.Show(L.T("Gimbo Converter läuft schon mit Administratorrechten und lässt sich von hier aus nicht nach vorne holen. Bitte dort weiterarbeiten oder es zuerst beenden.",
                            "Gimbo Converter is already running with administrator rights and cannot be brought to the front from here. Please continue there or close it first."),
                        Title, MessageBoxButton.OK, MessageBoxImage.Information);
                _instance.SignalFirst();
                // Holt die laufende Instanz den Auftrag nicht ab, weil sie gerade beendet wird: selbst übernehmen.
                // 45 s: Beenden kann Läufe bis zu 3 × 10 s abwarten.
                if (requestFile is null || _instance.OtherIsElevated || !_instance.TakeOverIfFreed(requestFile, TimeSpan.FromSeconds(45)))
                {
                    // Die Instanz mit Adminrechten holt ihn nie ab: sonst liefe er beim nächsten normalen Start ungefragt.
                    if (_instance.OtherIsElevated && requestFile is not null) try { File.Delete(requestFile); } catch { }
                    _instance.Dispose();
                    _instance = null;
                    Shutdown(0);
                    return;
                }
            }
            _instance.OnShowRequested(() => Dispatcher.BeginInvoke(() => { ShowMainWindow(); ScheduleShellRequests(); }));
        }

        _ranAsMain = true;
        var app = AppState.Instance;
        var s = app.Settings;
        if (e.Args.Contains("--nach-update"))
            app.Run.UpdateNotice = L.T($"Gimbo wurde auf Version {SettingsViewModel_Version()} aktualisiert.", $"Gimbo was updated to version {SettingsViewModel_Version()}.");
        var fi = Array.IndexOf(e.Args, FailedUpdateArg);
        if (fi >= 0 && fi + 1 < e.Args.Length)
        {
            s.FailedAppVersion = e.Args[fi + 1];
            s.FailedAppVersionUtc = DateTime.UtcNow;
            app.Save();
            app.WriteLog($"Programm-Update auf {s.FailedAppVersion} gescheitert: eine Woche lang nicht automatisch eingespielt");
            app.Run.UpdateNotice = L.T($"Das Update auf {s.FailedAppVersion} ließ sich nicht starten, die bisherige Version läuft weiter.",
                $"The update to {s.FailedAppVersion} could not start, the previous version keeps running.");
        }
        // Einstellungen nicht lesbar (Ersatzwerte, nur lesen): nichts nach außen angleichen, sonst würden Autostart, Rechtsklickmenü
        // und Startmenü-Eintrag nach Standardwerten statt nach den echten Einstellungen umgestellt.
        var trusted = ScreenshotFolder is null && !app.Store.ReadOnlyFallback;
        app.Store.CleanLogs(s.LogRetentionDays);
        if (trusted) Autostart.Sync(s.StartWithWindows);
        if (trusted) ExplorerMenu.Sync(s.ShellMenu, app.WriteLog);
        // Installierte Fassung: nach einem Update aus dem Programm die Version unter „Apps“ nachziehen.
        if (ScreenshotFolder is null) _ = Task.Run(() => InstallInfo.RefreshVersion(ExePath, SettingsViewModel_Version()));

        var window = new MainWindow();
        MainWindow = window;

        var toastStart = ScreenshotFolder is null && Notifier.StartedByToast(e.Args);
        if (ScreenshotFolder is null)
        {
            // Hinweise als Windows-Benachrichtigung (Rückfall: eigenes Hinweisfenster), nie im Screenshot-Modus.
            Notices = new Notifier(OnNoticeAction) { LogSink = app.WriteLog };
            var host = new AppTrayHost(this, app);
            _trayHost = host;
            Tray = new TrayIcon(host, Notices)
            {
                LogSink = app.WriteLog,
                Enrich = n => n.Kind == NoticeKind.Update ? n with { CanInstallUpdate = app.SettingsPage.AppUpdateAvailable } : n,
            };
            // Erst anmelden, dann zeigen: Kommt das Symbol erst später (Explorer antwortet beim Windows-Start nicht), erfährt
            // es das Fenster und versteckt sich erst dann in den Infobereich.
            Tray.AvailableChanged += window.OnTrayAvailableChanged;
            Tray.Visible = s.ShowTrayIcon;
            // Anmelden (Klicks auf Benachrichtigungen kommen an) erst, wenn das Fenster steht; nach Start per Benachrichtigung gleich.
            if (toastStart) Notices.Register();
            else Dispatcher.BeginInvoke(() => Notices?.Register(), DispatcherPriority.ApplicationIdle);
            void Deliver(Notice notice, string title, string text, bool warn)
            {
                Tray?.Notify(notice);
                var push = app.Settings.PushUrl;
                if (push.Length > 0)
                    PushNotify.Fire(push, title, text, warn, err => { try { app.WriteLog("Handy-Benachrichtigung fehlgeschlagen: " + err); } catch { } });
            }
            void Notify(string title, string text, bool warn)
            {
                if (!app.Settings.Notifications && !warn) return;
                Deliver(Notice.From(title, text, warn), title, text, warn);
            }
            app.Run.Notify += (title, text, warn) =>
            {
                if (!app.Settings.Notifications && !warn) return;
                Deliver(RunNotice(app, title, text, warn), title, text, warn);
            };
            // Meldungen je Datei hängen nur an "Für jede fertige Datei" (prüft der Lauf selbst), nicht an "Wenn ein Lauf fertig ist".
            app.Run.NotifyFile += (title, text) => Deliver(new Notice(NoticeKind.Done, title, text) { ReplaceKey = Notice.ReplaceFile }, title, text, false);
            app.Convert.Notify += Notify;
            app.Repair.Notify += Notify;
        }

        // Neustart nach einem automatischen Update: war das Fenster versteckt (Infobereich) oder in der Taskleiste minimiert, bleibt es so.
        var keepHidden = e.Args.Contains("--versteckt");
        var keepMinimized = e.Args.Contains("--minimiert");
        var hidden = shellRequest is null && ((StartedByAutostart && s.AutostartMinimized) || s.StartMinimized || toastStart || keepHidden || keepMinimized);
        window.Loaded += (_, _) => ScheduleShellRequests();
        if (hidden && ScreenshotFolder is null)
        {
            // Ganz in den Infobereich nur beim Windows-Start mit "nur im Infobereich" oder wenn Minimieren ohnehin dorthin führt;
            // sonst minimiert in der Taskleiste. Startet Windows das Programm für einen Klick auf eine Benachrichtigung,
            // entscheidet die Aktion (Öffnen holt das Fenster, „Zielordner“ öffnet nur den Ordner).
            // Versteckt wird erst, wenn das Symbol wirklich da ist (MainWindow.OnLoaded), sonst bleibt es in der Taskleiste.
            window.StartHidden = s.ShowTrayIcon && ((StartedByAutostart && s.AutostartMinimized) || s.MinimizeToTray || toastStart || keepHidden);
            window.WindowState = WindowState.Minimized;
        }
        if (toastStart) BeginToastLaunch(s);
        else _toastSettled.TrySetResult();
        window.Show();
        // Erst nach gelungenem Start: bis dahin bleibt die alte Version als .old für die Rücknahme liegen (siehe OnStartup).
        if (ScreenshotFolder is null && Environment.ProcessPath is { } exe)
        {
            if (!File.Exists(exe + ".old") && !File.Exists(exe + ".new")) Core.Util.AppUpdate.CleanupOld(exe);
            // Nach einem Update: .old bleibt 2 Minuten für die Rücknahme (auch Fehler beim Laden des Fensters), dann bis zu 10 Minuten
            // lang erneut versuchen (die alte bzw. gescheiterte Version beendet sich erst Sekunden später). Bliebe .old liegen, nähme
            // ein späterer, ganz anderer Fehler diese funktionierende Version zurück.
            else _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromMinutes(2));
                for (var i = 0; i < 16 && (File.Exists(exe + ".old") || File.Exists(exe + ".new")); i++)
                {
                    if (!AppState.Instance.UpdateInProgress) Core.Util.AppUpdate.CleanupOld(exe);
                    await Task.Delay(TimeSpan.FromSeconds(30));
                }
            });
        }
    }

    public void ShowMainWindow()
    {
        if (MainWindow is not MainWindow w) return;
        w.ShowFromTray();
    }

    private DispatcherTimer? _shellTimer;

    /// <summary>Aufträge aus dem Rechtsklickmenü kurz sammeln (der Explorer startet je Datei einen Prozess) und dann ausführen.</summary>
    private void ScheduleShellRequests()
    {
        if (_shellTimer is null)
        {
            _shellTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _shellTimer.Tick += (_, _) =>
            {
                _shellTimer.Stop();
                if (MainWindow is not MainWindow w || !w.IsLoaded || w.IsClosing || ExitRequested) { _shellTimer.Start(); return; }
                foreach (var r in ShellRequests.Take(ShellRequests.DefaultFolder))
                {
                    AppState.Instance.WriteLog($"Rechtsklickmenü: {r.Action}, {r.Paths.Count} Pfad(e)");
                    w.RunShellAction(r.Action, r.Paths);
                }
            };
        }
        _shellTimer.Stop();
        _shellTimer.Start();
    }

    // ---------------- Start durch Klick auf eine Benachrichtigung ----------------

    private readonly TaskCompletionSource _toastSettled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _toastLaunchPending;
    private bool _exitAfterToastFolder;
    private DispatcherTimer? _toastLaunchTimer;

    /// <summary>Fertig, sobald klar ist, wofür Windows das Programm über eine Benachrichtigung gestartet hat (sonst sofort).
    /// Bis dahin wartet der Programmstart mit Arbeit (Werkzeuge, Update-Suche, automatischer Laufstart), damit ein Start nur
    /// für „Zielordner“ nichts anstößt, bevor sich das Programm wieder beendet.</summary>
    public Task ToastSettled => _toastSettled.Task;

    private void BeginToastLaunch(Core.Settings.AppSettings s)
    {
        _toastLaunchPending = true;
        _exitAfterToastFolder = NoticeRules.ExitAfterToastFolder(s.StartWithWindows, s.ShowTrayIcon);
        // Kommt die Aktion nicht an, nicht unsichtbar weiterlaufen, wenn das Programm sonst nicht im Hintergrund liefe.
        _toastLaunchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _toastLaunchTimer.Tick += (_, _) =>
        {
            if (!_toastLaunchPending) return;
            EndToastLaunch();
            try { AppState.Instance.WriteLog("Start über Benachrichtigung: keine Aktion angekommen."); } catch { }
            if (_exitAfterToastFolder) ShowMainWindow();
        };
        _toastLaunchTimer.Start();
    }

    private void EndToastLaunch()
    {
        _toastLaunchPending = false;
        _toastLaunchTimer?.Stop();
        _toastLaunchTimer = null;
        _toastSettled.TrySetResult();
    }

    public Notifier? Notices { get; private set; }

    private AppTrayHost? _trayHost;

    /// <summary>Klick auf einen Hinweis oder einen seiner Knöpfe (Windows-Benachrichtigung oder eigenes Hinweisfenster).</summary>
    private void OnNoticeAction(string action, string path)
    {
        if (MainWindow is not MainWindow w)
        {
            HandleNoticeAction(action, path);
            return;
        }
        // Alles außer „Zielordner“ zeigt das Fenster: dann nicht erst noch verstecken. Ausgeführt wird erst, wenn das Fenster
        // geladen ist (beim Start über eine Benachrichtigung meldet Windows den Klick schon vorher).
        if (action != Notifier.ActionFolder) w.StartHidden = false;
        w.WhenReady(() => HandleNoticeAction(action, path));
    }

    private void HandleNoticeAction(string action, string path)
    {
        var launch = _toastLaunchPending;
        if (launch) EndToastLaunch();
        switch (action)
        {
            case Notifier.ActionFolder:
                AppTrayHost.OpenFolder(path.Length > 0 ? path : _trayHost?.TargetFolder() ?? "");
                // Nur für den Ordner gestartet und das Fenster nie gezeigt: wieder beenden (siehe NoticeRules.ExitAfterToastFolder).
                if (launch && _exitAfterToastFolder && MainWindow is MainWindow mw && !mw.IsShownToUser)
                {
                    try { AppState.Instance.WriteLog("Start über Benachrichtigung nur für den Zielordner: beende wieder."); } catch { }
                    ExitApp();
                }
                break;
            case Notifier.ActionUpdate:
            case Notifier.ActionInstall:
                var vm = AppState.Instance.SettingsPage;
                // Nur ffmpeg ist neu: das steht auf der ffmpeg-Seite, nicht in den Einstellungen.
                var ffmpegOnly = action == Notifier.ActionUpdate && !vm.AppUpdateAvailable && AppState.Instance.Ffmpeg.UpdateAvailable;
                (MainWindow as MainWindow)?.ShowPageFromTray(ffmpegOnly ? typeof(Pages.FfmpegPage) : typeof(Pages.SettingsPage));
                if (action == Notifier.ActionInstall) _ = vm.InstallFromNoticeAsync();
                break;
            default:
                ShowMainWindow();
                break;
        }
    }

    /// <summary>„Lauf fertig“ mit Zahlen, Bild und Knopf „Zielordner“; andere Meldungen des Laufs wie bisher.</summary>
    private static Notice RunNotice(AppState app, string title, string text, bool warn)
    {
        var run = app.Run;
        // Profil des Laufs selbst (nicht aus dem Titel gelesen: ein Profilname mit „ · “ passte dort nicht).
        var running = run.RunProfile;
        var profile = running?.Name ?? app.Settings.SelectedProfile;
        var folder = running is not null ? running.OutputDir : app.Settings.FindProfile(profile)?.OutputDir ?? "";
        var done = title == L.T("Gimbo Konverter – fertig", "Gimbo Converter – done");
        var pass = title == L.T("Gimbo Konverter – Durchlauf beendet", "Gimbo Converter – pass finished");
        if ((!done && !pass) || run.Done == 0) return Notice.From(title, text, warn) with { Folder = warn ? folder : "" };
        var compress = run.Kind is Core.Jobs.RunKind.Library or Core.Jobs.RunKind.Queue;
        // Im Dauerbetrieb zählt Done nur den letzten Durchlauf, die Laufzeit alle: dann ohne Zeit.
        var line = profile + " · " + Core.Jobs.RunTexts.Files(run.Done) + (done && run.Pass == 1 && run.ElapsedText.Length > 0 ? L.T(" in ", " in ") + run.ElapsedText : "");
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // Beim Komprimieren stehen die Zahlen im Bild; sonst (z. B. Prüflauf) die Zusammenfassung als Text.
        var more = compress ? lines.Skip(1).Where(l => !l.EndsWith(L.T("gewonnen", "saved"), StringComparison.Ordinal)) : lines.Take(1);
        return new Notice(run.CountErrors > 0 ? NoticeKind.Warning : NoticeKind.Done,
            done ? L.T("Lauf fertig", "Run finished") : L.T("Durchlauf fertig", "Pass finished"),
            string.Join("\n", new[] { line }.Concat(more)))
        {
            Counts = new RunCounts(run.CountNew, run.CountOk, run.CountSkipped, run.CountErrors, run.GainText, compress),
            Folder = folder,
        };
    }

    public void ExitApp()
    {
        if (!CloseMainWindowForExit()) return;
        Shutdown(0);
    }

    /// <summary>Schließt das Hauptfenster zum Beenden. false, wenn das Schließen abgelehnt wurde oder schon eine
    /// Beenden-Rückfrage offen ist (die entscheidet dann; ein zweites Close() würde mitten im Schließen werfen).</summary>
    private bool CloseMainWindowForExit(bool quiet = false)
    {
        if (MainWindow is not MainWindow w || w.ClosedForReal) { ExitRequested = true; return true; }
        if (w.IsClosing) return false;
        ExitRequested = true;
        w.QuietExit = quiet;
        var closed = false;
        try
        {
            closed = w.CloseForExit();
        }
        finally
        {
            // Sonst schlösse später ein Klick auf X das Programm ganz statt in den Infobereich.
            if (!closed)
            {
                ExitRequested = false;
                w.QuietExit = false;
            }
        }
        return closed;
    }

    public void Restart() => Restart(null);

    /// <summary>Schließt das Fenster und startet neu. Gibt false zurück, wenn das Schließen abgebrochen wurde.
    /// quiet: ohne Rückfrage wegen eines (dafür schon abgebrochenen) Laufs, siehe <see cref="MainWindow.QuietExit"/>.</summary>
    public bool Restart(string? extra, bool quiet = false) =>
        ExitAndStart(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--restart" + (extra is null ? "" : " " + extra)) { UseShellExecute = false }, quiet);

    /// <summary>Schließt das Fenster, startet <paramref name="next"/> und beendet. false, wenn das Schließen abgebrochen wurde.</summary>
    private const string FailedUpdateArg = "--update-gescheitert";

    // Zielversion eines Updates, falls die neue EXE beim Neustart fehlt (Quarantäne) und ihre Nummer nicht lesbar ist.
    public const string TargetArg = "--ziel";

    public bool ExitAndStart(System.Diagnostics.ProcessStartInfo next, bool quiet = false)
    {
        if (!CloseMainWindowForExit(quiet)) return false;
        try
        {
            var started = System.Diagnostics.Process.Start(next);
            // Nach einem Update wartet die neue Version bis zu 20 s auf diese Instanz (Mutex). Endet sie vorher, ist sie abgestürzt,
            // bevor ihre eigene Rücknahme greifen konnte (Fehler in den Ressourcen, vom Virenscanner beendet).
            if (next.Arguments.Contains("--nach-update") && started is not null && started.WaitForExit(5000))
            {
                // Hat sie sich doch selbst zurückgenommen (.old schon zurückgelegt), läuft die alte Version bereits wieder an.
                if (!File.Exists(next.FileName + ".old")) { Shutdown(0); return true; }
                throw new InvalidOperationException(L.T($"Die neue Version endete gleich nach dem Start (Code {started.ExitCode}).", $"The new version ended right after starting (code {started.ExitCode})."));
            }
        }
        catch (Exception ex)
        {
            try { AppState.Instance.WriteLog("Neustart fehlgeschlagen: " + ex.Message); } catch { }
            // Nach einem Update (z.B. vom Virenscanner blockierte neue EXE): alte Version zurücklegen und starten, sonst bliebe
            // der PC ohne lauffähiges Programm, und nachts stünde ein Meldungsfenster, das niemand wegklickt.
            if (next.Arguments.Contains("--nach-update") && File.Exists(next.FileName + ".old"))
            {
                try
                {
                    var failed = "";
                    try { failed = Version.TryParse(System.Diagnostics.FileVersionInfo.GetVersionInfo(next.FileName).FileVersion, out var v) ? v.ToString(3) : ""; } catch { }
                    // Neue EXE vom Virenscanner entfernt: Nummer aus dem Aufruf, sonst wiederholte sich das Update alle paar Stunden.
                    if (failed.Length == 0 && System.Text.RegularExpressions.Regex.Match(next.Arguments, TargetArg + @" (\S+)") is { Success: true } m) failed = m.Groups[1].Value;
                    Core.Util.AppUpdate.Unswap(next.FileName);
                    var back = System.Text.RegularExpressions.Regex.Replace(next.Arguments.Replace("--nach-update", ""), TargetArg + @" \S+", "").Trim();
                    if (failed.Length > 0) back += $" {FailedUpdateArg} {failed}";
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(next.FileName, back) { UseShellExecute = false });
                    try { AppState.Instance.WriteLog("Neue Version startet nicht: alte Version zurückgelegt und neu gestartet"); } catch { }
                    Shutdown(0);
                    return true;
                }
                catch (Exception rex)
                {
                    try { AppState.Instance.WriteLog("Alte Version nicht zurückgelegt: " + rex.Message); } catch { }
                }
            }
            // Auch bei einem Auto-Update: hier steht kein lauffähiges Programm mehr bereit, das muss jemand sehen.
            MessageBox.Show(L.T("Gimbo konnte nicht automatisch neu gestartet werden. Bitte von Hand starten.\n\n", "Gimbo could not restart automatically. Please start it by hand.\n\n") + ex.Message,
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        Shutdown(0);
        return true;
    }

    private static string SettingsViewModel_Version() => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";

    private bool _ranAsMain;
    private string[] _args = [];
    private int _rolledBack;
    private DateTime _rollbackUntil;

    /// <summary>Gerade wird zur alten Version zurückgewechselt: das Fenster schließt ohne Rückfrage und ohne zu speichern.</summary>
    public bool RollingBack => Volatile.Read(ref _rolledBack) == 1;

    /// <summary>
    /// Startet die gerade eingesetzte Version nicht richtig, die alte zurücklegen und starten: sonst stünde ein PC mit
    /// automatischen Updates still. Die alte liegt nach einem Update noch einige Minuten als .old da (siehe StartUp).
    /// </summary>
    /// <param name="late">Fehler nach dem Start (Fenster, andere Threads): nur in den ersten Minuten nach einem Update-Neustart,
    /// sonst nähme ein liegengebliebenes .old bei irgendeinem späteren Fehler eine funktionierende Version zurück.</param>
    private bool StartOldVersion(bool late = false)
    {
        if (ScreenshotFolder is not null || _instance is null || Environment.ProcessPath is not { } failed || !File.Exists(failed + ".old")) return false;
        if (late && (!_args.Contains("--nach-update") || DateTime.UtcNow > _rollbackUntil)) return false;
        if (Interlocked.Exchange(ref _rolledBack, 1) == 1) return true;
        try
        {
            Core.Util.AppUpdate.Unswap(failed);
            AppState.Instance.WriteLog("Neue Version startet nicht: alte Version zurückgelegt und neu gestartet");
        }
        catch
        {
            Volatile.Write(ref _rolledBack, 0);
            return false;
        }
        // Nicht mehr speichern: die alte Version liest gleich die Einstellungen und vermerkt die gescheiterte Version.
        _ranAsMain = false;
        try { _instance?.Dispose(); } catch { }
        _instance = null;
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(failed) { UseShellExecute = false };
            foreach (var a in _args.Where(a => a != "--nach-update").Append("--restart").Distinct()) psi.ArgumentList.Add(a);
            // Die alte Version merkt sich diese, sonst spielte das tägliche Auto-Update sie immer wieder ein.
            psi.ArgumentList.Add(FailedUpdateArg);
            psi.ArgumentList.Add(SettingsViewModel_Version());
            System.Diagnostics.Process.Start(psi);
        }
        catch { }
        return true;
    }

    private bool TryRollback(bool late = false)
    {
        if (!StartOldVersion(late)) return false;
        Tray?.Dispose();
        Tray = null;
        Shutdown(1);
        return true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_ranAsMain) { try { AppState.Instance.Save(); } catch { } }
        Tray?.Dispose();
        Notices?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try { AppState.Instance.WriteLog("FEHLER " + e.Exception); } catch { }
        if (ScreenshotFolder is not null)
        {
            try { File.WriteAllText(Path.Combine(ScreenshotFolder, "FEHLER.txt"), e.Exception.ToString()); } catch { }
            e.Handled = true;
            Shutdown(1);
            return;
        }
        e.Handled = true;
        // Kurz nach einem Update (z. B. Fehler beim Laden des Fensters): zurück zur alten Version statt einer Meldung in der Nacht.
        if (TryRollback(late: true)) return;
        MessageBox.Show(e.Exception.Message, Title + L.T(" – unerwarteter Fehler", " – unexpected error"), MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
