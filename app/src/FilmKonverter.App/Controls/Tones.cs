using System.ComponentModel;
using System.Windows.Media;

namespace FilmKonverter.App.Controls;

/// <summary>
/// Flächenfarben für Diagramme, Ringe und Symbolkreise. Im dunklen Design hellere, im hellen dunklere Töne,
/// damit Flächen auf beiden Hintergründen gut sichtbar sind (mindestens 3:1). Wechselt mit dem Design wie ThemeColors.
/// In XAML: Fill="{Binding Path=(c:Tones.Accent)}".
/// </summary>
public static class Tones
{
    // Reihenfarben für Diagramme. Index 0 ist die Akzentfarbe der App (Windows-Akzent, wie Knöpfe und Fortschrittsbalken),
    // die übrigen sind deutlich davon unterscheidbar.
    private static readonly (SolidColorBrush Dark, SolidColorBrush Light)[] Series =
    [
        (Palette.B("#60CDFF"), Palette.B("#005FB8")), // Akzent (Ersatz, falls die App-Ressource fehlt)
        (Palette.B("#A78BFA"), Palette.B("#7C3AED")), // Violett
        (Palette.B("#FBBF24"), Palette.B("#B45309")), // Bernstein
        (Palette.B("#F472B6"), Palette.B("#DB2777")), // Rosa
        (Palette.B("#4ADE80"), Palette.B("#15803D")), // Grün
        (Palette.B("#2DD4BF"), Palette.B("#0F766E")), // Türkis
        (Palette.B("#94A3B8"), Palette.B("#64748B")), // Schiefer
        (Palette.B("#F87171"), Palette.B("#DC2626")), // Rot
    ];

    private static readonly SolidColorBrush DarkSlate = Palette.B("#8B949E"), LightSlate = Palette.B("#57606A");

    static Tones()
    {
        Wpf.Ui.Appearance.ApplicationThemeManager.Changed += (_, _) =>
        {
            foreach (var name in new[] { nameof(Accent), nameof(Purple), nameof(Amber), nameof(Pink), nameof(Green), nameof(Teal), nameof(Slate), nameof(Red), nameof(Neutral) })
                StaticPropertyChanged?.Invoke(null, new PropertyChangedEventArgs(name));
            Changed?.Invoke();
        };
    }

    public static event EventHandler<PropertyChangedEventArgs>? StaticPropertyChanged;

    /// <summary>Für Steuerelemente, die ihre Formen selbst zeichnen und beim Designwechsel neu aufbauen.</summary>
    public static event Action? Changed;

    public static bool IsLight =>
        Wpf.Ui.Appearance.ApplicationThemeManager.GetAppTheme() == Wpf.Ui.Appearance.ApplicationTheme.Light;

    private static SolidColorBrush Pick(int i) => IsLight ? Series[i].Light : Series[i].Dark;

    /// <summary>Akzentfarbe der App (WPF-UI, folgt Design und Windows-Akzent).</summary>
    public static SolidColorBrush Accent =>
        System.Windows.Application.Current?.TryFindResource("AccentFillColorDefaultBrush") as SolidColorBrush ?? Series[0].Dark;

    public static SolidColorBrush Purple => Pick(1);
    public static SolidColorBrush Amber => Pick(2);
    public static SolidColorBrush Pink => Pick(3);
    public static SolidColorBrush Green => Pick(4);
    public static SolidColorBrush Teal => Pick(5);
    public static SolidColorBrush Slate => Pick(6);
    public static SolidColorBrush Red => Pick(7);

    /// <summary>Grau für „bereits vorhanden“, „andere PCs“ u. ä., als Text auf beiden Designs lesbar.</summary>
    public static SolidColorBrush Neutral => IsLight ? LightSlate : DarkSlate;

    /// <summary>Reihenfarbe für Diagramme (Index läuft über die Palette).</summary>
    public static SolidColorBrush SeriesAt(int index)
    {
        var i = ((index % Series.Length) + Series.Length) % Series.Length;
        return i == 0 ? Accent : Pick(i);
    }

    /// <summary>Gleiche Farbe mit geringerer Deckkraft (für getönte Hintergründe).</summary>
    public static SolidColorBrush Tint(Brush? brush, double opacity)
    {
        var c = brush is SolidColorBrush s ? s.Color : Colors.Gray;
        var b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * Math.Clamp(opacity, 0, 1)), c.R, c.G, c.B));
        b.Freeze();
        return b;
    }
}
