namespace FilmKonverter.App.Pages;

public partial class FfmpegPage
{
    public FfmpegPage()
    {
        InitializeComponent();
        DataContext = AppState.Instance.Ffmpeg;
        Loaded += async (_, _) =>
        {
            AppState.Instance.Ffmpeg.Refresh();
            await AppState.Instance.Ffmpeg.CheckOnOpenAsync();
        };
    }
}
