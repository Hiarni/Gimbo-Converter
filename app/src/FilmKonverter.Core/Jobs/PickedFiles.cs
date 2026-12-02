using FilmKonverter.Core.Library;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

// Gezielt ausgewählte Einzeldateien (Nachbessern, Prüflauf): bereinigt, ohne Doppelte, sortiert. Unpassende Endungen,
// Arbeitsdateien, Dateien in Arbeitsordnern des Zielordners (_Test, _Pruefung, _Originale ...) und Pfade, die Windows
// anders öffnen würde, zählen als ungeeignet, fehlende Dateien als nicht gefunden; beides wird im Lauf als ausgelassen gemeldet.
public sealed record PickedFiles(List<string> Files, int Unsuitable, int Missing, string? CommonFolder)
{
    // Teil von Unsuitable: in einem Arbeitsordner des Zielordners.
    public int InWorkFolder { get; init; }

    // Teil von Unsuitable: Punkt oder Leerzeichen am Ende eines Namens ("Serie.\Folge.mkv" öffnete "Serie\Folge.mkv").
    public int OddNames { get; init; }

    // Teil von Unsuitable: falsche Endung oder Arbeitsdatei (.part.mkv).
    public int WrongType => Unsuitable - InWorkFolder - OddNames;

    // Meldungsteile für die besonderen Gründe (die falsche Endung benennt jeder Lauf selbst).
    public IEnumerable<string> OtherReasons()
    {
        if (InWorkFolder > 0)
            yield return L.T($"{InWorkFolder} in Arbeitsordnern des Programms ({string.Join(", ", Scanner.ExcludedFolders.Take(4))} ...)",
                             $"{InWorkFolder} in the program's work folders ({string.Join(", ", Scanner.ExcludedFolders.Take(4))} ...)");
        if (OddNames > 0) yield return Scanner.OddNamesText(OddNames);
    }

    // workRoot: der Zielordner des Profils; Dateien in seinen Arbeitsordnern sind nie gemeint (wie beim Scanner).
    public static PickedFiles Of(IEnumerable<string>? paths, IEnumerable<string> extensions, string? workRoot = null)
    {
        var exts = new HashSet<string>(extensions.Select(e => e.StartsWith('.') ? e : "." + e), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        int unsuitable = 0, missing = 0, work = 0, odd = 0;
        foreach (var raw in paths ?? [])
        {
            var p = (raw ?? "").Trim().Trim('"');
            if (p.Length == 0) continue;
            // GetFullPath (und jedes Öffnen) entfernt Punkte und Leerzeichen am Ende der Pfadteile: das wäre eine andere Datei.
            if (Scanner.HasTrailingDotOrSpace(p))
            {
                if (seen.Add(p)) { unsuitable++; odd++; }
                continue;
            }
            string full;
            try { full = Path.GetFullPath(p); }
            catch { unsuitable++; continue; }
            if (!seen.Add(full)) continue;
            if (!exts.Contains(Path.GetExtension(full)) || Scanner.IsTemp(full)) { unsuitable++; continue; }
            if (!string.IsNullOrWhiteSpace(workRoot) && Scanner.IsInside(full, workRoot)
                && Scanner.ExcludedFolderOf(Path.GetRelativePath(workRoot, full)) is not null)
            {
                unsuitable++;
                work++;
                continue;
            }
            bool exists;
            try { exists = File.Exists(full); } catch { exists = false; }
            if (!exists) { missing++; continue; }
            files.Add(full);
        }
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return new PickedFiles(files, unsuitable, missing, Common(files)) { InWorkFolder = work, OddNames = odd };
    }

    // Gemeinsamer Elternordner aller Dateien (null: keiner, z.B. verschiedene Laufwerke).
    public static string? Common(IEnumerable<string> files)
    {
        string? common = null;
        foreach (var f in files)
        {
            var dir = Path.GetDirectoryName(f);
            if (string.IsNullOrEmpty(dir)) return null;
            if (common is null) { common = dir; continue; }
            while (!Scanner.IsInside(dir, common))
            {
                common = Path.GetDirectoryName(PathText.TrimEnd(common));
                if (string.IsNullOrEmpty(common)) return null;
            }
        }
        return common;
    }

    // Anzeigename im Lauf: relativ zum gemeinsamen Ordner, sonst der volle Pfad.
    public string Display(string file) => CommonFolder is { } c ? Path.GetRelativePath(c, file) : file;
}
