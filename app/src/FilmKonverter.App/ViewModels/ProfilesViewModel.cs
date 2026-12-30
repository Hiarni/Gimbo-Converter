using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Settings;
using Microsoft.Win32;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.ViewModels;

public sealed record EncoderOption(EncoderKind Kind, string Text);
public sealed record BasisOption(RateBasis Basis, string Text);
public sealed record OrderOption(FileOrder Order, string Text);
public sealed record ForcedOption(ForcedSubtitleMode Mode, string Text);
public sealed record ResolutionOption(int Width, int Height, string Text);
public sealed record IntOption(int Value, string Text);
public sealed record CheckOption(OutputCheck Check, string Text);
public sealed record DeinterlaceOption(DeinterlaceMode Mode, string Text);
public sealed record AudioTargetOption(AudioTarget Target, string Text);
public sealed record CodecOption(VideoCodec Codec, string Text);

public sealed partial class ProfilesViewModel : ObservableObject
{
    private readonly AppState _app;

    public ProfilesViewModel(AppState app)
    {
        _app = app;
        foreach (var p in app.Settings.Profiles) Items.Add(p);
        _selected = app.Settings.FindProfile(app.Settings.SelectedProfile) ?? Items.FirstOrDefault();
        _ = CheckAsync();
    }

    public ObservableCollection<Profile> Items { get; } = [];

    public IReadOnlyList<EncoderOption> Encoders { get; } =
    [
        new(EncoderKind.Nvenc, "NVIDIA (hevc_nvenc)"),
        new(EncoderKind.Amf, "AMD (hevc_amf)"),
        new(EncoderKind.Qsv, "Intel (hevc_qsv)"),
        new(EncoderKind.Cpu, L.T("Prozessor (libx265, langsam)", "Processor (libx265, slow)")),
    ];

    public IReadOnlyList<BasisOption> Bases { get; } =
    [
        new(RateBasis.Video, L.T("Video-Datenrate", "Video bitrate")),
        new(RateBasis.Total, L.T("Gesamtdatenrate", "Total bitrate")),
    ];

    public IReadOnlyList<OrderOption> Orders { get; } =
    [
        new(FileOrder.Name, L.T("Alphabetisch (auf allen PCs gleich)", "Alphabetical (same on all PCs)")),
        new(FileOrder.HighestRateFirst, L.T("Größtes Sparpotenzial zuerst (höchste Datenrate)", "Largest saving first (highest bitrate)")),
        new(FileOrder.LargestFirst, L.T("Größte zuerst (schnell viel Platz)", "Largest first (much space quickly)")),
        new(FileOrder.NewestFirst, L.T("Neueste zuerst", "Newest first")),
        new(FileOrder.OldestFirst, L.T("Älteste zuerst", "Oldest first")),
    ];

    public IReadOnlyList<ResolutionOption> Resolutions { get; } =
    [
        new(0, 0, L.T("Original (nie verkleinern)", "Original (never downscale)")),
        new(3840, 2160, "4K · 3840 x 2160"),
        new(2560, 1440, "1440p · 2560 x 1440"),
        new(1920, 1080, "1080p · 1920 x 1080 (Full HD)"),
        new(1280, 720, "720p · 1280 x 720"),
        new(1024, 576, "576p · 1024 x 576 (PAL)"),
        new(854, 480, "480p · 854 x 480"),
        new(-1, -1, L.T("Eigene …", "Custom …")),
    ];

    public IReadOnlyList<IntOption> FpsOptions { get; } =
    [
        new(0, "Original"),
        new(60, "max. 60 fps"),
        new(50, "max. 50 fps"),
        new(30, "max. 30 fps"),
        new(25, "max. 25 fps"),
        new(24, "max. 24 fps"),
    ];

    public IReadOnlyList<DeinterlaceOption> DeinterlaceOptions { get; } =
    [
        new(DeinterlaceMode.Auto, L.T("Automatisch (nur interlaced Quellen)", "Automatic (interlaced sources only)")),
        new(DeinterlaceMode.Off, L.T("Aus", "Off")),
        new(DeinterlaceMode.Always, L.T("Immer", "Always")),
    ];

    private bool _customResolution;

    public ResolutionOption? Resolution
    {
        get
        {
            if (Selected is null) return null;
            var match = Resolutions.FirstOrDefault(r => r.Width == Selected.MaxWidth && r.Height == Selected.MaxHeight);
            return _customResolution || match is null ? Resolutions[^1] : match;
        }
        set
        {
            if (Selected is null || value is null) return;
            _customResolution = value.Width < 0;
            if (!_customResolution)
            {
                Selected.MaxWidth = value.Width;
                Selected.MaxHeight = value.Height;
            }
            else if (Selected.MaxWidth <= 0)
            {
                Selected.MaxWidth = 1920;
                Selected.MaxHeight = 1080;
            }
            NotifyVideo();
        }
    }

