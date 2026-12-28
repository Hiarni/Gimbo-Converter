using System.Text.RegularExpressions;

namespace FilmKonverter.Core.Library;

/// <summary>
/// Entfernt Vermerke längst verschwundener Dateien, sonst wachsen Merkliste und Prüfvermerke für immer. Sehr zurückhaltend: nur
/// sechs Monate alte, zu denen es weder Quelle noch Ausgabe gibt. Ginge einer zu Unrecht verloren, würde die Datei nur neu beurteilt.
/// </summary>
public static partial class MarkCleanup
{
    public static readonly TimeSpan MinAge = TimeSpan.FromDays(180);
    private static readonly TimeSpan Every = TimeSpan.FromDays(7);
    private const string StampFile = "vermerke-aufgeraeumt.txt";

    // Liegt in der Ablage, sobald ein PC sie für mehrere Quellen nutzt: die anderen kennen vielleicht nur eine davon und hielten
    // die Vermerke der übrigen für verwaist. Wird wöchentlich erneuert und gilt sonst nach MinAge nicht mehr (Quelle nur umgestellt).
    private const string SeveralFile = "mehrere-quellen.txt";

    [GeneratedRegex(@"^(?<name>.+)\.(G\d+|CQ\d+_G\d+|QP[\d-]+_G\d+|ok_G\d+_\d+_\d+|fehler_\d+)\.txt$", RegexOptions.IgnoreCase)]
    private static partial Regex MarkRx();

    [GeneratedRegex(@"^(?<name>.+)\.[^.]+\.\d+(\.quelle)?\.ok$", RegexOptions.IgnoreCase)]
    private static partial Regex VerifyRx();

    /// <summary>Höchstens einmal je Woche; Ergebnis: Zahl der entfernten Vermerke.</summary>
    public static int RunIfDue(string inputDir, string outputDir, CancellationToken ct = default)
    {
        var stamp = Path.Combine(DataStore.LocalRoot(outputDir), StampFile);
        try
        {
            if (DataStore.HasSeveralSources(outputDir))
            {
                var note = Path.Combine(DataStore.Marks(outputDir), SeveralFile);
                if (!NotedWithin(note, Every)) DataStore.WriteFile(outputDir, note, f => File.WriteAllText(f, FileLock.ComputerName));
                return 0;
            }
            // Beim ersten Mal nur vormerken: eine Woche Zeit, damit die anderen PCs ihre Quellen melden.
            if (!File.Exists(stamp))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(stamp)!);
                File.WriteAllText(stamp, DateTime.UtcNow.ToString("yyyy-MM-dd"));
                return 0;
            }
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp) is var age && age >= TimeSpan.Zero && age < Every) return 0;
            var n = Run(inputDir, outputDir, DateTime.UtcNow - MinAge, ct);
            if (n < 0) return 0;
            Directory.CreateDirectory(Path.GetDirectoryName(stamp)!);
            File.WriteAllText(stamp, DateTime.UtcNow.ToString("yyyy-MM-dd"));
            return n;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    // -1: gerade nicht sicher zu beurteilen (Ordner nicht erreichbar, mehrere Quellen teilen sich die Vermerke).
    public static int Run(string inputDir, string outputDir, DateTime olderThanUtc, CancellationToken ct)
    {
        if (DataStore.HasSeveralSources(outputDir) || NotedWithin(Path.Combine(DataStore.Marks(outputDir), SeveralFile), MinAge) || !Reachable(inputDir) || !Reachable(outputDir)) return -1;
        var n = 0;
        foreach (var (root, rx) in new[] { (DataStore.Marks(outputDir), MarkRx()), (DataStore.VerifyMarks(outputDir), VerifyRx()) })
        {
            if (!Directory.Exists(root)) continue;
            var old = new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc < olderThanUtc).Select(f => (File: f.FullName, Match: rx.Match(f.Name))).Where(x => x.Match.Success).ToList();
            foreach (var group in old.GroupBy(x => Path.GetDirectoryName(x.File)!, StringComparer.OrdinalIgnoreCase))
            {
                ct.ThrowIfCancellationRequested();
                var rel = Path.GetRelativePath(root, group.Key);
                var there = Names(Path.Combine(inputDir, rel));
                there.UnionWith(Names(Path.Combine(outputDir, rel)));
                var gone = group.Where(x => !there.Contains(MarkList.NameFor(x.Match.Groups["name"].Value))).ToList();
                // Ein weggefallenes NAS sieht aus wie ein leerer Ordner: vor dem Löschen noch einmal nachsehen.
                if (gone.Count > 0 && (!Reachable(inputDir) || !Reachable(outputDir))) return -1;
                foreach (var (file, _) in gone)
                {
                    File.Delete(file);
                    DataStore.BackupDelete(outputDir, file);
                    n++;
                }
            }
        }
        return n;
    }

    // Leer heißt nicht eingehängt oder abgeräumt: dann sagt „fehlt“ nichts aus.
    private static bool NotedWithin(string note, TimeSpan age) => File.Exists(note) && DateTime.UtcNow - File.GetLastWriteTimeUtc(note) < age;

    private static bool Reachable(string dir)
    {
        try { return Directory.Exists(dir) && Directory.EnumerateDirectories(dir).Any(d => !Scanner.ExcludedFolders.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)) || Directory.Exists(dir) && Directory.EnumerateFiles(dir).Any(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static HashSet<string> Names(string dir) => Directory.Exists(dir)
        ? Directory.EnumerateFiles(dir).Select(f => MarkList.NameFor(Path.GetFileNameWithoutExtension(f))).ToHashSet(StringComparer.OrdinalIgnoreCase)
        : [];
}
