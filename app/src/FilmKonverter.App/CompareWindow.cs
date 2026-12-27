using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FilmKonverter.App.Controls;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App;

/// <summary>Ein Ausschnitt zum Vergleichen: Name (z. B. „CQ 27“), Datei, gemessene Ähnlichkeit.</summary>
public sealed record CompareClip(string Name, string File, string Ssim)
{
    public override string ToString() => Name;
}

public sealed class CompareWindow : Window
{
    private readonly FfmpegTools _tools;
    private readonly string _source;
    private readonly double _clipStart;
    private CompareClip _clip;

    private readonly Image _under = new() { Stretch = Stretch.Uniform };
    private readonly Image _over = new() { Stretch = Stretch.Uniform };
    private readonly Grid _stage = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, Visibility = Visibility.Hidden };
    private readonly Border _line = new() { Width = 2, Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, Opacity = 0.9 };
    private readonly Border _grip = new() { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Slider _time = new() { Width = 260, Minimum = 0, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
    private readonly TextBlock _timeText = TrayUi.Styled("", "Num", 13);
    private readonly TextBlock _status = TrayUi.Text("", 12.5, "Text2");
    private readonly TextBlock _title = TrayUi.Styled("", "H2", 18);
    private readonly TextBlock _ssim = TrayUi.Styled("", "Num", 13);
    private readonly TextBlock _right = new() { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 12 };
    private readonly Wpf.Ui.Controls.ToggleSwitch _oneToOne = new() { VerticalAlignment = VerticalAlignment.Center, Content = L.T("Originalgröße 1:1", "Actual size 1:1") };
    private double _split = 0.5;
    private int _w, _h;
    private CancellationTokenSource? _cts;
    private readonly string _id = Guid.NewGuid().ToString("N")[..8];

    public CompareWindow(FfmpegTools tools, string source, string clip, double clipStart, double clipLength)
        : this(tools, source, [new CompareClip(Path.GetFileNameWithoutExtension(clip), clip, "")], 0, clipStart, clipLength)
    {
    }

    public CompareWindow(FfmpegTools tools, string source, IReadOnlyList<CompareClip> clips, int selected, double clipStart, double clipLength)
    {
        _tools = tools;
        _source = source;
        _clip = clips[selected];
        _clipStart = clipStart;
        clipLength = Math.Max(1, clipLength);
        Width = 1280;
        Height = 820;
        MinWidth = 760;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        FontSize = 13;
        SetResourceReference(BackgroundProperty, "Bg1");
        SetResourceReference(ForegroundProperty, "Text1");
        SetResourceReference(FontFamilyProperty, "UiFont");
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 58, CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0, 0, 0, 1), ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false });

        // Ganz am Ende des Ausschnitts gibt es kein Bild mehr (der letzte Frame endet davor): einen halben Takt Abstand halten.
        _time.Maximum = Math.Max(0, clipLength - 0.5);
        _time.Value = clipLength / 2;
        _time.SmallChange = 1;
        _time.LargeChange = 5;

        var head = TrayUi.Columns(TrayUi.Star, GridLength.Auto, GridLength.Auto);
        head.Margin = new Thickness(20, 12, 6, 12);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(TrayUi.Styled(L.T("BILDVERGLEICH", "PICTURE COMPARISON"), "Caps"));
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        titles.Children.Add(_title);
        head.Children.Add(titles);
        if (clips.Count > 1)
        {
            var list = new ListBox { ItemsSource = clips, SelectedIndex = selected, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 0) };
            list.SetResourceReference(StyleProperty, "SegmentList");
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(list, true);
            System.Windows.Automation.AutomationProperties.SetName(list, L.T("Ausschnitt", "Clip"));
            list.SelectionChanged += async (_, _) =>
            {
                if (list.SelectedItem is not CompareClip c || c == _clip) return;
                _clip = c;
                _w = 0;
                ShowNames();
                await LoadAsync();
            };
            head.Children.Add(TrayUi.At(list, 1));
        }
        var caption = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        Button Cap(string glyph, string name, string style, Action click)
        {
            var b = new Button { Content = glyph, ToolTip = name };
            b.SetResourceReference(StyleProperty, style);
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => click();
            caption.Children.Add(b);
            return b;
        }
        Cap("\uE921", L.T("Minimieren", "Minimize"), "Caption", () => WindowState = WindowState.Minimized);
        var max = Cap("\uE922", L.T("Maximieren", "Maximize"), "Caption", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        Cap("\uE8BB", L.T("Schließen", "Close"), "CaptionClose", Close);
        head.Children.Add(TrayUi.At(caption, 2));

        var load = new Wpf.Ui.Controls.Button
        {
            Content = L.T("Bild laden", "Load frame"),
            Icon = new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.Image24 },
            Appearance = Wpf.Ui.Controls.ControlAppearance.Primary,
            ToolTip = L.T("Beide Bilder an dieser Stelle laden (auch mit den Pfeiltasten ← →)", "Load both frames at this position (also with the arrow keys ← →)"),
        };
        load.Click += async (_, _) => await LoadAsync();
        _oneToOne.ToolTip = L.T("Bildpunkte 1:1 statt eingepasst; zum Verschieben scrollen", "Pixels 1:1 instead of fitted; scroll to move");
        var bar = new WrapPanel();
        foreach (var e in new FrameworkElement[] { TrayUi.Text(L.T("Stelle im Ausschnitt", "Position in the clip"), 12.5, "Text2"), _time, _timeText, load, _oneToOne, _status })
        {
            e.Margin = new Thickness(0, 4, 14, 4);
            bar.Children.Add(e);
        }
        var foot = TrayUi.Columns(TrayUi.Star, GridLength.Auto);
        foot.Margin = new Thickness(20, 10, 20, 12);
        var left = new StackPanel();
        left.Children.Add(bar);
        var hint = TrayUi.Styled(L.T("Die Trennlinie folgt der Maus. Am besten dunkle Flächen, Gesichter und feine Strukturen ansehen. Pfeiltasten: eine Sekunde vor oder zurück.",
            "The dividing line follows the mouse. Best look at dark areas, faces and fine textures. Arrow keys: one second forward or back."), "Faint");
        hint.Margin = new Thickness(0, 4, 0, 0);
        left.Children.Add(hint);
        foot.Children.Add(left);
        _ssim.Margin = new Thickness(16, 0, 0, 0);
        foot.Children.Add(TrayUi.At(_ssim, 1));
        _time.ValueChanged += (_, _) => _timeText.Text = Fmt.Time(_clipStart + _time.Value);
        _timeText.Text = Fmt.Time(_clipStart + _time.Value);

        _grip.SetResourceReference(Border.BackgroundProperty, "GoFill");
        var arrows = new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.ArrowSwap24, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        arrows.SetResourceReference(Control.ForegroundProperty, "GoText");
        _grip.Child = arrows;
        _stage.Children.Add(_under);
        _stage.Children.Add(_over);
        _stage.Children.Add(_line);
        _stage.Children.Add(_grip);
        _stage.Children.Add(Label(new TextBlock { Text = "ORIGINAL", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 12 }, HorizontalAlignment.Left));
        _stage.Children.Add(Label(_right, HorizontalAlignment.Right));
        _stage.MouseMove += (_, e) => { var x = e.GetPosition(_stage).X; if (_stage.ActualWidth > 0) { _split = Math.Clamp(x / _stage.ActualWidth, 0, 1); UpdateClip(); } };
        _stage.SizeChanged += (_, _) => UpdateClip();
        _scroll.Content = _stage;
        _oneToOne.Checked += (_, _) => ApplyZoom();
        _oneToOne.Unchecked += (_, _) => ApplyZoom();

        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(head);
        root.Children.Add(foot);
        root.Children.Add(new Border { Background = Brushes.Black, ClipToBounds = true, Child = _scroll });
        Content = root;
        // Mit eigener Titelleiste ragt das maximierte Fenster über den Bildschirmrand: Rand ausgleichen.
        StateChanged += (_, _) =>
        {
            root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
            max.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        };
        ShowNames();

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

    private void ShowNames()
    {
        Title = L.T($"Bildvergleich · Original ↔ {_clip.Name}", $"Picture comparison · original ↔ {_clip.Name}");
        _title.Text = $"Original ↔ {_clip.Name}";
        _right.Text = _clip.Name;
        _ssim.Text = _clip.Ssim.Length > 0 ? "SSIM " + _clip.Ssim : "";
    }

    private static Border Label(TextBlock text, HorizontalAlignment side) => new()
    {
        HorizontalAlignment = side,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(14),
        Padding = new Thickness(10, 4, 10, 5),
        CornerRadius = new CornerRadius(12),
        Background = new SolidColorBrush(Color.FromArgb(0xA8, 0, 0, 0)),
        IsHitTestVisible = false,
        Child = text,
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
        _grip.Margin = new Thickness(Math.Clamp(x - 16, 0, Math.Max(0, w - 32)), 0, 0, 0);
        _line.VerticalAlignment = VerticalAlignment.Top;
    }

    private Task _loading = Task.CompletedTask;
    private int _loadNo;

    /// <summary>Lädt die Bilder zur gewählten Zeit; ein laufender Ladevorgang wird erst abgebrochen und abgewartet, jeder schreibt in eigene Dateien.</summary>
    private async Task LoadAsync()
    {
        _cts?.Cancel();
        var cts = new CancellationTokenSource();
        _cts = cts;
        var ct = cts.Token;
        var clip = _clip.File;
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
                var info = await _tools.ProbeAsync(clip, ct);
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
            var okB = await QualityCheck.ExtractFrameAsync(_tools, clip, t, _w, _h, b, ct);
            ct.ThrowIfCancellationRequested();
            if (!okA || !okB) { _status.Text = L.T("Bild konnte nicht gelesen werden.", "Frame could not be read."); return; }
            _under.Source = Load(a);
            _over.Source = Load(b);
            _stage.Visibility = Visibility.Visible;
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