    public bool IsCustomResolution => Resolution?.Width < 0;

    public int CustomWidth
    {
        get => Selected?.MaxWidth ?? 0;
        set { if (Selected is not null) { Selected.MaxWidth = Math.Max(0, value); NotifyVideo(); } }
    }

    public int CustomHeight
    {
        get => Selected?.MaxHeight ?? 0;
        set { if (Selected is not null) { Selected.MaxHeight = Math.Max(0, value); NotifyVideo(); } }
    }

    public int MaxFps
    {
        get => Selected?.MaxFps ?? 0;
        set { if (Selected is not null) { Selected.MaxFps = value; NotifyVideo(); } }
    }

    public DeinterlaceMode DeinterlaceValue
    {
        get => Selected?.Deinterlace ?? DeinterlaceMode.Auto;
        set { if (Selected is not null) { Selected.Deinterlace = value; NotifyVideo(); } }
    }

    public bool TenBit
    {
        get => Selected?.TenBit ?? false;
        set { if (Selected is not null) { Selected.TenBit = value; NotifyVideo(); } }
    }

    public bool HardwareDecode
    {
        get => Selected?.HardwareDecode ?? false;
        set { if (Selected is not null) { Selected.HardwareDecode = value; NotifyVideo(); } }
    }

    public bool GpuPipeline
    {
        get => Selected?.GpuPipeline ?? true;
        set { if (Selected is not null) { Selected.GpuPipeline = value; NotifyVideo(); } }
    }

    private void NotifyVideo()
    {
        foreach (var n in new[] { nameof(Resolution), nameof(IsCustomResolution), nameof(CustomWidth), nameof(CustomHeight), nameof(MaxFps),
                     nameof(DeinterlaceValue), nameof(TenBit), nameof(HardwareDecode), nameof(GpuPipeline), nameof(SelectedSummary) })
            OnPropertyChanged(n);
    }

    public IReadOnlyList<ForcedOption> ForcedModes { get; } =
    [
        new(ForcedSubtitleMode.Auto, L.T("Automatisch erkennen (empfohlen)", "Detect automatically (recommended)")),
        new(ForcedSubtitleMode.Keep, L.T("Unverändert lassen", "Leave unchanged")),
        new(ForcedSubtitleMode.First, L.T("Erste Spur immer erzwingen", "Always force the first track")),
    ];

    public IReadOnlyList<AudioTargetOption> AudioTargets { get; } =
    [
        new(AudioTarget.Eac3, "E-AC3 (Dolby Digital Plus)"),
        new(AudioTarget.Ac3, "AC3 (Dolby Digital, max. 640 kbit/s)"),
    ];

