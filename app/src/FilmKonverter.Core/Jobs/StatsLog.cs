using System.Text;
using System.Text.Json;
using FilmKonverter.Core.Library;

namespace FilmKonverter.Core.Jobs;

public sealed class StatsRecord
{
    public DateTime TimeUtc { get; set; }
    public string Machine { get; set; } = "";
    public string Profile { get; set; } = "";
    public string Encoder { get; set; } = "";
    public string File { get; set; } = "";
    public string Group { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string Reason { get; set; } = "";
    public long SourceBytes { get; set; }
    public long OutputBytes { get; set; }
    public long GainBytes { get; set; }
    public double DurationSeconds { get; set; }
    public double EncodeSeconds { get; set; }
    public string SourceCodec { get; set; } = "";
    public int SourceHeight { get; set; }
    public int OutputHeight { get; set; }
    public bool AudioOnly { get; set; }
    public double? Ssim { get; set; }
    public bool SsimLow { get; set; }

    public bool IsSuccess => Outcome is "Encoded" or "Replaced";

    public double Ratio => SourceBytes > 0 && OutputBytes > 0 ? OutputBytes / (double)SourceBytes : 0;

    public double Speed => EncodeSeconds > 0 ? DurationSeconds / EncodeSeconds : 0;
}

public static class StatsLog
{
    // Derselbe Lock wie der Abgleich der Protokolle (DataStore.Sync): sonst kopiert ein Abgleich zwischen den beiden
    // Schreibschritten eines Datensatzes (Sicherung, dann gemeinsam) die laengere Fassung hinueber, und er steht doppelt.
    private static object WriteLock => DataStore.StatsLock;
    private static readonly JsonSerializerOptions Json = new();

    public static string Folder(string outputRoot) => DataStore.Stats(outputRoot);

    public static bool Append(string outputRoot, StatsRecord r)
    {
        if (string.IsNullOrWhiteSpace(outputRoot)) return false;
        var name = FileName(r.Machine);
        var line = JsonSerializer.Serialize(r, Json) + "\n";
        lock (WriteLock)
        {
            var (dir, backup) = DataStore.StatsDirs(outputRoot);
            var saved = backup is not null && AppendLine(Path.Combine(backup, name), line);
            return AppendLine(Path.Combine(dir, name), line) || saved;
        }
    }

    internal static string FileName(string machine)
    {
        var bad = Path.GetInvalidFileNameChars();
        // Eigene Datensätze mit der Kennung der Installation: zwei PCs mit gleichem Namensanfang überschrieben sich sonst im Abgleich.
        var id = machine == FileLock.ComputerName ? "-" + FileLock.MachineId[..Math.Min(6, FileLock.MachineId.Length)] : "";
        return new string((machine + id).Select(c => bad.Contains(c) ? '_' : c).ToArray()) + ".jsonl";
    }

