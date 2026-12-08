using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Jobs;

/// <summary>Wie weit eine laufende Datei ist (0…1), für Ring, Karte und Menü am Infobereich und die Taskleiste.</summary>
public static class RunProgress
{
    /// <summary>
    /// Anteil der Datei nach einer Fortschrittsmeldung. Beim Komprimieren zählt nur das Kodieren („Encoding“); die Prüfung danach
    /// („Decode“) und die Probeläufe der Zielqualität lassen den Wert stehen. Die anderen Laufarten haben nur eine Hauptstufe
    /// (Prüflauf „Decode“, Nachbessern „Bereinigen“), dort zählt jede Meldung. Früher zählte überall nur „Encoding“, und
    /// Prüflauf, Nachbessern und Testmodus standen bis zum Schluss auf 0 %.
    /// </summary>
    /// <param name="previous">bisheriger Anteil der Datei</param>
    public static double SlotFraction(RunKind kind, string stage, ProgressInfo pi, double previous)
    {
        if (pi.FileFraction >= 0 && !double.IsNaN(pi.FileFraction)) return Math.Min(pi.FileFraction, 1);
        if (double.IsNaN(pi.Fraction) || pi.Fraction <= 0) return previous;
        var main = kind is not (RunKind.Library or RunKind.Queue) || stage == "Encoding";
        return main ? Math.Min(pi.Fraction, 1) : previous;
    }

    /// <summary>Anteil der ganzen Datei, wenn sie aus mehreren gleich langen Ausschnitten besteht (Testmodus).</summary>
    public static double ClipFraction(int index, int count, double clipFraction)
    {
        if (count <= 0) return -1;
        var f = double.IsNaN(clipFraction) ? 0 : Math.Clamp(clipFraction, 0, 1);
        return Math.Clamp((index + f) / count, 0, 1);
    }
}
