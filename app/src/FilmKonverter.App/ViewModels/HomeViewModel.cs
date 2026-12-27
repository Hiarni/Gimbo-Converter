using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.ViewModels;

public sealed record RecentRow(string When, string Files, string Gain);

/// <summary>Zahlen der Startseite ohne Lauf (Stand der Bibliothek, letzte Tage) und der freie Platz im Ziel für die Titelleiste.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private readonly AppState _app;
    private readonly BusyFlag _reading = new();

    [ObservableProperty] private double _percent;
    [ObservableProperty] private string _percentText = "–";
    [ObservableProperty] private string _filesText = "";
    [ObservableProperty] private string _openText = "–";
    [ObservableProperty] private string _openDetail = "";
    [ObservableProperty] private double _openShare = double.NaN;
    [ObservableProperty] private string _expectedText = "–";
    [ObservableProperty] private string _expectedDetail = "";
    [ObservableProperty] private string _freeText = "";
    [ObservableProperty] private bool _hasFree;
    [ObservableProperty] private string _freeTip = "";
    [ObservableProperty] private bool _hasRecent;

    public ObservableCollection<RecentRow> Recent { get; } = [];

    public HomeViewModel(AppState app)
    {
        _app = app;
        app.Profiles.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ProfilesViewModel.Selected)) Refresh(); };
        app.Run.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(RunViewModel.IsRunning) && !app.Run.IsRunning) Refresh(); };
        Clear();
    }

    /// <summary>Liest Protokolle und freien Platz im Hintergrund neu; ein nicht erreichbares Ziel hält nichts auf.</summary>
    public void Refresh()
    {
        if (App.ScreenshotFolder is not null) return;
        if (_app.Profiles.Selected is not { } p || string.IsNullOrWhiteSpace(p.OutputDir))
        {
            Clear();
            return;
        }
        var target = p.OutputDir;
        _app.Snapshots.TryGetValue(p.Name, out var snap);
        if (snap is not null && !string.Equals(snap.OutputDir, target, StringComparison.OrdinalIgnoreCase)) snap = null;
        _reading.Run(() =>
        {
            var free = Native.FreeBytes(target);
            var after = DateTime.UtcNow.AddDays(-60);
            if (snap is not null && snap.CreatedUtc < after) after = snap.CreatedUtc;
            var stats = StatsLog.ReadAll([target], after);
            var progress = snap is null ? null : LibraryProgress.From(snap, stats);
            var recent = RecentDay.From(stats, 3);
            App.Current?.Dispatcher.BeginInvoke(() =>
            {
                // Inzwischen anderes Profil gewählt: dessen eigene Abfrage zeigt das Ergebnis.
                if (string.Equals(_app.Profiles.Selected?.OutputDir, target, StringComparison.OrdinalIgnoreCase)) Show(target, free, progress, recent);
                else Refresh();
            });
        });
    }

    private void Clear() => Show("", -1, null, []);

    private void Show(string target, long free, LibraryProgress? s, List<RecentDay> recent)
    {
        HasFree = free >= 0;
        FreeText = HasFree ? Fmt.Size(free) : target.Length == 0 ? "" : L.T("nicht erreichbar", "not reachable");
        FreeTip = target.Length == 0 ? "" : free >= 0 ? L.T($"Freier Platz im Ziel {target}", $"Free space in the target {target}") : L.T($"Ziel {target} nicht erreichbar", $"Target {target} not reachable");
        Percent = s?.Percent ?? 0;
        PercentText = s is null ? "–" : Fmt.Percent((s.Percent < 99 ? Math.Round(s.Percent) : Math.Floor(s.Percent)) / 100, 0);
        FilesText = s is null ? L.T("noch nicht analysiert", "not analysed yet") : L.T($"{s.Done.ToString("N0", Fmt.De)} von {s.Files.ToString("N0", Fmt.De)} Dateien", $"{s.Done.ToString("N0", Fmt.De)} of {s.Files.ToString("N0", Fmt.De)} files");
        OpenText = s is null ? "–" : Fmt.Size(s.OpenBytes);
        OpenDetail = s is null ? L.T("Bibliothek einmal analysieren", "Analyse the library once") : RunTexts.Files(s.OpenFiles);
        OpenShare = s is null ? double.NaN : s.Files > 0 ? s.OpenFiles * 100d / s.Files : double.NaN;
        ExpectedText = s is null ? "–" : "~" + Fmt.Size(s.ExpectedGain);
        ExpectedDetail = s is null ? "" : L.T("geschätzt aus fertigen Dateien", "estimated from finished files");
        Recent.Clear();
        foreach (var d in recent) Recent.Add(new RecentRow(d.Last.ToString(L.German ? "dd.MM.yyyy · HH:mm" : "g", L.Culture), RunTexts.Files(d.Files), Fmt.Size(d.GainBytes)));
        HasRecent = Recent.Count > 0;
    }

    /// <summary>Nur Screenshot-Modus: Beispielzahlen.</summary>
    public void FillDemo()
    {
        const double gb = 1024d * 1024 * 1024;
        var day = new DateTime(2026, 11, 13);
        Show(DemoText.T(@"\\NAS\Komprimiert"), (long)(252 * gb), new LibraryProgress(618, 148, 448, (long)(834.24 * gb), (long)(534.03 * gb)),
        [
            new RecentDay(day, day.AddHours(22).AddMinutes(47), 170, (long)(83.71 * gb)),
            new RecentDay(day.AddDays(-1), day.AddDays(-1).AddHours(23).AddMinutes(10), 142, (long)(61.2 * gb)),
            new RecentDay(day.AddDays(-2), day.AddDays(-2).AddHours(21).AddMinutes(35), 98, (long)(44.06 * gb)),
        ]);
    }
}
