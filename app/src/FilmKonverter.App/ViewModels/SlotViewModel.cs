using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.ViewModels;

public sealed partial class SlotViewModel : ObservableObject
{
    public SlotViewModel(int slot)
    {
        Slot = slot;
        Lines.CollectionChanged += (_, _) => SplitLines();
    }

    public int Slot { get; }

    public ObservableCollection<LineItem> Lines { get; } = [];

    /// <summary>Immer sichtbar: Quelle, Ziel und alle Warnungen. Der Rest (Datenrate, Ton, Untertitel) klappt auf.</summary>
    public ObservableCollection<LineItem> MainLines { get; } = [];

    public ObservableCollection<LineItem> MoreLines { get; } = [];

    [ObservableProperty] private bool _showDetails;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private string _moreText = "";

    /// <summary>Dateiname groß, Ordner klein darunter.</summary>
    [ObservableProperty] private string _fileTitle = "";
    [ObservableProperty] private string _folderText = "";

    /// <summary>Nebenwerte in einer Zeile: Stelle, Laufzeit, Tempo, Datenrate, bisherige Größe.</summary>
    [ObservableProperty] private string _statsText = "";

    private static readonly string[] SecondaryLabels = ["Datenrate", "Bitrate", "Ton", "Audio", "Untertitel", "Subtitles"];

    private static bool IsSecondary(LineItem l) =>
        l.Kind is not (LineKind.Warn or LineKind.Error) && SecondaryLabels.Contains(l.Label, StringComparer.Ordinal);

    private void SplitLines()
    {
        MainLines.Clear();
        MoreLines.Clear();
        foreach (var l in Lines) (IsSecondary(l) ? MoreLines : MainLines).Add(l);
        HasMore = MoreLines.Count > 0;
        MoreText = string.Join(" · ", MoreLines.Select(l => l.Label));
    }

    partial void OnCurrentNameChanged(string value)
    {
        var name = value.Replace('/', Path.DirectorySeparatorChar);
        var cut = name.LastIndexOf(Path.DirectorySeparatorChar);
        FileTitle = cut >= 0 ? name[(cut + 1)..] : name;
        FolderText = cut > 0 ? name[..cut] : "";
    }

    private void UpdateStats()
    {
        var parts = new List<string>();
        if (TimeText.Length > 0) parts.Add(L.T("Stelle ", "Position ") + TimeText);
        if (ElapsedText.Length > 0) parts.Add(L.T("läuft seit ", "running for ") + ElapsedText);
        if (TempoText.Length > 0) parts.Add(TempoText);
        if (BitrateText.Length > 0) parts.Add(BitrateText);
        if (SizeText.Length > 0) parts.Add(L.T("bisher ", "so far ") + SizeText);
        StatsText = string.Join("   ·   ", parts);
    }

    public FileStart? Current { get; private set; }

    /// <summary>Nummer der Datei im Durchgang, wie der Lauf sie kennt (für Überspringen/Anhalten); <see cref="Current"/> zählt im Warteschlangen-Lauf für die Anzeige weiter.</summary>
    public int RunNumber { get; private set; }

    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _currentName = "";
    [ObservableProperty] private string _currentPosition = "";
    [ObservableProperty] private string _stageName = "";
    [ObservableProperty] private double _stagePercent;
    [ObservableProperty] private bool _stageIndeterminate;
    [ObservableProperty] private string _percentText = "";
    [ObservableProperty] private string _timeText = "";
    [ObservableProperty] private string _etaText = "";
    [ObservableProperty] private string _fpsText = "";
    [ObservableProperty] private string _speedText = "";
    [ObservableProperty] private string _tempoText = "";
    [ObservableProperty] private string _bitrateText = "";
    [ObservableProperty] private string _sizeText = "";
    [ObservableProperty] private string _estimateText = "";
    [ObservableProperty] private bool _estimateWarn;
    [ObservableProperty] private bool _hasStage;
    [ObservableProperty] private string _elapsedText = "";

    /// <summary>Karte sichtbar nur, solange auf diesem Platz eine Datei läuft (kurz nachlaufend gegen Flackern zwischen zwei Dateien).</summary>
    [ObservableProperty] private bool _shown;
    [ObservableProperty] private bool _paused;
    [ObservableProperty] private bool _skipping;
    [ObservableProperty] private bool _canSkip;
    [ObservableProperty] private bool _canPause;

    /// <summary>Die fertige Datei wird gerade geprüft und das lässt sich überspringen (nur beim Komprimieren).</summary>
    [ObservableProperty] private bool _canSkipCheck;

    /// <summary>So lange bleibt die Karte nach dem Ende einer Datei stehen, falls gleich die nächste beginnt.</summary>
    public static TimeSpan HideDelay { get; set; } = TimeSpan.FromSeconds(2);

    private DateTime _startedAt;
    private int _generation;

    public double Fraction { get; private set; }
    public double Speed { get; private set; }
    public double EtaSeconds { get; private set; } = -1;

