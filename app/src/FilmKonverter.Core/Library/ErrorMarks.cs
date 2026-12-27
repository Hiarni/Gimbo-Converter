using System.Text.RegularExpressions;

namespace FilmKonverter.Core.Library;

public sealed record ErrorMark(string File, string Name, long SourceBytes, int Count, DateTime Time, string Machine, string Reason)
{
    public int OwnCount { get; init; }

    public bool Blocks => OwnCount >= ErrorMarks.MaxFailures;
}

public static partial class ErrorMarks
{
    // Windows kürzt Rechnernamen auf 15 Zeichen: mit der Kennung der Installation zählen zwei gleich beginnende PCs nicht als einer.
    // Zeilen älterer Versionen tragen nur den Namen und zählen weiter als eigene.
    private static string OwnTag => $"{FileLock.ComputerName} ({FileLock.MachineId[..Math.Min(6, FileLock.MachineId.Length)]})";

    private static bool IsOwn(string field) =>
        field.Trim().Equals(OwnTag, StringComparison.OrdinalIgnoreCase) || field.Trim().Equals(FileLock.ComputerName, StringComparison.OrdinalIgnoreCase);

    private static string MachineOf(string field) => MachineTagRx().Replace(field.Trim(), "");

    [GeneratedRegex(@" \([0-9A-Za-z]{1,6}\)$")]
    private static partial Regex MachineTagRx();

    public const int MaxFailures = 2;

    [GeneratedRegex(@"^(?<name>.+)\.fehler_(?<bytes>\d+)\.txt$", RegexOptions.IgnoreCase)]
    private static partial Regex MarkName();

    public static string FileFor(LibraryPaths p, long sourceBytes) => Path.Combine(p.MarkDir, $"{MarkList.NameFor(p.Name)}.fehler_{sourceBytes}.txt");

    public static bool TryParseName(string file, out string name, out long sourceBytes)
    {
        var m = MarkName().Match(Path.GetFileName(file));
        name = m.Success ? m.Groups["name"].Value : "";
        sourceBytes = 0;
        return m.Success && long.TryParse(m.Groups["bytes"].Value, out sourceBytes);
    }

    public static ErrorMark? Read(string file)
    {
        if (!TryParseName(file, out var name, out var bytes)) return null;
        try
        {
            var lines = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).ToList();
            if (lines.Count == 0) return null;
            var parts = lines[^1].Split(" - ", 4);
            var own = lines.Count(l => l.Split(" - ", 4) is { Length: > 2 } p && IsOwn(p[2]));
            return new ErrorMark(file, name, bytes, lines.Count, File.GetLastWriteTime(file),
                parts.Length > 2 ? MachineOf(parts[2]) : "", parts.Length > 3 ? parts[3].Trim() : lines[^1].Trim()) { OwnCount = own };
        }
        catch
        {
            return null;
        }
    }

    public static ErrorMark? Get(LibraryPaths p, long sourceBytes)
    {
        var f = FileFor(p, sourceBytes);
        try { return File.Exists(f) ? Read(f) : null; }
        catch { return null; }
    }

    public static Action<string>? AfterWriteForTests { get; set; }

    public static int Add(LibraryPaths p, long sourceBytes, string reason)
    {
        try
        {
            // Ordner einmal bestimmen: Aufraeumen, Lesen und Schreiben passieren so in derselben Ablage.
            var dir = p.MarkDir;
            var f = Path.Combine(dir, $"{MarkList.NameFor(p.Name)}.fehler_{sourceBytes}.txt");
            foreach (var old in Own(dir, p).Where(o => !SamePath(o, f))) TryDelete(p, old);
            var text = string.Join(" ", reason.Split('\r', '\n').Select(x => x.Trim()).Where(x => x.Length > 0));
            var count = 0;
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm} - {OwnTag} - {text}";
            var firstCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            // Faellt der gemeinsame Ordner gerade weg, schreibt WriteFile lokal weiter (dort liegt die Sicherung der
            // bisherigen Zeilen) und merkt den Vermerk fuer den naechsten Abgleich vor, statt ihn zu verlieren.
            var ok = DataStore.WriteFile(p.OutputRoot, f, target =>
            {
                var lines = File.Exists(target) ? File.ReadAllLines(target).Where(l => l.Trim().Length > 0).ToList() : [];
                // Zweiter Versuch, nachdem nur die Antwort des NAS verloren ging: die Zeile steht schon da, nicht doppelt zählen.
                var before = firstCount.TryAdd(target, lines.Count) ? lines.Count : firstCount[target];
                if (lines.Count == before + 1 && lines[^1] == $"{lines.Count} - {line}")
                {
                    count = lines.Count;
                    return;
                }
                lines.Add($"{lines.Count + 1} - {line}");
                // Über eine Hilfsdatei: reißt das Schreiben ab (NAS weg), bleibt der bisherige Zähler, statt bei 0 neu zu beginnen.
                var tmp = target + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
                try
                {
                    File.WriteAllLines(tmp, lines);
                    File.Move(tmp, target, overwrite: true);
                    AfterWriteForTests?.Invoke(target);
                }
                finally
                {
                    try { File.Delete(tmp); } catch { }
                }
                count = lines.Count;
            });
            return ok ? count : 0;
        }
        catch
        {
            return 0;
        }
    }

    public static int Clear(LibraryPaths p)
    {
        var n = 0;
        foreach (var f in Own(p.MarkDir, p)) if (TryDelete(p, f)) n++;
        return n;
    }

    private static List<string> Own(string dir, LibraryPaths p)
    {
        try
        {
            if (!Directory.Exists(dir)) return [];
            var own = MarkList.NameFor(p.Name);
            return Directory.EnumerateFiles(dir, own + ".fehler_*.txt")
                .Where(f => TryParseName(f, out var name, out _) && name.Equals(own, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        catch
        {
            return [];
        }
    }

    private static bool SamePath(string a, string b) => string.Equals(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);

    private static bool TryDelete(LibraryPaths p, string f)
    {
        try
        {
            File.Delete(f);
            DataStore.BackupDelete(p.OutputRoot, f);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
