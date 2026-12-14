namespace FilmKonverter.App.Services;

// Reine Pfadlogik für installierte und portable Kopie (ohne Registry): entscheidet beim Deinstallieren und Start, welcher
// Autostart- oder Menüeintrag zu welcher Kopie gehört. Im Testprojekt direkt eingebunden.
internal static class CopyPaths
{
    /// <summary>EXE aus einem Befehl wie <c>"C:\x\Gimbo.exe" --tray</c> oder <c>C:\x\Gimbo.exe --tray</c>.</summary>
    internal static string? ExeOf(string command)
    {
        var c = command.Trim();
        if (c.StartsWith('"'))
        {
            var end = c.IndexOf('"', 1);
            return end > 1 ? c[1..end] : null;
        }
        var arg = c.IndexOf(" --", StringComparison.Ordinal);
        var path = (arg >= 0 ? c[..arg] : c).Trim();
        return path.Length > 0 ? path : null;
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
