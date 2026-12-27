using System.Globalization;
using System.Windows.Data;
using FilmKonverter.App.ViewModels;
using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;
using Wpf.Ui.Controls;

namespace FilmKonverter.App.Controls;

/// <summary>Umrechnungen für die Ui-Bausteine (Ton, Symbol, kurzer Text). In XAML: {x:Static c:UiConverters.Tone} usw.</summary>
public static class UiConverters
{
    /// <summary>Farbton zu Encoder, Zeilenzustand, Umbenennen-Status, Filterschlüssel oder Ja/Nein (Parameter „Ton wahr|Ton falsch“).</summary>
    public static readonly IValueConverter Tone = new Fn((v, p) => ToneOf(v, p as string));

    /// <summary>Symbol zu Konvertier-Ziel oder Zeilenzustand.</summary>
    public static readonly IValueConverter Symbol = new Fn((v, _) => SymbolOf(v));

    /// <summary>Kurzer Text zu Encoder oder Umbenennen-Status.</summary>
    public static readonly IValueConverter Text = new Fn((v, _) => TextOf(v));

    /// <summary>Symbol nach Ja/Nein, Parameter „SymbolWahr|SymbolFalsch“ (Namen aus SymbolRegular).</summary>
    public static readonly IValueConverter BoolSymbol = new Fn((v, p) =>
        p is string s && s.Split('|') is [var t, var f] && Enum.TryParse<SymbolRegular>(v is true ? t : f, out var sym) ? sym : SymbolRegular.Empty);

    /// <summary>Sichtbar bei 0 (z. B. Hinweis „noch nichts da“ über einer leeren Liste), sonst ausgeblendet.</summary>
    public static readonly IValueConverter ZeroVisible = new Fn((v, _) => v is 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed);

    /// <summary>Lage des wandernden Balkens: Fortschritt 0 bis 1, Breite der Bahn, Breite des Balkens.</summary>
    public static readonly IMultiValueConverter Slide = new SlideConverter();

    private sealed class SlideConverter : IMultiValueConverter
    {
        public object Convert(object[] v, Type targetType, object? parameter, CultureInfo culture) =>
            v is [double way, double lane, double width] ? way * (lane + width) - width : 0d;

        public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => [];
    }

    public static UiTone ToneOf(object? value, string? parameter = null) => value switch
    {
        EncoderKind.Nvenc => UiTone.Ok,
        EncoderKind.Amf => UiTone.Orange,
        EncoderKind.Qsv => UiTone.Info,
        EncoderKind.Cpu => UiTone.Neutral,
        RenameStatus.Ready => UiTone.Ok,
        RenameStatus.Check => UiTone.Warn,
        RenameStatus.Conflict => UiTone.Error,
        RenameStatus.Unknown => UiTone.Neutral,
        RenameStatus.Unchanged => UiTone.Info,
        ConvertRowState.Running => UiTone.Info,
        ConvertRowState.Done => UiTone.Ok,
        ConvertRowState.Ready => UiTone.Accent,
        ConvertRowState.NotPossible => UiTone.Warn,
        ConvertRowState.Failed => UiTone.Error,
        ConvertRowState => UiTone.Neutral,
        RepairRowState.Ready => UiTone.Warn,
        RepairRowState.Running => UiTone.Info,
        RepairRowState.Repaired or RepairRowState.Fine => UiTone.Ok,
        RepairRowState.Failed => UiTone.Error,
        RepairRowState => UiTone.Neutral,
        // Verlauf eines Laufs und Probleme der Bibliothek
        Outcome.Encoded => UiTone.Ok,
        Outcome.Replaced => UiTone.Info,
        Outcome.Skipped => UiTone.Warn,
        Outcome.Error => UiTone.Error,
        Outcome.OtherPc => UiTone.Purple,
        ProblemKind.SkipList => UiTone.Warn,
        ProblemKind.Error => UiTone.Error,
        ProblemKind.Quality => UiTone.Purple,
        // Filter auf der Seite Umbenennen
        "changes" => UiTone.Accent,
        "check" => UiTone.Warn,
        "conflict" => UiTone.Error,
        "unknown" => UiTone.Neutral,
        "unchanged" => UiTone.Info,
        "all" => UiTone.Neutral,
        // Bildqualität (SSIM) im Testmodus
        double ssim => ssim >= 0.97 ? UiTone.Ok : ssim >= 0.95 ? UiTone.Info : UiTone.Warn,
        bool b when parameter is not null => Enum.TryParse<UiTone>(parameter.Split('|')[b ? 0 : 1], out var t) ? t : UiTone.Neutral,
        _ => UiTone.Neutral,
    };

    public static SymbolRegular SymbolOf(object? value) => value switch
    {
        ConvertTarget.RemuxMkv => SymbolRegular.Box24,
        ConvertTarget.RemuxMp4 => SymbolRegular.BoxMultiple24,
        ConvertTarget.Compatible => SymbolRegular.Tv24,
        ConvertTarget.Mobile => SymbolRegular.Phone24,
        ConvertTarget.Apple => SymbolRegular.Tablet24,
        ConvertTarget.Av1 => SymbolRegular.Sparkle24,
        ConvertTarget.AudioMp3 => SymbolRegular.MusicNote224,
        ConvertTarget.AudioM4a => SymbolRegular.MusicNote124,
        ConvertTarget.AudioFlac => SymbolRegular.HeadphonesSoundWave24,
        ConvertRowState.Reading or RepairRowState.Reading => SymbolRegular.Search24,
        ConvertRowState.Ready => SymbolRegular.ArrowCircleRight24,
        RepairRowState.Ready => SymbolRegular.Wrench24,
        ConvertRowState.Queued or RepairRowState.Queued => SymbolRegular.Clock24,
        ConvertRowState.Running or RepairRowState.Running => SymbolRegular.ArrowSync24,
        ConvertRowState.Done or RepairRowState.Repaired or RepairRowState.Fine => SymbolRegular.CheckmarkCircle24,
        ConvertRowState.Exists => SymbolRegular.DocumentCopy24,
        ConvertRowState.NotPossible => SymbolRegular.Warning24,
        RepairRowState.NotPossible => SymbolRegular.Info24,
        RepairRowState.Skipped => SymbolRegular.ArrowRedo24,
        ConvertRowState.Failed or RepairRowState.Failed => SymbolRegular.ErrorCircle24,
        ConvertRowState.Cancelled or RepairRowState.Cancelled => SymbolRegular.DismissCircle24,
        _ => SymbolRegular.Circle24,
    };

    public static string TextOf(object? value) => value switch
    {
        EncoderKind.Nvenc => "NVIDIA",
        EncoderKind.Amf => "AMD",
        EncoderKind.Qsv => "Intel",
        EncoderKind.Cpu => L.T("Prozessor", "CPU"),
        RenameStatus.Ready => L.T("sicher", "safe"),
        RenameStatus.Check => L.T("prüfen", "check"),
        RenameStatus.Conflict => L.T("Konflikt", "conflict"),
        RenameStatus.Unknown => L.T("nicht erkannt", "not recognised"),
        RenameStatus.Unchanged => L.T("schon richtig", "correct"),
        _ => value?.ToString() ?? "",
    };

    private sealed class Fn(Func<object?, object?, object> convert) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => convert(value, parameter);

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
