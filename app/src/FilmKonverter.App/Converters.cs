using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using FilmKonverter.Core.Jobs;

namespace FilmKonverter.App;

internal static class Palette
{
    // Textfarben passend zum aktuellen Design (siehe ThemeColors).
    public static SolidColorBrush TextOk => ThemeColors.Ok;
    public static SolidColorBrush TextWarn => ThemeColors.Warn;
    public static SolidColorBrush TextErr => ThemeColors.Err;
}

/// <summary>Textfarben je Design, auf Karte, Seitengrund und eigener Tönung mindestens 4,5:1; folgen dem Design. In XAML: Foreground="{Binding Path=(l:ThemeColors.Ok)}".</summary>
public static class ThemeColors
{
    static ThemeColors()
    {
        Controls.ThemeBrushes.Changed += () =>
        {
            foreach (var name in new[] { nameof(Ok), nameof(Warn), nameof(Err), nameof(Info), nameof(Purple), nameof(Neutral), nameof(Accent) })
                StaticPropertyChanged?.Invoke(null, new System.ComponentModel.PropertyChangedEventArgs(name));
        };
    }

    public static event EventHandler<System.ComponentModel.PropertyChangedEventArgs>? StaticPropertyChanged;

    public static SolidColorBrush Ok => Controls.ThemeBrushes.Ok;
    public static SolidColorBrush Warn => Controls.ThemeBrushes.Warn;
    public static SolidColorBrush Err => Controls.ThemeBrushes.Err;
    public static SolidColorBrush Info => Controls.ThemeBrushes.Info;
    public static SolidColorBrush Purple => Controls.ThemeBrushes.Purple;
    public static SolidColorBrush Neutral => Controls.ThemeBrushes.Neutral;

    /// <summary>Akzentfarbe als Schrift (neutral).</summary>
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

public sealed class UpperConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => (value as string ?? "").ToUpperInvariant();

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
