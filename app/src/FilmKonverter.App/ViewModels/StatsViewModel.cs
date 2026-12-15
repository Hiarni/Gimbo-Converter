using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FilmKonverter.App.Controls;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.ViewModels;

public sealed record RankRow(string Name, string Text, double Percent, string Value, SolidColorBrush Brush);

public sealed record MachineRow(string Machine, string Files, string Gain, string Ratio, string Speed, string Time, string Errors, double Share, SolidColorBrush Brush);

/// <summary>Zeile der Legende neben einem Ringdiagramm.</summary>
public sealed record LegendRow(string Label, string Value, string Share, SolidColorBrush Brush, string Tooltip);

public sealed partial class StatsViewModel(AppState app) : ObservableObject
{
    private List<StatsRecord> _records = [];
    // Nur die Einträge aus dem Zielordner der letzten Analyse, für die Prognose.
    private List<StatsRecord> _openRecords = [];
    private string _openRoot = "";
    private bool _themeHooked;

    public ObservableCollection<ChartBar> Bars { get; } = [];
    public ObservableCollection<ChartPoint> CumulativePoints { get; } = [];
    public ObservableCollection<ChartSlice> ResultSlices { get; } = [];
    public ObservableCollection<LegendRow> ResultLegend { get; } = [];
    public ObservableCollection<ChartSlice> CodecSlices { get; } = [];
    public ObservableCollection<LegendRow> CodecLegend { get; } = [];
    public ObservableCollection<MachineRow> Machines { get; } = [];
    public ObservableCollection<RankRow> Codecs { get; } = [];
    public ObservableCollection<RankRow> Resolutions { get; } = [];
    public ObservableCollection<RankRow> Groups { get; } = [];
    public ObservableCollection<RankRow> TopSavings { get; } = [];
    public ObservableCollection<RankRow> WorstRatios { get; } = [];

    public IReadOnlyList<SortOption> Periods { get; } =
    [
        new(nameof(StatsPeriod.Week), L.T("Letzte 7 Tage", "Last 7 days")),
        new(nameof(StatsPeriod.Month), L.T("Letzte 30 Tage", "Last 30 days")),
        new(nameof(StatsPeriod.Quarter), L.T("Letzte 90 Tage", "Last 90 days")),
        new(nameof(StatsPeriod.ThisYear), L.T("Dieses Jahr", "This year")),
        new(nameof(StatsPeriod.TwelveMonths), L.T("Letzte 12 Monate", "Last 12 months")),
        new(nameof(StatsPeriod.All), L.T("Gesamter Zeitraum", "All time")),
    ];

    [ObservableProperty] private string _period = nameof(StatsPeriod.Month);
    partial void OnPeriodChanged(string value) => Show();

