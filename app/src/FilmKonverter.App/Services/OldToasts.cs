using Microsoft.Win32;

namespace FilmKonverter.App.Services;

/// <summary>Entfernt die Anmeldung für Windows-Benachrichtigungen, die Versionen bis 4.2.3 angelegt haben (AppUserModelId, COM-Eintrag, Bilderordner); nur Einträge, die auf diese EXE zeigen.</summary>
public static class OldToasts
{
    public static void Remove(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return;
        try
        {
            var images = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GimboKonverter", "toast");
            if (Directory.Exists(images)) Directory.Delete(images, true);
        }
        catch
        {
        }
        using var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable: true);
        using var ids = classes?.OpenSubKey("AppUserModelId", writable: true);
        if (classes is null || ids is null) return;
        foreach (var id in ids.GetSubKeyNames())
        {
            string? clsid;
            using (var key = ids.OpenSubKey(id)) clsid = key?.GetValue("CustomActivator") as string;
            if (string.IsNullOrEmpty(clsid)) continue;
            using (var server = classes.OpenSubKey($@"CLSID\{clsid}\LocalServer32"))
                if (server?.GetValue(null) is not string command || !IsOurs(command, exePath)) continue;
            ids.DeleteSubKeyTree(id, false);
            classes.DeleteSubKeyTree($@"CLSID\{clsid}", false);
            using var settings = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings", writable: true);
            settings?.DeleteSubKeyTree(id, false);
        }
    }

    internal static bool IsOurs(string command, string exePath) =>
        command.Contains("-ToastActivated", StringComparison.OrdinalIgnoreCase)
        && command.TrimStart().TrimStart('"').StartsWith(exePath, StringComparison.OrdinalIgnoreCase);
}
