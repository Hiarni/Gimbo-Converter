namespace FilmKonverter.Core.Library;

public static class MarkList
{
    public static string MarkFile(LibraryPaths p, string tag) => MarkFile(p.MarkDir, p, tag);

    // Der Ordner wird je Aufruf einmal bestimmt (MarkDir fragt die Ablage), damit Pruefen und Schreiben am selben Ort passieren.
    private static string MarkFile(string dir, LibraryPaths p, string tag) => Path.Combine(dir, $"{p.Name}.{tag}.txt");

    public static bool IsMarked(LibraryPaths p, string tag)
    {
        var dir = p.MarkDir;
        var file = MarkFile(dir, p, tag);
        if (File.Exists(file)) return ForThisSource(file, p);
        if (!Directory.Exists(dir)) return false;
        try
        {
            return Directory.EnumerateFiles(dir, $"{p.Name}.CQ*_{tag}.txt").Any(f => ForThisSource(f, p))
                || Directory.EnumerateFiles(dir, $"{p.Name}.QP*_{tag}.txt").Any(f => ForThisSource(f, p));
        }
        catch
        {
            return false;
        }
    }

    // Schreibfehler im gemeinsamen Ordner landen nicht im Nichts: DataStore.WriteFile schreibt dann lokal und merkt vor.
    public static bool Mark(LibraryPaths p, string tag, string reason, string settingsText, int limit)
    {
        try
        {
            var bytes = Jobs.FileReplace.Stamp(p.Source).Bytes;
            var text = $"{reason} - {settingsText} - Grenze {limit} - {FileLock.ComputerName} - Quelle {p.Source}" + (bytes >= 0 ? $" - Bytes {bytes}" : "");
            return DataStore.WriteFile(p.OutputRoot, MarkFile(p.MarkDir, p, tag), f => File.WriteAllText(f, text));
        }
        catch
        {
            return false;
        }
    }

