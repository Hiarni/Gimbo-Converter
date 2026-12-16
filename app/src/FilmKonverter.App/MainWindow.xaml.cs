using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using FilmKonverter.App.Pages;
using FilmKonverter.App.Services;
using FilmKonverter.App.ViewModels;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;
using Forms = System.Windows.Forms;

namespace FilmKonverter.App;

public partial class MainWindow
{
    public bool StartHidden { get; set; }

    public bool ClosedForReal { get; private set; }

    private static App? CurrentApp => Application.Current as App;

    public MainWindow()
    {
        InitializeComponent();
        _defaultSize = new Size(Width, Height);
        if (App.ScreenshotFolder is null)
        {
            var wa = SystemParameters.WorkArea;
            MinWidth = Math.Min(MinWidth, wa.Width);
            MinHeight = Math.Min(MinHeight, wa.Height);
            Width = Math.Min(Width, wa.Width);
            Height = Math.Min(Height, wa.Height);
            if (AppState.Instance.Settings.Window is { } place && IsOnScreen(place))
            {
                _savedPlace = place;
                WindowStartupLocation = WindowStartupLocation.Manual;
            }
        }
        TaskbarItemInfo = new TaskbarItemInfo();
        Loaded += OnLoaded;
        Closing += OnClosing;
        Closed += (_, _) => ClosedForReal = true;
        StateChanged += OnStateChanged;
        StateChanged += (_, _) => RememberPlace();
        LocationChanged += (_, _) => RememberPlace();
        SizeChanged += (_, _) => RememberPlace();
        AppState.Instance.ToolsPage.NavigateToDashboard += () => RootNavigation.Navigate(typeof(DashboardPage));
        AppState.Instance.Library.NavigateToDashboard += () => RootNavigation.Navigate(typeof(DashboardPage));
        AppState.Instance.Library.NavigateToConvert += () => RootNavigation.Navigate(typeof(ConvertPage));
        AppState.Instance.Run.PropertyChanged += OnRunChanged;
    }

    private DateTime _lastRenameShell;

