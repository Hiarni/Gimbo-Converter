using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App;

public sealed class CompareWindow : Window
{
    private readonly FfmpegTools _tools;
    private readonly string _source;
    private readonly string _clip;
    private readonly double _clipStart;
    private readonly double _clipLength;
    private readonly string _clipName;

    private readonly Image _under = new() { Stretch = Stretch.Uniform };
    private readonly Image _over = new() { Stretch = Stretch.Uniform };
    private readonly Grid _stage = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
    private readonly Border _line = new() { Width = 2, Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, Opacity = 0.9 };
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Slider _time = new() { Width = 260, Minimum = 0, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
    private readonly TextBlock _timeText = new() { Margin = new Thickness(10, 0, 0, 0), MinWidth = 64, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Consolas") };
    private readonly TextBlock _status = new() { Margin = new Thickness(16, 3, 0, 3), VerticalAlignment = VerticalAlignment.Center };
    private readonly Wpf.Ui.Controls.ToggleSwitch _oneToOne = new() { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = L.T("Originalgröße 1:1", "Actual size 1:1") } };
    private double _split = 0.5;
    private int _w, _h;
    private CancellationTokenSource? _cts;
    private readonly string _id = Guid.NewGuid().ToString("N")[..8];

    public CompareWindow(FfmpegTools tools, string source, string clip, double clipStart, double clipLength)
    {
        _tools = tools;
        _source = source;
        _clip = clip;
        _clipStart = clipStart;
        _clipLength = Math.Max(1, clipLength);
        _clipName = Path.GetFileNameWithoutExtension(clip);
        Title = L.T($"Bildvergleich · Original ↔ {_clipName}", $"Picture comparison · original ↔ {_clipName}");
        Width = 1280;
        Height = 820;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "ApplicationBackgroundBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");

        // Ganz am Ende des Ausschnitts gibt es kein Bild mehr (der letzte Frame endet davor): einen halben Takt Abstand halten.
        _time.Maximum = Math.Max(0, _clipLength - 0.5);
        _time.Value = _clipLength / 2;
        _time.SmallChange = 1;
        _time.LargeChange = 5;

        Controls.UiTheme.Ensure();
        _status.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        _timeText.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");

        // Kopf: Symbol, Titel, was links und rechts zu sehen ist
        var head = new DockPanel { Margin = new Thickness(20, 16, 20, 12) };
        var badge = new Controls.UiIconBadge { Size = 40, Square = true, Symbol = Wpf.Ui.Controls.SymbolRegular.ImageMultiple24, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(badge, Dock.Left);
        head.Children.Add(badge);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = L.T("Bildvergleich", "Picture comparison"), FontSize = 18, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        titles.Children.Add(title);
        var sides = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        sides.Children.Add(new Controls.UiChip { Text = L.T("links: Original", "left: original"), Tone = Controls.UiTone.Neutral });
        var arrow = new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.ArrowSwap24, FontSize = 14, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        arrow.SetResourceReference(Control.ForegroundProperty, "TextFillColorTertiaryBrush");
        sides.Children.Add(arrow);
        sides.Children.Add(new Controls.UiChip { Text = L.T($"rechts: {_clipName}", $"right: {_clipName}"), Tone = Controls.UiTone.Accent });
        titles.Children.Add(sides);
        head.Children.Add(titles);

        // Bedienleiste als Karte: Stelle im Ausschnitt, Bild laden, 1:1, Status
        var bar = new WrapPanel();
        var label = new TextBlock { Text = L.T("Stelle im Ausschnitt", "Position in the clip"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var load = new Wpf.Ui.Controls.Button
        {
            Content = L.T("Bild laden", "Load frame"),
            Icon = new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.Image24 },
            Appearance = Wpf.Ui.Controls.ControlAppearance.Primary,
            Margin = new Thickness(14, 0, 0, 0),
            ToolTip = L.T("Beide Bilder an dieser Stelle laden (auch mit den Pfeiltasten ← →)", "Load both frames at this position (also with the arrow keys ← →)"),
        };
        load.Click += async (_, _) => await LoadAsync();
        _oneToOne.ToolTip = L.T("Bildpunkte 1:1 statt eingepasst; zum Verschieben scrollen", "Pixels 1:1 instead of fitted; scroll to move");
        foreach (var e in new FrameworkElement[] { label, _time, _timeText, load, _oneToOne }) { e.Margin = new Thickness(e.Margin.Left, 3, e.Margin.Right, 3); bar.Children.Add(e); }
        bar.Children.Add(_status);
        var barCard = new Border { Margin = new Thickness(16, 0, 16, 10), Padding = new Thickness(16, 10, 16, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = bar };
        barCard.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        barCard.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        _time.ValueChanged += (_, _) => _timeText.Text = Fmt.Time(_clipStart + _time.Value);
        _timeText.Text = Fmt.Time(_clipStart + _time.Value);

        var hintIcon = new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.Info24, FontSize = 14, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Top };
        hintIcon.SetResourceReference(Control.ForegroundProperty, Controls.UiTheme.Key(Controls.UiTone.Info));
        var hintText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Text = L.T("Die Trennlinie folgt der Maus. Am besten dunkle Flächen, Gesichter und feine Strukturen ansehen. Pfeiltasten: eine Sekunde vor oder zurück.",
                       "The dividing line follows the mouse. Best look at dark areas, faces and fine textures. Arrow keys: one second forward or back."),
        };
        hintText.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var hint = new DockPanel { Margin = new Thickness(20, 0, 20, 10) };
        DockPanel.SetDock(hintIcon, Dock.Left);
        hint.Children.Add(hintIcon);
        hint.Children.Add(hintText);

        _stage.Children.Add(_under);
        _stage.Children.Add(_over);
        _stage.Children.Add(_line);
        _stage.Children.Add(Label(L.T("Original", "Original"), HorizontalAlignment.Left));
        _stage.Children.Add(Label(_clipName, HorizontalAlignment.Right));
        _stage.MouseMove += (_, e) => { var x = e.GetPosition(_stage).X; if (_stage.ActualWidth > 0) { _split = Math.Clamp(x / _stage.ActualWidth, 0, 1); UpdateClip(); } };
        _stage.SizeChanged += (_, _) => UpdateClip();
        _scroll.Content = _stage;
        _oneToOne.Checked += (_, _) => ApplyZoom();
        _oneToOne.Unchecked += (_, _) => ApplyZoom();

        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(barCard, Dock.Top);
        DockPanel.SetDock(hint, Dock.Top);
        root.Children.Add(head);
        root.Children.Add(barCard);
        root.Children.Add(hint);
        root.Children.Add(new Border { Margin = new Thickness(16, 0, 16, 16), Background = Brushes.Black, CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = _scroll });
        Content = root;

        Loaded += async (_, _) => await LoadAsync();
        Closed += (_, _) => { try { _cts?.Cancel(); } catch (ObjectDisposedException) { } };
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key is not (Key.Right or Key.Left)) return;
            e.Handled = true;
            _time.Value = Math.Clamp(_time.Value + (e.Key == Key.Right ? 1 : -1), 0, _time.Maximum);
            await LoadAsync();
        };
        Closed += (_, _) =>
        {
            try { Directory.Delete(Path.Combine(Path.GetTempPath(), "GimboKonverter", "Vergleich", _id), true); } catch { }
        };
    }

    private static Border Label(string text, HorizontalAlignment side) => new()
    {
        HorizontalAlignment = side,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(12),
        Padding = new Thickness(10, 4, 10, 5),
        CornerRadius = new CornerRadius(12),
        Background = new SolidColorBrush(Color.FromArgb(0xB8, 0, 0, 0)),
        IsHitTestVisible = false,
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold },
    };

    private void ApplyZoom()
    {
        var oneToOne = _oneToOne.IsChecked == true;
        foreach (var img in new[] { _under, _over })
        {
            img.Stretch = oneToOne ? Stretch.None : Stretch.Uniform;
            RenderOptions.SetBitmapScalingMode(img, oneToOne ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        }
        _scroll.HorizontalScrollBarVisibility = oneToOne ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        _scroll.VerticalScrollBarVisibility = oneToOne ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }

    private void UpdateClip()
    {
        var w = _over.ActualWidth;
        var h = _over.ActualHeight;
        if (w <= 0 || h <= 0) return;
        var x = w * _split;
        _over.Clip = new RectangleGeometry(new Rect(x, 0, Math.Max(0, w - x), h));
        _line.Margin = new Thickness(Math.Max(0, x - 1), 0, 0, 0);
        _line.Height = h;
        _line.VerticalAlignment = VerticalAlignment.Top;
    }

    private Task _loading = Task.CompletedTask;
    private int _loadNo;

    /// <summary>
    /// Lädt die Bilder zur gewählten Zeit. Ein noch laufender Ladevorgang (schnelle Pfeiltasten) wird abgebrochen und
    /// abgewartet, bevor der neue beginnt; jeder schreibt in eigene Dateien, damit sich zwei ffmpeg nie dieselbe teilen.
    /// </summary>
    private async Task LoadAsync()
    {
        _cts?.Cancel();
        var cts = new CancellationTokenSource();
        _cts = cts;
        var ct = cts.Token;
        var previous = _loading;
        var done = new TaskCompletionSource();
        _loading = done.Task;
        _status.Text = L.T("Lade Bilder …", "Loading frames …");
        string? a = null, b = null;
        try
        {
            await previous;
            ct.ThrowIfCancellationRequested();
            if (_w == 0)
            {
                var info = await _tools.ProbeAsync(_clip, ct);
                var v = info?.Video;
                _w = v is null ? 0 : v.DisplayWidth;
                _h = v is null ? 0 : v.DisplayHeight;
                // Der fertige Ausschnitt kann kürzer sein als geplant (Quelle endet früher): den Regler auf seine echte Länge kürzen.
                if (info?.DurationSeconds is > 0 and var real && real - 0.5 < _time.Maximum) _time.Maximum = Math.Max(0, real - 0.5);
            }
            var dir = Path.Combine(Path.GetTempPath(), "GimboKonverter", "Vergleich", _id);
            Directory.CreateDirectory(dir);
            var t = _time.Value;
            var no = ++_loadNo;
            a = Path.Combine(dir, $"original-{no}.png");
            b = Path.Combine(dir, $"clip-{no}.png");
            var okA = await QualityCheck.ExtractFrameAsync(_tools, _source, _clipStart + t, _w, _h, a, ct);
            var okB = await QualityCheck.ExtractFrameAsync(_tools, _clip, t, _w, _h, b, ct);
            ct.ThrowIfCancellationRequested();
            if (!okA || !okB) { _status.Text = L.T("Bild konnte nicht gelesen werden.", "Frame could not be read."); return; }
            _under.Source = Load(a);
            _over.Source = Load(b);
            _status.Text = L.T($"{Fmt.Time(_clipStart + t)} in der Quelle · {_w}x{_h}", $"{Fmt.Time(_clipStart + t)} in the source · {_w}x{_h}");
            UpdateLayout();
            UpdateClip();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) _status.Text = ex.Message;
        }
        finally
        {
            // Bilder sind mit OnLoad vollständig im Speicher: die Dateien werden nicht mehr gebraucht.
            foreach (var f in new[] { a, b })
                if (f is not null) try { File.Delete(f); } catch { }
            if (_cts == cts) _cts = null;
            cts.Dispose();
            done.TrySetResult();
        }
    }

    private static BitmapImage Load(string file)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        img.UriSource = new Uri(file);
        img.EndInit();
        img.Freeze();
        return img;
    }
}
