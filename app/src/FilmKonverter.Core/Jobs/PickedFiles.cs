using FilmKonverter.Core.Library;

namespace FilmKonverter.Core.Jobs;

// Gezielt ausgewählte Einzeldateien (Nachbessern, Prüflauf): bereinigt, ohne Doppelte, sortiert. Unpassende Endungen und
// Arbeitsdateien zählen als ungeeignet, fehlende Dateien als nicht gefunden; beides wird im Lauf als ausgelassen gemeldet.
public sealed record PickedFiles(List<string> Files, int Unsuitable, int Missing, string? CommonFolder)
{
    public static PickedFiles Of(IEnumerable<string>? paths, IEnumerable<string> extensions)
    {
        var exts = new HashSet<string>(extensions.Select(e => e.StartsWith('.') ? e : "." + e), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        int unsuitable = 0, missing = 0;
        foreach (var raw in paths ?? [])
        {
            var p = (raw ?? "").Trim().Trim('"');
            if (p.Length == 0) continue;
            string full;
            try { full = Path.GetFullPath(p); }
            catch { unsuitable++; continue; }
            if (!seen.Add(full)) continue;
            if (!exts.Contains(Path.GetExtension(full)) || Scanner.IsTemp(full)) { unsuitable++; continue; }
            bool exists;
            try { exists = File.Exists(full); } catch { exists = false; }
            if (!exists) { missing++; continue; }
            files.Add(full);
        }
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return new PickedFiles(files, unsuitable, missing, Common(files));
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
                common = Path.GetDirectoryName(common.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(common)) return null;
            }
        }
        return common;
    }

    // Anzeigename im Lauf: relativ zum gemeinsamen Ordner, sonst der volle Pfad.
    public string Display(string file) => CommonFolder is { } c ? Path.GetRelativePath(c, file) : file;
}
