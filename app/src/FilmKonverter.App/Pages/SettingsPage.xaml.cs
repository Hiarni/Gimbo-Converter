namespace FilmKonverter.App.Pages;

public partial class SettingsPage
{
    public SettingsPage()
    {
        InitializeComponent();
        DataContext = AppState.Instance.SettingsPage;
        Loaded += (_, _) => AppState.Instance.SettingsPage.RefreshStats();
    }
}
