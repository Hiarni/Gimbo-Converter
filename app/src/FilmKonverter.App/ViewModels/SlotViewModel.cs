using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.ViewModels;

public sealed partial class SlotViewModel : ObservableObject
{
    public SlotViewModel(int slot) => Slot = slot;

    public int Slot { get; }

    public ObservableCollection<LineItem> Lines { get; } = [];

    public FileStart? Current { get; private set; }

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

    /// <summary>Karte sichtbar: nur solange auf diesem Platz eine Datei läuft (kurz nachlaufend, damit sie zwischen zwei
    /// Dateien nicht flackert). Ungenutzte Plätze und Dateien nach dem Ende des Laufs zeigen keine leere oder alte Karte.</summary>
    [ObservableProperty] private bool _shown;
    [ObservableProperty] private bool _paused;
    [ObservableProperty] private bool _skipping;
    [ObservableProperty] private bool _canSkip;
    [ObservableProperty] private bool _canPause;

    /// <summary>So lange bleibt die Karte nach dem Ende einer Datei stehen, falls gleich die nächste beginnt.</summary>
    public static TimeSpan HideDelay { get; set; } = TimeSpan.FromSeconds(2);

    private DateTime _startedAt;
    private int _generation;

    public double Fraction { get; private set; }
    public double Speed { get; private set; }
    public double EtaSeconds { get; private set; } = -1;

    public void Start(FileStart start)
    {
        _generation++;
        Current = start;
        Lines.Clear();
        ClearProgress();
        Busy = true;
        Shown = true;
        Paused = false;
        Skipping = false;
        _startedAt = DateTime.Now;
        CurrentName = start.RelativePath;
        CurrentPosition = L.T($"Datei {start.Number.ToString("N0", Fmt.De)} / {start.Total.ToString("N0", Fmt.De)}", $"File {start.Number.ToString("N0", Fmt.De)} / {start.Total.ToString("N0", Fmt.De)}");
    }

    public void Finish()
    {
        Busy = false;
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
        _startedAt = DateTime.Now - span;
        Tick();
    }

    /// <summary>Wie lange die Datei schon bearbeitet wird (Uhrzeit, nicht Stelle im Film).</summary>
    public void Tick()
    {
        if (Busy) ElapsedText = Fmt.Time((DateTime.Now - _startedAt).TotalSeconds);
    }

    public void Progress(string stage, ProgressInfo pi)
    {
        HasStage = true;
        Tick();
        StageName = stage switch
        {
            "Encoding" => L.T("Kodieren", "Encoding"),
            "Decode" => L.T("Prüfen", "Checking"),
            _ => stage,
        };
        StageIndeterminate = pi.Fraction < 0;
        StagePercent = pi.Fraction < 0 ? 0 : pi.Fraction * 100;
        Fraction = stage == "Encoding" && pi.Fraction > 0 ? pi.Fraction : Fraction;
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
