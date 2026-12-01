namespace FilmKonverter.App.Pages;

public partial class LibraryPage
{
    public LibraryPage()
    {
        InitializeComponent();
        DataContext = AppState.Instance.Library;
        Loaded += async (_, _) =>
        {
            if (App.ScreenshotFolder is null && AppState.Instance.Library.RefreshProblemsCommand.CanExecute(null))
                await AppState.Instance.Library.RefreshProblemsAsync();
        };
    }

    /// <summary>
    /// Die Übersicht füllt die Fensterhöhe, damit die Liste darin selbst scrollt. Brauchen Kennzahlen und Verteilungen
    /// (schmale Fenster: mehrere Zeilen) mehr Platz, wächst die Mindesthöhe mit, die Liste behält mindestens 260 px
    /// und der ganze Reiter scrollt.
    /// </summary>
    private void OnOverviewPartSized(object sender, System.Windows.SizeChangedEventArgs e)
    {
        static double H(System.Windows.FrameworkElement x) => x.IsVisible ? x.ActualHeight + x.Margin.Top + x.Margin.Bottom : 0;
        Overview.MinHeight = Math.Max(580, H(OverviewKpis) + H(OverviewShares) + H(OverviewFooter) + 260);
    }
}
