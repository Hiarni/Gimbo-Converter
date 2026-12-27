using System.Text.Json;
using System.Text.Json.Serialization;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

public sealed class QueueEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Relative { get; set; } = "";
    public string AddedBy { get; set; } = "";
    public DateTime AddedUtc { get; set; }

    public string Name => Relative.Length == 0 ? L.T("(ganze Quelle)", "(whole source)") : Relative;

    // Beim Einreihen festgehalten: Datei (true) oder Ordner (false). Fehlt bei Eintraegen aelterer Versionen (null).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsFile { get; set; }

    // Quellordner, wie ihn der einreihende PC sieht: mehrere Quellen koennen sich ein Ziel und damit die Warteschlange teilen.
    // Fehlt bei Eintraegen aelterer Versionen (null).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Source { get; set; }

    // Eintrag fuer eine einzelne Datei (statt eines Ordners): wie beim Einreihen festgehalten, bei aelteren Eintraegen
    // an der Endung erkannt (ohne Zugriff auf die Quelle; ein Ordner "Doku.TS" saehe dann wie eine Datei aus).
    public bool LooksLikeFile(IEnumerable<string> extensions)
    {
        if (IsFile is { } known) return known;
        if (Relative.Length == 0) return false;
        var ext = Path.GetExtension(Relative);
        return ext.Length > 1 && extensions.Any(e => ext.Equals(e.StartsWith('.') ? e : "." + e, StringComparison.OrdinalIgnoreCase));
    }

    // Felder neuerer Versionen beim Zurueckschreiben behalten, statt sie still zu verwerfen.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    // Nur Pfade unterhalb der Quelle: gewurzelte Pfade (D:\Filme\x.mkv, \\nas\...) und ".."-Teile ergaeben sonst einen
    // Zielordner im Quellordner, und die Ausgabe ueberschriebe das Original.
    public static bool IsSafeRelative(string? relative)
    {
        if (relative is null) return false;
        if (relative.Length == 0) return true;
        if (Path.IsPathRooted(relative) || relative.Contains(':') || relative.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return false;
        return !relative.Split('\\', '/').Any(s => s.Trim() == "..");
    }
}

