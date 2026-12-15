using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Util;

/// <summary>Eine Funktion im Rechtsklickmenü des Explorers.</summary>
public sealed record ShellAction(string Id, string German, string English, bool Files, bool Folders, bool Single = false)
{
    public string Label => L.T(German, English);
}

/// <summary>
/// Rechtsklickmenü im Explorer: ein Untermenü „Gimbo Konverter“ an Videodateien und Ordnern, je Funktion einzeln
/// einschaltbar. Nur für diesen Benutzer (HKCU, ohne Adminrechte). Unter Windows 11 steht es unter „Weitere Optionen anzeigen“.
/// Ein Klick startet das Programm mit <c>--aktion &lt;id&gt; "&lt;Pfad&gt;"</c>; bei mehreren gewählten Dateien startet der Explorer
/// je Datei einen Prozess, die laufende Instanz sammelt sie (<see cref="ShellRequests"/>).
/// </summary>
public static class ShellMenu
{
    public const string KeyName = "GimboKonverter";
    public const string ClassesRoot = @"Software\Classes";
    public const string FolderKey = ClassesRoot + @"\Directory\shell\" + KeyName;

    public static readonly IReadOnlyList<ShellAction> Actions =
    [
        new("komprimieren", "Komprimieren (Bibliothek)", "Compress (library)", true, true),
        new("konvertieren", "Konvertieren …", "Convert …", true, true),
        new("umbenennen", "Umbenennen …", "Rename …", true, true),
        new("reparieren", "Reparieren …", "Repair …", true, true),
        new("pruefen", "Prüfen", "Verify", true, true),
        new("nachbessern", "Nachbessern …", "Touch up …", true, true),
        new("analysieren", "Bibliothek analysieren", "Analyse library", false, true, Single: true),
        new("testen", "Testkodierung …", "Test encode …", true, false, Single: true),
    ];

    public static ShellAction? Find(string id) => Actions.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Dateitypen, an denen das Menü erscheint.</summary>
    public static IReadOnlyList<string> FileTypes => Profile.DefaultExtensions;

    public static string FileKey(string extension) => ClassesRoot + @"\SystemFileAssociations\" + extension + @"\shell\" + KeyName;

    /// <summary>Alle Schlüssel, die das Programm anlegen kann (zum vollständigen Entfernen).</summary>
    public static IEnumerable<string> AllKeys() => FileTypes.Select(FileKey).Append(FolderKey);

    public sealed record Entry(string Key, string? Name, string Value);

    /// <summary>Was in die Registrierung gehört (Schlüssel, Wertname oder null für den Standardwert, Wert). Leer: Menü aus.</summary>
    public static List<Entry> Entries(string exe, IEnumerable<string> enabled)
    {
        var on = new HashSet<string>(enabled, StringComparer.OrdinalIgnoreCase);
        var list = new List<Entry>();
        var actions = Actions.Where(a => on.Contains(a.Id)).ToList();
        void Menu(string root, IEnumerable<ShellAction> items)
        {
            var mine = items.ToList();
            if (mine.Count == 0) return;
            list.Add(new Entry(root, "MUIVerb", L.T("Gimbo Konverter", "Gimbo Converter")));
            list.Add(new Entry(root, "Icon", $"\"{exe}\",0"));
            // Leerer Wert „SubCommands“: die Einträge stehen als Unterschlüssel unter shell (aufklappendes Untermenü).
            list.Add(new Entry(root, "SubCommands", ""));
            var n = 0;
            foreach (var a in mine)
            {
                var key = $@"{root}\shell\{++n:00}{a.Id}";
                list.Add(new Entry(key, "MUIVerb", a.Label));
                // Bis zu 100 gewählte Dateien (ohne: höchstens 15, danach zeigt der Explorer den Eintrag nicht).
                // Funktionen für genau eine Datei bzw. einen Ordner nur bei Einzelauswahl zeigen: sonst startete der Explorer je
                // gewählter Datei einen Auftrag, und das Programm nähme stillschweigend nur den ersten.
                list.Add(new Entry(key, "MultiSelectModel", a.Single ? "Single" : "Player"));
                list.Add(new Entry(key + @"\command", null, $"\"{exe}\" {ShellRequests.Argument} {a.Id} \"%1\""));
            }
        }
        foreach (var ext in FileTypes) Menu(FileKey(ext), actions.Where(a => a.Files));
        Menu(FolderKey, actions.Where(a => a.Folders));
        return list;
    }
}