    /// <summary>Auftrag aus dem Rechtsklickmenü: Fenster zeigen, Seite öffnen, Auswahl übernehmen. Was etwas verändert, startet
    /// nicht von selbst (außer Komprimieren: das stellt nur in die Warteschlange, wie Ziehen auf die Startseite).</summary>
    public async void RunShellAction(string action, IReadOnlyList<string> paths)
    {
        var app = AppState.Instance;
        try
        {
            ShowFromTray();
            switch (action)
            {
                case "komprimieren":
                    if (await app.Run.ProfileForAsync(paths) is null)
                    {
                        // Liegt in keinem Quellordner eines Profils: über Konvertieren (Ziel frei wählbar).
                        // Erst die Seite zeigen, dann einlesen: bei vielen Dateien sah man sonst lange nichts.
                        var adding = app.Convert.AddSourcesAsync(paths);
                        RootNavigation.Navigate(typeof(ConvertPage));
                        await adding;
                        break;
                    }
                    RootNavigation.Navigate(typeof(DashboardPage));
                    await app.Run.StartSelectionAsync(paths);
                    break;
                case "konvertieren":
                {
                    var adding = app.Convert.AddSourcesAsync(paths);
                    RootNavigation.Navigate(typeof(ConvertPage));
                    await adding;
                    break;
                }
                case "umbenennen":
                    // Mehrere Aufträge kurz hintereinander (große Auswahl) ergänzen sich, ein späterer ersetzt die Auswahl.
                    app.Rename.AddSources(paths, add: DateTime.UtcNow - _lastRenameShell < TimeSpan.FromSeconds(10));
                    _lastRenameShell = DateTime.UtcNow;
                    RootNavigation.Navigate(typeof(RenamePage));
                    break;
                case "reparieren":
                {
                    var adding = app.Repair.AddSourcesAsync(paths);
                    RootNavigation.Navigate(typeof(RepairPage));
                    await adding;
                    break;
                }
                case "analysieren":
                    RootNavigation.Navigate(typeof(LibraryPage));
                    // Läuft schon eine Analyse, nicht den Ordner darunter austauschen: die Anzeige gehörte sonst nicht zum Ergebnis.
                    if (!app.Library.AnalyzeCommand.CanExecute(null))
                    {
                        app.Library.Message = L.T("Es läuft schon eine Analyse. Bitte danach noch einmal wählen.", "An analysis is already running. Please choose again afterwards.");
                        break;
                    }
                    app.Library.CustomSource = paths[0];
                    await app.Library.AnalyzeCommand.ExecuteAsync(null);
                    if (paths.Count > 1)
                        app.Library.Message = L.T($"Analysiert wird ein Ordner auf einmal: {paths[0]}.", $"One folder is analysed at a time: {paths[0]}.");
                    break;
                case "pruefen":
                    RootNavigation.Navigate(typeof(ToolsPage));
                    await app.ToolsPage.UseForVerifyAsync(paths);
                    break;
                case "nachbessern":
                    RootNavigation.Navigate(typeof(ToolsPage));
                    await app.ToolsPage.UseForCleanupAsync(paths);
                    break;
                case "testen":
                    RootNavigation.Navigate(typeof(ToolsPage));
                    app.ToolsPage.UseForTest(paths[0]);
                    if (paths.Count > 1)
                        app.ToolsPage.Message = L.T($"Testkodierung geht mit einer Datei auf einmal: {Path.GetFileName(paths[0])}.", $"Test encoding works on one file at a time: {Path.GetFileName(paths[0])}.");
                    break;
            }
        }
        catch (Exception ex)
        {
            app.WriteLog($"Rechtsklickmenü ({action}): {ex.Message}");
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ThemeHelper.Apply(AppState.Instance.Settings.Theme);
        RootNavigation.IsPaneOpen = false;
        if (App.ScreenshotFolder is not null)
        {
            await TakeScreenshotsAsync(App.ScreenshotFolder);
            Application.Current.Shutdown(0);
            return;
        }
        RootNavigation.IsPaneOpen = AppState.Instance.Settings.SidebarExpanded;
        RootNavigation.PaneOpened += (_, _) => RememberSidebar(true);
        RootNavigation.PaneClosed += (_, _) => RememberSidebar(false);
        RootNavigation.Navigate(typeof(DashboardPage));
        HideContentFocusFrame();
        RootNavigation.Navigated += (_, _) => HideContentFocusFrame();
        // In den Infobereich nur, wenn das Symbol wirklich da ist; sonst bleibt das Fenster minimiert in der Taskleiste und
        // versteckt sich, sobald das Symbol doch noch erscheint (OnTrayAvailableChanged).
        if (StartHidden)
        {
            if (TrayAvailable) Hide();
            else _hideWhenTray = true;
        }
        Ready();

        AppState.Instance.SaveIfChanged();
        var autosave = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        autosave.Tick += (_, _) => { try { AppState.Instance.SaveIfChanged(); } catch { } };
        autosave.Start();

        if (AppState.Instance.Store.ReadOnlyFallback)
            AppState.Instance.Run.SettingsWarning = L.T("Die Einstellungen konnten nicht gelesen werden (Datei gesperrt, z.B. durch einen Virenscanner). Damit nichts überschrieben wird, speichert das Programm in dieser Sitzung keine Änderungen. Bitte neu starten.",
                "The settings could not be read (file locked, e.g. by a virus scanner). To avoid overwriting them, the program saves no changes in this session. Please restart.");
        else
            AppState.Instance.ShowSaveResult();
        if (AppState.Instance.Store.RestoreFailed is { } restoreFailed)
            AppState.Instance.Run.SettingsWarning = (AppState.Instance.Run.SettingsWarning is { Length: > 0 } w ? w + "\n\n" : "") + L.T("Die Sicherung der Einstellungen ließ sich nicht übernehmen (Datei gesperrt). Es gelten die bisherigen Einstellungen; bitte das Wiederherstellen wiederholen. ",
                "The settings backup could not be applied (file locked). The previous settings stay; please restore again. ") + restoreFailed;
        // Start über eine Benachrichtigung: erst wissen, wofür (nur „Zielordner“ beendet das Programm gleich wieder).
        if (CurrentApp is { } started)
        {
            await started.ToastSettled;
            if (started.ExitRequested || ClosedForReal) return;
        }
        await AppState.Instance.EnsureToolsAsync();
        await AppState.Instance.LoadProbeCacheAsync();
        _ = AppState.Instance.SettingsPage.CheckUpdatesDailyAsync(atStart: true);
        var updates = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        updates.Tick += async (_, _) =>
        {
            // Auch hier, nicht nur beim Start: im Infobereich läuft Gimbo oft wochenlang.
            try { AppState.Instance.Store.CleanLogs(AppState.Instance.Settings.LogRetentionDays); } catch { }
            try { await AppState.Instance.SettingsPage.CheckUpdatesDailyAsync(); } catch { }
        };
        updates.Start();
        // Updates automatisch installieren: öfter nachsehen, ob gerade nichts bearbeitet wird (im Dauerbetrieb ist die Pause zwischen zwei Durchläufen oft kürzer als eine Stunde).
        var auto = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        auto.Tick += async (_, _) => { try { await AppState.Instance.SettingsPage.AutoInstallAsync(); } catch (Exception ex) { AppState.Instance.WriteLog("Automatisches Update: " + ex.Message); } };
        auto.Start();
        AppState.Instance.Run.ReadPeers();

        var s = AppState.Instance.Settings;
        if (s.AutoStartRun || App.ResumeRun)
        {
            var run = AppState.Instance.Run;
            // Startest du in der Zwischenzeit selbst einen Lauf, übernimmt die Schleife nicht (auch nicht nach deinem Abbruch,
            // auch nicht, wenn du schon in der Startphase abbrichst). Schon vor der Wartezeit beobachten.
            var userStarted = false;
            void OnRun(object? _, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName is nameof(run.IsRunning) or nameof(run.Starting) && run.IsBusy) userStarted = true;
            }
            run.PropertyChanged += OnRun;
            try { await Task.Delay(TimeSpan.FromSeconds(App.StartedByAutostart ? 30 : 3)); }
            catch { run.PropertyChanged -= OnRun; throw; }
            var waitedSince = DateTime.Now;
            // Wird der automatische Start oder (nach einem Update) der Dauerbetrieb abgeschaltet, nicht trotzdem nachts loslegen.
            // Ein einzelner Lauf ohne Dauerbetrieb wird nach dem Update fortgesetzt wie bisher.
            var continuous = AppState.Instance.Settings.ContinuousMode;
            bool Wanted() => !userStarted && (AppState.Instance.Settings.AutoStartRun
                || (App.ResumeRun && (AppState.Instance.Settings.ContinuousMode || !continuous)));
            var waited = false;
            try
            {
                while (run.IsIdle && Wanted())
                {
                    var p = AppState.Instance.Settings.FindProfile(AppState.Instance.Settings.SelectedProfile);
                    if (p is null || await Io.DirExistsAsync(p.InputDir, 8000)) break;
                    waited = true;
                    run.StatusText = L.T($"Warte auf den Quellordner {p.InputDir} (seit {waitedSince:HH:mm}) …", $"Waiting for the source folder {p.InputDir} (since {waitedSince:HH:mm}) …");
                    await Task.Delay(TimeSpan.FromSeconds(60));
                }
            }
            finally
            {
                run.PropertyChanged -= OnRun;
            }
            if (Wanted() && run.StartCommand.CanExecute(null)) run.StartCommand.Execute(null);
            // Abgeschaltet, während gewartet wurde: den Warte-Hinweis nicht stehen lassen.
            else if (waited && !userStarted && run.IsIdle) run.StatusText = L.T("Bereit", "Ready");
        }
    }

