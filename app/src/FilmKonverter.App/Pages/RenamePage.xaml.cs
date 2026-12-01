using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.Pages;

public partial class RenamePage
{
    public RenamePage()
    {
        InitializeComponent();
        DataContext = AppState.Instance.Rename;
        if (AppState.Instance.Rename.Rows.Count == 0) AppState.Instance.Rename.LoadJournals();
    }

    // Mindesthoehe der Liste, darunter scrollt die Seite statt die Liste zu zerdruecken.
    private const double MinListHeight = 220;

    // Seite so hoch wie der sichtbare Bereich, aber nie so niedrig, dass fuer die Liste weniger als MinListHeight bleibt.
    // Die Liste behaelt eine feste Hoehe und damit ihre Virtualisierung (in einem ScrollViewer mit freier Hoehe wuerde sie
    // alle Zeilen auf einmal erzeugen).
    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.HeightChanged || sender == PageScroll) FitPage();
    }

    // Der sichtbare Bereich kann sich aendern, ohne dass der ScrollViewer selbst seine Groesse aendert (Navigation, Leisten).
    // ScrollChanged steigt auch aus der Liste auf: nur den eigenen beachten.
    private void OnPageScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, PageScroll) && e.ViewportHeightChange != 0) FitPage();
    }

    private void FitPage()
    {
        var rows = PageGrid.RowDefinitions;
        var fixedParts = 0.0;
        for (var i = 0; i < rows.Count; i++)
            if (i != 4) fixedParts += rows[i].ActualHeight;
        var need = fixedParts + MinListHeight + PageGrid.Margin.Top + PageGrid.Margin.Bottom;
        var height = Math.Max(PageScroll.ViewportHeight, need);
        if (height > 0 && Math.Abs(PageBody.ActualHeight - height) > 0.5) PageBody.Height = height;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            AppState.Instance.Rename.AddSources(paths, add: (Keyboard.Modifiers & ModifierKeys.Control) != 0);
    }

    private void OnTokenClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string token) return;
        var box = SchemaBox;
        var pos = Math.Clamp(box.CaretIndex, 0, box.Text.Length);
        box.Text = box.Text.Insert(pos, token);
        box.CaretIndex = pos + token.Length;
        box.Focus();
    }

    private void OnRecentClick(object sender, RoutedEventArgs e)
    {
        var vm = AppState.Instance.Rename;
        var menu = new ContextMenu { PlacementTarget = sender as UIElement, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var path in vm.Recent)
        {
            var item = new MenuItem { Header = path, Command = vm.UseRecentCommand, CommandParameter = path };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = L.T("Liste leeren", "Clear list"), Command = vm.ClearRecentCommand });
        menu.IsOpen = true;
    }
}
