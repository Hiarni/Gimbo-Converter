using System.Windows;
using System.Windows.Media;

namespace FilmKonverter.App.Controls;

/// <summary>Farbton eines Bausteins: Akzent der App, Status (ok, Info, Warnung, Fehler), neutral oder eine Zusatzfarbe.</summary>
public enum UiTone
{
    Accent,
    Ok,
    Info,
    Warn,
    Error,
    Neutral,
    Purple,
    Orange,
}

/// <summary>
/// Farben der Ui-Bausteine als Anwendungs-Ressourcen, passend zum hellen oder dunklen Design und zur Akzentfarbe.
/// Schlüssel je Ton: „Ui.{Ton}“ (Text und Symbol), „Ui.{Ton}.Fill“ (getönter Grund), „Ui.{Ton}.Stroke“ (Rahmen).
/// In XAML über {DynamicResource Ui.Ok} usw., im Code über SetResourceReference; beim Designwechsel stellt
/// <see cref="Ensure"/> die Pinsel neu ein, alles mit DynamicResource zieht nach.
/// </summary>
public static class UiTheme
{
    private static bool _hooked;

    public static string Key(UiTone tone) => "Ui." + tone;

    public static string FillKey(UiTone tone) => "Ui." + tone + ".Fill";

    public static string StrokeKey(UiTone tone) => "Ui." + tone + ".Stroke";

    /// <summary>Legt die Pinsel an (einmal) und hält sie beim Wechsel von Design oder Akzentfarbe aktuell.</summary>
    public static void Ensure()
    {
        if (_hooked || Application.Current is null) return;
        _hooked = true;
        Apply();
        Wpf.Ui.Appearance.ApplicationThemeManager.Changed += (_, _) => Apply();
    }

    private static bool IsLight =>
        Wpf.Ui.Appearance.ApplicationThemeManager.GetAppTheme() == Wpf.Ui.Appearance.ApplicationTheme.Light;

    public static Color ToneColor(UiTone tone)
    {
        var light = IsLight;
        return tone switch
        {
            UiTone.Accent => AccentText(light),
            UiTone.Ok => ThemeColors.Ok.Color,
            UiTone.Info => ThemeColors.Info.Color,
            UiTone.Warn => ThemeColors.Warn.Color,
            UiTone.Error => ThemeColors.Err.Color,
            UiTone.Purple => light ? C("#8250DF") : C("#A371F7"),
            UiTone.Orange => light ? C("#BC4C00") : C("#F0883E"),
            _ => light ? C("#57606A") : C("#9BA4AE"),
        };
    }

    private static Color AccentText(bool light)
    {
        if (Application.Current?.TryFindResource("AccentTextFillColorPrimaryBrush") is SolidColorBrush b) return b.Color;
        return light ? C("#006B7D") : C("#4CC2D9");
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static SolidColorBrush Brush(Color c, byte alpha)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private static void Apply()
    {
        if (Application.Current is not { } app) return;
        var light = IsLight;
        foreach (var tone in Enum.GetValues<UiTone>())
        {
            var c = ToneColor(tone);
            app.Resources[Key(tone)] = Brush(c, 0xFF);
            app.Resources[FillKey(tone)] = Brush(c, light ? (byte)0x1C : (byte)0x26);
            app.Resources[StrokeKey(tone)] = Brush(c, light ? (byte)0x55 : (byte)0x5C);
        }
    }
}