/// <summary>
/// Aufträge aus dem Rechtsklickmenü an die laufende Instanz. Jeder vom Explorer gestartete Prozess legt seinen Auftrag als
/// kleine Datei ab (und meldet sich bei der laufenden Instanz); die laufende Instanz liest alle, fasst sie je Funktion
/// zusammen und führt sie aus. So landen 20 gewählte Dateien als eine Auswahl im Programm.
/// </summary>
public static class ShellRequests
{
    public const string Argument = "--aktion";

    public static string DefaultFolder => Path.Combine(Path.GetTempPath(), "GimboKonverter-Auftraege");

    /// <summary>Älter als das: liegen geblieben (Programm abgestürzt), werden verworfen statt Stunden später ausgeführt.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

    public sealed record Request(string Action, List<string> Paths);

    public static Request? Parse(IReadOnlyList<string> args)
    {
        var i = -1;
        for (var k = 0; k < args.Count; k++)
            if (string.Equals(args[k], Argument, StringComparison.OrdinalIgnoreCase)) { i = k; break; }
        if (i < 0 || i + 1 >= args.Count || ShellMenu.Find(args[i + 1]) is not { } action) return null;
        var paths = args.Skip(i + 2).Select(p => p.Trim().Trim('"')).Where(p => p.Length > 0).ToList();
        return paths.Count == 0 ? null : new Request(action.Id, paths);
    }

    private static long _sequence;

    public static string Write(string folder, Request request)
    {
        Directory.CreateDirectory(folder);
        // Sortiert nach Eingang: Zeit auf 100 ns, bei gleicher Zeit aus demselben Prozess der Zähler (sonst entschied die GUID zufällig).
        var name = $"{DateTime.UtcNow:yyyyMMddHHmmssfffffff}-{Interlocked.Increment(ref _sequence):D10}-{Guid.NewGuid():N}";
        var temp = Path.Combine(folder, name + ".tmp");
        File.WriteAllLines(temp, request.Paths.Prepend(request.Action));
        // Erst fertig geschrieben sichtbar machen: die laufende Instanz liest nur .txt.
        var file = Path.Combine(folder, name + ".txt");
        File.Move(temp, file);
        return file;
    }

    /// <summary>Alle wartenden Aufträge holen (und löschen), je Funktion zusammengefasst in der Reihenfolge des Eingangs.</summary>
    public static List<Request> Take(string folder, DateTime? nowUtc = null)
    {
        var result = new List<Request>();
        string[] files;
        try { files = Directory.GetFiles(folder, "*.txt"); }
        catch { return result; }
        var now = nowUtc ?? DateTime.UtcNow;
        foreach (var f in files.OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            string[] lines;
            DateTime written;
            try
            {
                written = File.GetLastWriteTimeUtc(f);
                lines = File.ReadAllLines(f);
                File.Delete(f);
            }
            catch
            {
                continue;
            }
            if (now - written > MaxAge || lines.Length < 2 || ShellMenu.Find(lines[0]) is not { } action) continue;
            var req = result.FirstOrDefault(r => r.Action == action.Id);
            if (req is null) result.Add(req = new Request(action.Id, []));
            foreach (var p in lines.Skip(1).Select(l => l.Trim()).Where(l => l.Length > 0))
                if (!req.Paths.Contains(p, StringComparer.OrdinalIgnoreCase)) req.Paths.Add(p);
        }
        // Liegen gebliebene halbe Dateien (Absturz beim Schreiben) aufräumen.
        try
        {
            foreach (var t in Directory.GetFiles(folder, "*.tmp"))
                if (now - File.GetLastWriteTimeUtc(t) > MaxAge) File.Delete(t);
        }
        catch
        {
        }
        return result;
    }
}
