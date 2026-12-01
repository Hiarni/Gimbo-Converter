using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FilmKonverter.App.Services;

/// <summary>Bildschirm-Helfer für die Fenster am Infobereich (Karte, Hinweis): alles in echten Pixeln, damit es bei
/// mehreren Bildschirmen mit unterschiedlicher Skalierung passt.</summary>
public static class TrayNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;

        public readonly bool Contains(Point p, int grow = 0) =>
            p.X >= Left - grow && p.X < Right + grow && p.Y >= Top - grow && p.Y < Bottom + grow;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public int dwFlags;
    }

    public enum Edge { Bottom, Top, Left, Right }

    public static Point Cursor()
    {
        GetCursorPos(out var p);
        return p;
    }

    /// <summary>Bildschirm- und Arbeitsbereich (ohne Taskleiste) des Bildschirms, auf dem der Punkt liegt.</summary>
    public static (Rect Monitor, Rect Work) MonitorAt(Point p)
    {
        var mon = MonitorFromPoint(p, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref info)) return (info.rcMonitor, info.rcWork);
        var wa = SystemParameters.WorkArea;
        var r = new Rect { Left = (int)wa.Left, Top = (int)wa.Top, Right = (int)wa.Right, Bottom = (int)wa.Bottom };
        return (r, r);
    }

    /// <summary>Auf welcher Seite die Taskleiste liegt: dort, wo der Arbeitsbereich kleiner ist als der Bildschirm.</summary>
    public static Edge TaskbarEdge(Rect monitor, Rect work, Point near)
    {
        if (work.Bottom < monitor.Bottom) return Edge.Bottom;
        if (work.Top > monitor.Top) return Edge.Top;
        if (work.Left > monitor.Left) return Edge.Left;
        if (work.Right < monitor.Right) return Edge.Right;
        // Automatisch ausgeblendete Taskleiste: nach der Lage des Symbols raten.
        var dx = Math.Min(near.X - monitor.Left, monitor.Right - near.X);
        var dy = Math.Min(near.Y - monitor.Top, monitor.Bottom - near.Y);
        if (dy <= dx) return near.Y - monitor.Top < monitor.Bottom - near.Y ? Edge.Top : Edge.Bottom;
        return near.X - monitor.Left < monitor.Right - near.X ? Edge.Left : Edge.Right;
    }

    public static Rect WindowRect(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        GetWindowRect(h, out var r);
        return r;
    }

    public static void MoveTo(Window w, int x, int y)
    {
        var h = new WindowInteropHelper(w).Handle;
        SetWindowPos(h, new IntPtr(-1) /* HWND_TOPMOST */, x, y, 0, 0, 0x0001 /* NOSIZE */ | 0x0010 /* NOACTIVATE */);
    }

    /// <summary>Fenster, das beim Klick nicht aktiviert wird und nicht in Alt+Tab erscheint.</summary>
    public static void MakeToolWindow(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        var ex = GetWindowLongPtr(h, -20 /* GWL_EXSTYLE */).ToInt64();
        ex |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */;
        SetWindowLongPtr(h, -20, new IntPtr(ex));
    }

    public static double Scale(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        try
        {
            var dpi = h == IntPtr.Zero ? 0u : GetDpiForWindow(h);
            if (dpi > 0) return dpi / 96d;
        }
        catch
        {
        }
        return 1;
    }

    /// <summary>Ob Windows (nicht das Programm) hell eingestellt ist: Hinweise von Windows folgen dieser Einstellung.</summary>
    public static bool SystemUsesLightTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int v && v != 0;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point p);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point p, int flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, int flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
