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

    public static readonly SolidColorBrush Green = B("#2EA043");
    public static readonly SolidColorBrush Blue = B("#2F81F7");
    public static readonly SolidColorBrush Slate = B("#5F6B7A");
    public static readonly SolidColorBrush Amber = B("#D29922");
    public static readonly SolidColorBrush Gray = B("#6E7681");
    public static readonly SolidColorBrush Red = B("#DA3633");

    // Abzeichen mit weißer Schrift: dunkler, damit der Kontrast mindestens 4,5:1 erreicht.
    public static readonly SolidColorBrush BadgeGreen = B("#238636");
    public static readonly SolidColorBrush BadgeBlue = B("#1F6FEB");
    public static readonly SolidColorBrush BadgeAmber = B("#9E6A03");

    // Textfarben passend zum aktuellen Design (siehe ThemeColors).
    public static SolidColorBrush TextOk => ThemeColors.Ok;
    public static SolidColorBrush TextWarn => ThemeColors.Warn;
    public static SolidColorBrush TextErr => ThemeColors.Err;

    public static Brush Resource(string key, Brush fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? fallback;
}

/// <summary>
/// Textfarben für Erfolg, Warnung, Fehler und Ersparnis. Im dunklen Design die bisherigen Töne,
/// im hellen dunklere, damit sie auf hellem Grund lesbar bleiben (mindestens 4,5:1).
/// In XAML: Foreground="{Binding Path=(l:ThemeColors.Ok)}", das wechselt mit dem Design.
/// </summary>
public static class ThemeColors
{
    private static readonly SolidColorBrush DarkOk = Palette.B("#3FB950"), LightOk = Palette.B("#1A7F37");
    private static readonly SolidColorBrush DarkWarn = Palette.B("#E3B341"), LightWarn = Palette.B("#9A6700");
    private static readonly SolidColorBrush DarkErr = Palette.B("#F85149"), LightErr = Palette.B("#CF222E");
    private static readonly SolidColorBrush DarkInfo = Palette.B("#2F81F7"), LightInfo = Palette.B("#0969DA");

    static ThemeColors()
    {
        Wpf.Ui.Appearance.ApplicationThemeManager.Changed += (_, _) =>
        {
            foreach (var name in new[] { nameof(Ok), nameof(Warn), nameof(Err), nameof(Info) })
                StaticPropertyChanged?.Invoke(null, new System.ComponentModel.PropertyChangedEventArgs(name));
        };
    }

    public static event EventHandler<System.ComponentModel.PropertyChangedEventArgs>? StaticPropertyChanged;

    private static bool IsLight =>
        Wpf.Ui.Appearance.ApplicationThemeManager.GetAppTheme() == Wpf.Ui.Appearance.ApplicationTheme.Light;

    public static SolidColorBrush Ok => IsLight ? LightOk : DarkOk;
    public static SolidColorBrush Warn => IsLight ? LightWarn : DarkWarn;
    public static SolidColorBrush Err => IsLight ? LightErr : DarkErr;
    public static SolidColorBrush Info => IsLight ? LightInfo : DarkInfo;
}

/// <summary>Fest hinterlegte Textfarben (Hex aus dem ViewModel) auf die Farben des aktuellen Designs abbilden.</summary>
public sealed class ThemeTextBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => (value as string)?.ToUpperInvariant() switch
    {
        "#3FB950" => ThemeColors.Ok,
        "#E3B341" => ThemeColors.Warn,
        "#F85149" => ThemeColors.Err,
        "#2F81F7" => ThemeColors.Info,
        "#8B949E" => Palette.Resource("TextFillColorSecondaryBrush", Palette.Gray),
        string s => new BrushConverter().ConvertFromString(s) as Brush ?? Binding.DoNothing,
        _ => Binding.DoNothing,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class LineKindBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        LineKind.Ok => Palette.TextOk,
        LineKind.Warn => Palette.TextWarn,
        LineKind.Error => Palette.TextErr,
        LineKind.Dim => Palette.Resource("TextFillColorTertiaryBrush", Palette.Gray),
        _ => Palette.Resource("TextFillColorPrimaryBrush", Brushes.White),
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Schwarz oder Weiß, je nachdem, was auf der übergebenen Hintergrundfarbe besser lesbar ist.</summary>
public sealed class ContrastTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not SolidColorBrush { Color: var c }) return Binding.DoNothing;
        static double Lin(byte v) { var s = v / 255d; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        var l = 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
        // Kontrast zu Weiß (1,05 / (l + 0,05)) gegen Kontrast zu Schwarz ((l + 0,05) / 0,05)
        return 1.05 / (l + 0.05) >= (l + 0.05) / 0.05 ? Brushes.White : Brushes.Black;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class OutcomeBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        Outcome.Encoded => Palette.BadgeGreen,
        Outcome.Replaced => Palette.BadgeBlue,
        Outcome.AlreadyOk => Palette.Slate,
        Outcome.Skipped => Palette.BadgeAmber,
        Outcome.OtherPc => Palette.Gray,
        Outcome.Cancelled => Palette.Gray,
        _ => Palette.Red,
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
        if (parameter as string == "peer") return warn ? Palette.TextOk : Palette.Gray;
        if (parameter as string == "invert") warn = !warn;
        return warn ? Palette.TextWarn : Palette.TextOk;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class RenameStatusBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        Core.Rename.RenameStatus.Ready => Palette.Green,
        Core.Rename.RenameStatus.Check => Palette.Amber,
        Core.Rename.RenameStatus.Conflict => Palette.Red,
        Core.Rename.RenameStatus.Unknown => Palette.Gray,
        _ => Palette.Slate,
    };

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