    // ---------------- Fensterposition ----------------

    private WindowPlace? _savedPlace;
    private bool _placeReady;
    private WindowState _lastShownState = WindowState.Normal;

    private static bool IsOnScreen(WindowPlace place)
    {
        // Die gespeicherte Lage ist in Arbeitsbereich-Koordinaten (WINDOWPLACEMENT): verschoben um den Versatz des
        // Arbeitsbereichs des Bildschirms, auf dem das Fenster liegt; die Bildschirme liefern Bildschirm-Koordinaten.
        // Bei Taskleiste oben oder links unterscheiden sich beide, und das je Bildschirm verschieden.
        // Darum für jeden Bildschirm mit seinem eigenen Versatz prüfen.
        return Forms.Screen.AllScreens.Any(s =>
        {
            var dx = s.WorkingArea.Left - s.Bounds.Left;
            var dy = s.WorkingArea.Top - s.Bounds.Top;
            var title = new System.Drawing.Rectangle(place.Left + dx, place.Top + dy, place.Right - place.Left, 40);
            var hit = System.Drawing.Rectangle.Intersect(s.WorkingArea, title);
            return hit.Width >= 150 && hit.Height >= 20;
        });
    }

    /// <summary>
    /// Begrenzt die Normallage auf den Arbeitsbereich des Bildschirms, auf dem sie am meisten liegt: gespeichert auf einem
    /// größeren oder inzwischen anders eingestellten Bildschirm (z. B. 3840x2160, heute 2560x1440), ragte das Fenster sonst hinaus.
    /// Gleiche Koordinaten wie <see cref="IsOnScreen"/> (Arbeitsbereich-Koordinaten je Bildschirm).
    /// </summary>
    internal static WindowPlace FitToScreen(WindowPlace place)
    {
        Forms.Screen? best = null;
        long bestArea = -1;
        foreach (var s in Forms.Screen.AllScreens)
        {
            var (dx, dy) = (s.WorkingArea.Left - s.Bounds.Left, s.WorkingArea.Top - s.Bounds.Top);
            var rect = new System.Drawing.Rectangle(place.Left + dx, place.Top + dy, place.Right - place.Left, place.Bottom - place.Top);
            var hit = System.Drawing.Rectangle.Intersect(s.WorkingArea, rect);
            var area = hit.Width > 0 && hit.Height > 0 ? (long)hit.Width * hit.Height : 0;
            if (area > bestArea) (best, bestArea) = (s, area);
        }
        if (best is null) return place;
        var wa = best.WorkingArea;
        var (ox, oy) = (wa.Left - best.Bounds.Left, wa.Top - best.Bounds.Top);
        var width = Math.Min(place.Right - place.Left, wa.Width);
        var height = Math.Min(place.Bottom - place.Top, wa.Height);
        var left = Math.Clamp(place.Left + ox, wa.Left, wa.Right - width) - ox;
        var top = Math.Clamp(place.Top + oy, wa.Top, wa.Bottom - height) - oy;
        return place with { Left = left, Top = top, Right = left + width, Bottom = top + height };
    }

    private void RestorePlace()
    {
        if (App.ScreenshotFolder is not null) return;
        if (_savedPlace is { } saved && FitToScreen(saved) is var place && WindowPlacement.Apply(new WindowInteropHelper(this).Handle, place) && place.Maximized)
        {
            // Minimiert gestartet (Autostart): minimiert lassen, beim Hervorholen aber maximiert zeigen.
            if (WindowState == WindowState.Minimized) _lastShownState = WindowState.Maximized;
            else WindowState = WindowState.Maximized;
        }
        _placeReady = true;
    }

