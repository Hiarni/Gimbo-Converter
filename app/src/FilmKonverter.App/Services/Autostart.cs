using Microsoft.Win32;

namespace FilmKonverter.App.Services;

public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Gimbo Converter";
    private static readonly string[] OldValueNames = ["Gimbo Konverter", "GimboKonverter"];
    public const string Argument = "--autostart";

    private static string Command => $"\"{Environment.ProcessPath}\" {Argument}";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
        catch
        {
            return false;
        }
    }

    public static string? Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            foreach (var old in OldValueNames)
                if (key.GetValue(old) is not null) key.DeleteValue(old);
            if (enabled) key.SetValue(ValueName, Command);
            else if (key.GetValue(ValueName) is not null) key.DeleteValue(ValueName);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Beim Programmstart: Eintrag an die Einstellung angleichen. Ist eine andere, noch vorhandene Kopie eingetragen
    /// (z. B. ein zweiter Programmordner oder ein entpacktes Archiv zum Ausprobieren), bleibt ihr Eintrag stehen:
    /// sonst bögen Starts verschiedener Kopien den Autostart jedes Mal um. Umgeschrieben wird nur, wenn der eingetragene
    /// Pfad fehlt oder nicht mehr existiert oder im eigenen Programmordner liegt; das bewusste Einschalten in den
    /// Einstellungen (<see cref="Set"/>) trägt immer die laufende Kopie ein.
    /// </summary>
    public static void Sync(bool enabled)
    {
        try
        {
            string? current;
            bool hasOld;
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                current = key?.GetValue(ValueName) as string;
                hasOld = OldValueNames.Any(old => key?.GetValue(old) is not null);
            }
            if (!enabled)
            {
                if (current is not null || hasOld) Set(false);
                return;
            }
            if (current == Command && !hasOld) return;
            if (current is not null && current != Command && IsOtherCopy(current))
            {
                if (hasOld) RemoveOldNames();
                return;
            }
            Set(true);
        }
        catch
        {
        }
    }

    /// <summary>Beim Deinstallieren: den Eintrag (auch unter alten Namen) nur entfernen, wenn er in diesen Ordner zeigt.</summary>
    public static void RemoveIfIn(string dir)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null) return;
        foreach (var name in OldValueNames.Append(ValueName))
            if (key.GetValue(name) is string cmd && ExeOf(cmd) is { } exe && InstallInfo.SameFolder(dir, exe)) key.DeleteValue(name);
    }

    private static void RemoveOldNames()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        foreach (var old in OldValueNames)
            if (key.GetValue(old) is not null) key.DeleteValue(old);
    }

    /// <summary>Zeigt der Befehl auf eine vorhandene EXE in einem anderen Ordner als die laufende?</summary>
    internal static bool IsOtherCopy(string command)
    {
        var exe = ExeOf(command);
        if (exe is null || Environment.ProcessPath is not { } own) return false;
        try
        {
            if (!File.Exists(exe)) return false;
            var a = Path.GetDirectoryName(Path.GetFullPath(exe))?.TrimEnd('\\');
            // Eigene Kopie unter beiden Namen: wie gestartet und (winget-Verknüpfung) der echte Ort dahinter.
            bool Same(string? path) => path is not null
                && string.Equals(a, Path.GetDirectoryName(Path.GetFullPath(path))?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            return !Same(own) && !Same(App.ExePath);
        }
        catch
        {
            return false;
        }
    }

    private static string? ExeOf(string command)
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
}
