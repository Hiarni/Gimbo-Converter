using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace FilmKonverter.App.Controls;

/// <summary>Teilstrich der Wertachse.</summary>
public sealed record ChartTick(double Value, string Label);

/// <summary>Ein Balken: Beschriftung unter dem Balken, Wert und ToolTip-Text.</summary>
public sealed record ChartBar(string Label, double Value, string Tooltip, string ValueText = "");

/// <summary>Ein Punkt einer Flächenlinie.</summary>
public sealed record ChartPoint(string Label, double Value, string Tooltip);

/// <summary>Ein Ringsegment. Die Farbe kommt aus der Palette (Index), damit sie mit dem Design wechselt.</summary>
public sealed record ChartSlice(string Label, double Value, int ColorIndex, string Tooltip)
{
    public SolidColorBrush Brush => Tones.SeriesAt(ColorIndex);
}

public static class ChartMath
{
    private const double Gb = 1024d * 1024 * 1024;
    private const double Mb = 1024d * 1024;

    /// <summary>Wertachse für Bytes mit runden Schritten (MB oder GB, wie Fmt.Size). Liefert das Achsenmaximum und die Teilstriche.</summary>
    public static (double Max, List<ChartTick> Ticks) SizeAxis(double max, int target = 4)
    {
        var unit = max >= Gb ? Gb : Mb;
        var name = unit == Gb ? " GB" : " MB";
        var (top, step) = Nice(max / unit, target);
        var ticks = new List<ChartTick>();
        for (var v = 0d; v <= top + step / 2; v += step)
        {
            var dec = step < 1 ? (step < 0.1 ? 2 : 1) : 0;
            ticks.Add(new ChartTick(v * unit, v == 0 ? "0" : v.ToString("N" + dec, Core.Util.Fmt.De) + name));
        }
        return (top * unit, ticks);
    }

    /// <summary>Runde Achse für eine Anzahl (Dateien o. ä.).</summary>
    public static (double Max, List<ChartTick> Ticks) CountAxis(double max, int target = 4)
    {
        var (top, step) = Nice(Math.Max(max, 1), target, integer: true);
        var ticks = new List<ChartTick>();
        for (var v = 0d; v <= top + step / 2; v += step) ticks.Add(new ChartTick(v, v.ToString("N0", Core.Util.Fmt.De)));
        return (top, ticks);
    }

    private static (double Top, double Step) Nice(double max, int target, bool integer = false)
    {
        if (double.IsNaN(max) || max <= 0) return (1, integer ? 1 : 0.25);
        var raw = max / Math.Max(1, target);
        var mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1, 2, 2.5, 5, 10 }.Select(f => f * mag).First(s => s >= raw * 0.999);
        if (integer) step = Math.Max(1, Math.Ceiling(step));
        var top = Math.Ceiling(max / step - 1e-9) * step;
        if (top <= 0) top = step;
        return (top, step);
    }
}