    public IReadOnlyList<string> NvencPresets { get; } = Profile.NvencPresets;
    public IReadOnlyList<string> CpuPresets { get; } = Profile.CpuPresets;
    public IReadOnlyList<string> QsvPresets { get; } = Profile.QsvPresets;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection), nameof(Encoder), nameof(IsAmf), nameof(IsNotAmf), nameof(IsNvenc),
        nameof(IsCpu), nameof(IsQsv), nameof(HasPresetChoice), nameof(QualityLabel), nameof(QualityHint), nameof(Basis), nameof(Order), nameof(ExtensionsText),
        nameof(Quality), nameof(QpI), nameof(QpP), nameof(AqStrength), nameof(Lookahead), nameof(SelectedSummary), nameof(EarlyAbortPercent), nameof(EarlyAbortText), nameof(HdrHint),
        nameof(ForcedMode), nameof(Target), nameof(ForcedHint), nameof(Name), nameof(Resolution), nameof(IsCustomResolution), nameof(CustomWidth),
        nameof(CustomHeight), nameof(MaxFps), nameof(DeinterlaceValue), nameof(TenBit), nameof(HardwareDecode), nameof(GpuPipeline), nameof(SsimMinText), nameof(TargetSsimText),
        nameof(TargetCodec), nameof(CodecHint), nameof(Check), nameof(CheckText), nameof(CheckWarning),
        nameof(InputDir), nameof(OutputDir))]
    private Profile? _selected;

    [ObservableProperty] private string _savedText = "";
    [ObservableProperty] private string _warnings = "";

    public bool HasSelection => Selected is not null;

    partial void OnSelectedChanging(Profile? value)
    {
        if (Selected is not null) Persist();
    }

    partial void OnSelectedChanged(Profile? value)
    {
        _customResolution = false;
        if (value is null) return;
        _app.Settings.SelectedProfile = value.Name;
        _app.Save();
        _ = CheckAsync();
        _ = CheckCodecAsync();
        _app.Run.RefreshTargetViews();
    }

    public string SelectedSummary => Selected is null ? "" :
        $"{Selected.QualityText} · {(Selected.LimitsResolution ? $"max. {Selected.MaxWidth}x{Selected.MaxHeight}" : L.T("Originalgröße", "original size"))}";

    public EncoderKind Encoder
    {
        get => Selected?.Encoder ?? EncoderKind.Nvenc;
        set
        {
            if (Selected is null || Selected.Encoder == value) return;
            Selected.Encoder = value;
            Quality = Selected.Quality; // neu begrenzen: AV1 erlaubt mehr als HEVC (55 bei hevc_nvenc ließe jede Datei scheitern)
            foreach (var n in new[] { nameof(Encoder), nameof(IsAmf), nameof(IsNotAmf), nameof(IsNvenc), nameof(IsCpu), nameof(IsQsv), nameof(HasPresetChoice),
                         nameof(QualityLabel), nameof(QualityHint), nameof(SelectedSummary), nameof(HdrHint), nameof(CodecHint) })
                OnPropertyChanged(n);
            RefreshListSoon();
            _ = CheckCodecAsync();
        }
    }

    public IReadOnlyList<CodecOption> Codecs { get; } =
    [
        new(VideoCodec.Hevc, L.T("HEVC (H.265, läuft überall)", "HEVC (H.265, plays everywhere)")),
        new(VideoCodec.Av1, L.T("AV1 (kleiner, neuere Geräte)", "AV1 (smaller, newer devices)")),
    ];

    public VideoCodec TargetCodec
    {
        get => Selected?.TargetCodec ?? VideoCodec.Hevc;
        set
        {
            if (Selected is null || Selected.TargetCodec == value) return;
            Selected.TargetCodec = value;
            Quality = Selected.Quality; // neu begrenzen wie beim Encoder
            foreach (var n in new[] { nameof(TargetCodec), nameof(CodecHint), nameof(SelectedSummary), nameof(QualityHint) })
                OnPropertyChanged(n);
            RefreshListSoon();
            _ = CheckCodecAsync();
        }
    }

    [ObservableProperty] private string _codecWarning = "";

    public string CodecHint => TargetCodec == VideoCodec.Av1
        ? L.T($"Kodiert mit {FilmKonverter.Core.Media.FfmpegTools.EncoderName(Encoder, VideoCodec.Av1)}. Spart bei ähnlicher Qualität meist 20–30 %: den Qualitätswert dafür etwa 2–4 höher wählen (wird nicht von selbst geändert). Nur neuere Fernseher und Geräte spielen AV1 ab. Grafikkarte: NVIDIA ab RTX 40, AMD ab RX 7000, Intel Arc; sonst über den Prozessor (SVT-AV1, langsamer).",
                $"Encodes with {FilmKonverter.Core.Media.FfmpegTools.EncoderName(Encoder, VideoCodec.Av1)}. Usually saves 20–30 % at similar quality: choose a quality value about 2–4 higher for it (not changed automatically). Only newer TVs and devices play AV1. Graphics card: NVIDIA from RTX 40, AMD from RX 7000, Intel Arc; otherwise via the processor (SVT-AV1, slower).")
        : L.T("Spielen praktisch alle Fernseher und Geräte der letzten Jahre direkt ab.", "Played directly by practically all TVs and devices of recent years.");

    // AV1 nur zulassen, wenn der Encoder auf diesem PC wirklich läuft (Ergebnis merkt sich ffmpeg je Encoder).
    private async Task CheckCodecAsync()
    {
        var p = Selected;
        if (p is null || !p.IsAv1 || App.ScreenshotFolder is not null) { CodecWarning = ""; return; }
        var tools = _app.Tools;
        if (tools is null) { CodecWarning = ""; return; }
        var probe = p.Clone();
        try
        {
            var caps = await Task.Run(() => tools.EncodeCapsAsync(probe));
            if (Selected == p && p.IsAv1 && p.Encoder == probe.Encoder) CodecWarning = caps.Av1 ? "" : caps.Av1Message;
        }
        catch (Exception ex)
        {
            if (Selected == p) CodecWarning = ex.Message;
        }
    }

    public int Quality
    {
        get => Selected?.Quality ?? 27;
        // Eingetippte Werte in den Bereich des Encoders holen: 0 oder 99 im Textfeld ließe ffmpeg später an jeder Datei scheitern.
        set { if (Selected is null) return; value = Math.Clamp(value, 1, Profile.MaxQuality(Selected.Encoder, Selected.TargetCodec)); if (Selected.Quality == value) { OnPropertyChanged(nameof(Quality)); return; } Selected.Quality = value; Changed(nameof(Quality)); }
    }

    public int QpI
    {
        get => Selected?.QpI ?? 23;
        set { if (Selected is null) return; value = Math.Clamp(value, 0, Profile.MaxQp); if (Selected.QpI == value) { OnPropertyChanged(nameof(QpI)); return; } Selected.QpI = value; Changed(nameof(QpI)); }
    }

    public int QpP
    {
        get => Selected?.QpP ?? 25;
        set { if (Selected is null) return; value = Math.Clamp(value, 0, Profile.MaxQp); if (Selected.QpP == value) { OnPropertyChanged(nameof(QpP)); return; } Selected.QpP = value; Changed(nameof(QpP)); }
    }

    // NVENC: -aq-strength 1–15, -rc-lookahead höchstens 32 (mehr lehnt der Treiber ab).
    public int AqStrength
    {
        get => Selected?.AqStrength ?? 8;
        set { if (Selected is null) return; value = Math.Clamp(value, 1, 15); if (Selected.AqStrength == value) { OnPropertyChanged(nameof(AqStrength)); return; } Selected.AqStrength = value; Changed(nameof(AqStrength)); }
    }

    public int Lookahead
    {
        get => Selected?.Lookahead ?? 32;
        set { if (Selected is null) return; value = Math.Clamp(value, 0, 32); if (Selected.Lookahead == value) { OnPropertyChanged(nameof(Lookahead)); return; } Selected.Lookahead = value; Changed(nameof(Lookahead)); }
    }

    private void Changed(string name)
    {
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(SelectedSummary));
        OnPropertyChanged(nameof(QualityHint));
        RefreshListSoon();
    }

    private System.Windows.Threading.DispatcherTimer? _listTimer;

    /// <summary>Profile melden Änderungen nicht selbst: die Liste links kurz nach der letzten Änderung neu aufbauen (gesammelt, ein Schieberegler ändert bei jedem Schritt).</summary>
    private void RefreshListSoon()
    {
        if (_listTimer is null)
        {
            _listTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _listTimer.Tick += (_, _) => { _listTimer.Stop(); RefreshList(); };
        }
        _listTimer.Stop();
        _listTimer.Start();
    }

    public RateBasis Basis
    {
        get => Selected?.RateBasis ?? RateBasis.Video;
        set { if (Selected is not null) { Selected.RateBasis = value; OnPropertyChanged(); } }
    }

    public string Name
    {
        get => Selected?.Name ?? "";
        set
        {
            if (Selected is null) return;
            var n = string.IsNullOrWhiteSpace(value) ? L.T("Profil", "Profile") : value.Trim();
            if (n == Selected.Name) return;
            var wasSelected = _app.Settings.SelectedProfile.Equals(Selected.Name, StringComparison.OrdinalIgnoreCase);
            var oldName = Selected.Name;
            Selected.Name = UniqueName(n, Selected);
            _app.RenameSnapshot(oldName, Selected.Name);
            if (wasSelected) _app.Settings.SelectedProfile = Selected.Name;
            Persist();
            RefreshList();
            OnPropertyChanged();
        }
    }

    // Ordner per Texteingabe: loest dasselbe aus wie "Waehlen …" (Pruefung, Bibliothek, Ziel-Ansichten).
    public string InputDir
    {
        get => Selected?.InputDir ?? "";
        set
        {
            if (Selected is null) return;
            var v = (value ?? "").Trim();
            if (v == Selected.InputDir) { OnPropertyChanged(); return; }
            Selected.InputDir = v;
            Reselect();
        }
    }

    public string OutputDir
    {
        get => Selected?.OutputDir ?? "";
        set
        {
            if (Selected is null) return;
            var v = (value ?? "").Trim();
            if (v == Selected.OutputDir) { OnPropertyChanged(); return; }
            Selected.OutputDir = v;
            Reselect();
            _app.Run.RefreshTargetViews();
        }
    }

    public ForcedSubtitleMode ForcedMode
    {
        get => Selected?.ForcedSubtitles ?? ForcedSubtitleMode.Auto;
        set { if (Selected is not null) { Selected.ForcedSubtitles = value; OnPropertyChanged(); OnPropertyChanged(nameof(ForcedHint)); } }
    }

    public string ForcedHint => ForcedMode switch
    {
        ForcedSubtitleMode.Auto => L.T("Erzwungen ist eine Spur, die schon so gekennzeichnet ist oder „forced“/„erzwungen“ im Titel trägt. Gibt es keine, bleibt alles unverändert.", "A track counts as forced if it is already flagged so or has forced/erzwungen in its title. If there is none, everything stays unchanged."),
        ForcedSubtitleMode.First => L.T("Markiert die erste Text-Untertitelspur als erzwungen und löscht alle anderen Kennzeichen. Ist sie ein vollständiger Untertitel, wird er immer angezeigt. Bild-Untertitel werden nie von selbst gewählt, weil Fernseher dafür das ganze Video umrechnen lassen.", "Flags the first text subtitle track as forced and clears all other flags. If it is a full subtitle, it is always shown. Image subtitles are never chosen automatically, because TVs then need the whole video transcoded."),
        _ => L.T("Die Kennzeichen der Quelle werden übernommen.", "The flags of the source are kept."),
    };

    public AudioTarget Target
    {
        get => Selected?.AudioTarget ?? AudioTarget.Eac3;
        set { if (Selected is not null) { Selected.AudioTarget = value; OnPropertyChanged(); } }
    }

    public FileOrder Order
    {
        get => Selected?.Order ?? FileOrder.Name;
        set { if (Selected is not null) { Selected.Order = value; OnPropertyChanged(); } }
    }

    public string ExtensionsText
    {
        get => Selected is null ? "" : string.Join(" ", Selected.Extensions);
        set
        {
            if (Selected is null) return;
            // „*.mkv“ wie im Explorer-Filter: Stern weg. Ein leeres Feld hieße „keine Datei passt“ und die Bibliothek bliebe still leer.
            var list = value.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(e => e.TrimStart('*').Trim()).Where(e => e.Trim('.').Length > 0)
                .Select(e => e.StartsWith('.') ? e : "." + e).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Selected.Extensions = list.Count > 0 ? list : [.. Profile.DefaultExtensions];
            OnPropertyChanged();
        }
    }

    public bool IsAmf => Encoder == EncoderKind.Amf;
    public bool IsNotAmf => !IsAmf;
    public bool IsNvenc => Encoder == EncoderKind.Nvenc;
    public bool IsCpu => Encoder == EncoderKind.Cpu;
    public bool IsQsv => Encoder == EncoderKind.Qsv;
    /// <summary>Nur x265 und QSV haben ein Preset: sonst stünde ein leerer Kasten da.</summary>
    public bool HasPresetChoice => IsCpu || IsQsv;

    public string QualityLabel => Encoder switch
    {
        EncoderKind.Nvenc => "CQ",
        EncoderKind.Qsv => L.T("Qualität (global_quality)", "Quality (global_quality)"),
        EncoderKind.Cpu => "CRF",
        _ => "",
    };

    public string QualityHint => Encoder switch
    {
        EncoderKind.Amf => L.T($"Kleiner = bessere Qualität, größere Datei. P sollte 1–2 über I liegen. Bewährt: 23/25 für Serien, 22/24 für Filme. Jeder Schritt ≈ 10–12 % Größe.", "Lower = better quality, larger file. P should be 1–2 above I. Proven: 23/25 for series, 22/24 for movies. Each step ≈ 10–12 % size."),
        EncoderKind.Nvenc => L.T($"Kleiner = bessere Qualität, größere Datei. Bewährt: 26–28 für Serien, 24–26 für Filme. Jeder Schritt ≈ 10–12 % Größe.", "Lower = better quality, larger file. Proven: 26–28 for series, 24–26 for movies. Each step ≈ 10–12 % size."),
        EncoderKind.Cpu => L.T("Kleiner = bessere Qualität, größere Datei. Bewährt: 22–26. x265 ist bei gleichem Wert sparsamer als die Grafikkarte, aber viel langsamer.", "Lower = better quality, larger file. Proven: 22–26. At the same value x265 is more efficient than the graphics card, but much slower."),
        _ => L.T("Kleiner = bessere Qualität, größere Datei. Bewährt: 23–27.", "Lower = better quality, larger file. Proven: 23–27."),
    };

    /// <summary>Über das ViewModel statt direkt an Selected gebunden: sonst änderte sich <see cref="EarlyAbortText"/> nicht mit.</summary>
    public int EarlyAbortPercent
    {
        get => Selected?.EarlyAbortPercent ?? 95;
        set
        {
            // Negativ ergäbe Vermerke wie „G-5“, die die Problemliste nie findet.
            value = Math.Clamp(value, 0, 100);
            if (Selected is null || Selected.EarlyAbortPercent == value) { OnPropertyChanged(); return; }
            Selected.EarlyAbortPercent = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EarlyAbortText));
        }
    }

    public string EarlyAbortText => Selected is null || Selected.EarlyAbortPercent <= 0
        ? L.T("Frühabbruch aus: es wird immer bis zum Ende kodiert. Fertige Dateien werden trotzdem mit der Grenze verglichen.", "Early abort off: always encodes to the end. Finished files are still checked against the limit.")
        : L.T($"Bricht ab, sobald absehbar ist, dass die neue Datei über {Selected.EarlyAbortPercent} % der Quelle liegt, und verwirft fertige Dateien über der Grenze.", $"Aborts as soon as it is foreseeable that the new file will exceed {Selected.EarlyAbortPercent} % of the source, and discards finished files above the limit.");

    public IReadOnlyList<CheckOption> Checks { get; } =
    [
        new(OutputCheck.Full, L.T("Vollständig", "Complete")),
        new(OutputCheck.Start, L.T("Nur Anfang", "Start only")),
        new(OutputCheck.Skip, L.T("Überspringen", "Skip")),
    ];

    public OutputCheck Check
    {
        get => Selected?.OutputCheck ?? OutputCheck.Full;
        set
        {
            if (Selected is null || Selected.OutputCheck == value) return;
            Selected.OutputCheck = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CheckText));
            OnPropertyChanged(nameof(CheckWarning));
        }
    }

    public string CheckText => Check switch
    {
        OutputCheck.Full => L.T("Jede neue Datei wird von Anfang bis Ende dekodiert, bevor sie zählt.", "Every new file is decoded from start to end before it counts."),
        OutputCheck.Start => L.T("Nur die ersten Bilder werden dekodiert, ein Schaden weiter hinten bleibt unbemerkt (schneller).", "Only the first frames are decoded, damage further in goes unnoticed (faster)."),
        _ => L.T("Neue Dateien werden nicht dekodiert. Spuren, Laufzeit und Größe werden weiter verglichen.", "New files are not decoded. Tracks, duration and size are still compared."),
    };

    public string CheckWarning => Check != OutputCheck.Skip ? "" : L.T("Auf eigene Gefahr: Beschädigte Dateien bleiben unbemerkt, auch wenn sie eine vorhandene Zieldatei ersetzen. Lösche die Originale erst nach einem Prüflauf (Werkzeuge).",
        "At your own risk: damaged files go unnoticed, even if they replace an existing target file. Only delete the originals after a verification (Tools).");

    public string SsimMinText
    {
        get => Selected?.SsimMin.ToString("0.00#", Fmt.De) ?? "";
        set
        {
            if (Selected is null) return;
            var t = (value ?? "").Trim().Replace(',', '.');
            // IsFinite: „nan“ gilt als Zahl, und NaN ließe sich nicht mehr speichern (alle Änderungen der Sitzung gingen verloren).
            if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v))
            {
                if (v > 1 && v <= 100) v /= 100;
                Selected.SsimMin = Math.Clamp(v, 0.5, 0.999);
            }
            OnPropertyChanged();
        }
    }

    public string TargetSsimText
    {
        get => Selected?.TargetSsim.ToString("0.000", Fmt.De) ?? "";
        set
        {
            if (Selected is null) return;
            var t = (value ?? "").Trim().Replace(',', '.');
            if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v))
            {
                if (v > 1 && v <= 100) v /= 100;
                Selected.TargetSsim = Math.Clamp(v, 0.9, 0.999);
            }
            OnPropertyChanged();
        }
    }

    public string HdrHint => IsAmf
        ? L.T("AMD (AMF): HDR bleibt erhalten, wenn die Grafikkarte 10 Bit kodiert und ffmpeg ab Version 8 läuft (wird beim Lauf geprüft). Sonst werden HDR-Quellen übersprungen.",
              "AMD (AMF): HDR is kept if the graphics card encodes 10 bit and ffmpeg is version 8 or newer (checked when the run starts). Otherwise HDR sources are skipped.")
        : "";

    private void Persist()
    {
        _app.Settings.Profiles = Items.ToList();
        _app.Save();
    }

    [RelayCommand]
    private void Save()
    {
        if (Selected is not null)
        {
            Selected.Name = string.IsNullOrWhiteSpace(Selected.Name) ? L.T("Profil", "Profile") : Selected.Name.Trim();
            if (Items.Any(p => p != Selected && p.Name.Equals(Selected.Name, StringComparison.OrdinalIgnoreCase)))
                Selected.Name = UniqueName(Selected.Name, Selected);
            _app.Settings.SelectedProfile = Selected.Name;
        }
        Persist();
        RefreshList();
        SavedText = _app.Store.LastSaveError is { } err
            ? L.T($"Nicht gespeichert ({err}). Die Änderungen gelten nur bis zum Beenden.", $"Not saved ({err}). The changes only last until exit.")
            : L.T($"Gespeichert um {DateTime.Now:HH:mm:ss}", $"Saved at {DateTime.Now:HH:mm:ss}");
        _ = CheckAsync();
    }

    [RelayCommand]
    private void AddPreset(string which)
    {
        var p = which switch
        {
            "nvidia" => Profile.Nvidia(),
            "amd" => Profile.Amd(),
            "intel" => Profile.Intel(),
            "cpu" => Profile.Cpu(),
            _ => new Profile { Name = L.T("Neues Profil", "New profile") },
        };
        p.Name = UniqueName(p.Name);
        Items.Add(p);
        Selected = p;
        Save();
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (Selected is null) return;
        var p = Selected.Clone();
        p.Name = UniqueName(p.Name + L.T(" Kopie", " copy"));
        Items.Add(p);
        Selected = p;
        Save();
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is null || Items.Count <= 1) return;
        // Der Ordnervergleich gilt nur für ein inzwischen umbenanntes Profil, nicht für Kopien.
        bool InUse()
        {
            if (!_app.Run.IsBusy || _app.Run.RunProfile is not { } running) return false;
            if (running.Name != Selected.Name && (Items.Any(x => x.Name == running.Name)
                || !PathText.Same(running.InputDir, Selected.InputDir) || !PathText.Same(running.OutputDir, Selected.OutputDir))) return false;
            SavedText = L.T("Mit diesem Profil läuft gerade ein Lauf. Bitte zuerst den Lauf beenden.", "A run is using this profile right now. Please end the run first.");
            return true;
        }
        if (InUse()) return;
        var answer = Dialog.Ask(L.T($"Profil \"{Selected.Name}\" löschen?", $"Delete profile \"{Selected.Name}\"?"), defaultNo: true, yes: L.T("Löschen", "Delete"), no: L.T("Abbrechen", "Cancel"));
        // Während der Rückfrage kann ein automatischer Lauf begonnen haben.
        if (!answer || InUse()) return;
        var i = Items.IndexOf(Selected);
        _app.RemoveSnapshot(Selected.Name);
        Items.Remove(Selected);
        // Absichtlich am Feld vorbei: das geloeschte Profil soll beim Wechsel nicht noch einmal gespeichert werden.
