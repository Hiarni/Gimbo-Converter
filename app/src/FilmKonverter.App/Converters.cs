using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using FilmKonverter.Core.Jobs;

namespace FilmKonverter.App;

internal static class Palette
{
    public static SolidColorBrush B(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    // Abzeichen mit weißem Symbol (Hinweisfenster, Bild der Windows-Benachrichtigung): dunkel genug für mindestens
    // 4,5:1 gegen Weiß, unabhängig vom Design.
    public static readonly SolidColorBrush BadgeGreen = B("#238636");
    public static readonly SolidColorBrush BadgeBlue = B("#1F6FEB");
    public static readonly SolidColorBrush BadgeAmber = B("#9E6A03");
    public static readonly SolidColorBrush BadgeRed = B("#C93C37");

    // Textfarben passend zum aktuellen Design (siehe ThemeColors).
    public static SolidColorBrush TextOk => ThemeColors.Ok;
    public static SolidColorBrush TextWarn => ThemeColors.Warn;
    public static SolidColorBrush TextErr => ThemeColors.Err;
}

/// <summary>
/// Textfarben für Erfolg, Warnung, Fehler, Information (gewonnen), andere PCs und Neutrales. Je Design ein eigener Ton, der auf
/// Karte, Seitengrund und auf seiner eigenen Tönung (Chip) mindestens 4,5:1 erreicht (siehe <see cref="Controls.ThemeBrushes"/>).
/// Die Pinsel ändern beim Designwechsel ihre Farbe selbst; in XAML: Foreground="{Binding Path=(l:ThemeColors.Ok)}".
/// </summary>
public static class ThemeColors
{
    static ThemeColors()
    {
        Controls.ThemeBrushes.Changed += () =>
        {
            foreach (var name in new[] { nameof(Ok), nameof(Warn), nameof(Err), nameof(Info), nameof(Purple), nameof(Neutral), nameof(Accent) })
                StaticPropertyChanged?.Invoke(null, new System.ComponentModel.PropertyChangedEventArgs(name));
        };
        Controls.ThemeBrushes.Ensure();
    }

    public static event EventHandler<System.ComponentModel.PropertyChangedEventArgs>? StaticPropertyChanged;

    public static SolidColorBrush Ok => Controls.ThemeBrushes.Ok;
    public static SolidColorBrush Warn => Controls.ThemeBrushes.Warn;
    public static SolidColorBrush Err => Controls.ThemeBrushes.Err;
    public static SolidColorBrush Info => Controls.ThemeBrushes.Info;
    public static SolidColorBrush Purple => Controls.ThemeBrushes.Purple;
    public static SolidColorBrush Neutral => Controls.ThemeBrushes.Neutral;

    /// <summary>Akzentfarbe als Schrift (im Hellen dunkleres Türkis statt Akzent-Cyan).</summary>
    public static SolidColorBrush Accent => Controls.ThemeBrushes.AccentText;
}

public sealed class LineKindBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        LineKind.Ok => Palette.TextOk,
        LineKind.Warn => Palette.TextWarn,
        LineKind.Error => Palette.TextErr,
        LineKind.Dim => Controls.ThemeBrushes.TextTertiary,
        _ => Controls.ThemeBrushes.TextPrimary,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class BoolVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var b = value is true;
        if (parameter as string == "invert") b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class TextVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class BoolTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var parts = (parameter as string ?? "|").Split('|');
        return value is true ? parts[0] : parts.ElementAtOrDefault(1) ?? "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class WarnBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var warn = value is true;
        if (parameter as string == "peer") return warn ? Palette.TextOk : ThemeColors.Neutral;
        if (parameter as string == "invert") warn = !warn;
        return warn ? Palette.TextWarn : Palette.TextOk;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

public sealed class PercentWidthConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var pct = values.Length > 0 && values[0] is double p ? p : 0;
        var width = values.Length > 1 && values[1] is double w ? w : 0;
        return Math.Max(0, Math.Min(width, width * pct / 100d));
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => [];
}