    private void RememberPlace()
    {
        if (!_placeReady || App.ScreenshotFolder is not null) return;
        if (WindowPlacement.Read(new WindowInteropHelper(this).Handle) is { } place)
        {
            // Minimiert gestartet und nie geöffnet: Windows kennt "maximiert wiederherstellen" dann nicht,
            // gemeint ist aber weiter maximiert (siehe RestorePlace).
            if (!place.Maximized && WindowState == WindowState.Minimized && _lastShownState == WindowState.Maximized)
                place = place with { Maximized = true };
            AppState.Instance.Settings.Window = place;
        }
    }

    /// <summary>Größe aus MainWindow.xaml, bevor Bildschirm oder gespeicherte Lage sie ändern.</summary>
    private readonly Size _defaultSize;

    /// <summary>
    /// Ursprüngliche Fenstergröße wiederherstellen: nicht mehr maximiert, Größe aus MainWindow.xaml, mittig auf dem
    /// Bildschirm, auf dem das Fenster gerade liegt (kleiner, wenn der Bildschirm nicht reicht). Die neue Lage wird wie jede
    /// andere gespeichert und gilt auch beim nächsten Start.
    /// </summary>
    public void ResetPlace()
    {
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        _lastShownState = WindowState.Normal;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var wa = Forms.Screen.FromHandle(hwnd).WorkingArea;
        var (left, top, width, height) = WindowPlacement.CenteredDefault(wa.Left, wa.Top, wa.Width, wa.Height,
            _defaultSize.Width, _defaultSize.Height, VisualTreeHelper.GetDpi(this).DpiScaleX);
        WindowPlacement.Move(hwnd, left, top, width, height);
        RememberPlace();
    }

    // ---------------- Tray ----------------

    /// <summary>Symbol gewünscht und wirklich im Infobereich. Nur dann darf sich das Fenster dorthin verstecken.</summary>
    private bool TrayAvailable => CurrentApp?.Tray?.Available == true;

    // Sollte versteckt sein (Start „nur im Infobereich“ oder vorher schon im Infobereich), aber das Symbol fehlte:
    // versteckt sich, sobald das Symbol da ist, solange das Fenster minimiert ist.
    private bool _hideWhenTray;

    private bool _ready;
    private readonly List<Action> _whenReady = [];

    /// <summary>Führt die Aktion aus, sobald das Fenster geladen ist und über das Verstecken beim Start entschieden hat
    /// (Klicks auf Benachrichtigungen und Signale eines zweiten Starts kommen teils früher an).</summary>
    public void WhenReady(Action action)
    {
        if (_ready) action();
        else _whenReady.Add(action);
    }

    private void Ready()
    {
        _ready = true;
        var pending = _whenReady.ToList();
        _whenReady.Clear();
        foreach (var a in pending)
        {
            try { a(); }
            catch (Exception ex) { try { AppState.Instance.WriteLog("Aufgeschobene Aktion fehlgeschlagen: " + ex.Message); } catch { } }
        }
    }