/// <summary>
/// Grundlage der selbst gezeichneten Diagramme: ein Canvas, das seine Formen bei Größen-, Daten- oder Designwechsel neu aufbaut.
/// Keine Fremdpakete, damit die EXE klein bleibt.
/// </summary>
public abstract class ChartBase : Canvas
{
    public static readonly DependencyProperty TicksProperty = DependencyProperty.Register(nameof(Ticks), typeof(IEnumerable), typeof(ChartBase), new PropertyMetadata(null, OnDataChanged));
    public static readonly DependencyProperty AxisMaxProperty = DependencyProperty.Register(nameof(AxisMax), typeof(double), typeof(ChartBase), new PropertyMetadata(0d, OnDataChanged));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(ChartBase), new PropertyMetadata(null, OnDataChanged));

    public IEnumerable? Ticks { get => (IEnumerable?)GetValue(TicksProperty); set => SetValue(TicksProperty, value); }
    public double AxisMax { get => (double)GetValue(AxisMaxProperty); set => SetValue(AxisMaxProperty, value); }
    public Brush? Accent { get => (Brush?)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    private bool _pending;

    protected ChartBase()
    {
        ClipToBounds = false;
        Background = Brushes.Transparent;
        SizeChanged += (_, _) => Schedule();
        Loaded += (_, _) => { Tones.Changed += Schedule; Schedule(); };
        Unloaded += (_, _) => Tones.Changed -= Schedule;
    }

    protected static void OnDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var c = (ChartBase)d;
        // Schwach anmelden: die Listen gehören langlebigen Ansichtsmodellen und dürfen alte Diagramme (samt Seite) nicht festhalten.
        if (e.OldValue is INotifyCollectionChanged o) CollectionChangedEventManager.RemoveHandler(o, c.OnCollectionChanged);
        if (e.NewValue is INotifyCollectionChanged n) CollectionChangedEventManager.AddHandler(n, c.OnCollectionChanged);
        c.Schedule();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Schedule();

    /// <summary>Fasst viele Änderungen (Clear und Add je Eintrag) zu einem Neuaufbau zusammen.</summary>
    protected void Schedule()
    {
        if (_pending) return;
        _pending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _pending = false;
            // Nicht angezeigte Diagramme (Seite verlassen) nicht neu aufbauen; Loaded baut wieder auf.
            if (!IsLoaded) return;
            Children.Clear();
            if (ActualWidth > 4 && ActualHeight > 4) Build();
        });
    }

    protected abstract void Build();

    protected Brush AccentBrush => Accent ?? Tones.Accent;

    protected static TextBlock Text(string text, double size = 11, string brushKey = "TextFillColorSecondaryBrush")
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.NoWrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return t;
    }

    protected void Place(UIElement e, double x, double y)
    {
        SetLeft(e, x);
        SetTop(e, y);
        Children.Add(e);
    }

    protected List<ChartTick> TickList => Ticks?.OfType<ChartTick>().ToList() ?? [];

    /// <summary>Zeichnet Gitterlinien und Wertachse, liefert die Zeichenfläche.</summary>
    protected Rect DrawAxis(double top = 18, double bottom = 24)
    {
        var ticks = TickList;
        var labels = ticks.Select(t => (Tick: t, Block: Text(t.Label))).ToList();
        var left = labels.Count == 0 ? 0 : labels.Max(l => l.Block.DesiredSize.Width) + 10;
        var plot = new Rect(left, top, Math.Max(10, ActualWidth - left), Math.Max(10, ActualHeight - top - bottom));
        var max = AxisMax > 0 ? AxisMax : 1;
        foreach (var (tick, block) in labels)
        {
            var y = Math.Round(plot.Bottom - tick.Value / max * plot.Height) + 0.5;
            var line = new Line { X1 = plot.Left, X2 = plot.Right, Y1 = y, Y2 = y, StrokeThickness = 1, SnapsToDevicePixels = true, IsHitTestVisible = false };
            line.SetResourceReference(Shape.StrokeProperty, tick.Value == 0 ? "ControlStrongStrokeColorDefaultBrush" : "DividerStrokeColorDefaultBrush");
            if (tick.Value != 0) line.StrokeDashArray = [3, 3];
            Children.Add(line);
            Place(block, left - 10 - block.DesiredSize.Width, y - block.DesiredSize.Height / 2);
        }
        return plot;
    }

    /// <summary>Beschriftungen unter der Fläche: so ausgedünnt, dass sie sich nicht überlappen, der letzte Eintrag (heute) immer sichtbar.</summary>
    protected void DrawXLabels(Rect plot, IReadOnlyList<string> labels, Func<int, double> centerOf)
    {
        if (labels.Count == 0) return;
        var blocks = labels.Select(l => Text(l)).ToList();
        var widest = blocks.Max(b => b.DesiredSize.Width) + 10;
        var slot = labels.Count > 1 ? Math.Abs(centerOf(1) - centerOf(0)) : plot.Width;
        var step = Math.Max(1, (int)Math.Ceiling(widest / Math.Max(1, slot)));
        var limit = double.PositiveInfinity; // linker Rand der zuletzt gesetzten Beschriftung
        for (var i = labels.Count - 1; i >= 0; i -= step)
        {
            var b = blocks[i];
            var w = b.DesiredSize.Width;
            var x = Math.Clamp(centerOf(i) - w / 2, plot.Left - 4, Math.Max(plot.Left - 4, ActualWidth - w));
            if (x + w + 8 > limit) continue; // würde die rechte Nachbarin berühren (z. B. am Rand verschoben)
            Place(b, x, plot.Bottom + 5);
            limit = x;
        }
    }

    protected static void Tip(FrameworkElement e, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        e.ToolTip = text;
        ToolTipService.SetInitialShowDelay(e, 100);
        ToolTipService.SetBetweenShowDelay(e, 0);
    }
}

