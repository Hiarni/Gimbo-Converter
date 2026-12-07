using System.Runtime.InteropServices;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.App.Services;

public static class WindowPlacement
{
    private const int SwHide = 0;
    private const int SwShowMinimized = 2;
    private const int SwShowMaximized = 3;
    private const int WpfRestoreToMaximized = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        public int Length;
        public int Flags;
        public int ShowCmd;
        public Point MinPosition;
        public Point MaxPosition;
        public Rect NormalPosition;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);

    public static WindowPlace? Read(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        var p = new Placement { Length = Marshal.SizeOf<Placement>() };
        if (!GetWindowPlacement(hwnd, ref p)) return null;
        var maximized = p.ShowCmd == SwShowMaximized || (p.ShowCmd == SwShowMinimized && (p.Flags & WpfRestoreToMaximized) != 0);
        var r = p.NormalPosition;
        var place = new WindowPlace(r.Left, r.Top, r.Right, r.Bottom, maximized);
        return place.IsUsable ? place : null;
    }

    /// <summary>
    /// Ursprüngliche Fenstergröße (<paramref name="width"/> × <paramref name="height"/> in DIP, umgerechnet mit dem Maßstab
    /// des Bildschirms) mittig im Arbeitsbereich in Bildschirm-Pixeln; reicht der Bildschirm nicht, so groß wie er.
    /// </summary>
    public static (int Left, int Top, int Width, int Height) CenteredDefault(int areaLeft, int areaTop, int areaWidth, int areaHeight,
        double width, double height, double scale)
    {
        if (scale <= 0 || double.IsNaN(scale)) scale = 1;
        var w = Math.Min((int)Math.Round(width * scale), areaWidth);
        var h = Math.Min((int)Math.Round(height * scale), areaHeight);
        return (areaLeft + (areaWidth - w) / 2, areaTop + (areaHeight - h) / 2, w, h);
    }

    private const uint SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>Setzt Lage und Größe in Bildschirm-Pixeln, ohne das Fenster nach vorn zu holen.</summary>
    public static bool Move(IntPtr hwnd, int left, int top, int width, int height)
        => hwnd != IntPtr.Zero && SetWindowPos(hwnd, IntPtr.Zero, left, top, width, height, SwpNoZOrder | SwpNoActivate);

    public static bool Apply(IntPtr hwnd, WindowPlace place)
    {
        if (hwnd == IntPtr.Zero || !place.IsUsable) return false;
        var p = new Placement { Length = Marshal.SizeOf<Placement>() };
        if (!GetWindowPlacement(hwnd, ref p)) return false;
        p.Flags = 0;
        p.ShowCmd = SwHide;
        p.NormalPosition = new Rect { Left = place.Left, Top = place.Top, Right = place.Right, Bottom = place.Bottom };
        // Per-Monitor-DPI: Der erste Aufruf bringt das Fenster auf den Zielbildschirm (die DPI wechselt dabei),
        // der zweite setzt die Größe in der dann gültigen DPI. Sonst wird sie auf Bildschirmen mit anderer Skalierung doppelt umgerechnet.
        if (!SetWindowPlacement(hwnd, ref p)) return false;
        return SetWindowPlacement(hwnd, ref p);
    }
}
