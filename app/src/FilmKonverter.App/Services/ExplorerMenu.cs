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

    public static void Remove()
    {
        foreach (var key in ShellMenu.AllKeys())
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false); }
            catch { }
        }
    }

    /// <summary>Beim Programmstart: Pfad und Sprache der Einträge an die laufende Kopie angleichen (Programm verschoben,
    /// winget-Update, Sprache gewechselt). Ist nichts eingeschaltet, bleibt die Registrierung unberührt.</summary>
    public static void Sync(IReadOnlyList<string> enabled, Action<string>? log = null)
    {
        if (enabled.Count == 0) return;
        var err = Apply(enabled);
        if (err is not null) log?.Invoke("Rechtsklickmenü konnte nicht eingetragen werden: " + err);
    }
}
