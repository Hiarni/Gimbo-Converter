using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FilmKonverter.App.Controls;
using FilmKonverter.App.Services;
using FilmKonverter.App.ViewModels;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App;

public partial class MainWindow
{
    /// <summary>Fenster zeigen und eine Seite öffnen (aus Menü oder Hinweis am Infobereich).</summary>
    public void ShowPageFromTray(Type page)
    {
        // Vor dem Laden (Klick kurz nach dem Start) erst danach: sonst versteckte OnLoaded das Fenster wieder bzw. öffnete die Übersicht.
        StartHidden = false;
        WhenReady(() =>
        {
            ShowFromTray();
            ShowPage(page);
        });
    }

    // ---------------- Screenshot-Modus: Karte, Menü und Hinweise am Infobereich ----------------

    private sealed class DemoTrayHost : ITrayHost
    {
        public TrayState Demo { get; init; } = new();
        public TrayState State() => Demo;
        public void Open() { }
        public void Start() { }
        public void PauseResume(bool pause) { }
        public void StopAfterCurrent() { }
        public void Cancel() { }
        public void SetPauseOnUse(bool on) { }
        public void SetAfterRun(AfterRunAction action) { }
        public void SelectProfile(string name) { }
        public void OpenTargetFolder() { }
        public void OpenLog() { }
        public void OpenConvert() { }
        public void Exit() { }
    }

    /// <summary>Bilder der Karte am Infobereich, des Menüs und der Hinweisfenster (dunkel und hell) sowie das Bild,
    /// das in der Windows-Benachrichtigung „Lauf fertig“ steht. Die Benachrichtigung selbst zeichnet Windows.</summary>
    private static async Task ShowcaseTrayAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        const long gb = 1024L * 1024 * 1024;
        var app = AppState.Instance;
        var now = DateTime.Now;
        var running = AppTrayHost.Snapshot(app, TimeSpan.FromHours(1) + TimeSpan.FromMinutes(52)) with { PauseOnUse = true };
        var idle = running with
        {
            Phase = TrayPhase.Ready,
            Slots = [],
            RemainingSeconds = null,
            LastRun = L.T("Fertig · Komprimieren · NVIDIA", "Done · Compressing · NVIDIA"),
            Status = L.T("Alle Dateien bearbeitet. Nächster Start um 22:00 Uhr.", "All files processed. Next start at 22:00."),
            Update = L.T("Neue Version verfügbar: Gimbo 2.6.0", "New version available: Gimbo 2.6.0"),
            CanStart = true,
            CanPause = false,
            CanStop = false,
            CanCancel = false,
            CanSwitchProfile = true,
        };
        var gain = Fmt.Size(83.71 * gb);
        var done = new Notice(NoticeKind.Done, L.T("Lauf fertig", "Run finished"), L.T("NVIDIA · 170 Dateien in 04:41:10", "NVIDIA · 170 files in 04:41:10"))
        {
            Counts = new RunCounts(57, 91, 22, 0, gain),
            Folder = DemoText.T(@"\\NAS\Komprimiert"),
            Time = now,
        };
        var warn = new Notice(NoticeKind.Warning, L.T("Speicher knapp", "Low disk space"),
            L.T(@"Auf \\NAS\Komprimiert sind nur noch 12 GB frei. Der Lauf wartet, bis wieder Platz ist.", @"Only 12 GB left on \\NAS\Compressed. The run waits until there is space again."))
        {
            Folder = DemoText.T(@"\\NAS\Komprimiert"),
            Time = now,
        };
        var error = new Notice(NoticeKind.Error, L.T("Fehler", "Error"), L.T("ffmpeg ist unerwartet beendet worden (Serie A S03E01).", "ffmpeg ended unexpectedly (Series A S03E01)."))
        {
            Counts = new RunCounts(12, 3, 0, 1, Fmt.Size(9.4 * gb)),
            Folder = DemoText.T(@"\\NAS\Komprimiert"),
            Time = now,
        };

