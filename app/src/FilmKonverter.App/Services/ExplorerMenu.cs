using FilmKonverter.Core.Util;
using Microsoft.Win32;

namespace FilmKonverter.App.Services;

/// <summary>Schreibt das Rechtsklickmenü (<see cref="ShellMenu"/>) in die Registrierung dieses Benutzers bzw. entfernt es.</summary>
public static class ExplorerMenu
{
    /// <summary>Menü genau nach den eingeschalteten Funktionen anlegen (leer: ganz entfernen). null = ok, sonst Fehlertext.</summary>
    public static string? Apply(IEnumerable<string> enabled, string? exe = null)
    {
        try
        {
            Remove();
            exe ??= App.ExePath ?? Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return L.T("Programmpfad unbekannt.", "Program path unknown.");
            foreach (var key in ShellMenu.Entries(exe, enabled).GroupBy(e => e.Key))
            {
                using var k = Registry.CurrentUser.CreateSubKey(key.Key, writable: true);
                foreach (var e in key) k.SetValue(e.Name ?? "", e.Value);
            }
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Programm, auf das das Menü gerade zeigt (Wert „Icon“: <c>"C:\…\Gimbo Converter.exe",0</c>), null: keines.</summary>
    private static string? CurrentIcon()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(ShellMenu.FolderKey)
                          ?? ShellMenu.FileTypes.Select(ext => Registry.CurrentUser.OpenSubKey(ShellMenu.FileKey(ext))).FirstOrDefault(x => x is not null);
            return k?.GetValue("Icon") as string;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Beim Deinstallieren: das Menü nur entfernen, wenn es auf eine EXE in diesem Ordner zeigt.</summary>
    public static void RemoveIfIn(string dir)
    {
        if (CurrentIcon() is not { } icon) return;
        var exe = icon.Trim();
        var comma = exe.LastIndexOf(',');
        if (comma > 0 && int.TryParse(exe[(comma + 1)..], out _)) exe = exe[..comma];
        exe = exe.Trim().Trim('"');
        if (CopyPaths.SameFolder(dir, exe)) Remove();
    }

    public static void Remove()
    {
        foreach (var key in ShellMenu.AllKeys())
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false); }
            catch { }
        }
    }

    /// <summary>Beim Programmstart: Pfad und Sprache der Einträge an die laufende Kopie angleichen (Programm verschoben,
    /// Update, Sprache gewechselt). Ist nichts eingeschaltet, verschwindet ein Menü dieser Kopie.</summary>
    public static void Sync(IReadOnlyList<string> enabled, Action<string>? log = null)
    {
        if (enabled.Count == 0)
        {
            if (CurrentIcon() is { } own && !Autostart.KeepOtherCopy(own)) Remove();
            return;
        }
        // Zeigt das Menü auf eine andere, noch vorhandene Kopie (z. B. die Installation, gestartet wurde eine
        // Testkopie aus dem Download-Ordner), bleibt es dort: wie beim Autostart, sonst wechselte es mit jedem Start.
        // Die installierte Kopie übernimmt dagegen ein Menü der portablen (Umstieg auf das Setup), siehe Autostart.KeepOtherCopy.
        if (CurrentIcon() is { } icon && Autostart.KeepOtherCopy(icon)) return;
        var err = Apply(enabled);
        if (err is not null) log?.Invoke("Rechtsklickmenü konnte nicht eingetragen werden: " + err);
    }
}