    // Ersetzt z. B. Radarr die Quelle unter demselben Namen durch eine andere Fassung, gilt der Vermerk nicht mehr (sonst für immer
    // „schon versucht“). Vermerke älterer Versionen ohne Größe und eine gerade nicht lesbare Quelle gelten weiter.
    internal static bool ForThisSource(string markFile, LibraryPaths p)
    {
        try
        {
            var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(markFile), @" - Bytes (\d+)\s*$");
            if (!m.Success) return true;
            var now = Jobs.FileReplace.Stamp(p.Source).Bytes;
            return now < 0 || now.ToString(System.Globalization.CultureInfo.InvariantCulture) == m.Groups[1].Value;
        }
        catch
        {
            return true;
        }
    }

    public static string OkFile(LibraryPaths p, string tag, long sourceBytes, long outputBytes) => OkFile(p.MarkDir, p, tag, sourceBytes, outputBytes);

    private static string OkFile(string dir, LibraryPaths p, string tag, long sourceBytes, long outputBytes) =>
        Path.Combine(dir, $"{p.Name}.ok_{tag}_{sourceBytes}_{outputBytes}.txt");

    public static bool IsOk(LibraryPaths p, string tag, long sourceBytes, long outputBytes) =>
        File.Exists(OkFile(p, tag, sourceBytes, outputBytes));

    public static bool MarkOk(LibraryPaths p, string tag, long sourceBytes, long outputBytes)
    {
        try
        {
            var text = $"erfuellt die Vorgaben - {DateTime.Now:yyyy-MM-dd HH:mm} - {FileLock.ComputerName}";
            var file = OkFile(p.MarkDir, p, tag, sourceBytes, outputBytes);
            if (!DataStore.WriteFile(p.OutputRoot, file, f => File.WriteAllText(f, text))) return false;
            // Vermerke früherer Größen (ersetzte Quelle oder Ausgabe) gelten nie mehr: entfernen, sonst wachsen sie nur.
            var rx = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(p.Name) + @"\.ok_" + System.Text.RegularExpressions.Regex.Escape(tag) + @"_\d+_\d+\.txt$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (var old in Directory.EnumerateFiles(Path.GetDirectoryName(file)!, p.Name + ".ok_*.txt"))
            {
                if (!rx.IsMatch(Path.GetFileName(old)) || string.Equals(old, file, StringComparison.OrdinalIgnoreCase)) continue;
                try { File.Delete(old); DataStore.BackupDelete(p.OutputRoot, old); } catch { }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string VerifyFile(string outputRoot, string outputFile, long size)
    {
        var rel = Path.GetRelativePath(outputRoot, outputFile);
        return Path.Combine(DataStore.VerifyMarks(outputRoot), rel + "." + size + ".ok");
    }

    public static bool IsVerified(string outputRoot, string outputFile, long size) => File.Exists(VerifyFile(outputRoot, outputFile, size));

    // Geprüfte Größen je Datei (Pfad relativ zum Ziel), mit einer einzigen Ordnersuche statt einer Abfrage je Datei.
    public static Dictionary<string, HashSet<long>> VerifiedSizes(string outputRoot)
    {
        var map = new Dictionary<string, HashSet<long>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var dir = DataStore.VerifyMarks(outputRoot);
            if (!Directory.Exists(dir)) return map;
            foreach (var f in Directory.EnumerateFiles(dir, "*.ok", SearchOption.AllDirectories))
            {
                var m = System.Text.RegularExpressions.Regex.Match(Path.GetRelativePath(dir, f), @"^(?<f>.+)\.(?<n>[0-9]+)\.ok$");
                if (!m.Success || !long.TryParse(m.Groups["n"].Value, out var n)) continue;
                if (!map.TryGetValue(m.Groups["f"].Value, out var set)) map[m.Groups["f"].Value] = set = [];
                set.Add(n);
            }
        }
        catch
        {
        }
        return map;
    }

    // Video unverändert aus einem schon beschädigten Original übernommen: Zahl der Dekodierfehler der ganzen Datei, leer solange
    // unbekannt. Eigener Name, damit die Datei nicht als geprüft gilt; „.ok“ am Ende, damit Umbenennen den Vermerk mitnimmt.
    public static string SourceDamagedFile(string outputRoot, string outputFile, long size) =>
        VerifyFile(outputRoot, outputFile, size)[..^".ok".Length] + ".quelle.ok";

    public static bool MarkSourceDamaged(string outputRoot, string outputFile, long size, int? errors)
    {
        try
        {
            var text = errors?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
            return DataStore.WriteFile(outputRoot, SourceDamagedFile(outputRoot, outputFile, size), f => File.WriteAllText(f, text));
        }
        catch
        {
            return false;
        }
    }

    // null: kein Vermerk, -1: Fehlerzahl noch unbekannt.
    public static int? SourceErrors(string outputRoot, string outputFile, long size)
    {
        try
        {
            var f = SourceDamagedFile(outputRoot, outputFile, size);
            if (!File.Exists(f)) return null;
            return int.TryParse(File.ReadAllText(f).Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1;
        }
        catch
        {
            return null;
        }
    }

    public static bool MarkVerified(string outputRoot, string outputFile, long size, string how)
    {
        try
        {
            var text = $"geprueft {how} - {DateTime.Now:yyyy-MM-dd HH:mm} - {FileLock.ComputerName}";
            var file = VerifyFile(outputRoot, outputFile, size);
            if (!DataStore.WriteFile(outputRoot, file, f => File.WriteAllText(f, text))) return false;
            // Vermerke früherer Größen derselben Datei gelten nie mehr: entfernen, sonst wachsen die Prüfvermerke nur.
            var name = Path.GetFileName(outputFile);
            var rx = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(name) + @"\.\d+\.ok$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (var old in Directory.EnumerateFiles(Path.GetDirectoryName(file)!, name + ".*.ok"))
            {
                if (!rx.IsMatch(Path.GetFileName(old)) || string.Equals(old, file, StringComparison.OrdinalIgnoreCase)) continue;
                try { File.Delete(old); DataStore.BackupDelete(outputRoot, old); } catch { }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static IEnumerable<string> OwnMarks(string dir, string name)
    {
        if (!Directory.Exists(dir)) return [];
        var rx = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(name)
            + @"\.(G\d+|CQ\d+_G\d+|QP[\d-]+_G\d+|ok_G\d+_\d+_\d+|fehler_\d+)\.txt$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        try { return Directory.EnumerateFiles(dir, name + ".*.txt").Where(f => rx.IsMatch(Path.GetFileName(f))).ToList(); }
        catch { return []; }
    }

    public static int Clear(string outputRoot, string outputFile)
    {
        var rel = Path.GetDirectoryName(Path.GetRelativePath(outputRoot, outputFile)) ?? "";
        var dir = rel.Length == 0 ? DataStore.Marks(outputRoot) : Path.Combine(DataStore.Marks(outputRoot), rel);
        if (!Directory.Exists(dir)) return 0;
        var name = Path.GetFileNameWithoutExtension(outputFile);
        var n = 0;
        foreach (var f in OwnMarks(dir, name))
        {
            try { File.Delete(f); n++; DataStore.BackupDelete(outputRoot, f); } catch { }
        }
        return n;
    }
}