    private StatsPeriod PeriodValue => Enum.TryParse<StatsPeriod>(Period, out var p) ? p : StatsPeriod.Month;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task ResetAsync()
    {
        var ok = Dialog.Ask(L.T("Statistik zurücksetzen? Die Protokolle aller PCs werden archiviert (nicht gelöscht), die Statistik beginnt bei null. Auch Fehler und Qualitäts-Hinweise in der Problemliste verschwinden.",
                "Reset statistics? The logs of all PCs are archived (not deleted), statistics start from zero. Errors and quality notes in the problem list disappear too."));
        if (!ok) return;
        IsBusy = true;
        try
        {
            var roots = Roots;
            // Ein nicht erreichbares Ziel würde still übergangen: seine alten Protokolle kämen später zurück.
            foreach (var r in roots)
                if (!await Io.DirExistsAsync(r, 8000))
                {
                    Message = L.T($"Nicht zurückgesetzt: {r} ist nicht erreichbar. Bitte erneut versuchen, wenn alle Ziele erreichbar sind.",
                                  $"Not reset: {r} is not reachable. Please try again when all targets are reachable.");
                    return;
                }
            var n = await Task.Run(() => StatsLog.Archive(roots));
            app.Stats.BytesSaved = 0;
            app.Stats.FilesEncoded = 0;
            app.Stats.FilesReplaced = 0;
            app.Stats.EncodeSeconds = 0;
            app.Stats.FirstRun = null;
            app.SaveStats();
            InfoText = L.T($"Zurückgesetzt, {n} Protokolle archiviert.", $"Reset, {n} logs archived.");
        }
        finally
        {
            IsBusy = false;
        }
        var info = InfoText;
        await RefreshAsync();
        InfoText = info;
    }

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(ResetCommand))] private bool _isBusy;
    [ObservableProperty] private bool _hasData;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _infoText = "";

    [ObservableProperty] private string _gainText = "–";
    [ObservableProperty] private string _gainDetail = "";
    [ObservableProperty] private string _filesText = "–";
    [ObservableProperty] private string _filesDetail = "";
    [ObservableProperty] private string _ratioText = "–";
    [ObservableProperty] private string _ratioDetail = "";
    [ObservableProperty] private string _timeText = "–";
    [ObservableProperty] private string _timeDetail = "";
    [ObservableProperty] private string _forecast = "";
    [ObservableProperty] private string _chartTitle = "";
    [ObservableProperty] private string _chartSubtitle = "";
    [ObservableProperty] private double _barAxisMax = 1;
    [ObservableProperty] private List<ChartTick> _barTicks = [];
    [ObservableProperty] private double _barAverage = double.NaN;
    [ObservableProperty] private string _barAverageLabel = "";
    [ObservableProperty] private double _cumulativeAxisMax = 1;
    [ObservableProperty] private List<ChartTick> _cumulativeTicks = [];
    [ObservableProperty] private string _cumulativeText = "";
    [ObservableProperty] private string _resultTotal = "0";
    [ObservableProperty] private string _codecTotal = "";
    [ObservableProperty] private double _ratioShare = double.NaN;
    [ObservableProperty] private string _footer = "";

    private bool CanRefresh() => !IsBusy;

    private List<string> Roots => app.Settings.Profiles.Select(p => p.OutputDir).Where(d => !string.IsNullOrWhiteSpace(d))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    public async Task RefreshAsync()
    {
        IsBusy = true;
        _released = false;
        Message = "";
        InfoText = "";
        try
        {
            var roots = Roots;
            var openFrom = app.Library.LastOpenFrom;
            var openRoot = openFrom?.Root ?? "";
            (_records, _openRecords) = await Task.Run(() =>
            {
                foreach (var r in roots) FilmKonverter.Core.Library.DataStore.Sync(r);
                var all = StatsLog.ReadAll(roots);
                return (all, openRoot.Length > 0 ? StatsLog.ReadAll([openRoot], openFrom!.Value.At.ToUniversalTime()) : all);
            });
            _openRoot = openRoot;
            Show();
        }
        catch (Exception ex)
        {
            Message = ex.Message;
        }
        finally
        {
            IsBusy = false;
            if (_released) Release();
        }
    }

    private bool _released;

    /// <summary>Seite verlassen: die Datensätze aller PCs nicht für die ganze Laufzeit im Speicher halten
    /// (beim nächsten Öffnen liest die Seite ohnehin neu).</summary>
    public void Release()
    {
        if (App.ScreenshotFolder is not null) return;
        // Lädt die Seite noch: nach dem Laden freigeben, sonst blieben die Daten aller PCs bis zum nächsten Besuch im Speicher.
        if (IsBusy) { _released = true; return; }
        _records = [];
        _openRecords = [];
    }

    private void Show()
    {
        if (!_themeHooked)
        {
            // Legenden und Ranglisten tragen Farben des Designs; beim Wechsel neu aufbauen.
            _themeHooked = true;
            Tones.Changed += () => { if (_records.Count > 0) Show(); };
        }
        var s = StatsSummary.Build(_records, DateTime.Now, PeriodValue);
        HasData = _records.Count > 0;
        IsEmpty = !HasData;
        var legacy = app.Stats;

        GainText = Fmt.Size(s.GainBytes);
        var periodText = Periods.First(x => x.Key == Period).Text;
        GainDetail = s.Period == StatsPeriod.All && s.First is { } f
            ? L.T($"gewonnen seit {f:dd.MM.yyyy}", $"saved since {f:d}")
            : L.T($"gewonnen · {periodText}", $"saved · {periodText}");
        if (s.Period == StatsPeriod.All && legacy.BytesSaved > s.GainBytes)
            GainDetail += L.T($" · dieser PC insgesamt {Fmt.Size(legacy.BytesSaved)}", $" · this PC in total {Fmt.Size(legacy.BytesSaved)}");
        FilesText = s.Files.ToString("N0", Fmt.De);
        FilesDetail = L.T($"Dateien komprimiert · davon {s.AudioOnly:N0} nur Ton · {s.Skipped:N0} übersprungen", $"files compressed · {s.AudioOnly:N0} audio only · {s.Skipped:N0} skipped")
                      + (s.Cleaned > 0 ? L.T($" · {s.Cleaned:N0} nachgebessert", $" · {s.Cleaned:N0} touched up") : "");
        RatioText = s.SourceBytes > 0 ? Fmt.Percent(s.Ratio, 0) : "–";
        RatioShare = s.SourceBytes > 0 ? s.Ratio * 100 : double.NaN;
        RatioDetail = s.SourceBytes > 0 ? L.T($"der Originalgröße bleiben: {Fmt.Size(s.SourceBytes)} » {Fmt.Size(s.OutputBytes)}", $"of the original size remains: {Fmt.Size(s.SourceBytes)} » {Fmt.Size(s.OutputBytes)}") : L.T("Größe nachher / vorher", "size after / before");
        TimeText = FormatHours(s.EncodeSeconds);
        TimeDetail = L.T($"Rechenzeit · {s.DurationSeconds / 3600:N0} Stunden Video · Fehlerquote {Fmt.Percent(s.ErrorRate, 1)}", $"encoding time · {s.DurationSeconds / 3600:N0} hours of video · error rate {Fmt.Percent(s.ErrorRate, 1)}");

        var open = app.Library.LastOpenBytes;
        // Seit der Analyse Erledigtes abziehen: sonst stünde nach Tagen im Infobereich noch der alte Rest da.
        if (open is not null && app.Library.LastOpenFrom is { } from)
            open = Math.Max(0, open.Value - (from.Root.Equals(_openRoot, StringComparison.OrdinalIgnoreCase) ? _openRecords : _records)
                .Where(r => r.IsSuccess && from.Open.Contains(r.File) && r.TimeUtc.ToLocalTime() > from.At)
                .DistinctBy(r => r.File, StringComparer.OrdinalIgnoreCase).Sum(r => r.SourceBytes));
        Forecast = s.SourceBytesPerDay <= 0
            ? L.T("Prognose: sobald in den letzten 14 Tagen gearbeitet wurde.", "Forecast: as soon as there was work in the last 14 days.")
            : open is null
                ? L.T($"Tempo der letzten 14 Tage: {Fmt.Size(s.SourceBytesPerDay)} Quelle pro Tag, {Fmt.Size(s.GainBytesPerDay)} gewonnen pro Tag. Für eine Prognose einmal die Bibliothek analysieren.",
                      $"Pace of the last 14 days: {Fmt.Size(s.SourceBytesPerDay)} of source per day, {Fmt.Size(s.GainBytesPerDay)} saved per day. Analyse the library once for a forecast.")
                : s.DaysLeft(open.Value) is double dl && dl > 3650
                    ? L.T("Bei diesem Tempo dauert der Rest mehr als zehn Jahre.", "At this pace the rest takes more than ten years.")
                : s.DaysLeft(open.Value) is double d
                    ? L.T($"Bei diesem Tempo ({Fmt.Size(s.SourceBytesPerDay)} Quelle pro Tag, alle PCs zusammen) ist der Rest von {Fmt.Size(open.Value)} in etwa {d:N0} Tagen erledigt, also um den {DateTime.Now.AddDays(d):dd.MM.yyyy}.",
                          $"At this pace ({Fmt.Size(s.SourceBytesPerDay)} of source per day, all PCs together) the remaining {Fmt.Size(open.Value)} will be done in about {d:N0} days, around {DateTime.Now.AddDays(d):d}.")
                    : L.T("Laut letzter Analyse ist nichts mehr offen.", "According to the last analysis nothing is left open.");

        Bars.Clear();
        var points = s.Buckets;
        var max = points.Count == 0 ? 0 : points.Max(p => p.GainBytes);
        ChartTitle = s.Grain switch
        {
            StatsGrain.Week => L.T("Gewonnen pro Woche", "Saved per week"),
            StatsGrain.Month => L.T("Gewonnen pro Monat", "Saved per month"),
            StatsGrain.Year => L.T("Gewonnen pro Jahr", "Saved per year"),
            _ => L.T("Gewonnen pro Tag", "Saved per day"),
        };
        var (axisMax, ticks) = ChartMath.SizeAxis(Math.Max(max, 1024d * 1024 * 1024));
        BarAxisMax = axisMax;
        BarTicks = ticks;
        var active = points.Where(p => p.GainBytes > 0).ToList();
        var avg = active.Count > 0 ? active.Average(p => (double)p.GainBytes) : double.NaN;
        BarAverage = avg;
        var unitText = s.Grain switch
        {
            StatsGrain.Week => L.T("Woche", "week"),
            StatsGrain.Month => L.T("Monat", "month"),
            StatsGrain.Year => L.T("Jahr", "year"),
            _ => L.T("Tag", "day"),
        };
        BarAverageLabel = double.IsNaN(avg) ? "" : "Ø " + Fmt.Size(avg);
        ChartSubtitle = active.Count == 0
            ? L.T("Im Zeitraum noch nichts gewonnen.", "Nothing saved in this period yet.")
            : L.T($"Spitze {Fmt.Size(max)} · Ø {Fmt.Size(avg)} pro {unitText} mit Arbeit · Maus auf eine Säule zeigt Details",
                  $"Peak {Fmt.Size(max)} · avg {Fmt.Size(avg)} per {unitText} with work · hover a bar for details");
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var week = System.Globalization.ISOWeek.GetWeekOfYear(p.Date);
            var label = s.Grain switch
            {
                StatsGrain.Week => L.T($"KW {week}", $"W{week}"),
                StatsGrain.Month => p.Date.ToString(points.Count > 12 ? "MM/yy" : "MMM", L.Culture),
                StatsGrain.Year => p.Date.ToString("yyyy", L.Culture),
                _ => p.Date.ToString(L.German ? "dd.MM." : "M/d", L.Culture),
            };
            var head = s.Grain switch
            {
                StatsGrain.Week => L.T($"Woche ab {p.Date:dd.MM.yyyy} (KW {week})", $"Week from {p.Date:d} (W{week})"),
                StatsGrain.Month => p.Date.ToString("MMMM yyyy", L.Culture),
                StatsGrain.Year => p.Date.ToString("yyyy", L.Culture),
                _ => p.Date.ToString(L.German ? "ddd dd.MM.yyyy" : "ddd, MMM d, yyyy", L.Culture),
            };
            var tip = head + (p.GainBytes > 0
                ? L.T($"\n{Fmt.Size(p.GainBytes)} gewonnen · {p.Files} Dateien", $"\n{Fmt.Size(p.GainBytes)} saved · {p.Files} files")
                : L.T("\nnichts gewonnen", "\nnothing saved"));
            Bars.Add(new ChartBar(label, p.GainBytes, tip, Fmt.Size(p.GainBytes)));
        }

        CumulativePoints.Clear();
        if (s.Cumulative.Count > 1)
        {
            var cmax = Math.Max(1, s.Cumulative[^1].GainBytes);
            var (cAxis, cTicks) = ChartMath.SizeAxis(cmax, 3);
            CumulativeAxisMax = cAxis;
            CumulativeTicks = cTicks;
            foreach (var c in s.Cumulative)
                CumulativePoints.Add(new ChartPoint(c.Date.ToString(L.German ? "dd.MM." : "d MMM", L.Culture), c.GainBytes,
                    L.T($"bis {c.Date:dd.MM.yyyy}: {Fmt.Size(c.GainBytes)} gewonnen", $"until {c.Date:d}: {Fmt.Size(c.GainBytes)} saved")));
            var cStart = s.CumulativeStart ?? s.Cumulative[0].Date;
            CumulativeText = L.T($"{cStart:dd.MM.yyyy} bis heute · zusammen {Fmt.Size(cmax)}", $"{cStart:d} until today · {Fmt.Size(cmax)} in total");
        }
        else CumulativeText = "";

        // Ergebnisse als Ring: komprimiert (Bild), nur Ton, nachgebessert, übersprungen, Fehler
        ResultSlices.Clear();
        ResultLegend.Clear();
        var results = new (string Label, int Count, int Color)[]
        {
            (L.T("Komprimiert", "Compressed"), s.Files - s.AudioOnly, 4),
            (L.T("Nur Ton", "Audio only"), s.AudioOnly, 0),
            (L.T("Nachgebessert", "Touched up"), s.Cleaned, 1),
            (L.T("Übersprungen", "Skipped"), s.Skipped, 2),
            (L.T("Fehler", "Errors"), s.Errors, 7),
        };
        var resultSum = Math.Max(1, results.Sum(r => r.Count));
        ResultTotal = results.Sum(r => r.Count).ToString("N0", Fmt.De);
        foreach (var (label, count, color) in results)
        {
            if (count <= 0) continue;
            var share = Fmt.Percent(count / (double)resultSum, 0);
            var tip = $"{label}: {count.ToString("N0", Fmt.De)} ({share})";
            ResultSlices.Add(new ChartSlice(label, count, color, tip));
            ResultLegend.Add(new LegendRow(label, count.ToString("N0", Fmt.De), share, Tones.SeriesAt(color), tip));
        }

        CodecSlices.Clear();
        CodecLegend.Clear();
        var codecSum = Math.Max(1, s.Codecs.Sum(c => c.GainBytes));
        CodecTotal = Fmt.Size(s.Codecs.Sum(c => c.GainBytes));
        for (var i = 0; i < s.Codecs.Count; i++)
        {
            var c = s.Codecs[i];
            var share = Fmt.Percent(c.GainBytes / (double)codecSum, 0);
            var tip = L.T($"{c.Key}: {Fmt.Size(c.GainBytes)} gewonnen ({share}) · {c.Files:N0} Dateien · bleiben {Fmt.Percent(c.Ratio, 0)}",
                          $"{c.Key}: {Fmt.Size(c.GainBytes)} saved ({share}) · {c.Files:N0} files · {Fmt.Percent(c.Ratio, 0)} remains");
            CodecSlices.Add(new ChartSlice(c.Key, c.GainBytes, i, tip));
            CodecLegend.Add(new LegendRow(c.Key, Fmt.Size(c.GainBytes), share, Tones.SeriesAt(i), tip));
        }

        Machines.Clear();
        var machineMax = Math.Max(1, s.Machines.Count == 0 ? 1 : s.Machines.Max(m => m.GainBytes));
        for (var i = 0; i < s.Machines.Count; i++)
        {
            var m = s.Machines[i];
            Machines.Add(new MachineRow(m.Key, m.Files.ToString("N0", Fmt.De), Fmt.Size(m.GainBytes), m.SourceBytes > 0 ? Fmt.Percent(m.Ratio, 0) : "–",
                m.Speed > 0 ? m.Speed.ToString("N1", Fmt.De) + "x" : "–", FormatHours(m.EncodeSeconds), m.Errors.ToString("N0", Fmt.De),
                m.GainBytes * 100d / machineMax, Tones.SeriesAt(i == 0 ? 0 : i + 1)));
        }

        Fill(Codecs, s.Codecs, i => Tones.SeriesAt(i));
        Fill(Resolutions, s.Resolutions, i => Tones.SeriesAt(i + 1));
        Fill(Groups, s.Groups, _ => Tones.Accent);

        TopSavings.Clear();
        var topMax = Math.Max(1, s.TopSavings.FirstOrDefault()?.GainBytes ?? 1);
        foreach (var r in s.TopSavings)
            TopSavings.Add(new RankRow(Path.GetFileName(r.File), $"{Fmt.Size(r.SourceBytes)} » {Fmt.Size(r.OutputBytes)} · {r.TimeUtc.ToLocalTime().ToString(L.German ? "dd.MM.yyyy" : "d", L.Culture)} · {r.Machine}", r.GainBytes * 100d / topMax, Fmt.Size(r.GainBytes), Tones.Green));
        WorstRatios.Clear();
        foreach (var r in s.WorstRatios)
            WorstRatios.Add(new RankRow(Path.GetFileName(r.File), $"{Fmt.Size(r.SourceBytes)} » {Fmt.Size(r.OutputBytes)} · {LibraryCodec(r.SourceCodec)} · {r.Profile}", r.Ratio * 100, Fmt.Percent(r.Ratio, 0), Tones.Amber));

        Footer = HasData
            ? L.T($"{_records.Count:N0} Einträge aus {string.Join(", ", s.Machines.Select(m => m.Key))}. Die Protokolle sind im Datenordner dieses PCs gesichert.",
                  $"{_records.Count:N0} entries from {string.Join(", ", s.Machines.Select(m => m.Key))}. The logs are backed up in this PC's data folder.")
            : "";
    }

    private static string LibraryCodec(string c) => Core.Library.LibraryAnalyzer.CodecName(c);

    private static void Fill(ObservableCollection<RankRow> target, List<StatsBucket> buckets, Func<int, SolidColorBrush> color)
    {
        target.Clear();
        var max = Math.Max(1, buckets.Count == 0 ? 1 : buckets.Max(b => b.GainBytes));
        for (var i = 0; i < buckets.Count; i++)
        {
            var b = buckets[i];
            target.Add(new RankRow(b.Key,
                L.T($"{b.Files:N0} Dateien · bleiben {Fmt.Percent(b.Ratio, 0)}", $"{b.Files:N0} files · {Fmt.Percent(b.Ratio, 0)} remains"),
                b.GainBytes * 100d / max, Fmt.Size(b.GainBytes), color(i)));
        }
    }

    private static string FormatHours(double seconds) =>
        seconds >= 3600 * 48 ? (seconds / 86400).ToString("N1", Fmt.De) + L.T(" Tage", " days")
        : seconds >= 3600 ? (seconds / 3600).ToString("N1", Fmt.De) + L.T(" Std.", " h")
        : (seconds / 60).ToString("N0", Fmt.De) + L.T(" Min.", " min");

    public void FillDemo()
    {
        var rnd = new Random(3);
        var list = new List<StatsRecord>();
        var groups = new[] { (DemoText.T("Serie A"), "h264", 1080, 4.1e9), (DemoText.T("Serie B"), "h264", 1080, 3.6e9), (DemoText.T("Serie D"), "h264", 720, 1.6e9), (DemoText.T("Serie F"), "mpeg2video", 576, 2.1e9), (DemoText.T("Serie C"), "hevc", 2160, 6.0e9), (DemoText.T("Serie E"), "h264", 720, 0.9e9) };
        for (var day = 75; day >= 0; day--)
        {
            var n = day % 7 == 3 ? 0 : rnd.Next(4, 16);
            for (var i = 0; i < n; i++)
            {
                var (g, codec, h, size) = groups[rnd.Next(groups.Length)];
                var src = (long)(size * (0.7 + rnd.NextDouble() * 0.6));
                var audioOnly = codec == "hevc";
                var ratio = audioOnly ? 0.82 : codec == "mpeg2video" ? 0.22 : h == 720 ? 0.45 : 0.3;
                var outB = (long)(src * ratio * (0.8 + rnd.NextDouble() * 0.4));
                var machine = rnd.Next(3) == 0 ? "PC-2" : "PC-1";
                var dur = 2700 + rnd.Next(-400, 500);
                list.Add(new StatsRecord
                {
                    TimeUtc = DateTime.UtcNow.AddDays(-day).AddMinutes(-rnd.Next(0, 600)), Machine = machine, Profile = machine == "PC-2" ? "AMD" : "NVIDIA",
                    File = DemoText.T($@"{g}\Staffel {rnd.Next(1, 6)}\{g.Replace(' ', '.')}.S0{rnd.Next(1, 6)}E{rnd.Next(1, 22):00}.mkv"), Group = g, Outcome = rnd.Next(60) == 0 ? "Error" : "Encoded",
                    SourceBytes = src, OutputBytes = outB, GainBytes = src - outB, DurationSeconds = dur,
                    EncodeSeconds = audioOnly ? dur / 40d : dur / (machine == "PC-2" ? 1.6 : 4.2), SourceCodec = codec, SourceHeight = h, OutputHeight = Math.Min(h, 1080), AudioOnly = audioOnly,
                });
            }
        }
        // Ein paar übersprungene Dateien, damit der Ergebnis-Ring alle Arten zeigt (eigener Zufall, die übrigen Demodaten bleiben gleich).
        var skip = new Random(11);
        for (var i = 0; i < 14; i++)
        {
            var (g, codec, h, size) = groups[skip.Next(groups.Length)];
            list.Add(new StatsRecord
            {
                TimeUtc = DateTime.UtcNow.AddDays(-skip.Next(0, 60)).AddMinutes(-skip.Next(0, 600)), Machine = skip.Next(2) == 0 ? "PC-1" : "PC-2", Profile = "NVIDIA",
                File = DemoText.T($@"{g}\Staffel {skip.Next(1, 6)}\{g.Replace(' ', '.')}.S0{skip.Next(1, 6)}E{skip.Next(1, 22):00}.mkv"), Group = g, Outcome = "Skipped",
                SourceBytes = (long)size, SourceCodec = codec, SourceHeight = h,
            });
        }
        _records = list.OrderBy(r => r.TimeUtc).ToList();
        Show();
    }
}
