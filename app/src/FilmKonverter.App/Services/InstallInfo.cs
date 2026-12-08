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
    }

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
