using System.Text.RegularExpressions;

namespace FilmKonverter.Core.Util;

/// <summary>Kurzfassung der Release-Notizen für die Update-Anzeige (wie in Gimbo Wall): die Hauptpunkte aus dem
/// Abschnitt „### … Deutsch“ bzw. „### … English“ und die Zahl der Fehlerbehebungen aus dessen Tabelle.</summary>
public static class ReleaseNotes
{
    public static string Summary(string? notes, string version)
    {
        if (string.IsNullOrWhiteSpace(notes)) return "";
        var (wanted, other) = L.German ? ("Deutsch", "English") : ("English", "Deutsch");
        var m = Regex.Match(notes, $@"^#{{1,6}}[^\n]*\b{wanted}\b[^\n]*\n(?<s>.*?)(?=^#{{1,6}}[^\n]*\b{other}\b|\z)",
                            RegexOptions.Singleline | RegexOptions.Multiline);
        var section = m.Success ? m.Groups["s"].Value : notes;
        var points = section.Split('\n').Select(l => l.TrimEnd('\r'))
            .Where(l => l.StartsWith("* ", StringComparison.Ordinal) || l.StartsWith("- ", StringComparison.Ordinal))
            .Select(l => Clean(l[2..])).Where(t => t.Length > 0).Distinct().Take(4).ToList();
        var fixes = Regex.Matches(section, @"^\|\s*<picture>", RegexOptions.Multiline).Count;
        if (points.Count == 0 && fixes == 0) return "";
        var lines = points.Select(p => "✓  " + p).ToList();
        if (fixes > 0)
            lines.Add(points.Count == 0
                ? L.T($"{fixes} Fehlerbehebung{(fixes == 1 ? "" : "en")}", $"{fixes} fix{(fixes == 1 ? "" : "es")}")
                : L.T($"und {fixes} Fehlerbehebung{(fixes == 1 ? "" : "en")}", $"and {fixes} fix{(fixes == 1 ? "" : "es")}"));
        return L.T($"Das ist neu in {version}:", $"What's new in {version}:") + "\n" + string.Join("\n", lines);
    }

    private static string Clean(string line) =>
        Regex.Replace(line, @"\[([^\]]+)\]\([^)]*\)", "$1").Replace("**", "").Replace("`", "").Trim();
}
