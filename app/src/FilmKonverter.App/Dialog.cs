using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using FilmKonverter.App.Controls;
using FilmKonverter.Core.Util;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace FilmKonverter.App;

public enum DialogKind
{
    Info,
    Question,
    Warning,
}

/// <summary>Ersatz für die MessageBox, deren Knöpfe der Windows-Sprache folgen und die bei dunkler App hell bleibt; Texte kommen übersetzt, die Knöpfe übersetzt der Dialog.</summary>
internal static class Dialog
{
    /// <summary>Rückfrage. <paramref name="defaultNo"/>: für Löschen und Ähnliches, Enter wählt „Nein“ und „Ja“ ist rot.</summary>
    public static bool Ask(string text, DialogKind kind = DialogKind.Question, bool defaultNo = false, string? yes = null, string? no = null) =>
        Show(new DialogWindow(text, kind, yes ?? L.T("Ja", "Yes"), no ?? L.T("Nein", "No"), defaultNo)) == 0;

    public static void Info(string text, DialogKind kind = DialogKind.Info) => Show(new DialogWindow(text, kind, "OK", null, false));

    /// <summary>Frage mit mehreren Knöpfen: Nummer des gewählten, der letzte ist der Hauptknopf. Escape wählt <paramref name="cancel"/>.</summary>
    public static int Choose(string text, DialogKind kind, int cancel, params string[] buttons)
    {
        var picked = Show(new DialogWindow(text, kind, UiTone.Info, buttons.Select((b, i) => new DialogButton(b, i, i == buttons.Length - 1, i == cancel, i == buttons.Length - 1)).ToList()));
        return picked < 0 ? cancel : picked;
    }

    private static int Show(DialogWindow window)
    {
        if (FindOwner() is { } owner)
        {
            // Während des Schließens (Rückfrage beim Beenden) ist das Hauptfenster noch gültig; scheitert es doch, ohne Besitzer.
            try { window.Owner = owner; } catch (InvalidOperationException) { }
        }
        window.WindowStartupLocation = window.Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        window.ShowInTaskbar = window.Owner is null;
        window.ShowDialog();
        return window.Picked;
    }

    private static Window? FindOwner()
    {
        if (Application.Current is not { } app) return null;
        return app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible && w is not DialogWindow)
               ?? (app.MainWindow is { IsVisible: true } main ? main : null);
    }
}

internal sealed record DialogButton(string Text, int Result, bool Primary, bool Cancel, bool Default, bool Danger = false);

internal sealed class DialogWindow : Window
{
    private const double Shadow = 24;
    private Wpf.Ui.Controls.Button? _default;

    /// <summary>Nummer des gedrückten Knopfs, −1 ohne Wahl.</summary>
    public int Picked { get; private set; } = -1;

    public DialogWindow(string text, DialogKind kind, string yes, string? no, bool defaultNo)
        : this(text, kind, defaultNo ? UiTone.Error : kind switch { DialogKind.Warning => UiTone.Warn, DialogKind.Question => UiTone.Accent, _ => UiTone.Info },
            no is null ? [new DialogButton(yes, 0, true, true, true)]
            // Der gefahrlose Knopf ist hervorgehoben; beim Löschen ist das „Nein“.
            : defaultNo ? [new DialogButton(yes, 0, false, false, false, Danger: true), new DialogButton(no, 1, true, true, true)]
            : [new DialogButton(no, 1, false, true, false), new DialogButton(yes, 0, true, false, true)])
    {
    }

    public DialogWindow(string text, DialogKind kind, UiTone tone, IReadOnlyList<DialogButton> buttons)
    {
        Title = App.Title;
        Icon = Application.Current?.MainWindow?.Icon;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "UiFont");
        SetResourceReference(ForegroundProperty, "Text1");

        var (heading, body) = Split(text, kind);
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new UiDot { Tone = tone, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(TrayUi.Styled(App.Title.ToUpper(L.Culture), "Caps"));

        var texts = new StackPanel();
        var title = TrayUi.Styled(heading, "H2");
        title.TextWrapping = TextWrapping.Wrap;
        title.Margin = new Thickness(0, 0, 0, 0);
        texts.Children.Add(title);
        if (body.Length > 0)
        {
            var message = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21, Margin = new Thickness(0, 10, 0, 0) };
            message.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            texts.Children.Add(message);
        }
        // Lange Texte (z. B. die Ordnerliste beim Löschen) scrollen, statt über den Bildschirm hinauszuwachsen.
        var scroll = new ScrollViewer
        {
            Content = texts,
            Margin = new Thickness(0, 14, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(200, SystemParameters.WorkArea.Height * 0.6),
            Focusable = false,
        };

        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var button in buttons)
        {
            // Als TextBlock, damit ein Unterstrich im Text nicht als Zugriffstaste verschluckt wird.
            var b = new Wpf.Ui.Controls.Button
            {
                Content = new TextBlock { Text = button.Text },
                MinWidth = 90,
                Margin = new Thickness(10, 8, 0, 0),
                IsCancel = button.Cancel,
                IsDefault = button.Default,
                Appearance = button.Primary ? ControlAppearance.Primary : button.Danger ? ControlAppearance.Danger : ControlAppearance.Secondary,
            };
            AutomationProperties.SetName(b, button.Text);
            b.Click += (_, _) => { Picked = button.Result; if (IsVisible) DialogResult = true; };
            if (button.Default) _default = b;
            row.Children.Add(b);
        }

        var root = new StackPanel();
        root.Children.Add(head);
        root.Children.Add(scroll);
        root.Children.Add(row);
        var card = new Border { Width = 470, Padding = new Thickness(28, 26, 28, 22), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Child = root };
        card.SetResourceReference(Border.BackgroundProperty, "Bg2");
        card.SetResourceReference(Border.BorderBrushProperty, "Stroke2");
        Content = new Border
        {
            Padding = new Thickness(Shadow),
            Child = new Border { Child = card, Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = Design.IsLight ? 0.28 : 0.55, Color = Colors.Black } },
        };
        card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Loaded += (_, _) => _default?.Focus();
    }

    /// <summary>Ein kurzer erster Absatz mit weiterem Text wird zur Überschrift, ebenso eine kurze Frage am Ende; sonst eine Überschrift passend zur Art.</summary>
    internal static (string Heading, string Body) Split(string text, DialogKind kind)
    {
        text = text.Trim();
        var cut = text.IndexOf("\n\n", StringComparison.Ordinal);
        if (cut > 0 && cut <= 120 && text[..cut].IndexOf('\n') < 0)
            return (text[..cut], text[(cut + 2)..].Trim());
        var last = text.LastIndexOf("\n\n", StringComparison.Ordinal);
        if (last > 0 && text.Length - last <= 62 && text.EndsWith('?') && text.IndexOf('\n', last + 2) < 0)
            return (text[(last + 2)..], text[..last].Trim());
        var heading = kind switch
        {
            DialogKind.Warning => L.T("Achtung", "Attention"),
            DialogKind.Question => L.T("Bitte bestätigen", "Please confirm"),
            _ => L.T("Hinweis", "Note"),
        };
        return (heading, text);
    }
}
