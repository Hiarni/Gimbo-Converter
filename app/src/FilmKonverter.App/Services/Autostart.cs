using Microsoft.Win32;

namespace FilmKonverter.App.Services;

public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Schalter im Task-Manager (Autostart): ein abgeschalteter Eintrag startet trotz Run-Wert nicht.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "Gimbo Converter";
    private static readonly string[] OldValueNames = ["Gimbo Konverter", "GimboKonverter"];
    public const string Argument = "--autostart";

    private static string Command => $"\"{Environment.ProcessPath}\" {Argument}";

    /// <param name="byUser">In den Einstellungen bewusst geschaltet: dann auch den Schalter im Task-Manager zurücksetzen. Beim
    /// Angleichen nach dem Start nicht, dort bleibt die Wahl im Task-Manager stehen.</param>
    public static string? Set(bool enabled, bool byUser = false)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            foreach (var old in OldValueNames)
                if (key.GetValue(old) is not null) key.DeleteValue(old);
            if (enabled) key.SetValue(ValueName, Command);
            else if (key.GetValue(ValueName) is not null) key.DeleteValue(ValueName);
            if (!enabled || byUser) ClearApproved();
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
    /// Einstellungen (<see cref="Set"/>) trägt immer die laufende Kopie ein. Ausnahme Umstieg portabel → Setup: die
    /// installierte Kopie übernimmt Einträge einer nicht installierten (<see cref="KeepOtherCopy"/>).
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
            if (current is not null && current != Command && KeepOtherCopy(current))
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
            if (key.GetValue(name) is string cmd && CopyPaths.ExeOf(cmd) is { } exe && CopyPaths.SameFolder(dir, exe))
            {
                key.DeleteValue(name);
                if (name == ValueName) ClearApproved();
            }
    }

    private static void ClearApproved()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            if (key?.GetValue(ValueName) is not null) key.DeleteValue(ValueName);
        }
        catch
        {
        }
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
        var exe = CopyPaths.ExeOf(command);
        if (exe is null || Environment.ProcessPath is not { } own) return false;
        try
        {
            if (!File.Exists(exe)) return false;
            var a = Path.GetDirectoryName(Path.GetFullPath(exe))?.TrimEnd('\\');
            // Eigene Kopie: wie gestartet und wie Gimbo sich selbst kennt.
            bool Same(string? path) => path is not null
                && string.Equals(a, Path.GetDirectoryName(Path.GetFullPath(path))?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            return !Same(own) && !Same(App.ExePath);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Bleibt ein Eintrag (Autostart, Rechtsklickmenü), der auf eine andere vorhandene Kopie zeigt, beim Start stehen?
    /// Ja, außer diese Kopie ist die installierte (Setup): dann zeigt er auf eine nicht installierte, meist die
    /// portable aus der Zeit vor dem Umstieg, und die Installation übernimmt ihn. Umgekehrt (die portable startet, der Eintrag
    /// zeigt auf die Installation) bleibt er dort, so wechselt nichts hin und her.
    /// </summary>
    internal static bool KeepOtherCopy(string command) =>
        IsOtherCopy(command) && !InstallInfo.IsInstalled(App.ExePath ?? Environment.ProcessPath);
}