#pragma warning disable MVVMTK0034
        _selected = null;
#pragma warning restore MVVMTK0034
        Selected = Items[Math.Clamp(i, 0, Items.Count - 1)];
        Save();
    }

    [RelayCommand]
    private void Export()
    {
        var dlg = new SaveFileDialog
        {
            Title = L.T("Profile exportieren", "Export profiles"),
            FileName = L.T("Gimbo-Konverter-Profile.json", "Gimbo-Converter-Profiles.json"),
            Filter = L.T("Profile (*.json)|*.json", "Profiles (*.json)|*.json"),
        };
        if (dlg.ShowDialog() != true) return;
        Persist();
        try
        {
            SettingsStore.ExportProfiles(dlg.FileName, Items);
            SavedText = L.T($"{Items.Count} Profile exportiert.", $"{Items.Count} profiles exported.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or ArgumentException)
        {
            // z. B. schreibgeschützte Datei, gesperrter Ordner, Netzlaufwerk weg: Meldung statt Fehlerbox.
            SavedText = L.T("Export fehlgeschlagen: ", "Export failed: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void Import()
    {
        var dlg = new OpenFileDialog { Title = L.T("Profile importieren", "Import profiles"), Filter = L.T("Profile (*.json)|*.json|Alle Dateien|*.*", "Profiles (*.json)|*.json|All files|*.*") };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var list = SettingsStore.ImportProfiles(dlg.FileName);
            Profile? last = null;
            foreach (var p in list)
            {
                p.Name = UniqueName(p.Name);
                Items.Add(p);
                last = p;
            }
            if (last is not null) Selected = last;
            Save();
            if (_app.Store.LastSaveError is null) SavedText = list.Count == 1
                ? L.T($"Profil \"{list[0].Name}\" importiert.", $"Profile \"{list[0].Name}\" imported.")
                : L.T($"{list.Count} Profile importiert.", $"{list.Count} profiles imported.");
        }
        catch (Exception ex)
        {
            SavedText = L.T("Import fehlgeschlagen: ", "Import failed: ") + ex.Message;
        }
    }

    [RelayCommand]
    private void BrowseInput()
    {
        if (Selected is null) return;
        var path = PickFolder(Selected.InputDir);
        if (path is null) return;
        Selected.InputDir = path;
        Reselect();
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        if (Selected is null) return;
        var path = PickFolder(Selected.OutputDir);
        if (path is null) return;
        Selected.OutputDir = path;
        Reselect();
        _app.Run.RefreshTargetViews();
    }

    [RelayCommand]
    private void OpenFolder(string which)
    {
        var dir = which == "out" ? Selected?.OutputDir : Selected?.InputDir;
        if (Io.DirExistsQuick(dir))
            Services.AppTrayHost.OpenFolder(dir!);
    }

    [RelayCommand]
    private void ResetToPreset()
    {
        if (Selected is null) return;
        var answer = Dialog.Ask(L.T("Alle Einstellungen dieses Profils auf die Vorlage für den gewählten Encoder zurücksetzen?\nName und Ordner bleiben erhalten.", "Reset all settings of this profile to the template for the selected encoder?\nName and folders are kept."));
        if (!answer) return;
        var preset = Selected.Encoder switch
        {
            EncoderKind.Amf => Profile.Amd(),
            EncoderKind.Qsv => Profile.Intel(),
            EncoderKind.Cpu => Profile.Cpu(),
            _ => Profile.Nvidia(),
        };
        preset.Name = Selected.Name;
        preset.InputDir = Selected.InputDir;
        preset.OutputDir = Selected.OutputDir;
        var i = Items.IndexOf(Selected);
        Items[i] = preset;
        Selected = preset;
        Save();
    }

    private static string? PickFolder(string start)
    {
        var dlg = new OpenFolderDialog { Title = L.T("Ordner wählen", "Choose folder") };
        if (Io.DirExistsQuick(start)) dlg.InitialDirectory = start;
        return dlg.ShowDialog() == true ? dlg.FolderName : null;
    }

    // Reselect und RefreshList setzen das Feld absichtlich direkt: über die Eigenschaft liefen sonst bei jedem Auffrischen OnSelectedChanging/OnSelectedChanged (Speichern, Pruefen, Ziel-Ansichten) mit.
#pragma warning disable MVVMTK0034
    private void Reselect()
    {
        var p = Selected;
        _selected = null;
        OnPropertyChanged(nameof(Selected));
        _selected = p;
        OnPropertyChanged(nameof(Selected));
        foreach (var n in new[] { nameof(SelectedSummary), nameof(ExtensionsText), nameof(Quality), nameof(QpI), nameof(QpP), nameof(AqStrength), nameof(Lookahead), nameof(Order), nameof(Basis), nameof(Encoder), nameof(IsAmf), nameof(IsNotAmf), nameof(IsNvenc), nameof(IsCpu), nameof(IsQsv), nameof(HasPresetChoice), nameof(QualityLabel), nameof(QualityHint), nameof(ForcedMode), nameof(Target), nameof(Resolution), nameof(IsCustomResolution),
                     nameof(MaxFps), nameof(DeinterlaceValue), nameof(TenBit), nameof(HardwareDecode), nameof(GpuPipeline), nameof(InputDir), nameof(OutputDir),
                     nameof(TargetCodec), nameof(CodecHint), nameof(EarlyAbortPercent), nameof(EarlyAbortText), nameof(Check), nameof(CheckText), nameof(CheckWarning) })
            OnPropertyChanged(n);
        Persist();
        _ = CheckAsync();
    }

    private void RefreshList()
    {
        var p = Selected;
        var copy = Items.ToList();
        _selected = null;
        Items.Clear();
        foreach (var x in copy) Items.Add(x);
        _selected = p;
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(SelectedSummary));
        OnPropertyChanged(nameof(EarlyAbortText));
    }
#pragma warning restore MVVMTK0034

    private string UniqueName(string name, Profile? except = null)
    {
        var n = name;
        var i = 2;
        while (Items.Any(p => p != except && p.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) n = $"{name} ({i++})";
        return n;
    }

    private async Task CheckAsync()
    {
        var p = Selected;
        if (p is null || App.ScreenshotFolder is not null) { Warnings = ""; return; }
        var (input, output) = (p.InputDir, p.OutputDir);
        var list = await Task.Run(() =>
        {
            var w = new List<string>();
            if (string.IsNullOrWhiteSpace(input)) w.Add(L.T("Kein Quellordner eingestellt.", "No source folder set."));
            else if (!Directory.Exists(input)) w.Add(L.T($"Quellordner nicht erreichbar: {input}", $"Source folder not reachable: {input}"));
            if (string.IsNullOrWhiteSpace(output)) w.Add(L.T("Kein Zielordner eingestellt.", "No target folder set."));
            if (!string.IsNullOrWhiteSpace(input) && !string.IsNullOrWhiteSpace(output))
            {
                if (Scanner.IsInside(input, output)) w.Add(L.T("Der Quellordner liegt im Zielordner (oder ist derselbe). Das geht nicht.", "The source folder is inside the target folder (or the same). That does not work."));
                else if (Scanner.IsInside(output, input)) w.Add(L.T("Hinweis: Der Zielordner liegt in der Quelle. Er wird beim Durchsuchen ausgelassen.", "Note: the target folder is inside the source. It is skipped when scanning."));
            }
            return w;
        });
        if (Selected == p) Warnings = string.Join("\n", list);
    }
}
