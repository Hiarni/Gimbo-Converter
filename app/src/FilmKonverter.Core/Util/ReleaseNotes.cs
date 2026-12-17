using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FilmKonverter.Core.Util;

/// <summary>Eine Version im eingebauten Changelog: Hauptpunkte und Fehlerbehebungen (wie Gimbo Defragger und Gimbo Wall).</summary>
public sealed record ChangelogEntry(string Version, string[] Points, string[] Fixes)
{
    public string FixTitle => Fixes.Length switch
    {
        0 => "",
        1 => L.T("1 Fehlerbehebung", "1 fix"),
        _ => L.T($"{Fixes.Length} Fehlerbehebungen", $"{Fixes.Length} fixes"),
    };
    public string Teaser => Points.Length > 0 ? Points[0] : FixTitle; // reine Fehlerbehebungs-Versionen
}

/// <summary>Liest Release-Notizen und Changelog für die Anzeige in der App (Vorbild Gimbo Defragger, ReleaseNotes).</summary>
public static class ReleaseNotes
{
    private const RegexOptions Html = RegexOptions.IgnoreCase | RegexOptions.Singleline;

    /// <summary>Neuerungen eines Updates: die Hauptpunkte (höchstens 4) aus dem Teil „### … Deutsch“ bzw. „English“ der
    /// Release-Notizen und die Zahl der Fehlerbehebungen; ohne Notizen ein Hinweis.</summary>
    public static string Summary(string? notes)
    {
        var points = Peek(notes);
        var fixes = FixCount(notes);
        var lines = points.Select(p => "✓  " + p).ToList();
        if (fixes > 0)
            lines.Add(points.Length == 0
                ? L.T($"{fixes} Fehlerbehebung{(fixes == 1 ? "" : "en")}", $"{fixes} fix{(fixes == 1 ? "" : "es")}")
                : L.T($"und {fixes} Fehlerbehebung{(fixes == 1 ? "" : "en")}", $"and {fixes} fix{(fixes == 1 ? "" : "es")}"));
        return lines.Count > 0 ? string.Join("\n", lines) : L.T("Keine Versionshinweise verfügbar.", "Release notes are unavailable.");
    }

    public static string[] Peek(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return [];
        var content = Regex.Replace(Section(body) ?? body, @"<details\b.*?</details>|<!--.*?-->", "", Html);
        var points = new List<string>();
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.TrimEnd();
            // nur Punkte der obersten Ebene: Setup-Hinweis, Tabellen und Links sind keine
            if (line.Length > 2 && line[1] == ' ' && line[0] is '*' or '-' && Clean(line[2..]) is { Length: > 0 } text)
                points.Add(text);
        }
        return points.Distinct().Take(4).ToArray();
    }

    /// <summary>Zeilen der Fehler-Tabelle („| &lt;picture&gt;… | Text |“) im Teil dieser Sprache.</summary>
    public static int FixCount(string? body) => string.IsNullOrWhiteSpace(body) ? 0
        : Regex.Matches(Section(body) ?? body, @"^\|\s*<picture>", RegexOptions.Multiline).Count;

    private static string? Section(string body)
    {
        var (wanted, other) = L.German ? ("Deutsch", "English") : ("English", "Deutsch");
        var section = Regex.Match(body, $@"^#{{1,6}}[^\r\n]*\b{wanted}\b[^\r\n]*\r?\n(?<notes>.*?)(?=^#{{1,6}}[^\r\n]*\b{other}\b|^---|\z)",
            Html | RegexOptions.Multiline);
        return section.Success ? section.Groups["notes"].Value : null;
    }

    /// <summary>CHANGELOG.md: je „## Version“ die Punkte „- …“ und die Zeilen der Fehler-Tabelle, neueste zuerst.</summary>
    public static IReadOnlyList<ChangelogEntry> ParseChangelog(string markdown)
    {
        var entries = new List<ChangelogEntry>();
        string? version = null;
        List<string> points = [], fixes = [];
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                version = line[3..].Trim();
            }
            else if (version is null) continue;
            else if (line.StartsWith("- ", StringComparison.Ordinal))
                points.Add(Clean(line[2..]));
            else if (Regex.Match(line, @"^\|\s*<picture>.*?</picture>\s*\|(?<text>.*)\|\s*$") is { Success: true } row)
                fixes.Add(Clean(row.Groups["text"].Value));
        }
        Flush();
        return entries;

        void Flush()
        {
            if (version is not null) entries.Add(new ChangelogEntry(version, [.. points], [.. fixes]));
            points = [];
            fixes = [];
        }
    }

    /// <summary>Markdown-Auszeichnung, Links und vorangestellte Symbole entfernen.</summary>
    public static string Clean(string line)
    {
        line = Regex.Replace(line, @"\[([^\]]+)\]\([^)]*\)", "$1");
        line = line.Replace("**", "").Replace("__", "").Replace("`", "");
        line = Regex.Replace(line, @"(?<!\w)\*([^*\s][^*]*)\*(?!\w)", "$1").Trim(); // *kursiv*
        int prefix = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (!Rune.IsWhiteSpace(rune) && Rune.GetUnicodeCategory(rune) is not
                (UnicodeCategory.OtherSymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.NonSpacingMark or UnicodeCategory.Format))
                break;
            prefix += rune.Utf16SequenceLength;
        }
        return line[prefix..].TrimEnd(':').TrimEnd();
    }
}
