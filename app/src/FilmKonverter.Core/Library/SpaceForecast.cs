using System.Text.Json;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Library;

public sealed class AnalysisSnapshot
{
    public string Profile { get; set; } = "";
    public string OutputDir { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    /// <summary>Alle und fertige Dateien der Analyse; 0 in Ständen vor 4.3.0.</summary>
    public int Files { get; set; }
    public int DoneFiles { get; set; }
    public int OpenFiles { get; set; }
    public long OpenBytes { get; set; }
    public long EstimatedOutputBytes { get; set; }
    // Relativ zum Quellordner, wie StatsRecord.File: nur deren Kodierungen verringern den geschätzten Bedarf.
    public List<string> OpenRelative { get; set; } = [];

    public static AnalysisSnapshot From(string profile, string outputDir, LibraryAnalysis a)
    {
        var open = a.Files.Where(f => f.State == AnalysisState.Open).ToList();
        return new AnalysisSnapshot
        {
            Profile = profile,
            OutputDir = outputDir,
            // Beginn, nicht Ende: was ein anderer PC während einer langen Analyse kodiert, zählt als seither fertig.
            CreatedUtc = DateTime.UtcNow - a.Took,
            Files = a.Files.Count,
            DoneFiles = a.Files.Count(f => f.State == AnalysisState.Done),
            OpenFiles = open.Count,
            OpenBytes = open.Sum(f => f.SourceBytes),
            EstimatedOutputBytes = open.Sum(f => f.EstimatedBytes),
            OpenRelative = open.Select(f => f.Relative).ToList(),
        };
    }
}

public sealed record SpaceVerdict(bool Warn, long FreeBytes, long NeededBytes, double Fraction, string Text);

public static class SpaceForecast
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Dictionary<string, AnalysisSnapshot> Load(string file)
    {
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<Dictionary<string, AnalysisSnapshot>>(File.ReadAllText(file), Json) is { } d)
                return new Dictionary<string, AnalysisSnapshot>(d, StringComparer.OrdinalIgnoreCase);
        }
        catch { }
        return new(StringComparer.OrdinalIgnoreCase);
    }

    public static void Save(string file, Dictionary<string, AnalysisSnapshot> data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            // Über eine Temp-Datei: ein Absturz beim Schreiben ließe sonst eine unlesbare Datei und alle Analyse-Stände wären weg.
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Json));
            File.Move(temp, file, overwrite: true);
        }
        catch { }
    }

    // Zahl und Einheit nie trennen: geschütztes Leerzeichen statt des normalen in „1,50 GB“.
    private static string Size(long bytes) => Fmt.Size(bytes).Replace(' ', '\u00A0');

    public static SpaceVerdict Evaluate(AnalysisSnapshot snap, long freeBytes, long reserveBytes, IEnumerable<StatsRecord> stats)
    {
        // Nur neu Kodiertes war in der Analyse offen (Schätzung); „Replaced“ ersetzt eine schon vorhandene Ausgabe und braucht keinen neuen Platz.
        // Seither neu dazugekommene Dateien waren nie geschätzt: nicht abziehen. Ältere Stände ohne Liste: alle abziehen.
        var open = snap.OpenRelative.Count > 0 ? new HashSet<string>(snap.OpenRelative, StringComparer.OrdinalIgnoreCase) : null;
        // Zweimal kodiert (Ausgabe gelöscht, zwei PCs zugleich): auf der Platte liegt nur die letzte.
        var written = stats.Where(r => r.TimeUtc > snap.CreatedUtc && r.Outcome == "Encoded" && (open is null || open.Contains(r.File)))
            .OrderByDescending(r => r.TimeUtc).DistinctBy(r => r.File, StringComparer.OrdinalIgnoreCase).Sum(r => r.OutputBytes);
        var needed = Math.Max(0, snap.EstimatedOutputBytes - written);
        var usable = Math.Max(0, freeBytes - reserveBytes);
        if (freeBytes < 0 || needed == 0) return new SpaceVerdict(false, freeBytes, needed, 1, "");
        var fraction = Math.Min(1, usable / (double)needed);
        if (usable >= needed)
            return new SpaceVerdict(false, freeBytes, needed, 1,
                L.T($"Platz reicht: {Size(freeBytes)} frei, für den Rest werden etwa {Size(needed)} gebraucht.",
                    $"Space is sufficient: {Size(freeBytes)} free, about {Size(needed)} needed for the rest."));
        var date = snap.CreatedUtc.ToLocalTime().ToString(L.German ? "dd.MM." : "d MMM", L.Culture);
        return new SpaceVerdict(true, freeBytes, needed, fraction,
            L.T($"Speicherplatz wird knapp: Im Ziel sind {Size(freeBytes)} frei" + (reserveBytes > 0 ? $" (davon {Size(reserveBytes)} Reserve)" : "")
                + $", für den Rest der Bibliothek werden laut Analyse vom {date} etwa {Size(needed)} gebraucht. Das reicht für etwa {fraction * 100:N0}\u00A0%.",
                $"Disk space is getting tight: {Size(freeBytes)} free in the target" + (reserveBytes > 0 ? $" ({Size(reserveBytes)} of it reserve)" : "")
                + $", the rest of the library needs about {Size(needed)} according to the analysis of {date}. That is enough for about {fraction * 100:N0}\u00A0%."));
    }
}
