using FilmKonverter.Core.Library;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

/// <summary>Passendes Profil für eine Auswahl (Rechtsklick „Komprimieren“, Ziehen auf die Startseite, Bibliothek).</summary>
/// <param name="Index">Stelle des Profils in der übergebenen Liste</param>
/// <param name="Sources">Auswahl in der Schreibweise des Quellordners (so kommt sie in die Warteschlange)</param>
/// <param name="InOutput">Teile der Auswahl, die im Zielordner liegen (Zielordner im Quellordner): Ergebnisse, nicht erneut komprimieren</param>
public sealed record SelectionMatch(int Index, List<string> Sources, List<string> InOutput);

public static class QueueSelection
{
    /// <summary>
    /// Erstes Profil, in dessen Quellordner alles Ausgewählte liegt. Erst nach der Schreibweise (schnell, ohne Netz), dann auch bei
    /// anderer Schreibweise desselben Ordners (Laufwerksbuchstabe gegen UNC, wie <see cref="Scanner.RelativeInside"/>): Früher landete
    /// „Z:\Downloads\Film.mkv“ bei einem Profil „\\SERVER\Downloads“ ohne Profil im Konvertieren. Die Pfade kommen dann in der
    /// Schreibweise des Profils zurück, sonst ließe die Warteschlange sie aus.
    /// </summary>
    /// <param name="roots">Quell- und Zielordner der Profile, das bevorzugte (gewählte) zuerst</param>
    /// <param name="relativeInside">Pfad relativ zum Ordner auch bei anderer Schreibweise, null = nicht darin (im Programm Scanner.RelativeInside)</param>
    /// <param name="outputInside">Zielordner in der Schreibweise der Quelle, wenn er darin liegt (im Programm ScanFilter.OutputInside)</param>
    public static SelectionMatch? Match(IReadOnlyList<string> sources, IReadOnlyList<(string InputDir, string OutputDir)> roots,
        Func<string, string, string?>? relativeInside = null, Func<string, string, string?>? outputInside = null)
    {
        if (sources.Count == 0) return null;
        relativeInside ??= Scanner.RelativeInside;
        outputInside ??= ScanFilter.OutputInside;
        for (var i = 0; i < roots.Count; i++)
        {
            var input = roots[i].InputDir;
            if (!string.IsNullOrWhiteSpace(input) && sources.All(s => Scanner.IsInside(s, input)))
                return Split(i, [.. sources], roots[i], outputInside);
        }
        for (var i = 0; i < roots.Count; i++)
        {
            var input = roots[i].InputDir;
            if (string.IsNullOrWhiteSpace(input)) continue;
            var mapped = MapInto(sources, input, relativeInside);
            if (mapped is not null) return Split(i, mapped, roots[i], outputInside);
        }
        return null;
    }

    // Alle Pfade in die Schreibweise des Quellordners; null, sobald einer nicht darin liegt. Je Ordner nur ein Nachsehen
    // (jedes legt eine Markierungsdatei an), nicht je Datei.
    private static List<string>? MapInto(IReadOnlyList<string> sources, string input, Func<string, string, string?> relativeInside)
    {
        var byDir = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var s in sources)
        {
            var path = PathText.TrimEnd(s);
            var dir = Path.GetDirectoryName(path);
            string? rel = null;
            if (!string.IsNullOrEmpty(dir))
            {
                if (!byDir.TryGetValue(dir, out var relDir)) byDir[dir] = relDir = relativeInside(dir, input);
                if (relDir is not null) rel = Path.Combine(relDir, Path.GetFileName(path));
            }
            // Der Quellordner selbst (oder ein Pfad ohne Ordner darüber): direkt nachsehen.
            rel ??= relativeInside(path, input);
            if (rel is null) return null;
            list.Add(rel.Length == 0 ? input : Path.Combine(input, rel));
        }
        return list;
    }

    private static SelectionMatch Split(int index, List<string> sources, (string InputDir, string OutputDir) root, Func<string, string, string?> outputInside)
    {
        // Zielordner im Quellordner: Was darin liegt, lässt der Scanner aus. Eingereiht verschwände es still aus der
        // Warteschlange, obwohl „kommt als Nächstes dran“ gemeldet wurde.
        var output = outputInside(root.InputDir, root.OutputDir);
        if (string.IsNullOrEmpty(output)) return new SelectionMatch(index, sources, []);
        var inOutput = sources.Where(s => Scanner.IsInside(s, output)).ToList();
        return new SelectionMatch(index, [.. sources.Except(inOutput)], inOutput);
    }
}
