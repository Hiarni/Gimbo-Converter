using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using FilmKonverter.App.Controls;
using Forms = System.Windows.Forms;

namespace FilmKonverter.App.Services;

/// <summary>
/// Symbol im Infobereich: Linksklick zeigt eine Karte mit dem Fortschritt (Darüberfahren nur den Tooltip von Windows),
/// Doppelklick öffnet das Fenster, Rechtsklick ein Menü im Stil des Programms. Hinweise laufen über <see cref="Notifier"/>.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly ITrayHost _host;
    private readonly Notifier _notices;
    private readonly System.Drawing.Icon _iconImage;
    private readonly ShellIcon _shell;
    private readonly DispatcherTimer _watch;
    private readonly DispatcherTimer _tip;
    private FlyoutWindow? _card;
    private System.Windows.Controls.ContextMenu? _menu;
    private TrayNative.Point _lastPoint;
    private int _ticks;
    private readonly TrayClicks _clicks = new();
    private bool _visible;
    private bool _disposed;

    public TrayIcon(ITrayHost host, Notifier notices)
    {
        _host = host;
        _notices = notices;
        _iconImage = LoadIcon();
        _shell = new ShellIcon(_iconImage.Handle, App.Title, text => LogSink?.Invoke(text));
        _shell.Message += OnMessage;
        _shell.AddedChanged += _ => RaiseAvailable();
        _watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _watch.Tick += (_, _) => Watch();
        _tip = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _tip.Tick += (_, _) => UpdateTip();
        _notices.Anchor = () => _visible ? _shell.Bounds() : null;
    }

    /// <summary>Ob das Symbol nach Wunsch des Nutzers sichtbar ist. Ob es wirklich da ist: <see cref="Available"/>.</summary>
    public bool Visible
    {
        get => _visible;
        set
        {
            _visible = value;
            _shell.Visible = value;
            if (value) { UpdateTip(); _tip.Start(); }
            else { _tip.Stop(); HideCard(); }
            RaiseAvailable();
        }
    }

    /// <summary>Ob das Symbol gewünscht und wirklich im Infobereich ist. Nur dann darf sich das Fenster dorthin verstecken,
    /// sonst wäre das Programm nicht mehr erreichbar (z. B. wenn der Explorer beim Windows-Start nicht antwortet).</summary>
    public bool Available => !_disposed && _visible && _shell.Added;

    /// <summary><see cref="Available"/> hat sich geändert (neuer Wert).</summary>
    public event Action<bool>? AvailableChanged;

    private bool _lastAvailable;

    private void RaiseAvailable()
    {
        var now = Available;
        if (now == _lastAvailable) return;
        _lastAvailable = now;
        if (!now) HideCard();
        AvailableChanged?.Invoke(now);
    }

    /// <summary>Lage des Symbols in Bildschirmpixeln (für Hinweisfenster), null wenn nicht sichtbar.</summary>
    public TrayNative.Rect? Bounds() => _visible ? _shell.Bounds() : null;

    private static System.Drawing.Icon LoadIcon()
    {
        // Eigenes Symbol (rote Fläche mit Filmstreifen, ohne G, 16 bis 32 px pixelgenau): das ganze Logo ist im Infobereich
        // zu klein und mit anderen Gimbo-Programmen zu verwechseln.
        var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/GimboKonverter;component/Assets/Tray.ico"));
        using var s = info!.Stream;
        return new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
    }

    private void OnMessage(int msg, int x, int y)
    {
        if (_disposed) return;
        switch (msg)
        {
            case ShellIcon.WmMouseMove:
                _lastPoint = new TrayNative.Point { X = x, Y = y };
                break;
            case ShellIcon.WmLButtonUp:
                _lastPoint = new TrayNative.Point { X = x, Y = y };
                Do(_clicks.LeftUp(_card?.IsVisible == true, _menu?.IsOpen == true));
                break;
            case ShellIcon.WmLButtonDblClk:
                Do(_clicks.DoubleClick());
                break;
            case ShellIcon.NinKeySelect:
                HideCard();
                _host.Open();
                break;
            case ShellIcon.WmContextMenu:
                HideCard();
                ShowMenu();
                break;
        }
    }

    private void Do(TrayClicks.Action action)
    {
        switch (action)
        {
            case TrayClicks.Action.ShowCard: ShowCard(); break;
            case TrayClicks.Action.HideCard: HideCard(); break;
            case TrayClicks.Action.Open: HideCard(); _host.Open(); break;
        }
    }

    // ---------------- Karte ----------------

    private TrayNative.Rect IconRect() =>
        _shell.Bounds() ?? new TrayNative.Rect { Left = _lastPoint.X - 12, Top = _lastPoint.Y - 12, Right = _lastPoint.X + 12, Bottom = _lastPoint.Y + 12 };

    private bool OverIcon(int grow) => IconRect().Contains(TrayNative.Cursor(), grow);

    private void ShowCard()
    {
        if (_disposed || !_visible) return;
        try
        {
            if (_card is null)
            {
                _card = new FlyoutWindow { Title = App.Title };
                _card.MouseLeftButtonUp += (_, _) => { HideCard(); _host.Open(); };
                _card.Closed += (_, _) => _card = null;
            }
            _card.SetCard(TrayCard.Build(_host.State(), DateTime.Now));
            _card.ShowAt(_shell.Bounds() ?? IconRect(), corner: false);
            _ticks = 0;
            TrayNative.MouseButtonPressed(); // Klick, der die Karte geöffnet hat, nicht als Klick daneben werten
            _watch.Start();
        }
        catch (Exception ex)
        {
            LogSink?.Invoke("Karte am Infobereich: " + ex.Message);
            HideCard();
        }
    }

    private void HideCard()
    {
        _watch.Stop();
        if (_card is { } c)
        {
            _card = null;
            try { c.Close(); } catch { }
        }
    }

    /// <summary>Die Karte bleibt offen, bis man daneben klickt (wie die Fenster von Windows am Infobereich), und wird jede
    /// Sekunde aufgefrischt. Den Klick fragt ein Zeitgeber ab: die Karte wird nie aktiviert (kein Fokuswechsel), ein
    /// Verlassen des Fokus gibt es also nicht.</summary>
    private void Watch()
    {
        if (_card is not { IsVisible: true } card) { _watch.Stop(); return; }
        if (TrayNative.MouseButtonPressed())
        {
            var p = TrayNative.Cursor();
            // Klick aufs Symbol entscheidet OnMessage (Karte zu bzw. Doppelklick).
            if (!OverIcon(4) && !card.CardRect().Contains(p, 6)) { HideCard(); return; }
        }
        if (++_ticks % 20 == 0)
        {
            try { card.SetCard(TrayCard.Build(_host.State(), DateTime.Now)); }
            catch { HideCard(); }
        }
    }

    // ---------------- Menü ----------------

    private void ShowMenu()
    {
        if (_menu?.IsOpen == true) _menu.IsOpen = false;
        var menu = TrayMenu.Build(_host.State(), _host);
        menu.Placement = PlacementMode.MousePoint;
        menu.Closed += (_, _) =>
        {
            if (_menu == menu) _menu = null;
            _shell.AfterMenu();
        };
        _menu = menu;
        menu.IsOpen = true;
        // Ohne Vordergrundfenster schließt das Menü nicht, wenn man daneben klickt, und Tastatur (Pfeile, Esc) geht nicht.
        // Vordergrund bekommt das Popup des Menüs selbst (erst nach IsOpen vorhanden), wie bei Hardcodet.NotifyIcon.
        var popup = PresentationSource.FromVisual(menu) is HwndSource source ? source.Handle : IntPtr.Zero;
        _shell.TakeForeground(popup);
    }

    // ---------------- Tooltip-Text (für Sprachausgabe) und Hinweise ----------------

    private void UpdateTip()
    {
        try
        {
            var s = _host.State();
            _shell.Tip = App.Title + " – " + s.PhaseText;
        }
        catch
        {
        }
    }

    /// <summary>Hinweis wie bisher (Titel, Text, Warnung); erscheint als Windows-Benachrichtigung.</summary>
    public void Notify(string title, string text, bool warning = false) => Notify(Notice.From(title, text, warning));

    public void Notify(Notice notice)
    {
        if (_disposed) return;
        _notices.Show(Enrich?.Invoke(notice) ?? notice);
    }

    /// <summary>Protokoll für Fehler von Karte und Menü (das Programm setzt AppState.WriteLog).</summary>
    public Action<string>? LogSink { get; set; }

    /// <summary>Ergänzt Hinweise um Programmwissen (z. B. ob „Jetzt aktualisieren“ geht).</summary>
    public Func<Notice, Notice>? Enrich { get; set; }

    public void Dispose()
    {
        _disposed = true;
        AvailableChanged = null;
        _watch.Stop();
        _tip.Stop();
        HideCard();
        if (_menu is { IsOpen: true } m) m.IsOpen = false;
        _shell.Dispose();
        _iconImage.Dispose();
    }
}
