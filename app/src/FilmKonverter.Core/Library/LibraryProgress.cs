using FilmKonverter.Core.Jobs;

namespace FilmKonverter.Core.Library;

/// <summary>Stand der Bibliothek für die Startseite: letzte Analyse, fortgeschrieben mit allem, was seither fertig wurde.</summary>
public sealed record LibraryProgress(int Files, int Done, int OpenFiles, long OpenBytes, long ExpectedGain)
{
    public double Percent => Files > 0 ? Math.Clamp(Done * 100d / Files, 0, 100) : 0;

    /// <summary>null, wenn die Analyse von einer älteren Version stammt (ohne Gesamtzahl) oder leer war.</summary>
    public static LibraryProgress? From(AnalysisSnapshot snap, IEnumerable<StatsRecord> stats)
    {
        if (snap.Files <= 0) return null;
        // Nur was in der Analyse offen war: neu dazugekommene Dateien stehen nicht in der Gesamtzahl.
        var open = new HashSet<string>(snap.OpenRelative, StringComparer.OrdinalIgnoreCase);
        var since = stats.Where(r => r.TimeUtc > snap.CreatedUtc && r.IsSuccess && open.Contains(r.File))
            .DistinctBy(r => r.File, StringComparer.OrdinalIgnoreCase).ToList();
        var bytes = Math.Max(0, snap.OpenBytes - since.Sum(r => r.SourceBytes));
        var gain = snap.OpenBytes > 0 ? Math.Max(0, snap.OpenBytes - snap.EstimatedOutputBytes) * (bytes / (double)snap.OpenBytes) : 0;
        return new LibraryProgress(snap.Files, Math.Min(snap.Files, snap.DoneFiles + since.Count), Math.Max(0, snap.OpenFiles - since.Count), bytes, (long)gain);
    }
}

/// <summary>Was an einem Tag fertig wurde, alle PCs zusammen.</summary>
public sealed record RecentDay(DateTime Date, DateTime Last, int Files, long GainBytes)
{
    public static List<RecentDay> From(IEnumerable<StatsRecord> stats, int count) =>
        stats.Where(r => r.IsSuccess).Select(r => (Local: r.TimeUtc.ToLocalTime(), r.GainBytes)).GroupBy(r => r.Local.Date)
            .OrderByDescending(g => g.Key).Take(count)
            .Select(g => new RecentDay(g.Key, g.Max(r => r.Local), g.Count(), g.Sum(r => r.GainBytes))).ToList();
}