        foreach (var light in new[] { false, true })
        {
            ThemeHelper.Apply(light ? Core.Settings.ThemeMode.Light : Core.Settings.ThemeMode.Dark);
            await Task.Delay(400);
            var suffix = light ? "-hell" : "";
            await SaveTrayShotAsync(TrayCard.Build(running, now), Path.Combine(folder, $"21-tray-karte{suffix}.png"), light);
            await SaveTrayShotAsync(TrayCard.Build(idle, now), Path.Combine(folder, $"21-tray-karte-bereit{suffix}.png"), light);
            await SaveTrayShotAsync(await MenuShotAsync(running), Path.Combine(folder, $"22-tray-menue{suffix}.png"), light);
            await SaveTrayShotAsync(await MenuShotAsync(idle), Path.Combine(folder, $"22-tray-menue-bereit{suffix}.png"), light);
            await SaveTrayShotAsync(NoticeCard.Build(done, _ => { }, () => { }), Path.Combine(folder, $"23-hinweis-fertig{suffix}.png"), light);
            await SaveTrayShotAsync(NoticeCard.Build(warn, _ => { }, () => { }), Path.Combine(folder, $"23-hinweis-warnung{suffix}.png"), light);
            await SaveTrayShotAsync(NoticeCard.Build(error, _ => { }, () => { }), Path.Combine(folder, $"23-hinweis-fehler{suffix}.png"), light);
            var counts = new RunCounts(57, 91, 22, 1, gain);
            ToastImages.SavePng(ToastImages.Summary(counts, light), ToastImages.SummaryWidth, ToastImages.SummaryHeight, Path.Combine(folder, $"24-toast-bild{suffix}.png"));
        }
        ThemeHelper.Apply(Core.Settings.ThemeMode.Dark);
        await Task.Delay(200);
    }

    /// <summary>Menü mit geöffnetem Untermenü „Danach: …“ nebeneinander, aus zwei Bildern zusammengesetzt
    /// (ein Menü darf kein Elternelement haben).</summary>
    private static async Task<FrameworkElement> MenuShotAsync(TrayState state)
    {
        const double scale = 1.5;
        var host = new DemoTrayHost { Demo = state };
        var menu = TrayMenu.Build(state, host);
        var after = menu.Items.OfType<MenuItem>().First(i => i.Items.Count > 0 && i.Icon is Wpf.Ui.Controls.SymbolIcon { Symbol: Wpf.Ui.Controls.SymbolRegular.WeatherMoon24 });
        var source = TrayMenu.Build(state, host).Items.OfType<MenuItem>().First(i => i.Icon is Wpf.Ui.Controls.SymbolIcon { Symbol: Wpf.Ui.Controls.SymbolRegular.WeatherMoon24 });
        var sub = new ContextMenu { MinWidth = 200 };
        foreach (var i in source.Items.OfType<MenuItem>().ToList())
        {
            source.Items.Remove(i);
            sub.Items.Add(i);
        }
        var (mainImg, mainSize) = await RenderMenuAsync(menu, scale);
        var y = after.TransformToAncestor(menu).Transform(new Point(0, 0)).Y - VisualTreeHelper.GetDescendantBounds(menu).Top;
        var (subImg, subSize) = await RenderMenuAsync(sub, scale);
        var grid = new Grid();
        grid.Children.Add(new Image { Source = mainImg, Width = mainSize.Width, Height = mainSize.Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        grid.Children.Add(new Image
        {
            Source = subImg, Width = subSize.Width, Height = subSize.Height,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(mainSize.Width - 6, Math.Max(0, y - 4), 0, 0),
        });
        return grid;
    }

    private static async Task<(BitmapSource Image, Size Size)> RenderMenuAsync(ContextMenu m, double scale)
    {
        // Nicht öffnen (kein Popup auf dem Bildschirm): das Menü ohne Elternelement messen, anordnen und abbilden.
        // Der Stil gibt dem Menü einen Rand (Platz für den Schatten im Popup); das Bild nimmt nur das Menü selbst,
        // den Schatten zeichnet SaveTrayShotAsync.
        void Layout()
        {
            m.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            m.Arrange(new Rect(m.DesiredSize));
            m.UpdateLayout();
        }
        Layout();
        await Task.Delay(200);
        Layout();
        var off = VisualTreeHelper.GetOffset(m);
        var size = new Size(m.ActualWidth, m.ActualHeight);
        var full = new RenderTargetBitmap((int)Math.Ceiling((off.X + size.Width) * scale), (int)Math.Ceiling((off.Y + size.Height) * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        full.Render(m);
        var crop = new CroppedBitmap(full, new Int32Rect((int)Math.Round(off.X * scale), (int)Math.Round(off.Y * scale),
            (int)Math.Floor(size.Width * scale), (int)Math.Floor(size.Height * scale)));
        crop.Freeze();
        return (crop, size);
    }

    private static async Task SaveTrayShotAsync(FrameworkElement content, string file, bool light)
    {
        const double scale = 1.5;
        // Hintergrund wie ein Desktop, damit Rand und Schatten der Karte zu sehen sind.
        var backdrop = new LinearGradientBrush(
            light ? Color.FromRgb(0xD5, 0xE4, 0xF4) : Color.FromRgb(0x14, 0x22, 0x3A),
            light ? Color.FromRgb(0xEC, 0xE2, 0xF3) : Color.FromRgb(0x25, 0x1A, 0x33), 35);
        FrameworkElement inner = TrayUi.Shadowed(content);
        var host = new Border { Background = backdrop, Padding = new Thickness(14), Child = inner };
        void Layout()
        {
            host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            host.Arrange(new Rect(host.DesiredSize));
            host.UpdateLayout();
        }
        Layout();
        await Task.Delay(250);
        if (content.Tag is Action place)
        {
            place();
            Layout();
        }
        await Task.Delay(150);
        Layout();
        var w = host.ActualWidth;
        var h = host.ActualHeight;
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(file);
        enc.Save(fs);
    }
}
