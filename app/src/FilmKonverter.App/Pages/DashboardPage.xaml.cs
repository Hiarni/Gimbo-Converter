using System.Windows;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.Pages;

public partial class DashboardPage
{
    public DashboardPage()
    {
        InitializeComponent();
        DataContext = AppState.Instance.Run;
        // Zahlen ohne Lauf (Ersparnis, Stand der Bibliothek) beim Öffnen auffrischen
        Loaded += (_, _) =>
        {
            if (App.ScreenshotFolder is not null) return;
            AppState.Instance.Run.RefreshWelcome();
            AppState.Instance.Home.Refresh();
        };
    }

    private void OnQuick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Primitives.ButtonBase { CommandParameter: Type page }) (Application.Current.MainWindow as MainWindow)?.ShowPage(page);
    }

    private static string[] DroppedPaths(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] paths ? paths : [];

    private void OnDragOver(object sender, DragEventArgs e)
    {
        var ok = DroppedPaths(e).Length > 0;
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        DropHint.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => DropHint.Visibility = Visibility.Collapsed;

    private async void OnDrop(object sender, DragEventArgs e)
    {
        DropHint.Visibility = Visibility.Collapsed;
        var paths = DroppedPaths(e);
        if (paths.Length > 0) await AppState.Instance.Run.StartSelectionAsync(paths);
    }

    // Beim Vorbereiten und im Testmodus gibt es nichts „nach den laufenden Dateien“ zu stoppen.
    private void OnStopMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.ContextMenu { Items: [System.Windows.Controls.MenuItem first, ..] }) first.IsEnabled = AppState.Instance.Run.StopAfterCurrentCommand.CanExecute(null);
    }

    private void OnStopAfterCurrent(object sender, RoutedEventArgs e)
    {
        var cmd = AppState.Instance.Run.StopAfterCurrentCommand;
        if (cmd.CanExecute(null)) cmd.Execute(null);
    }

    private void OnCancelRun(object sender, RoutedEventArgs e)
    {
        var cmd = AppState.Instance.Run.CancelCommand;
        if (cmd.CanExecute(null)) cmd.Execute(null);
    }

    private async void OnPickSelection(object sender, RoutedEventArgs e)
    {
        var run = AppState.Instance.Run;
        var p = AppState.Instance.Profiles.Selected;
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = L.T("Serien- oder Staffelordner zum Kodieren wählen (mehrere mit Strg)", "Choose series or season folders to encode (several with Ctrl)"),
            Multiselect = true,
        };
        if (p is not null && Io.DirExistsQuick(p.InputDir)) dlg.InitialDirectory = p.InputDir;
        if (dlg.ShowDialog() == true && dlg.FolderNames.Length > 0) await run.StartSelectionAsync(dlg.FolderNames);
    }

    private async void OnPickFiles(object sender, RoutedEventArgs e)
    {
        var run = AppState.Instance.Run;
        var p = AppState.Instance.Profiles.Selected;
        var types = (p?.Extensions is { Count: > 0 } own ? own : [.. Core.Settings.Profile.DefaultExtensions]).Select(x => "*" + (x.StartsWith('.') ? x : "." + x));
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Folgen oder Filme zum Kodieren wählen (mehrere mit Strg)", "Choose episodes or movies to encode (several with Ctrl)"),
            Filter = L.T("Videos|", "Videos|") + string.Join(";", types) + L.T("|Alle Dateien|*.*", "|All files|*.*"),
            Multiselect = true,
        };
        if (p is not null && Io.DirExistsQuick(p.InputDir)) dlg.InitialDirectory = p.InputDir;
        if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0) await run.StartSelectionAsync(dlg.FileNames);
    }
}