/// <summary>Säulendiagramm mit Wertachse, Hover-Hervorhebung, ToolTip je Säule und optionaler Durchschnittslinie.</summary>
public sealed class BarChart : ChartBase
{
    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(nameof(Items), typeof(IEnumerable), typeof(BarChart), new PropertyMetadata(null, OnDataChanged));
    public static readonly DependencyProperty AverageProperty = DependencyProperty.Register(nameof(Average), typeof(double), typeof(BarChart), new PropertyMetadata(double.NaN, OnDataChanged));
    public static readonly DependencyProperty AverageLabelProperty = DependencyProperty.Register(nameof(AverageLabel), typeof(string), typeof(BarChart), new PropertyMetadata("", OnDataChanged));

    public IEnumerable? Items { get => (IEnumerable?)GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }
    public double Average { get => (double)GetValue(AverageProperty); set => SetValue(AverageProperty, value); }
    public string AverageLabel { get => (string)GetValue(AverageLabelProperty); set => SetValue(AverageLabelProperty, value); }

    protected override void Build()
    {
        var bars = Items?.OfType<ChartBar>().ToList() ?? [];
        var plot = DrawAxis();
        if (bars.Count == 0) return;
        var max = AxisMax > 0 ? AxisMax : Math.Max(1, bars.Max(b => b.Value));
        var slot = plot.Width / bars.Count;
        var width = Math.Clamp(slot * 0.64, 2, 44);
        var accent = AccentBrush;
        var top = bars.Max(b => b.Value);
        var topIndex = top > 0 ? bars.FindLastIndex(b => b.Value == top) : -1;
        for (var i = 0; i < bars.Count; i++)
        {
            var b = bars[i];
            var x = plot.Left + i * slot;
            var h = b.Value <= 0 ? 0 : Math.Max(2, b.Value / max * plot.Height);
            var hit = new Border { Width = slot, Height = plot.Height + 6, Background = Brushes.Transparent, CornerRadius = new CornerRadius(4) };
            var bar = new Border
            {
                Width = width, Height = h, Background = accent, Opacity = 0.82, IsHitTestVisible = false,
                CornerRadius = new CornerRadius(Math.Min(4, width / 2), Math.Min(4, width / 2), 0, 0),
            };
            hit.MouseEnter += (_, _) => { hit.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush"); bar.Opacity = 1; };
            hit.MouseLeave += (_, _) => { hit.Background = Brushes.Transparent; bar.Opacity = 0.82; };
            Tip(hit, b.Tooltip);
            Place(hit, x, plot.Top - 6);
            Place(bar, x + (slot - width) / 2, plot.Bottom - h);
            if (i == topIndex && h > 0)
            {
                var label = Text(b.ValueText, 11, "TextFillColorPrimaryBrush");
                if (label.Text.Length > 0)
                {
                    label.FontWeight = FontWeights.SemiBold;
                    label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    var lx = Math.Clamp(x + slot / 2 - label.DesiredSize.Width / 2, plot.Left, Math.Max(plot.Left, ActualWidth - label.DesiredSize.Width));
                    label.IsHitTestVisible = false;
                    Place(label, lx, plot.Bottom - h - label.DesiredSize.Height - 1);
                }
            }
        }
        if (!double.IsNaN(Average) && Average > 0 && Average <= max)
        {
            var y = Math.Round(plot.Bottom - Average / max * plot.Height) + 0.5;
            var line = new Line { X1 = plot.Left, X2 = plot.Right, Y1 = y, Y2 = y, StrokeThickness = 1.5, StrokeDashArray = [5, 3], Stroke = accent, Opacity = 0.9, IsHitTestVisible = false };
            Children.Add(line);
            if (AverageLabel.Length > 0)
            {
                var t = Text(AverageLabel, 11, "TextFillColorPrimaryBrush");
                var chip = new Border { Child = t, Padding = new Thickness(5, 0, 5, 1), CornerRadius = new CornerRadius(4), IsHitTestVisible = false };
                chip.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorTertiaryBrush");
                chip.BorderBrush = accent;
                chip.BorderThickness = new Thickness(1);
                chip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Place(chip, plot.Right - chip.DesiredSize.Width, y - chip.DesiredSize.Height / 2);
            }
        }
        DrawXLabels(plot, bars.Select(b => b.Label).ToList(), i => plot.Left + i * slot + slot / 2);
    }
}

/// <summary>Flächendiagramm (z. B. Ersparnis kumuliert) mit Verlauf, Achse und ToolTip je Punkt.</summary>
public sealed class AreaChart : ChartBase
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(IEnumerable), typeof(AreaChart), new PropertyMetadata(null, OnDataChanged));

    public IEnumerable? Points { get => (IEnumerable?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    protected override void Build()
    {
        var pts = Points?.OfType<ChartPoint>().ToList() ?? [];
        var plot = DrawAxis(top: 10);
        if (pts.Count < 2) return;
        var max = AxisMax > 0 ? AxisMax : Math.Max(1, pts.Max(p => p.Value));
        var accent = AccentBrush;
        var color = accent is SolidColorBrush s ? s.Color : Colors.Teal;
        double X(int i) => plot.Left + i * plot.Width / (pts.Count - 1);
        double Y(double v) => plot.Bottom - Math.Clamp(v / max, 0, 1) * plot.Height;

        var line = new PointCollection(pts.Count);
        var area = new PointCollection(pts.Count + 2) { new(plot.Left, plot.Bottom) };
        for (var i = 0; i < pts.Count; i++)
        {
            var p = new Point(X(i), Y(pts[i].Value));
            line.Add(p);
            area.Add(p);
        }
        area.Add(new Point(plot.Right, plot.Bottom));
        var fill = new LinearGradientBrush(Color.FromArgb(110, color.R, color.G, color.B), Color.FromArgb(8, color.R, color.G, color.B), 90);
        fill.Freeze();
        Children.Add(new Polygon { Points = area, Fill = fill, IsHitTestVisible = false });
        Children.Add(new Polyline { Points = line, Stroke = accent, StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });

        var marker = new Ellipse { Width = 10, Height = 10, Fill = accent, StrokeThickness = 2, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        marker.SetResourceReference(Shape.StrokeProperty, "CardBackgroundFillColorDefaultBrush");
        var guide = new Line { StrokeThickness = 1, StrokeDashArray = [2, 2], Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        guide.SetResourceReference(Shape.StrokeProperty, "TextFillColorTertiaryBrush");
        var slot = plot.Width / (pts.Count - 1);
        for (var i = 0; i < pts.Count; i++)
        {
            var idx = i;
            var hit = new Rectangle { Width = Math.Max(1, slot), Height = plot.Height, Fill = Brushes.Transparent };
            hit.MouseEnter += (_, _) =>
            {
                SetLeft(marker, X(idx) - 5);
                SetTop(marker, Y(pts[idx].Value) - 5);
                guide.X1 = guide.X2 = X(idx);
                guide.Y1 = Y(pts[idx].Value) + 5;
                guide.Y2 = plot.Bottom;
                marker.Visibility = guide.Visibility = Visibility.Visible;
            };
            hit.MouseLeave += (_, _) => marker.Visibility = guide.Visibility = Visibility.Collapsed;
            Tip(hit, pts[i].Tooltip);
            Place(hit, Math.Max(plot.Left, X(i) - slot / 2), plot.Top);
        }
        Children.Add(guide);
        Children.Add(marker);
        // Endpunkt hervorheben
        var end = new Ellipse { Width = 8, Height = 8, Fill = accent, IsHitTestVisible = false };
        Place(end, X(pts.Count - 1) - 4, Y(pts[^1].Value) - 4);
        DrawXLabels(plot, pts.Select(p => p.Label).ToList(), X);
    }
}