    public void Start(FileStart start, int? runNumber = null)
    {
        _generation++;
        Current = start;
        RunNumber = runNumber ?? start.Number;
        Lines.Clear();
        ClearProgress();
        Busy = true;
        Shown = true;
        Paused = false;
        Skipping = false;
        _startedAt = DateTime.UtcNow;
        CurrentName = start.RelativePath;
        CurrentPosition = L.T($"Datei {start.Number.ToString("N0", Fmt.De)} / {start.Total.ToString("N0", Fmt.De)}", $"File {start.Number.ToString("N0", Fmt.De)} / {start.Total.ToString("N0", Fmt.De)}");
    }

    private bool _checkSkipped;

    public void CheckSkipped()
    {
        _checkSkipped = true;
        CanSkipCheck = false;
    }

    public void Finish()
    {
        Busy = false;
        CanSkipCheck = false;
        HasStage = false;
        Fraction = 0;
        Paused = false;
        Skipping = false;
        HideLater(++_generation);
    }

    public void Reset()
    {
        _generation++;
        Current = null;
        Lines.Clear();
        Busy = false;
        Shown = false;
        Paused = false;
        Skipping = false;
        CurrentName = "";
        CurrentPosition = "";
        ClearProgress();
    }

    // Alle Werte der vorigen Datei weg: sonst stünden Erwartet, Bisher, Rest usw. noch da, bis die neue Datei sie überschreibt.
    private void ClearProgress()
    {
        HasStage = false;
        CanSkipCheck = false;
        _checkSkipped = false;
        StageName = "";
        StagePercent = 0;
        StageIndeterminate = false;
        PercentText = "";
        TimeText = "";
        EtaText = "";
        FpsText = "";
        SpeedText = "";
        TempoText = "";
        BitrateText = "";
        SizeText = "";
        EstimateText = "";
        EstimateWarn = false;
        ElapsedText = "";
        StatsText = "";
        Fraction = 0;
        Speed = 0;
        EtaSeconds = -1;
    }

    private async void HideLater(int generation)
    {
        try { await Task.Delay(HideDelay); }
        catch { }
        if (generation == _generation && !Busy) Shown = false;
    }

    /// <summary>Nur Screenshot-Modus: Beginn der Datei in die Vergangenheit legen.</summary>
    public void StartedAgo(TimeSpan span)
    {
        _startedAt = DateTime.UtcNow - span;
        Tick();
    }

    /// <summary>Wie lange die Datei schon bearbeitet wird (Uhrzeit, nicht Stelle im Film).</summary>
    public void Tick()
    {
        if (!Busy) return;
        ElapsedText = Fmt.Time((DateTime.UtcNow - _startedAt).TotalSeconds);
        UpdateStats();
    }

    /// <param name="kind">Laufart: bestimmt, welche Stufe den Anteil der Datei (<see cref="Fraction"/>) liefert</param>
    public void Progress(string stage, ProgressInfo pi, RunKind kind = RunKind.Library)
    {
        HasStage = true;
        Tick();
        StageName = stage switch
        {
            "Encoding" => L.T("Kodieren", "Encoding"),
            "Decode" => L.T("Prüfen", "Checking"),
            _ => stage,
        };
        // Nach einem neuen Versuch derselben Datei gilt der Klick von vorhin nicht mehr.
        if (stage != "Decode") _checkSkipped = false;
        CanSkipCheck = stage == "Decode" && kind is RunKind.Library or RunKind.Queue && !_checkSkipped;
        StageIndeterminate = pi.Fraction < 0;
        StagePercent = pi.Fraction < 0 ? 0 : pi.Fraction * 100;
        Fraction = RunProgress.SlotFraction(kind, stage, pi, Fraction);
        Speed = pi.Speed;
        EtaSeconds = pi.EtaSeconds;
        PercentText = pi.Fraction < 0 ? "" : Fmt.Percent(pi.Fraction);
        TimeText = $"{Fmt.Time(pi.PositionSeconds)} / {Fmt.Time(pi.DurationSeconds)}";
        EtaText = pi.EtaSeconds < 0 || double.IsNaN(pi.EtaSeconds) ? "--:--:--" : Fmt.Time(pi.EtaSeconds);
        FpsText = pi.Fps > 0 ? pi.Fps.ToString("N0", Fmt.De) + " fps" : "";
        SpeedText = RunTexts.Speed(pi.Speed);
        TempoText = string.Join(FileCard.Sep, new[] { FpsText, SpeedText }.Where(x => x.Length > 0));
        BitrateText = pi.BitrateKbit > 0 ? Fmt.Mbit(pi.BitrateKbit) + " Mbit/s" : "";
        SizeText = pi.SizeBytes > 0 ? Fmt.Size(pi.SizeBytes) : "";
        if (pi.EstimatedFinalBytes > 0 && Current is not null)
        {
            var src = Current.SourceBytes;
            EstimateText = FileCard.Estimate((long)pi.EstimatedFinalBytes, src);
            var limit = Current.LimitPercent;
            EstimateWarn = src > 0 && limit > 0 && pi.EstimatedFinalBytes > src * limit / 100d;
        }
        else if (pi.Final)
        {
            EstimateText = "";
        }
        UpdateStats();
    }

    public PeerFile ToPeer() => new()
    {
        Name = CurrentName,
        Percent = Math.Round(StagePercent, 1),
        Speed = Math.Round(Speed, 2),
        EtaSeconds = Math.Round(EtaSeconds),
        Stage = HasStage ? StageName : "",
    };
}
