using System.Windows;

namespace FilmKonverter.App.Pages;

public partial class ConvertPage
{
    public ConvertPage()
    {
        InitializeComponent();
        DataContext = AppState.Instance.Convert;
        Loaded += (_, _) => { if (App.ScreenshotFolder is null) _ = AppState.Instance.Convert.EnsureCapsAsync(); };
    }

    // Leerzustand hervorheben, solange Dateien darübergezogen werden.
    private void OnDragEnter(object sender, DragEventArgs e) => DropArea.IsActive = e.Data.GetDataPresent(DataFormats.FileDrop);

    private void OnDragLeave(object sender, DragEventArgs e) => DropArea.IsActive = false;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        DropArea.IsActive = false;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            _ = AppState.Instance.Convert.AddSourcesAsync(paths);
    }
}
