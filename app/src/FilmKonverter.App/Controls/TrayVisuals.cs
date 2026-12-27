using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using FilmKonverter.App.Services;
using FilmKonverter.Core.Util;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using Image = System.Windows.Controls.Image;
using TextBlock = System.Windows.Controls.TextBlock;

namespace FilmKonverter.App.Controls;

/// <summary>Bausteine für Karte, Hinweise und Menü am Infobereich.</summary>
internal static class TrayUi
{
    public const double CardWidth = 366;

    public static TextBlock Text(string text, double size = 13, string brush = "Text1", FontWeight? weight = null, bool wrap = false)
    {
        var t = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    /// <summary>Text in einem Stil aus Styles.xaml („Caps“, „Num“, „H2“, „Muted“, „Faint“).</summary>
    public static TextBlock Styled(string text, string style, double size = 0)
    {
        var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(FrameworkElement.StyleProperty, style);
        if (size > 0) t.FontSize = size;
        return t;
    }

    public static Grid Columns(params GridLength[] widths)
    {
        var g = new Grid();
        foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        return g;
    }

    public static T At<T>(T element, int column) where T : UIElement
    {
        Grid.SetColumn(element, column);
        return element;
    }

    public static readonly GridLength Star = new(1, GridUnitType.Star);

    /// <summary>Kopf jeder Karte: Symbol, Name, rechts beliebige Teile.</summary>
    public static Grid Head(params UIElement[] right)
    {
        var head = Columns([GridLength.Auto, Star, .. right.Select(_ => GridLength.Auto)]);
        head.Children.Add(AppIcon(24));
        var name = Text(App.Title, 15, weight: FontWeights.SemiBold);
        name.Margin = new Thickness(10, 0, 10, 0);
        head.Children.Add(At(name, 1));
        for (var i = 0; i < right.Length; i++) head.Children.Add(At(right[i], i + 2));
        return head;
    }

    public static Border StatusPill(string text, UiTone tone)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new UiDot { Tone = tone, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        var t = Text(text, 12, "Text2");
        t.MaxWidth = 150;
        row.Children.Add(t);
        var b = new Border { Child = row };
        b.SetResourceReference(FrameworkElement.StyleProperty, "Pill");
        b.Margin = new Thickness(0);
        return b;
    }

    public static ProgressBar Bar(double percent, bool indeterminate = false, double height = 6)
    {
        var b = new ProgressBar { Height = height, Value = indeterminate || double.IsNaN(percent) ? 0 : Math.Clamp(percent, 0, 100) };
        b.SetResourceReference(Control.ForegroundProperty, UiTheme.Key(UiTone.Info));
        return b;
    }

    /// <summary>Gestapelter Balken: komprimiert, schon in Ordnung, übersprungen, Fehler.</summary>
    public static Grid StackBar(RunCounts c, double height = 6)
    {
        var g = new Grid { Height = height };
        var parts = Segments(c).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(parts[i].Count, GridUnitType.Star), MinWidth = 5 });
            var seg = new Border { CornerRadius = new CornerRadius(height / 2), Margin = new Thickness(0, 0, i == parts.Count - 1 ? 0 : 3, 0) };
            seg.SetResourceReference(Border.BackgroundProperty, UiTheme.Key(parts[i].Tone));
            g.Children.Add(At(seg, i));
        }
        return g;
    }

    /// <summary>Teile des Balkens: Anzahl, Farbton (Bedeutung wie überall) und Beschriftung.</summary>
    public static IEnumerable<(int Count, UiTone Tone, string Label)> Segments(RunCounts c)
    {
        if (c.Compressed > 0) yield return (c.Compressed, UiTone.Ok, c.Compress ? L.T("komprimiert", "compressed") : L.T("erledigt", "done"));
        if (c.Ok > 0) yield return (c.Ok, UiTone.Neutral, L.T("schon gut", "already fine"));
        if (c.Skipped > 0) yield return (c.Skipped, UiTone.Warn, L.T("übersprungen", "skipped"));
        if (c.Errors > 0) yield return (c.Errors, UiTone.Error, c.Errors == 1 ? L.T("Fehler", "error") : L.T("Fehler", "errors"));
    }

    /// <summary>Knopfreihe über die ganze Breite.</summary>
    public static UIElement ButtonRow(IReadOnlyList<(string Label, SymbolRegular? Icon, bool Primary, bool Enabled, Action Click)> buttons)
    {
        var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = buttons.Count, Margin = new Thickness(-5, 14, -5, 0) };
        foreach (var (label, icon, primary, enabled, click) in buttons)
        {
            var b = new Button
            {
                Content = label,
                Appearance = primary ? ControlAppearance.Primary : ControlAppearance.Secondary,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(5, 0, 5, 0),
                IsEnabled = enabled,
                Focusable = false,
            };
            if (icon is { } i) b.Icon = new SymbolIcon { Symbol = i };
            b.Click += (_, _) => click();
            row.Children.Add(b);
        }
        return row;
    }

    /// <summary>Das Infobereich-Symbol (Tray.ico) in der passenden Größe aus der ICO-Datei, nicht ein verkleinertes großes Bild.</summary>
    public static Image AppIcon(double size)
    {
        var img = new Image { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        try
        {
            var scale = Application.Current?.MainWindow is { } w ? VisualTreeHelper.GetDpi(w).DpiScaleX : 1.0;
            img.Source = SymbolFrame(size * scale);
        }
        catch
        {
        }
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    private static BitmapFrame[]? _symbolFrames;

    private static BitmapSource? SymbolFrame(double pixels)
    {
        _symbolFrames ??= BitmapDecoder.Create(new Uri("pack://application:,,,/GimboKonverter;component/Assets/Tray.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderBy(f => f.PixelWidth).ToArray();
        return _symbolFrames.FirstOrDefault(f => f.PixelWidth >= Math.Round(pixels)) ?? _symbolFrames.LastOrDefault();
    }

    public static Border Surface(UIElement content)
    {
        var card = new Border { Width = CardWidth, Padding = new Thickness(18), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Child = content };
        card.SetResourceReference(Border.BackgroundProperty, "Bg1");
        card.SetResourceReference(Border.BorderBrushProperty, "Stroke2");
        card.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");
        return card;
    }

    /// <summary>Rand mit Schatten um eine Karte (das Fenster ist durchsichtig, der Schatten liegt im Rand).</summary>
    public static Border Shadowed(FrameworkElement card) => new()
    {
        Padding = new Thickness(ShadowMargin),
        Background = Brushes.Transparent,
        Child = new Border
        {
            Child = card,
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = Design.IsLight ? 0.22 : 0.5, Color = Colors.Black },
        },
    };

    public const double ShadowMargin = 18;
}

/// <summary>Karte beim Linksklick auf das Symbol im Infobereich.</summary>
internal static class TrayCard
{
    /// <param name="act">Knopf gedrückt: die Karte schließen und die Aktion ausführen; null ohne Funktion (Bilder)</param>
    public static Border Build(TrayState s, DateTime now, ITrayHost? host = null, Action<Action>? act = null)
    {
        void Do(Action a) { if (act is not null) act(a); }
        var root = new StackPanel();
        root.Children.Add(TrayUi.Head(TrayUi.StatusPill(s.PhaseText, s.Phase switch
        {
            TrayPhase.Paused => UiTone.Warn,
            TrayPhase.Running => UiTone.Ok,
            TrayPhase.Ready => UiTone.Neutral,
            _ => UiTone.Info,
        })));

        if (s.Active)
        {
            var sum = TrayUi.Columns(GridLength.Auto, TrayUi.Star);
            var percent = double.IsNaN(s.ListPercent) ? 0 : Math.Clamp(s.ListPercent, 0, 100);
            var ring = new Grid { Width = 92, Height = 92 };
            ring.Children.Add(new RingGauge { Value = percent, Thickness = 7 });
            var pct = TrayUi.Styled(Math.Floor(percent).ToString("0", L.Culture) + "\u00A0%", "Num", 19);
            pct.HorizontalAlignment = HorizontalAlignment.Center;
            ring.Children.Add(pct);
            sum.Children.Add(ring);
            var lines = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(TrayUi.Text(s.FilesText, 13, weight: FontWeights.SemiBold, wrap: true));
            var rest = s.RemainingText(now);
            if (s.Phase == TrayPhase.Paused) rest = s.AutoPaused ? L.T("geht von selbst weiter, wenn der PC frei ist", "continues on its own when the PC is free") : L.T("angehalten", "on hold");
            else if (rest.Length == 0 && s.Slots.Count == 0 && s.Status.Length > 0) rest = s.Status;
            foreach (var part in rest.Split(" · ", StringSplitOptions.RemoveEmptyEntries).Take(3))
            {
                var r = TrayUi.Text(part, 12.5, "Text2", wrap: true);
                r.MaxHeight = 36;
                r.Margin = new Thickness(0, 3, 0, 0);
                lines.Children.Add(r);
            }
            sum.Children.Add(TrayUi.At(lines, 1));
            var box = new Border { Child = sum, Margin = new Thickness(0, 14, 0, 0) };
            box.SetResourceReference(FrameworkElement.StyleProperty, "Inset");
            box.SetResourceReference(Border.BackgroundProperty, "Bg2");
            root.Children.Add(box);

            if (s.Slots.Count > 0)
            {
                Caps(root, L.T("IN ARBEIT", "IN PROGRESS"));
                foreach (var slot in s.Slots) root.Children.Add(SlotRow(slot));
            }
        }
        else
        {
            void Line(string text, bool strong = false)
            {
                if (text.Length == 0) return;
                var t = strong ? TrayUi.Text(text, 13, weight: FontWeights.SemiBold) : TrayUi.Text(text, 12.5, "Text2", wrap: true);
                if (!strong) t.MaxHeight = 52;
                t.Margin = new Thickness(0, root.Children.Count == 1 ? 14 : 4, 0, 0);
                root.Children.Add(t);
            }
            Line(s.Profile.Length > 0 ? L.T("Profil ", "Profile ") + s.Profile : "", strong: true);
            Line(s.LastRun.Length > 0 ? L.T("Letzter Lauf: ", "Last run: ") + s.LastRun : "");
            Line(s.Status);
        }

        var c = s.Counts;
        if (c.Compressed + c.Skipped + c.Errors > 0 || c.HasGain)
        {
            Caps(root, s.Active ? L.T("DIESER LAUF", "THIS RUN") : L.T("LETZTER LAUF", "LAST RUN"));
            void Row(UiTone tone, string label, string value)
            {
                var row = TrayUi.Columns(GridLength.Auto, TrayUi.Star, GridLength.Auto);
                row.Margin = new Thickness(0, 6, 0, 0);
                row.Children.Add(new UiDot { Tone = tone, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(TrayUi.At(TrayUi.Text(label, 12.5, "Text2"), 1));
                row.Children.Add(TrayUi.At(TrayUi.Styled(value, "Num", 13), 2));
                root.Children.Add(row);
            }
            string N(int x) => x.ToString("N0", L.Culture);
            Row(UiTone.Ok, c.Compress ? L.T("Komprimiert", "Compressed") : L.T("Erledigt", "Done"), N(c.Compressed));
            if (c.HasGain) Row(UiTone.Info, L.T("Gewonnen", "Saved"), c.Gain);
            if (c.Skipped > 0) Row(UiTone.Warn, L.T("Übersprungen", "Skipped"), N(c.Skipped));
            if (c.Errors > 0) Row(UiTone.Error, L.T("Fehler", "Errors"), N(c.Errors));
        }

        Note(root, s.OtherWork, UiTone.Info);
        Note(root, s.Update, UiTone.Info);

        List<(string, SymbolRegular?, bool, bool, Action)> buttons =
        [
            (L.T("Öffnen", "Open"), SymbolRegular.Open24, false, true, () => Do(() => host?.Open())),
        ];
        if (!s.Active) buttons.Add((L.T("Starten", "Start"), SymbolRegular.Play24, true, s.CanStart, () => Do(() => host?.Start())));
        else
        {
            var paused = s.Phase == TrayPhase.Paused;
            buttons.Add((paused ? L.T("Fortsetzen", "Resume") : "Pause", paused ? SymbolRegular.Play24 : SymbolRegular.Pause24, true, s.CanPause, () => Do(() => host?.PauseResume(!paused))));
        }
        root.Children.Add(TrayUi.ButtonRow(buttons));
        return TrayUi.Surface(root);
    }

    private static void Caps(Panel root, string text)
    {
        var t = TrayUi.Styled(text, "Caps");
        t.Margin = new Thickness(0, 14, 0, 2);
        root.Children.Add(t);
    }

    private static void Note(Panel root, string text, UiTone tone)
    {
        if (text.Length == 0) return;
        var row = TrayUi.Columns(GridLength.Auto, TrayUi.Star);
        row.Margin = new Thickness(0, 12, 0, 0);
        row.Children.Add(new UiDot { Tone = tone, Margin = new Thickness(0, 6, 9, 0), VerticalAlignment = VerticalAlignment.Top });
        row.Children.Add(TrayUi.At(TrayUi.Text(text, 12.5, wrap: true), 1));
        root.Children.Add(row);
    }

    private static UIElement SlotRow(TraySlot slot)
    {
        var box = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
        var top = TrayUi.Columns(TrayUi.Star, GridLength.Auto);
        var name = TrayUi.Text(FileTitle.Pretty(slot.File), 13);
        name.ToolTip = Path.GetFileName(slot.File);
        top.Children.Add(name);
        var pct = TrayUi.Styled(slot.PercentText, "Num", 13);
        pct.Margin = new Thickness(10, 0, 0, 0);
        top.Children.Add(TrayUi.At(pct, 1));
        box.Children.Add(top);
        var bar = TrayUi.Bar(slot.Percent, slot.Indeterminate);
        bar.Margin = new Thickness(0, 5, 0, 5);
        box.Children.Add(bar);
        if (slot.Detail is { Length: > 0 } detail) box.Children.Add(TrayUi.Styled(detail, "Faint"));
        return box;
    }
}
