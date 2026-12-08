using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Win32;

namespace FilmKonverter.App.Services;

/// <summary>
/// Installierte Fassung (Setup, auch über winget): Eintrag unter „Apps“ aktuell halten und beim Deinstallieren aufräumen.
/// Die portable Fassung (ZIP) hat keinen solchen Eintrag.
/// </summary>
public static class InstallInfo
{
    /// <summary>Startargument, mit dem das Deinstallieren die EXE aufruft (installer\GimboConverter.iss).</summary>
    public const string UninstallArg = "--deinstallieren";

    /// <summary>AppId des Setups (installer\GimboConverter.iss); Inno Setup hängt „_is1“ an. Das Setup installiert je Benutzer.</summary>
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{0B754D3C-424C-4649-A3A4-B46C0DAE1822}_is1";

    private static RegistryKey? Open(bool writable)
    {
        try
        {
            return Registry.CurrentUser.OpenSubKey(UninstallKey, writable) ?? Registry.LocalMachine.OpenSubKey(UninstallKey, writable);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Läuft diese EXE aus dem Ordner, den das Setup eingetragen hat?</summary>
    public static bool IsInstalled(string? exePath)
    {
        try
        {
            using var k = Open(writable: false);
            return k?.GetValue("InstallLocation") is string dir && SameFolder(dir, exePath);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Nach einem Update aus dem Programm heraus (tauscht nur die EXE) die Version unter „Apps“ nachziehen, damit Windows und
    /// winget den richtigen Stand sehen. Das Setup installiert je Benutzer: der Eintrag ist ohne Administratorrechte schreibbar.
    /// </summary>
    public static void RefreshVersion(string? exePath, string version)
    {
        if (string.IsNullOrEmpty(version)) return;
        try
        {
            if (!IsInstalled(exePath)) return;
            using var k = Open(writable: true);
            if (k == null || (k.GetValue("DisplayVersion") as string) == version) return;
            k.SetValue("DisplayVersion", version);
            k.SetValue("DisplayName", "Gimbo Converter");
        }
        catch
        {
            // ohne Nachtrag weiter
        }
    }

    /// <summary>
    /// Vom Deinstallieren aufgerufen: Autostart und Rechtsklickmenü entfernen, soweit sie auf diese Installation zeigen.
    /// Eine portable Kopie an anderem Ort behält ihre Einträge. Einstellungen, Statistik und Vermerke bleiben.
    /// </summary>
    public static void Cleanup(string? exePath)
    {
        var dir = exePath is null ? null : Path.GetDirectoryName(Path.GetFullPath(exePath));
        if (string.IsNullOrEmpty(dir)) return;
        try { Autostart.RemoveIfIn(dir); } catch { }
        try { ExplorerMenu.RemoveIfIn(dir); } catch { }
        // Anmeldung für Windows-Benachrichtigungen (AppUserModelId und COM-Eintrag mit dem Pfad dieser EXE) entfernen, sonst
        // blieben Einträge auf eine gelöschte EXE. Die Kennung bildet das Toolkit aus dem Pfad der EXE: eine portable Kopie
        // an anderem Ort hat ihre eigene und behält sie.
        try { ToastNotificationManagerCompat.Uninstall(); } catch { }
    }

    /// <summary>
    /// Vom Deinstallieren aufgerufen, bevor aufgeräumt und gelöscht wird: läuft diese Installation noch (anderer Prozess derselben
    /// EXE), sie beenden wie Windows beim Abmelden bzw. das Setup über den Restart Manager (WM_QUERYENDSESSION): Gimbo speichert
    /// und bricht laufende Arbeiten sauber ab. Das Fenster zu schließen (taskkill ohne /F) reichte nicht, es ginge nur in den
    /// Infobereich oder fragte nach. Eine portable Kopie an anderem Ort (gleicher Name, gleicher Mutex) bleibt unberührt.
    /// Hart beendet wird nur als Rückfall (das Setup prüft danach noch einmal, siehe installer\GimboConverter.iss).
    /// </summary>
    public static void CloseRunning(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return;
        var running = new List<Process>();
        try
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)))
            {
                if (p.Id != Environment.ProcessId && SameExe(p, exePath)) running.Add(p);
                else p.Dispose();
            }
            foreach (var p in running)
            {
                try
                {
                    if (AskToEnd(p.Id) && p.WaitForExit(TimeSpan.FromSeconds(20))) continue;
                    if (p.HasExited) continue;
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(TimeSpan.FromSeconds(5));
                }
                catch
                {
                    // z. B. mit Administratorrechten gestartet: dann bleibt es beim Hinweis des Setups, dass Dateien übrig sind
                }
            }
        }
        catch
        {
        }
        finally
        {
            foreach (var p in running) p.Dispose();
        }
    }

    private static bool SameExe(Process p, string exePath)
    {
        try
        {
            return p.MainModule?.FileName is { } file
                && string.Equals(Path.GetFullPath(file), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Schickt allen Fenstern des Prozesses „Sitzung endet“ (wie der Restart Manager). WPF beendet sich darauf
    /// selbst (App.SessionEnding speichert vorher). false, wenn kein Fenster die Nachricht annahm.</summary>
    private static bool AskToEnd(int pid)
    {
        var windows = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            if (GetWindowThreadProcessId(hwnd, out var owner) != 0 && owner == (uint)pid) windows.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        var asked = false;
        foreach (var hwnd in windows)
            if (SendMessageTimeout(hwnd, WmQueryEndSession, IntPtr.Zero, EndSessionCloseApp, SmtoAbortIfHung, 20000, out _) != IntPtr.Zero)
                asked = true;
        // Wie der Restart Manager danach "Sitzung endet jetzt": erst darauf beendet sich WPF (Shutdown). Auf die Rückfrage allein
        // speichert Gimbo nur und bliebe offen, bis es nach der Wartezeit hart beendet würde.
        if (asked)
            foreach (var hwnd in windows)
                SendMessageTimeout(hwnd, WmEndSession, (IntPtr)1, EndSessionCloseApp, SmtoAbortIfHung, 10000, out _);
        return asked;
    }

    private const uint WmQueryEndSession = 0x0011;
    private const uint WmEndSession = 0x0016;
    private const uint SmtoAbortIfHung = 0x0002;
    private static readonly IntPtr EndSessionCloseApp = 1;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeoutMs, out IntPtr result);

    internal static bool SameFolder(string dir, string? exePath)
    {
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(exePath)) return false;
        try
        {
            return string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), Path.GetDirectoryName(Path.GetFullPath(exePath))?.TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