    private static bool AppendLine(string file, string line)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var fs = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            if (fs.Length > 0)
            {
                fs.Seek(-1, SeekOrigin.End);
                if (fs.ReadByte() != '\n') line = "\n" + line;
            }
            fs.Seek(0, SeekOrigin.End);
            var bytes = new UTF8Encoding(false).GetBytes(line);
            fs.Write(bytes, 0, bytes.Length);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Failed: Ziele, deren Protokolle nicht archiviert werden konnten. Im Aussetzer der Ablage gilt der lokale
    /// Vermerk des Zurücksetzens, der Abgleich übernimmt ihn danach.</summary>
    public static (int Archived, List<string> Failed) Archive(IEnumerable<string> outputRoots)
    {
        var n = 0;
        var failed = new List<string>();
        var stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        foreach (var root in outputRoots.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            lock (WriteLock)
            {
                var (dir, backup) = DataStore.StatsDirs(root);
                // Zeit des Zurücksetzens nach der Uhr des Servers: ginge dieser PC vor, verschwänden sonst die Einträge
                // der anderen PCs aus der Zeit bis dahin für immer.
                var now = Scanner.ServerUtcNow(dir);
                try
                {
                    if (Directory.Exists(dir))
                    {
                        n += DataStore.ArchiveLogs(dir, stamp, out var stuck);
                        // Liest gerade ein anderer PC (Statistik-Seite, Platzprognose), ist die Datei nur kurz gesperrt.
                        for (var i = 0; stuck > 0 && i < 3; i++)
                        {
                            Thread.Sleep(500);
                            n += DataStore.ArchiveLogs(dir, stamp, out stuck);
                        }
                        if (!DataStore.WriteReset(dir, now) || stuck > 0) failed.Add(root);
                    }
                }
                catch { failed.Add(root); }
                try
                {
                    if (backup is not null && Directory.Exists(backup))
                    {
                        // Blieb ein Spiegel liegen, ohne Vermerk: dann archiviert der nächste Abgleich ihn, statt dass die alte,
                        // längere Kopie die neue gemeinsame Datei eines anderen PCs überschreibt.
                        DataStore.ArchiveLogs(backup, stamp, out var stuckLocal);
                        if (stuckLocal == 0) DataStore.WriteReset(backup, now);
                    }
                }
                catch { }
            }
        }
        return (n, failed);
    }

    /// <summary>Alle Datensätze seit dem letzten Zurücksetzen. <paramref name="after"/>: nur jüngere; Protokolle, die seitdem
    /// nicht mehr geschrieben wurden, werden dann gar nicht gelesen.</summary>
    private static readonly TimeSpan ResetSlack = TimeSpan.FromMinutes(10);

    public static List<StatsRecord> ReadAll(IEnumerable<string> outputRoots, DateTime? after = null)
    {
        var list = new List<StatsRecord>();
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Mit Archiv kann dieselbe Zeile in zwei Dateien stehen (beim Abgleich zurückgeschrieben): nur einmal zählen.
        var seenLines = after is null ? null : new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in outputRoots.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var dir = Folder(root);
            try
            {
                if (!Directory.Exists(dir)) continue;
                // Mit „after“ zählt, was seither geschrieben wurde, auch wenn die Statistik inzwischen zurückgesetzt und archiviert ist.
                var since = after is null ? DataStore.ReadReset(dir) : DateTime.MinValue;
                var archive = Path.Combine(dir, "Archiv");
                var files = Directory.EnumerateFiles(dir, "*.jsonl");
                if (after is not null && Directory.Exists(archive)) files = files.Concat(Directory.EnumerateFiles(archive, "*.jsonl", SearchOption.AllDirectories));
                foreach (var f in files)
                {
                    var fi = new FileInfo(f);
                    // Dateizeit kommt von der NAS-Uhr, after von diesem PC: mit Spielraum, sonst fehlen frische Einträge.
                    if (after is { } a && fi.LastWriteTimeUtc < a - ResetSlack) continue;
                    // Mit Archiv entscheiden die Zeilen: alte und neue Datei können gleich heißen, gleich lang und gleich alt sein.
                    if (after is null && !seenFiles.Add($"{fi.Name}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}")) continue;
                    using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var sr = new StreamReader(fs);
                    while (sr.ReadLine() is { } line)
                    {
                        if (line.Length < 2) continue;
                        try
                        {
                            // 10 min Spielraum: die Zeit des Zurücksetzens stammt von einem PC, ein nachgehender schriebe sonst unsichtbar.
                            // Das eigentliche Zurücksetzen erledigt das Archivieren der Protokolle. Gemerkt werden nur die neuen Zeilen.
                            if (JsonSerializer.Deserialize<StatsRecord>(line, Json) is { } r && (since == DateTime.MinValue || r.TimeUtc >= since - ResetSlack) && (after is null || r.TimeUtc > after)
                                && (seenLines is null || seenLines.Add(line))) list.Add(r);
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
        }
        return list.OrderBy(r => r.TimeUtc).ToList();
    }
}
