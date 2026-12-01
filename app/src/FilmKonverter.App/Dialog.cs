using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App;

public enum DialogKind
{
    Info,
    Question,
    Warning,
}

/// <summary>
/// Rückfragen und Hinweise statt der System-MessageBox: deren Knöpfe (Ja/Nein, Abbrechen) folgen der Windows-Sprache statt der
/// eingestellten App-Sprache, und sie bleibt bei dunkler App hell. Modal und synchron wie MessageBox.Show, Texte kommen schon
/// übersetzt (L.T), die Knöpfe übersetzt der Dialog selbst.
/// </summary>
internal static class Dialog
{
    /// <summary>Ja/Nein. <paramref name="defaultNo"/>: Enter wählt „Nein“ (für Löschen und Ähnliches).</summary>
    public static bool Ask(string text, DialogKind kind = DialogKind.Question, bool defaultNo = false) =>
        Show(text, kind, L.T("Ja", "Yes"), L.T("Nein", "No"), defaultNo);

    /// <summary>OK/Abbrechen, Enter wählt OK.</summary>
    public static bool OkCancel(string text, DialogKind kind = DialogKind.Info) =>
        Show(text, kind, "OK", L.T("Abbrechen", "Cancel"), false);

    /// <summary>Nur ein Hinweis mit OK.</summary>
    public static void Info(string text, DialogKind kind = DialogKind.Info) => Show(text, kind, "OK", null, false);

    private static bool Show(string text, DialogKind kind, string yes, string? no, bool defaultNo)
    {
        var window = new DialogWindow(text, kind, yes, no, defaultNo);
        if (FindOwner() is { } owner)
        {
            // Während des Schließens (Rückfrage beim Beenden) ist das Hauptfenster noch gültig; scheitert es doch, ohne Besitzer.
            try { window.Owner = owner; } catch (InvalidOperationException) { }
        }
        window.WindowStartupLocation = window.Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        window.ShowInTaskbar = window.Owner is null;
        return window.ShowDialog() == true;
    }

    private static Window? FindOwner()
    {
        if (Application.Current is not { } app) return null;
        return app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible && w is not DialogWindow)
               ?? (app.MainWindow is { IsVisible: true } main ? main : null);
    }
}

internal sealed class DialogWindow : Window
{
    private readonly System.Windows.Controls.Button _default;

    public DialogWindow(string text, DialogKind kind, string yes, string? no, bool defaultNo)
    {
        Title = App.Title;
        Icon = Application.Current?.MainWindow?.Icon;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        MinWidth = 380;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "ApplicationBackgroundBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");

        var symbol = new Wpf.Ui.Controls.SymbolIcon
        {
            Symbol = kind switch
            {
                DialogKind.Warning => Wpf.Ui.Controls.SymbolRegular.Warning24,
                DialogKind.Question => Wpf.Ui.Controls.SymbolRegular.QuestionCircle24,
                _ => Wpf.Ui.Controls.SymbolRegular.Info24,
            },
            Filled = true,
            FontSize = 30,
            Margin = new Thickness(0, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Foreground = kind == DialogKind.Warning ? ThemeColors.Warn : ThemeColors.Info,
        };
        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        // Lange Texte (z. B. die Ordnerliste beim Löschen) scrollen, statt über den Bildschirm hinauszuwachsen.
        var scroll = new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(200, SystemParameters.WorkArea.Height * 0.6),
            Focusable = false,
        };
        var top = new DockPanel { Margin = new Thickness(24, 22, 24, 22) };
        DockPanel.SetDock(symbol, Dock.Left);
        top.Children.Add(symbol);
        top.Children.Add(scroll);

        var yesButton = NewButton(yes, true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(yesButton);
        if (no is null)
        {
            yesButton.IsCancel = true;
            _default = yesButton;
        }
        else
        {
            var noButton = NewButton(no, false);
            noButton.Margin = new Thickness(8, 0, 0, 0);
            noButton.IsCancel = true;
            buttons.Children.Add(noButton);
            _default = defaultNo ? noButton : yesButton;
        }
        _default.IsDefault = true;
        if (_default is Wpf.Ui.Controls.Button primary) primary.Appearance = Wpf.Ui.Controls.ControlAppearance.Primary;

        var footer = new Border { Padding = new Thickness(24, 14, 24, 14), BorderThickness = new Thickness(0, 1, 0, 0), Child = buttons };
        footer.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        footer.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(top);
        Content = root;

        SourceInitialized += (_, _) =>
        {
            // Titelleiste passend zum App-Design (Windows zeichnet sie sonst nach dem Windows-Design).
            if (Wpf.Ui.Appearance.ApplicationThemeManager.GetAppTheme() == Wpf.Ui.Appearance.ApplicationTheme.Dark)
                Wpf.Ui.Appearance.WindowBackgroundManager.ApplyDarkThemeToWindow(this);
        };
        Loaded += (_, _) => _default.Focus();
    }

    private System.Windows.Controls.Button NewButton(string text, bool result)
    {
        var b = new Wpf.Ui.Controls.Button { Content = text, MinWidth = 100, Padding = new Thickness(16, 6, 16, 6) };
        b.Click += (_, _) => DialogResult = result;
        return b;
    }
}
