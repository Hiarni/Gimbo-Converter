using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FilmKonverter.App.Controls;
using FilmKonverter.App.Services;
using FilmKonverter.App.ViewModels;
using FilmKonverter.Core.Util;
using Wpf.Ui.Controls;

namespace FilmKonverter.App;

/// <summary>Rahmen des Fensters: Seiten, Seitenleiste, Titelleiste und kurze Meldungen.</summary>
public partial class MainWindow
{
    /// <summary>Breite der Seitenleiste mit Namen und nur mit Symbolen.</summary>
    internal const double WideBar = 92, SlimBar = 64;

    // Jede Seite wird beim ersten Öffnen gebaut und behalten: Reiter, Bildlauf und Eingaben bleiben beim Wechseln stehen.
    private readonly Dictionary<Type, FrameworkElement> _pages = [];

    private void InitShell()
    {
        VersionText.Text = App.VersionText;
        ApplySidebar(AppState.Instance.Settings.SidebarLabels);
        StateChanged += (_, _) => UpdateMaximized();
        AppState.Instance.Run.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RunViewModel.IsBusy)) Dispatcher.BeginInvoke(FitTitlePills);
        };
        AppState.Instance.Home.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HomeViewModel.FreeText)) FitTitlePills();
        };
        FitTitlePills();
        UpdateMaximized();
    }

    public void ShowPage(Type page)
    {
        if (!_pages.TryGetValue(page, out var view)) _pages[page] = view = (FrameworkElement)Activator.CreateInstance(page)!;
        if (!ReferenceEquals(Host.Content, view)) Host.Content = view;
        foreach (var item in NavButtons)
            if (item.CommandParameter as Type == page) item.IsChecked = true;
    }

    private IEnumerable<System.Windows.Controls.RadioButton> NavButtons =>
        NavItems.Children.OfType<System.Windows.Controls.RadioButton>().Concat(((System.Windows.Controls.Panel)SidebarToggle.Parent).Children.OfType<System.Windows.Controls.RadioButton>());

    private void OnNavChecked(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton { CommandParameter: Type page }) ShowPage(page);
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        // Kein Eintrag, der gewählt bleibt: bei „Weiterarbeiten“ in der Rückfrage wäre er sonst markiert.
        if (sender is System.Windows.Controls.RadioButton exit) exit.IsChecked = false;
        if (CurrentApp is { } app) app.ExitApp();
        else Close();
    }

    private void OnSidebarToggle(object sender, RoutedEventArgs e) => AppState.Instance.SettingsPage.SidebarLabels = !AppState.Instance.SettingsPage.SidebarLabels;

    /// <summary>Seitenleiste mit Namen unter den Symbolen oder nur mit Symbolen; Breite und Höhe der Einträge passen sich an.</summary>
    public void ApplySidebar(bool labels)
    {
        Nav.SetLabels(Sidebar, labels);
        Sidebar.Width = labels ? WideBar : SlimBar;
        SidebarToggle.Icon = new SymbolIcon { Symbol = labels ? SymbolRegular.PanelLeftContract24 : SymbolRegular.PanelLeftExpand24 };
        var tip = labels ? L.T("Seitenleiste: nur Symbole", "Sidebar: icons only") : L.T("Seitenleiste: mit Beschriftung", "Sidebar: with labels");
        SidebarToggle.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(SidebarToggle, tip);
        FitSidebar(Sidebar.ActualHeight);
    }

    private void OnSidebarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.HeightChanged) FitSidebar(e.NewSize.Height);
    }

    private void FitSidebar(double height)
    {
        if (height <= 0) return;
        var (item, logo, tight) = SidebarLayout.For(height, Nav.GetLabels(Sidebar));
        Logo.Height = logo;
        LogoImage.Width = LogoImage.Height = logo < 60 ? 28 : Nav.GetLabels(Sidebar) ? 34 : 30;
        Nav.SetTight(Sidebar, tight);
        Nav.SetItemHeight(Sidebar, item);
    }

    private void OnTitleAreaSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) FitTitlePills();
    }

    // Schmales Fenster: erst fällt der freie Platz weg, dann die Ersparnis; der Stand des Laufs bleibt.
    private void FitTitlePills()
    {
        var width = TitleArea.ActualWidth;
        var busy = AppState.Instance.Run.IsBusy;
        GainPill.Visibility = busy && (width <= 0 || width >= 720) ? Visibility.Visible : Visibility.Collapsed;
        SpacePill.Visibility = width <= 0 || width >= (busy ? 880 : 640) ? Visibility.Visible : Visibility.Collapsed;
        if (AppState.Instance.Home.FreeText.Length == 0) SpacePill.Visibility = Visibility.Collapsed;
    }

    private void UpdateMaximized()
    {
        // Mit eigener Titelleiste ragt das maximierte Fenster über den Bildschirmrand: Rand ausgleichen.
        var max = WindowState == WindowState.Maximized;
        Root.Margin = new Thickness(max ? 7 : 0);
        MaxButton.Content = max ? "\uE923" : "\uE922";
        System.Windows.Automation.AutomationProperties.SetName(MaxButton, max ? L.T("Wiederherstellen", "Restore") : L.T("Maximieren", "Maximize"));
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private DispatcherTimer? _messageTimer;

    /// <summary>Kurze Meldung unten im Fenster, nach 8 Sekunden weg.</summary>
    public void ShowMessage(string text, UiTone tone = UiTone.Ok)
    {
        MessageText.Text = text;
        MessageDot.Tone = tone;
        MessagePill.Visibility = Visibility.Visible;
        _messageTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(8), DispatcherPriority.Background, (_, _) => HideMessage(), Dispatcher);
        _messageTimer.Stop();
        _messageTimer.Start();
    }

    private void OnMessageClose(object sender, RoutedEventArgs e) => HideMessage();

    private void HideMessage()
    {
        _messageTimer?.Stop();
        MessagePill.Visibility = Visibility.Collapsed;
    }
}