public static class WorkQueue
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder(string outputRoot) => DataStore.Queue(outputRoot);
    public static string FileOf(string outputRoot) => Path.Combine(Folder(outputRoot), "queue.json");

    public static List<QueueEntry> Read(string outputRoot) => TryRead(outputRoot, out var l) ? l : [];

    // Nur die Eintraege dieser Quelle.
    public static List<QueueEntry> ReadFor(string outputRoot, string inputRoot) => [.. Read(outputRoot).Where(e => DataStore.IsSource(outputRoot, inputRoot, e.Source))];

    private enum ReadState { Ok, Corrupt, Failed }

    public static bool TryRead(string outputRoot, out List<QueueEntry> list) => ReadCore(outputRoot, out list) == ReadState.Ok;

    private static ReadState ReadCore(string outputRoot, out List<QueueEntry> list, string? file = null)
    {
        list = [];
        try
        {
            using var fs = new FileStream(file ?? FileOf(outputRoot), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            list = (JsonSerializer.Deserialize<List<QueueEntry?>>(fs, Json) ?? []).Where(e => e is not null && QueueEntry.IsSafeRelative(e.Relative)).Select(e => e!).ToList();
            return ReadState.Ok;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return DataStore.Reachable(outputRoot) ? ReadState.Ok : ReadState.Failed;
        }
        catch (JsonException)
        {
            return ReadState.Corrupt;
        }
        catch
        {
            return ReadState.Failed;
        }
    }

    private static readonly Dictionary<string, (string Content, DateTime SeenUtc)> LockSeen = new(StringComparer.OrdinalIgnoreCase);

    private static string LockContent(string lockDir)
    {
        try
        {
            using var fs = new FileStream(Path.Combine(lockDir, "owner.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs);
            return r.ReadToEnd();
        }
        catch { return ""; }
    }

    private static string LockIdentity(string lockDir)
    {
        long created;
        try { created = Directory.GetCreationTimeUtc(lockDir).Ticks; } catch { created = 0; }
        return LockContent(lockDir) + "|" + created;
    }

    // Mit Größe: grobe NAS-Zeitstempel (1–2 s) bleiben bei zwei Änderungen kurz hintereinander gleich.
    public static (DateTime Written, long Bytes) Stamp(string outputRoot)
    {
        try { var fi = new FileInfo(FileOf(outputRoot)); return fi.Exists ? (fi.LastWriteTimeUtc, fi.Length) : default; }
        catch { return default; }
    }

    public static bool Modify(string outputRoot, Action<List<QueueEntry>> change)
    {
        if (string.IsNullOrWhiteSpace(outputRoot)) return false;
        var dir = Folder(outputRoot);
        var lockDir = Path.Combine(dir, "queue.lock");
        try { Directory.CreateDirectory(dir); }
        catch { return false; }

        var deadline = DateTime.UtcNow.AddSeconds(8);
        var me = $"{FileLock.ComputerName} {Guid.NewGuid():N}";
        while (true)
        {
            bool got = false;
            try { got = Native.TryCreateDirectoryExclusive(lockDir); }
            catch { }
            if (got)
            {
                try { File.WriteAllText(Path.Combine(lockDir, "owner.txt"), me); }
                catch
                {
                    // Sonst bliebe eine Sperre ohne Besitzer liegen und blockierte alle PCs für Minuten.
                    try { Directory.Delete(lockDir, true); } catch { }
                    if (DateTime.UtcNow > deadline) return false;
                    Thread.Sleep(200);
                    continue;
                }
                lock (LockSeen) LockSeen.Remove(lockDir);
                break;
            }
            if (!Directory.Exists(lockDir))
            {
                lock (LockSeen) LockSeen.Remove(lockDir);
            }
            else
            {
                var identity = LockIdentity(lockDir);
                lock (LockSeen)
                {
                    if (!LockSeen.TryGetValue(lockDir, out var seen) || seen.Content != identity) LockSeen[lockDir] = (identity, DateTime.UtcNow);
                    else if (DateTime.UtcNow - seen.SeenUtc > TimeSpan.FromMinutes(2))
                    {
                        var grave = lockDir + ".alt-" + Guid.NewGuid().ToString("N")[..6];
                        try
                        {
                            // Direkt davor noch einmal lesen: hat ein anderer PC die tote Sperre schon aufgebrochen und ein dritter neu
                            // gesperrt, gehört sie jetzt dem. Danach Inhalt und Anlegezeit vergleichen (der Inhalt allein ist bei
                            // demselben PC gleich).
                            if (LockIdentity(lockDir) == identity)
                            {
                                Directory.Move(lockDir, grave);
                                if (LockIdentity(grave) == identity) Directory.Delete(grave, true);
                                else if (!Directory.Exists(lockDir)) Directory.Move(grave, lockDir);
                            }
                        }
                        catch { }
                        LockSeen.Remove(lockDir);
                    }
                }
            }
            if (DateTime.UtcNow > deadline) return false;
            Thread.Sleep(150);
        }
        try
        {
            // Aus dem Sperrordner, nicht neu bestimmt: kam das NAS während des Wartens zurück, läge die Datei sonst woanders
            // als die Sperre, und ein anderer PC könnte gleichzeitig schreiben.
            if (!string.Equals(Folder(outputRoot), dir, StringComparison.OrdinalIgnoreCase)) return false;
            var file = Path.Combine(dir, "queue.json");
            var state = ReadCore(outputRoot, out var list, file);
            if (state == ReadState.Failed) return false;
            if (state == ReadState.Corrupt)
            {
                try { File.Copy(file, file + ".defekt", overwrite: true); } catch { }
                list = [];
            }
            change(list);
            var tmp = file + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(fs, list, Json);
                    fs.Flush(true);
                }
                // Hing dieser PC so lange, dass ein anderer die Sperre aufgebrochen hat, überschriebe die alte Liste dessen Änderungen.
                var holder = LockContent(lockDir);
                if (!Directory.Exists(lockDir) || holder.Length > 0 && holder != me) return false;
                File.Move(tmp, file, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            // Ein kurzer Lesefehler (NAS, Virenscanner) darf die Sperre nicht liegen lassen: sonst scheitern alle PCs minutenlang.
            for (var i = 0; i < 5; i++)
            {
                var holder = LockContent(lockDir);
                if (holder.Length > 0 && holder != me) break;
                if (holder == me) try { Directory.Delete(lockDir, true); } catch { }
                // Halb gelöscht (ein anderer PC las gerade owner.txt): den leeren Rest entfernen. Nicht rekursiv, falls ihn schon jemand neu belegt.
                else if (!File.Exists(Path.Combine(lockDir, "owner.txt"))) try { Directory.Delete(lockDir); } catch { }
                if (!Directory.Exists(lockDir)) break;
                Thread.Sleep(200);
            }
        }
    }

    /// <summary>Pfade mit Punkt oder Leerzeichen am Ende eines Namens lassen sich nicht einreihen (Windows öffnet dort etwas anderes).</summary>
    public static bool CanQueue(string path) => !Scanner.HasTrailingDotOrSpace(PathText.TrimEnd(path));

    public static int Add(string outputRoot, string inputRoot, IEnumerable<string> paths, string machine)
    {
        DataStore.Link(outputRoot, inputRoot);
        // Nicht TrimEnd('\\'): "M:\" wuerde "M:" (laufwerksrelativ). Pfade mit Punkt oder Leerzeichen am Ende eines Namens
        // landeten durch GetRelativePath unter einem anderen Namen in der Warteschlange ("Serie." als "Serie").
        var rels = paths.Where(p => CanQueue(p) && Scanner.IsInside(p, inputRoot))
            .Select(p => (Path: p, Rel: Path.GetRelativePath(inputRoot, PathText.TrimEnd(p))))
            .Select(x => (x.Path, Rel: x.Rel == "." ? "" : x.Rel))
            .DistinctBy(x => x.Rel, StringComparer.OrdinalIgnoreCase)
            .Select(x => (x.Rel, IsFile: KindOf(x.Path)))
            .ToList();
        var added = 0;
        var source = PathText.TrimEnd(inputRoot);
        var ok = Modify(outputRoot, list =>
        {
            foreach (var (r, isFile) in rels)
            {
                // Steht er schon drin (z. B. neue Folge in „Serie“): neue Id, damit laufende PCs ihn neu auflösen und
                // nicht nach ihren alten Dateien entfernen.
                if (list.FirstOrDefault(e => e.Relative.Equals(r, StringComparison.OrdinalIgnoreCase) && DataStore.IsSource(outputRoot, inputRoot, e.Source)) is { } there)
                {
                    there.Id = Guid.NewGuid().ToString("N")[..10];
                    there.AddedUtc = DateTime.UtcNow;
                    // Zeit und PC gehören zusammen: der Lauf vertraut AddedUtc nur, wenn der Eintrag von ihm selbst stammt.
                    there.AddedBy = machine;
                    there.Source = source;
                    continue;
                }
                list.Add(new QueueEntry { Relative = r, AddedBy = machine, AddedUtc = DateTime.UtcNow, IsFile = isFile, Source = source });
                added++;
            }
        });
        return ok ? added : -1;
    }

    private static bool? KindOf(string path)
    {
        try { return File.Exists(path) ? true : Directory.Exists(path) ? false : null; }
        catch { return null; }
    }

    // Umbenannte Quellen (Umbenennen, Rueckgaengig): Eintraege dieses Ziels unter dem alten Namen zeigen danach auf den neuen,
    // statt nach zehn Minuten als "nicht gefunden" zu verfallen. Nur Pfade unterhalb der Quelle; geschrieben wird nur,
    // wenn ein Eintrag passt. Ergebnis: Zahl der angepassten Eintraege (-1: Warteschlange nicht erreichbar).
    public static int Follow(string outputRoot, string inputRoot, IEnumerable<(string From, string To)> moves)
    {
        if (string.IsNullOrWhiteSpace(outputRoot) || string.IsNullOrWhiteSpace(inputRoot)) return 0;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (from, to) in moves)
        {
            if (!Scanner.IsInside(from, inputRoot) || !Scanner.IsInside(to, inputRoot)) continue;
            var a = Path.GetRelativePath(inputRoot, from);
            var b = Path.GetRelativePath(inputRoot, to);
            if (a == "." || b == "." || !QueueEntry.IsSafeRelative(b) || string.Equals(a, b, StringComparison.Ordinal)) continue;
            map[a] = b;
        }
        if (map.Count == 0) return 0;
        bool Mine(QueueEntry e) => DataStore.IsSource(outputRoot, inputRoot, e.Source);
        if (!TryRead(outputRoot, out var now) || !now.Any(e => map.ContainsKey(e.Relative) && Mine(e))) return 0;
        var n = 0;
        var ok = Modify(outputRoot, list =>
        {
            // Erst alle umbenennen, dann vergleichen: bei verketteten Umbenennungen (E03→E04, dann E02→E03) ist der neue Name
            // sonst noch vom Eintrag belegt, der selbst gleich weiterwandert, und ein Eintrag fiele zu Unrecht weg.
            var moved = new HashSet<QueueEntry>();
            foreach (var e in list)
                // Neue Kennung wie in Add: ein PC, der den Eintrag schon unter dem alten Namen aufgelöst hat, fände die Datei nicht
                // mehr und entfernte den Eintrag als erledigt.
                if (Mine(e) && map.TryGetValue(e.Relative, out var to)) { e.Relative = to; e.Id = Guid.NewGuid().ToString("N")[..10]; moved.Add(e); n++; }
            // Steht der neue Name schon in der Warteschlange, genuegt der vorhandene Eintrag: der umbenannte faellt weg.
            var seen = new HashSet<string>(list.Where(e => !moved.Contains(e) && Mine(e)).Select(e => e.Relative), StringComparer.OrdinalIgnoreCase);
            list.RemoveAll(e => moved.Contains(e) && !seen.Add(e.Relative));
        });
        return ok ? n : -1;
    }

    public static bool Remove(string outputRoot, params IReadOnlyCollection<string> ids) => Modify(outputRoot, l => l.RemoveAll(e => ids.Contains(e.Id)));

    public static bool Clear(string outputRoot) => Modify(outputRoot, l => l.Clear());

    public static bool Move(string outputRoot, string id, int delta) => Modify(outputRoot, l =>
    {
        var i = l.FindIndex(e => e.Id == id);
        if (i < 0) return;
        var j = Math.Clamp(i + delta, 0, l.Count - 1);
        if (i == j) return;
        var e = l[i];
        l.RemoveAt(i);
        l.Insert(j, e);
    });
}
