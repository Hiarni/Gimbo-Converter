using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace FilmKonverter.App.Services;

/// <summary>
/// Symbol im Infobereich über Shell_NotifyIcon (Version 4). Ohne NIF_SHOWTIP zeigt Windows keinen eigenen Tooltip,
/// das Programm zeigt stattdessen seine Karte. Rechtsklick kommt als WM_CONTEXTMENU, Darüberfahren als WM_MOUSEMOVE bzw.
/// NIN_POPUPOPEN. Ein unsichtbares Fenster (kein reines Nachrichtenfenster) empfängt die Meldungen, auch „TaskbarCreated“
/// nach einem Neustart des Explorers, und dient vor dem Menü als Vordergrundfenster (sonst schließt es beim Klick daneben nicht).
/// </summary>
internal sealed class ShellIcon : IDisposable
{
    private const int CallbackMessage = 0x8000 + 0x4B1; // WM_APP + x
    private const uint IconId = 1;

    private const int NimAdd = 0, NimModify = 1, NimDelete = 2, NimSetVersion = 4;
    private const int NifMessage = 0x1, NifIcon = 0x2, NifTip = 0x4;
    private const int NotifyIconVersion4 = 4;

    public const int WmMouseMove = 0x0200, WmLButtonUp = 0x0202, WmLButtonDblClk = 0x0203, WmRButtonUp = 0x0205, WmContextMenu = 0x007B;
    public const int NinSelect = 0x400, NinKeySelect = 0x401, NinPopupOpen = 0x406, NinPopupClose = 0x407;

    private readonly HwndSource _window;
    private readonly int _taskbarCreated;
    private IntPtr _icon;
    private string _tip;
    private bool _added;

    /// <summary>Meldung (WM_MOUSEMOVE, WM_CONTEXTMENU, NIN_…) und Bildschirmpunkt in Pixeln.</summary>
    public event Action<int, int, int>? Message;

    public ShellIcon(IntPtr icon, string tip)
    {
        _icon = icon;
        _tip = tip;
        _window = new HwndSource(new HwndSourceParameters("GimboTrayHost") { Width = 0, Height = 0, WindowStyle = 0, ExtendedWindowStyle = 0x80 /* WS_EX_TOOLWINDOW */ });
        _window.AddHook(Hook);
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    }

    public IntPtr Handle => _window.Handle;

    public bool Visible
    {
        get => _added;
        set
        {
            if (value == _added) return;
            if (value) Add();
            else Remove();
        }
    }

    public string Tip
    {
        get => _tip;
        set
        {
            if (_tip == value) return;
            _tip = value;
            if (_added) Update(NimModify);
        }
    }

    private void Add()
    {
        _added = Update(NimAdd);
        if (!_added) return;
        var data = Data(0);
        data.uVersionOrTimeout = NotifyIconVersion4;
        Shell_NotifyIcon(NimSetVersion, ref data);
    }

    private void Remove()
    {
        var data = Data(0);
        Shell_NotifyIcon(NimDelete, ref data);
        _added = false;
    }

    private bool Update(int what)
    {
        var data = Data(NifMessage | NifIcon | NifTip);
        return Shell_NotifyIcon(what, ref data);
    }

    private NotifyIconData Data(int flags) => new()
    {
        cbSize = Marshal.SizeOf<NotifyIconData>(),
        hWnd = _window.Handle,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        hIcon = _icon,
        szTip = _tip.Length > 127 ? _tip[..127] : _tip,
        szInfo = "",
        szInfoTitle = "",
    };

    /// <summary>Lage des Symbols in Bildschirmpixeln (auch im Überlaufbereich), null wenn unbekannt.</summary>
    public TrayNative.Rect? Bounds()
    {
        if (!_added) return null;
        var id = new NotifyIconIdentifier { cbSize = Marshal.SizeOf<NotifyIconIdentifier>(), hWnd = _window.Handle, uID = IconId };
        return Shell_NotifyIconGetRect(ref id, out var r) == 0 && r.Right > r.Left ? r : null;
    }

    /// <summary>Macht das unsichtbare Fenster zum Vordergrundfenster, damit ein Menü beim Klick daneben schließt.</summary>
    public void TakeForeground() => SetForegroundWindow(_window.Handle);

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            // Version 4: LOWORD(lParam) = Meldung, wParam = Ankerpunkt (x, y) in Bildschirmpixeln.
            var what = (int)((long)lParam & 0xFFFF);
            var x = (short)((long)wParam & 0xFFFF);
            var y = (short)(((long)wParam >> 16) & 0xFFFF);
            Message?.Invoke(what, x, y);
            handled = true;
        }
        else if (msg == _taskbarCreated && _taskbarCreated != 0 && _added)
        {
            // Explorer neu gestartet: Symbol neu anlegen.
            _added = false;
            Add();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_added) Remove();
        _window.RemoveHook(Hook);
        _window.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uVersionOrTimeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public Guid guidItem;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier id, out TrayNative.Rect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
