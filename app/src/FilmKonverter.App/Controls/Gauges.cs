using System.Collections;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace FilmKonverter.App.Controls;

/// <summary>Fortschrittsring 0–100, unten offen; den Inhalt in der Mitte setzt die Seite per Grid darüber.</summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(RingGauge), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(RingGauge), new FrameworkPropertyMetadata(15d, FrameworkPropertyMetadataOptions.AffectsRender));

    // Winkel ab oben im Uhrzeigersinn
    private const double Start = 225, Sweep = 270;

    public RingGauge()
    {
        Loaded += (_, _) => { ThemeBrushes.Changed -= InvalidateVisual; ThemeBrushes.Changed += InvalidateVisual; };
        Unloaded += (_, _) => ThemeBrushes.Changed -= InvalidateVisual;
    }

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        var t = Thickness;
        var r = (size - t) / 2 - t * 0.6; // Platz für das Leuchten
        if (r <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawGeometry(null, Pen(Design.Brush("Track"), t), Arc(c, r, Start, Start + Sweep));
        // Teilstriche nur bei großen Ringen, in kleinen kreuzen sie sich in der Mitte
        for (var i = 0; i <= 10 && r - t / 2 - 14 > 40; i++)
        {
            var a = Start + Sweep * i / 10;
            dc.DrawLine(Pen(Design.Brush("Track"), 1.2), On(c, r - t / 2 - 6, a), On(c, r - t / 2 - (i % 5 == 0 ? 14 : 10), a));
        }
        var v = double.IsNaN(Value) ? 0 : Math.Clamp(Value, 0, 100) / 100;
        if (v <= 0.001) return;
        var arc = Arc(c, r, Start, Start + Sweep * v);
        Color from = Design.Color("Accent"), to = Design.Color("AccentHi");
        dc.DrawGeometry(null, Pen(new SolidColorBrush(Contrast.WithAlpha(from, 0.1)), t * 2.2), arc);
        dc.DrawGeometry(null, Pen(new LinearGradientBrush(from, to, new Point(0, 1), new Point(1, 0)), t), arc);
        dc.DrawEllipse(Design.Brush("Bg2"), null, On(c, r, Start + Sweep * v), t * 0.26, t * 0.26);
    }

    private static Pen Pen(Brush brush, double thickness)
    {
        var p = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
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
            empty.SetResourceReference(Shape.StrokeProperty, "Track");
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
