using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using FilmKonverter.Core.Jobs;
using Wpf.Ui.Controls;

namespace FilmKonverter.App.Controls;

/// <summary>
/// Kennzahlkarte: Symbol im getönten Kreis, Beschriftung, große Zahl in der Kartenfarbe, Nebenzeile und optional ein dünner Anteilsbalken.
/// Aussehen in Controls/Visuals.xaml.
/// </summary>
public sealed class KpiCard : Control
{
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(nameof(Symbol), typeof(SymbolRegular), typeof(KpiCard), new PropertyMetadata(SymbolRegular.Empty));
    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(Brush), typeof(KpiCard), new PropertyMetadata(null));
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(string), typeof(KpiCard), new PropertyMetadata(""));
    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(nameof(Caption), typeof(string), typeof(KpiCard), new PropertyMetadata(""));
    public static readonly DependencyProperty DetailProperty = DependencyProperty.Register(nameof(Detail), typeof(string), typeof(KpiCard), new PropertyMetadata(""));
    public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(nameof(Share), typeof(double), typeof(KpiCard), new PropertyMetadata(double.NaN));

    public SymbolRegular Symbol { get => (SymbolRegular)GetValue(SymbolProperty); set => SetValue(SymbolProperty, value); }
    public Brush? Tone { get => (Brush?)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }
    public string Detail { get => (string)GetValue(DetailProperty); set => SetValue(DetailProperty, value); }

    /// <summary>Anteil 0–100 für den Balken unten, NaN blendet ihn aus.</summary>
    public double Share { get => (double)GetValue(ShareProperty); set => SetValue(ShareProperty, value); }
}

/// <summary>Kleines getöntes Abzeichen („Chip“) mit Text in der Tonfarbe.</summary>
public sealed class Chip : ContentControl
{
    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(Brush), typeof(Chip), new PropertyMetadata(null));
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(nameof(Symbol), typeof(SymbolRegular), typeof(Chip), new PropertyMetadata(SymbolRegular.Empty));

    public Brush? Tone { get => (Brush?)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public SymbolRegular Symbol { get => (SymbolRegular)GetValue(SymbolProperty); set => SetValue(SymbolProperty, value); }
}

/// <summary>Kopf einer Karte: Symbol im getönten Kreis, Titel, optional Untertitel; Content steht rechts (z. B. Knöpfe).</summary>
public sealed class PanelHeader : ContentControl
{
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(nameof(Symbol), typeof(SymbolRegular), typeof(PanelHeader), new PropertyMetadata(SymbolRegular.Empty));
    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(Brush), typeof(PanelHeader), new PropertyMetadata(null));
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(PanelHeader), new PropertyMetadata(""));
    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(PanelHeader), new PropertyMetadata(""));

    public SymbolRegular Symbol { get => (SymbolRegular)GetValue(SymbolProperty); set => SetValue(SymbolProperty, value); }
    public Brush? Tone { get => (Brush?)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Subtitle { get => (string)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
}

/// <summary>
/// Raster, das je nach Breite 1/1, 1/2 oder 1/3 … der Elemente in eine Zeile legt (6 → 6, 3 oder 2 Spalten),
/// damit Karten in kleinen Fenstern nicht zu schmal werden. Alle Karten einer Zeile sind gleich hoch.
/// </summary>
public sealed class AdaptiveGrid : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(nameof(MinItemWidth), typeof(double), typeof(AdaptiveGrid), new FrameworkPropertyMetadata(170d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(AdaptiveGrid), new FrameworkPropertyMetadata(8d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    private List<UIElement> Visible => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();

    private int Columns(double width, int n)
    {
        if (n == 0) return 1;
        if (double.IsInfinity(width)) return n;
        for (var rows = 1; rows <= n; rows++)
        {
            var cols = (int)Math.Ceiling(n / (double)rows);
            if ((width - Gap * (cols - 1)) / cols >= MinItemWidth) return cols;
        }
        return 1;
    }

    private double[] _rowHeights = [];

    protected override Size MeasureOverride(Size available)
    {
        var items = Visible;
        foreach (UIElement c in InternalChildren)
            if (c.Visibility == Visibility.Collapsed) c.Measure(new Size(0, 0));
        var cols = Columns(available.Width, items.Count);
        var w = double.IsInfinity(available.Width) ? MinItemWidth : Math.Max(0, (available.Width - Gap * (cols - 1)) / cols);
        var rows = (int)Math.Ceiling(items.Count / (double)cols);
        _rowHeights = new double[rows];
        for (var i = 0; i < items.Count; i++)
        {
            items[i].Measure(new Size(w, double.PositiveInfinity));
            _rowHeights[i / cols] = Math.Max(_rowHeights[i / cols], items[i].DesiredSize.Height);
        }
        var height = _rowHeights.Sum() + Gap * Math.Max(0, rows - 1);
        var width = double.IsInfinity(available.Width) ? cols * w + Gap * (cols - 1) : available.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var items = Visible;
        var cols = Columns(final.Width, items.Count);
        var w = Math.Max(0, (final.Width - Gap * (cols - 1)) / cols);
        var rows = (int)Math.Ceiling(items.Count / (double)cols);
        if (_rowHeights.Length != rows) _rowHeights = new double[rows];
        var y = 0d;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                var i = r * cols + c;
                if (i >= items.Count) break;
                items[i].Arrange(new Rect(c * (w + Gap), y, w, _rowHeights[r]));
            }
            y += _rowHeights[r] + Gap;
        }
        return final;
    }
}

/// <summary>Brush → gleiche Farbe mit Deckkraft aus dem Parameter (Standard 0,16), für getönte Flächen.</summary>
public sealed class TintConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var o = double.TryParse(parameter as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) ? p : 0.16;
        return Tones.Tint(value as Brush, o);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>
/// Ergebnis eines Laufs oder Art eines Problems → Textfarbe des aktuellen Designs (grün komprimiert, blau ersetzt, gelb übersprungen, rot Fehler).
/// Als MultiBinding mit (c:Tones.Accent) als zweitem Wert, damit die Farbe beim Designwechsel neu berechnet wird.
/// </summary>
public sealed class OutcomeToneConverter : IMultiValueConverter, IValueConverter
{
    public static Brush For(object? value) => value switch
    {
        Core.Library.ProblemKind.SkipList => ThemeColors.Warn,
        Core.Library.ProblemKind.Error => ThemeColors.Err,
        Core.Library.ProblemKind.Quality => Tones.Purple,
        Core.Library.ProblemKind.Broken => Tones.Neutral,
        Outcome.Encoded => ThemeColors.Ok,
        Outcome.Replaced => ThemeColors.Info,
        Outcome.Skipped => ThemeColors.Warn,
        Outcome.Error => ThemeColors.Err,
        _ => Tones.Neutral,
    };

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) => For(values.Length > 0 ? values[0] : null);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => For(value);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => [];

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Zahl &gt; 0 → sichtbar; Parameter "number": jede Zahl außer NaN; "invert" kehrt um.</summary>
public sealed class PositiveVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var v = value switch { int i => i, double d => d, long l => l, _ => double.NaN };
        var show = parameter as string == "number" ? !double.IsNaN(v) : v > 0 && !double.IsNaN(v);
        if (parameter as string == "invert") show = !show;
        return show ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
