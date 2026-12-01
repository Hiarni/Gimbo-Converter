using System.Collections;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace FilmKonverter.App.Controls;

/// <summary>Fortschrittsring (0–100) mit runden Enden. Inhalt in der Mitte setzt die Seite per Grid darüber.</summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(RingGauge), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(RingGauge), new FrameworkPropertyMetadata(10d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(nameof(Brush), typeof(Brush), typeof(RingGauge), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(nameof(TrackBrush), typeof(Brush), typeof(RingGauge), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public Brush? Brush { get => (Brush?)GetValue(BrushProperty); set => SetValue(BrushProperty, value); }
    public Brush? TrackBrush { get => (Brush?)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness) return;
        var brush = Brush ?? Tones.Accent;
        var r = (size - Thickness) / 2;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var track = new Pen(TrackBrush ?? Tones.Tint(brush, 0.18), Thickness);
        dc.DrawEllipse(null, track, c, r, r);
        var v = double.IsNaN(Value) ? 0 : Math.Clamp(Value, 0, 100);
        if (v <= 0) return;
        var pen = new Pen(brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (v >= 99.95)
        {
            dc.DrawEllipse(null, pen, c, r, r);
            return;
        }
        dc.DrawGeometry(null, pen, Arc(c, r, 0, v / 100 * 360));
    }

    internal static Point On(Point c, double r, double deg)
    {
        var a = (deg - 90) * Math.PI / 180;
        return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
    }

    internal static Geometry Arc(Point c, double r, double fromDeg, double toDeg)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(On(c, r, fromDeg), false, false);
            ctx.ArcTo(On(c, r, toDeg), new Size(r, r), 0, toDeg - fromDeg > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}

/// <summary>Ringdiagramm aus ChartSlice-Einträgen. Jedes Segment hat einen ToolTip und rückt beim Überfahren etwas heraus.</summary>
public sealed class DonutChart : ChartBase
{
    public static readonly DependencyProperty SlicesProperty = DependencyProperty.Register(nameof(Slices), typeof(IEnumerable), typeof(DonutChart), new PropertyMetadata(null, OnDataChanged));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(DonutChart), new PropertyMetadata(18d, OnDataChanged));

    public IEnumerable? Slices { get => (IEnumerable?)GetValue(SlicesProperty); set => SetValue(SlicesProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    protected override void Build()
    {
        var slices = Slices?.OfType<ChartSlice>().Where(s => s.Value > 0).ToList() ?? [];
        const double pad = 5;
        var size = Math.Min(ActualWidth, ActualHeight) - 2 * pad;
        if (size <= Thickness * 2) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var outer = size / 2;
        var inner = outer - Thickness;
        var total = slices.Sum(s => s.Value);
        if (total <= 0)
        {
            var empty = new Ellipse { Width = size - Thickness, Height = size - Thickness, StrokeThickness = Thickness, IsHitTestVisible = false };
            empty.SetResourceReference(Shape.StrokeProperty, "SubtleFillColorSecondaryBrush");
            Place(empty, c.X - (size - Thickness) / 2, c.Y - (size - Thickness) / 2);
            return;
        }
        var gap = slices.Count > 1 ? 1.6 : 0;
        var start = 0d;
        foreach (var s in slices)
        {
            var sweep = s.Value / total * 360;
            var from = start + gap / 2;
            var to = start + Math.Max(sweep - gap / 2, gap / 2 + 0.01);
            start += sweep;
            var path = new System.Windows.Shapes.Path { Data = Sector(c, outer, inner, from, Math.Min(to, from + 359.99)), Fill = s.Brush, Opacity = 0.92, Cursor = System.Windows.Input.Cursors.Hand };
            var mid = (from + to) / 2;
            var shift = RingGauge.On(new Point(0, 0), 4, mid);
            var move = new TranslateTransform();
            path.RenderTransform = move;
            path.MouseEnter += (_, _) => { move.X = shift.X; move.Y = shift.Y; path.Opacity = 1; };
            path.MouseLeave += (_, _) => { move.X = 0; move.Y = 0; path.Opacity = 0.92; };
            Tip(path, s.Tooltip);
            Children.Add(path);
        }
    }

    private static Geometry Sector(Point c, double outer, double inner, double from, double to)
    {
        var large = to - from > 180;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(RingGauge.On(c, outer, from), true, true);
            ctx.ArcTo(RingGauge.On(c, outer, to), new Size(outer, outer), 0, large, SweepDirection.Clockwise, true, false);
            ctx.LineTo(RingGauge.On(c, inner, to), true, false);
            ctx.ArcTo(RingGauge.On(c, inner, from), new Size(inner, inner), 0, large, SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}