    /// <summary>Ob der Nutzer das Fenster sieht (sichtbar und nicht minimiert).</summary>
    public bool IsShownToUser => IsVisible && WindowState != WindowState.Minimized;

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized)
        {
            _lastShownState = WindowState;
            _hideWhenTray = false;
        }
        if (WindowState == WindowState.Minimized && AppState.Instance.Settings.MinimizeToTray && TrayAvailable) Hide();
    }

    /// <summary>Das Symbol im Infobereich ist erschienen oder verschwunden (Explorer neu gestartet, Anlegen erst nach
    /// einem neuen Versuch gelungen, Einstellung geändert).</summary>
    public void OnTrayAvailableChanged(bool available)
    {
        if (!_ready || ClosedForReal || IsClosing || App.ScreenshotFolder is not null) return;
        if (available)
        {
            if (IsVisible && WindowState == WindowState.Minimized && (_hideWhenTray || AppState.Instance.Settings.MinimizeToTray)) Hide();
            _hideWhenTray = false;
        }
        else if (!IsVisible && CurrentApp?.Tray?.Visible == true)
        {
            // Symbol weg, Fenster versteckt: sonst wäre das Programm nicht mehr erreichbar. Minimiert in die Taskleiste,
            // ohne den Nutzer zu stören; kommt das Symbol zurück, versteckt es sich wieder.
            _hideWhenTray = true;
            if (WindowState != WindowState.Minimized) WindowState = WindowState.Minimized;
            var activate = ShowActivated;
            ShowActivated = false;
            try { Show(); }
            finally { ShowActivated = activate; }
        }
    }

    public void ShowFromTray()
    {
        StartHidden = false;
        _hideWhenTray = false;
        if (!_ready)
        {
            WhenReady(ShowFromTray);
            return;
        }
        if (!IsVisible)
        {
            if (IsClosing) return;
            Show();
        }
        if (WindowState == WindowState.Minimized) WindowState = _lastShownState;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        if (CurrentApp is { } app) app.ExitApp();
        else Close();
    }

    private static void RememberSidebar(bool open)
    {
        var s = AppState.Instance.SettingsPage;
        if (s.SidebarExpanded != open) s.SidebarExpanded = open;
    }

    private void HideContentFocusFrame()
    {
        if (FindChild<Wpf.Ui.Controls.NavigationViewContentPresenter>(RootNavigation, _ => true) is { } presenter)
        {
            presenter.Focusable = false;
            presenter.FocusVisualStyle = null;
        }
    }

    /// <summary>true, solange OnClosing läuft (z. B. die Beenden-Rückfrage offen ist) und nachdem das Schließen nicht abgebrochen wurde.
    /// WPF wirft dann bei Close() und Show().</summary>
    public bool IsClosing { get; private set; }

    /// <summary>Beenden für den Neustart nach einem automatischen Update: der Lauf ist dafür schon bewusst abgebrochen (und wird
    /// danach fortgesetzt), „Es wird gerade gearbeitet … Trotzdem beenden?“ wäre hier falsch und holte das Fenster aus dem Infobereich.</summary>
    public bool QuietExit { get; set; }

    private bool NeedsExitPrompt()
    {
        var app = AppState.Instance;
        return app.Rename.IsExecuting || app.UpdateInProgress || ((app.Run.IsBusy || app.Convert.IsRunning || app.Repair.IsRunning) && app.Settings.ConfirmExit && !QuietExit);
    }

    /// <summary>Schließt das Fenster zum Beenden. Gibt zurück, ob es wirklich geschlossen wurde.</summary>
    public bool CloseForExit()
    {
        if (ClosedForReal) return true;
        if (IsClosing) return false;
        // Eine Rückfrage braucht das Fenster sichtbar; während des Schließens lässt WPF kein Show() mehr zu.
        if (!IsVisible && NeedsExitPrompt()) ShowFromTray();
        try
        {
            Close();
        }
        catch (InvalidOperationException ex)
        {
            try { AppState.Instance.WriteLog("Beenden: Fenster ließ sich nicht schließen: " + ex.Message); } catch { }
            return false;
        }
        return ClosedForReal;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (App.ScreenshotFolder is not null) return;
        if (CurrentApp?.SessionIsEnding == true || CurrentApp?.RollingBack == true) return;
        IsClosing = true;
        try
        {
            DecideClosing(e);
        }
        finally
        {
            if (e.Cancel) IsClosing = false;
        }
    }

    private void DecideClosing(CancelEventArgs e)
    {
        var app = AppState.Instance;
        var s = app.Settings;

        if (CurrentApp?.ExitRequested != true && s.CloseToTray && TrayAvailable)
        {
            e.Cancel = true;
            RememberPlace();
            Hide();
            if (!s.TrayHintShown)
            {
                s.TrayHintShown = true;
                try { app.Save(); } catch (Exception ex) { app.WriteLog("Speichern fehlgeschlagen: " + ex.Message); }
                CurrentApp?.Tray?.Notify(App.Title, L.T("Läuft im Infobereich weiter. Beenden über „Beenden“ unten in der Seitenleiste oder das Symbol (Rechtsklick → Beenden).", "Keeps running in the notification area. Exit via “Exit” at the bottom of the sidebar or the icon (right-click → Exit)."));
            }
            return;
        }

        var run = app.Run;
        var converting = app.Convert.IsRunning;
        var repairing = app.Repair.IsRunning;
        // Kein ShowFromTray() hier: während des Schließens wirft Show(). Sichtbar macht CloseForExit das Fenster vorher.
        if (app.Rename.IsExecuting)
        {
            Dialog.Info(L.T("Gerade wird umbenannt. Bitte warten, bis es fertig ist.", "Renaming is in progress. Please wait until it has finished."));
            e.Cancel = true;
            return;
        }
        if (app.UpdateInProgress)
        {
            // Unabhängig von „Beim Beenden nachfragen“: ein halb geladenes Update ist sonst verloren, und es bleibt unklar, ob es eingesetzt ist.
            var working = run.IsBusy || converting || repairing;
            var answer = Dialog.Ask(L.T("Gerade wird ein Update geladen. Beim Beenden wird es abgebrochen (es wird nichts geändert, es kann später erneut geladen werden)."
                    + (working ? " Die laufende Arbeit wird ebenfalls abgebrochen." : "") + "\n\nTrotzdem beenden?",
                    "An update is being downloaded. Exiting cancels it (nothing is changed, it can be downloaded again later)."
                    + (working ? " The running work is cancelled as well." : "") + "\n\nExit anyway?"), DialogKind.Warning);
            if (!answer)
            {
                e.Cancel = true;
                return;
            }
            app.SettingsPage.CancelAppUpdateLoading();
        }
        else if ((run.IsBusy || converting || repairing) && s.ConfirmExit && !QuietExit)
        {
            var answer = Dialog.Ask(L.T("Es wird gerade gearbeitet. Beim Beenden wird die laufende Arbeit abgebrochen (Temp-Dateien werden gelöscht, nichts geht verloren).\n\nTrotzdem beenden?", "Work is in progress. Exiting cancels the running work (temp files are deleted, nothing is lost).\n\nExit anyway?"), DialogKind.Warning);
            if (!answer)
            {
                e.Cancel = true;
                return;
            }
        }
        if (run.IsBusy) run.CancelAndWait(TimeSpan.FromSeconds(10));
        if (converting) app.Convert.CancelAndWait(TimeSpan.FromSeconds(10));
        if (repairing) app.Repair.CancelAndWait(TimeSpan.FromSeconds(10));
        RememberPlace();
        // Ein Speicherfehler (z. B. Datei kurz gesperrt) darf das Beenden nicht verhindern.
        try { app.Save(); } catch (Exception ex) { app.WriteLog("Speichern beim Beenden fehlgeschlagen: " + ex.Message); }
    }

    // ---------------- Fortschritt in der Taskleiste ----------------

    private void OnRunChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => OnRunChanged(sender, e)); return; }
        if (e.PropertyName is not (nameof(RunViewModel.IsRunning) or nameof(RunViewModel.ActiveFraction) or nameof(RunViewModel.Done)
            or nameof(RunViewModel.Total) or nameof(RunViewModel.IsPaused) or nameof(RunViewModel.CountErrors))) return;
        UpdateTaskbar();
    }

    /// <summary>Grün beim Arbeiten, gelb bei Pause, rot sobald im Lauf ein Fehler auftrat. Auch nach dem Umschalten der Einstellung aufrufen.</summary>
    public void UpdateTaskbar()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(UpdateTaskbar); return; }
        var run = AppState.Instance.Run;
        var info = TaskbarItemInfo;
        if (info is null) return;
        if (!AppState.Instance.Settings.TaskbarProgress || !run.IsRunning || run.Total <= 0)
        {
            info.ProgressState = TaskbarItemProgressState.None;
            return;
        }
        info.ProgressValue = Math.Clamp((run.Done + run.ActiveFraction) / run.Total, 0, 1);
        info.ProgressState = run.IsPaused ? TaskbarItemProgressState.Paused
            : run.CountErrors > 0 ? TaskbarItemProgressState.Error
            : TaskbarItemProgressState.Normal;
    }

    // ---------------- Screenshot-Modus (fuer den automatischen Test beim Build) ----------------

    /// <summary>
    /// Navigiert und markiert den passenden Eintrag links. ShowcaseAsync hängt den Fensterinhalt zum Rendern kurz ab; beim
    /// Entladen leert die NavigationView (WPF-UI) ihre Zuordnung Seite → Eintrag, danach navigiert Navigate zwar noch, markiert
    /// aber keinen Eintrag mehr (alle späteren Bilder zeigten keine oder eine veraltete Markierung).
    /// </summary>
    private void ShowPage(Type page)
    {
        RootNavigation.Navigate(page);
        foreach (var item in RootNavigation.MenuItems.OfType<Wpf.Ui.Controls.NavigationViewItem>()
                     .Concat(RootNavigation.FooterMenuItems.OfType<Wpf.Ui.Controls.NavigationViewItem>()))
            item.IsActive = item.TargetPageType == page;
    }


    private async Task TakeScreenshotsAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        SetResourceReference(BackgroundProperty, "ApplicationBackgroundBrush");
        // Nur der temporäre Einstellungsspeicher des Screenshot-Modus (AppState.Store), nie die echten Einstellungen.
        foreach (var p in AppState.Instance.Settings.Profiles)
        {
            p.InputDir = DemoText.T(@"\\NAS\Serien");
            p.OutputDir = DemoText.T(@"\\NAS\Komprimiert");
            p.TargetQualityMode = true;
        }
        AppState.Instance.SettingsPage.PushUrl = "https://ntfy.sh/gimbo-demo";
        await AppState.Instance.EnsureToolsAsync();
        AppState.Instance.Run.FillDemo();
        AppState.Instance.ToolsPage.FillDemo();
        AppState.Instance.Rename.FillDemo();
        AppState.Instance.Library.FillDemo();
        AppState.Instance.Statistics.FillDemo();
        AppState.Instance.Convert.FillDemo();
        AppState.Instance.Repair.FillDemo();

        var pages = new (Type Page, string Name)[]
        {
            (typeof(DashboardPage), "1-start"),
            (typeof(ProfilesPage), "2-profile"),
            (typeof(LibraryPage), "3-bibliothek"),
            (typeof(StatsPage), "3-statistik"),
            (typeof(ToolsPage), "3-werkzeuge"),
            (typeof(ConvertPage), "3-konvertieren"),
            (typeof(RepairPage), "3-reparieren"),
            (typeof(RenamePage), "4-umbenennen"),
            (typeof(FfmpegPage), "4-ffmpeg"),
            (typeof(SettingsPage), "5-einstellungen"),
        };
        foreach (var (page, name) in pages)
        {
            ShowPage(page);
            await Task.Delay(2000);
            if (page == typeof(FfmpegPage)) await ShowDemoFfmpegAsync();
            SavePng(this, Path.Combine(folder, name + ".png"));

            if (FindChild<TabControl>(RootNavigation, _ => true) is { } tabs)
            {
                for (var i = 0; i < tabs.Items.Count; i++)
                {
                    tabs.SelectedIndex = i;
                    await Task.Delay(700);
                    SavePng(this, Path.Combine(folder, $"{name}-tab{i + 1}.png"));
                }
                tabs.SelectedIndex = 0;
                continue;
            }

            if (FindChild<ScrollViewer>(RootNavigation, sv => Behaviors.Wheel.GetScrollPage(sv) && sv.ScrollableHeight > 0) is { } scroll)
            {
                foreach (var ex in FindChildren<Wpf.Ui.Controls.CardExpander>(scroll)) ex.IsExpanded = true;
                await Task.Delay(800);
                if (scroll.Content is FrameworkElement content)
                    SavePng(content, Path.Combine(folder, name + "-ganz.png"));
            }
        }

        AppState.Instance.Rename.FillMovieDemo();
        ShowPage(typeof(DashboardPage));
        await Task.Delay(300);
        ShowPage(typeof(RenamePage));
        await Task.Delay(1500);
        SavePng(this, Path.Combine(folder, "4-umbenennen-filme.png"));

        await ShowcaseAllAsync(Path.Combine(folder, "showcase"));

        ThemeHelper.Apply(Core.Settings.ThemeMode.Light);
        ShowPage(typeof(DashboardPage));
        await Task.Delay(2000);
        SavePng(this, Path.Combine(folder, "6-start-hell.png"));
        ShowPage(typeof(ProfilesPage));
        await Task.Delay(1500);
        SavePng(this, Path.Combine(folder, "7-profile-hell.png"));

        await SmallWindowAndWelcomeAsync(folder);
    }

    /// <summary>
    /// Start, Statistik und Bibliothek in kleinen Fenstern (die Seiten müssen scrollen, nichts darf abgeschnitten sein)
    /// und die Startseite ohne Lauf (Begrüßung), dunkel und hell. Nur Screenshot-Modus.
    /// Gerendert wie die Präsentationsbilder (Fensterinhalt in fester Größe), weil das echte Fenster im Screenshot-Modus
    /// nicht zuverlässig kleiner wird.
    /// </summary>
    private async Task SmallWindowAndWelcomeAsync(string folder)
    {
        ThemeHelper.Apply(Core.Settings.ThemeMode.Dark);
        foreach (var (sw, sh) in new[] { (1000d, 640d), (910d, 490d) })
        {
            foreach (var (page, name) in new[] { (typeof(DashboardPage), "start"), (typeof(StatsPage), "statistik"), (typeof(LibraryPage), "bibliothek") })
                await ShowcaseAsync(folder, page, $"8-{name}-{sw:0}x{sh:0}", -1, sh, false, sw, grow: false);
        }

        AppState.Instance.Run.FillWelcomeDemo();
        var showcase = Path.Combine(folder, "showcase");
        await ShowcaseAsync(folder, typeof(DashboardPage), "9-start-leer-1000x640", -1, 640, false, 1000, grow: false);
        await ShowcaseAsync(showcase, typeof(DashboardPage), "21-start-leer", -1, 900, false);
        ThemeHelper.Apply(Core.Settings.ThemeMode.Light);
        await ShowcaseAsync(showcase, typeof(DashboardPage), "22-start-leer-hell", -1, 900, false);
        ThemeHelper.Apply(Core.Settings.ThemeMode.Dark);
    }

    /// <summary>Ersetzt auf der ffmpeg-Seite die echten Ordner dieses PCs (mit Benutzernamen) durch neutrale Demo-Pfade.
    /// Nur die Anzeige im Screenshot-Modus; die Seite liest die Pfade beim Öffnen neu, darum nach jedem Navigieren aufrufen.</summary>
    private static async Task ShowDemoFfmpegAsync()
    {
        var app = AppState.Instance;
        var vm = app.Ffmpeg;
        var items = vm.Installations.ToList();
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var installed = 0;
        foreach (var i in items)
        {
            if (map.ContainsKey(i.Folder)) continue;
            map[i.Folder] = i.Bundled
                ? @"C:\Users\Gimbo\AppData\Local\GimboKonverter\ffmpeg\" + Path.GetFileName(i.Folder.TrimEnd('\\', '/'))
                : installed++ == 0 ? @"C:\Program Files\ffmpeg\bin" : $@"C:\Tools\ffmpeg-{installed}\bin";
        }
        if (app.Tools is { } t && !map.ContainsKey(t.Folder)) map[t.Folder] = @"C:\Program Files\ffmpeg\bin";
        string Demo(string folder) => folder.Length == 0 ? folder : map.TryGetValue(folder, out var d) ? d : @"C:\Program Files\ffmpeg\bin";

        vm.Installations.Clear();
        foreach (var i in items) vm.Installations.Add(i with { Folder = Demo(i.Folder) });
        // Längste Pfade zuerst, damit ein Ordner nicht als Teil eines anderen ersetzt wird.
        foreach (var (real, demo) in map.OrderByDescending(m => m.Key.Length))
            vm.ActiveText = vm.ActiveText.Replace(real, demo, StringComparison.OrdinalIgnoreCase);
        vm.Folder = Demo(vm.Folder);
        await Task.Delay(300);
    }

    // ---------------- Praesentations-Bilder ----------------

    private async Task ShowcaseAllAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        AppState.Instance.Rename.FillDemo();
        var shots = new (Type Page, string Name, int Tab, double Height, bool AlsoOpen)[]
        {
            (typeof(DashboardPage), "01-start", -1, 900, true),
            (typeof(LibraryPage), "02-bibliothek", 0, 960, true),
            (typeof(LibraryPage), "03-bibliothek-doppelte", 1, 760, false),
            (typeof(LibraryPage), "04-bibliothek-fehlende-folgen", 2, 640, false),
            (typeof(LibraryPage), "05-bibliothek-probleme", 3, 640, false),
            (typeof(StatsPage), "06-statistik", -1, 900, true),
            (typeof(ProfilesPage), "07-profil-qualitaet", 1, 900, false),
            (typeof(ProfilesPage), "08-profil-ton", 3, 900, false),
            (typeof(ProfilesPage), "18-profil-video", 2, 900, false),
            (typeof(ProfilesPage), "19-profil-erweitert", 6, 900, false),
            (typeof(RenamePage), "09-umbenennen-serien", -1, 860, true),
            (typeof(ToolsPage), "11-werkzeuge", -1, 900, false),
            (typeof(ConvertPage), "16-konvertieren", -1, 900, true),
            (typeof(RepairPage), "17-reparieren", -1, 760, false),
            (typeof(SettingsPage), "12-einstellungen-arbeitsweise", 1, 900, false),
            (typeof(SettingsPage), "20-einstellungen-hinweise", 2, 900, false),
            (typeof(FfmpegPage), "13-ffmpeg", -1, 760, false),
        };
        foreach (var (page, name, tab, height, alsoOpen) in shots)
        {
            await ShowcaseAsync(folder, page, name, tab, height, false);
            if (alsoOpen) await ShowcaseAsync(folder, page, name + "-seitenleiste", tab, height, true);
        }
        AppState.Instance.Rename.FillMovieDemo();
        await ShowcaseAsync(folder, typeof(RenamePage), "10-umbenennen-filme", -1, 860, false);

        ThemeHelper.Apply(Core.Settings.ThemeMode.Light);
        await ShowcaseAsync(folder, typeof(DashboardPage), "14-start-hell", -1, 900, false);
        await ShowcaseAsync(folder, typeof(StatsPage), "15-statistik-hell", -1, 900, false);
        ThemeHelper.Apply(Core.Settings.ThemeMode.Dark);
        RootNavigation.IsPaneOpen = false;
        await ShowcaseTrayAsync(folder);
    }

    private async Task ShowcaseAsync(string folder, Type page, string name, int tab, double minHeight, bool paneOpen, double width = 1440, bool grow = true)
    {
        const double scale = 1.5;
        RootNavigation.IsPaneOpen = paneOpen;
        ShowPage(page);
        await Task.Delay(1200);
        if (page == typeof(FfmpegPage)) await ShowDemoFfmpegAsync();
        if (tab >= 0 && FindChild<TabControl>(RootNavigation, _ => true) is { } tabs && tab < tabs.Items.Count)
        {
            tabs.SelectedIndex = tab;
            await Task.Delay(700);
        }
        if (Content is not FrameworkElement root) return;

        var bg = TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.Black;
        Content = null;
        var host = new Border { Background = bg, Child = root };
        try
        {
            var height = minHeight;
            void Layout()
            {
                host.Measure(new Size(width, height));
                host.Arrange(new Rect(0, 0, width, height));
                host.UpdateLayout();
            }
            Layout();
            await Task.Delay(400);
            for (var pass = 0; grow && pass < 6; pass++)
            {
                Layout();
                var sv = FindChildren<ScrollViewer>(host).Where(x => Behaviors.Wheel.GetScrollPage(x) && x.ActualHeight > 0).OrderByDescending(x => x.ScrollableHeight).FirstOrDefault();
                if (sv is null || sv.ScrollableHeight <= 1) break;
                height = Math.Min(9000, height + sv.ScrollableHeight + 2);
                await Task.Delay(200);
            }
            Layout();
            await Task.Delay(300);
            Layout();
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(host);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(Path.Combine(folder, name + ".png"));
            enc.Save(fs);
        }
        finally
        {
            host.Child = null;
            Content = root;
            UpdateLayout();
        }
    }

    private const int WmGetMinMaxInfo = 0x0024;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public int ReservedX, ReservedY, MaxSizeX, MaxSizeY, MaxPositionX, MaxPositionY, MinTrackX, MinTrackY, MaxTrackX, MaxTrackY;
    }

    private static IntPtr AllowHugeWindow(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmGetMinMaxInfo) return IntPtr.Zero;
        var mmi = System.Runtime.InteropServices.Marshal.PtrToStructure<MinMaxInfo>(lParam);
        mmi.MaxTrackX = 20000;
        mmi.MaxTrackY = 20000;
        System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, lParam, false);
        handled = true;
        return IntPtr.Zero;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        RestorePlace();
        if (App.ScreenshotFolder is not null && PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource src)
            src.AddHook(AllowHugeWindow);
    }

    private void SavePng(FrameworkElement element, string file, double scale = 0)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var sx = scale > 0 ? scale : dpi.DpiScaleX;
        var sy = scale > 0 ? scale : dpi.DpiScaleY;
        var w = Math.Max(1, element.ActualWidth);
        var h = Math.Max(1, element.ActualHeight);
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(w * sx), (int)Math.Ceiling(h * sy), 96 * sx, 96 * sy, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var bg = TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.Black;
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
        }
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(file);
        enc.Save(fs);
    }

    private static T? FindChild<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject =>
        FindChildren<T>(root).FirstOrDefault(match);

    private static IEnumerable<T> FindChildren<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var x in FindChildren<T>(c)) yield return x;
        }
    }
}
