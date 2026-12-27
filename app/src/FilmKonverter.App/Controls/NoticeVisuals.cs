using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using FilmKonverter.App.Services;
using FilmKonverter.Core.Util;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;

namespace FilmKonverter.App.Controls;

/// <summary>Benachrichtigung unten rechts.</summary>
internal static class NoticeCard
{
    public static Border Build(Notice n, Action<string> act, Action close)
    {
        var root = new StackPanel();
        var x = new Button
        {
            Icon = new SymbolIcon { Symbol = SymbolRegular.Dismiss24, FontSize = 13 },
            Appearance = ControlAppearance.Transparent,
            Margin = new Thickness(6, -4, -8, -4),
            Focusable = false,
            ToolTip = L.T("Schließen", "Close"),
        };
        System.Windows.Automation.AutomationProperties.SetName(x, L.T("Schließen", "Close"));
        x.Click += (_, _) => close();
        root.Children.Add(TrayUi.Head(TrayUi.Styled(n.Time.ToString("HH:mm", L.Culture), "Faint"), x));

        var body = TrayUi.Columns(GridLength.Auto, TrayUi.Star);
        body.Margin = new Thickness(0, 14, 0, 0);
        body.Children.Add(StatusCircle(n.Kind, 38));
        var texts = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(TrayUi.Text(n.Title, 14, weight: FontWeights.SemiBold, wrap: true));
        if (n.Text.Length > 0)
        {
            var t = TrayUi.Text(n.Text, 12.5, "Text2", wrap: true);
            t.MaxHeight = 88;
            t.Margin = new Thickness(0, 3, 0, 0);
            texts.Children.Add(t);
        }
        body.Children.Add(TrayUi.At(texts, 1));
        root.Children.Add(body);

        if (n.Counts is { Any: true } c)
        {
            var bar = TrayUi.StackBar(c);
            bar.Margin = new Thickness(0, 14, 0, 9);
            root.Children.Add(bar);
            var legend = new WrapPanel();
            foreach (var (count, tone, label) in TrayUi.Segments(c))
            {
                var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 2) };
                item.Children.Add(new UiDot { Tone = tone, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                item.Children.Add(TrayUi.Text(count.ToString("N0", L.Culture) + " " + label, 12, "Text2"));
                legend.Children.Add(item);
            }
            root.Children.Add(legend);
            if (c.HasGain)
            {
                var g = TrayUi.Styled(c.Gain.Replace(' ', '\u00A0') + " " + L.T("gewonnen", "saved"), "Num", 22);
                g.Margin = new Thickness(0, 6, 0, 0);
                root.Children.Add(g);
            }
        }

        var buttons = Notifier.Buttons(n);
        if (buttons.Count > 0)
            root.Children.Add(TrayUi.ButtonRow(buttons.Select((b, i) => (b.Label, (SymbolRegular?)null, i == buttons.Count - 1, true, (Action)(() => act(b.Action)))).ToList()));
        return TrayUi.Surface(root);
    }

    private static Grid StatusCircle(NoticeKind kind, double size)
    {
        var (tone, symbol) = kind switch
        {
            NoticeKind.Done => (UiTone.Ok, SymbolRegular.Checkmark24),
            NoticeKind.Warning => (UiTone.Warn, SymbolRegular.Warning24),
            NoticeKind.Error => (UiTone.Error, SymbolRegular.ErrorCircle24),
            NoticeKind.Update => (UiTone.Info, SymbolRegular.ArrowDownload24),
            _ => (UiTone.Info, SymbolRegular.Info24),
        };
        var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Top };
        var circle = new Ellipse();
        circle.SetResourceReference(Shape.FillProperty, UiTheme.FillKey(tone));
        g.Children.Add(circle);
        g.Children.Add(new UiIcon { Symbol = symbol, Tone = tone, Size = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        return g;
    }
}
