using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Library;

public sealed class LibraryPaths
{
    public const string MarkFolder = "_Merkliste";
    public const string VerifyFolder = "_Pruefung";
    public const string TestFolder = "_Test";
    public const string BrokenFolder = "_Defekt";
    public const string StatusFolder = "_Status";
    public const string StatsFolder = "_Statistik";
    public const string QueueFolder = "_Warteschlange";

    public string Source { get; }
    public string Name { get; }
    public string RelativeDir { get; }
    public string TargetDir { get; }
    public string Output { get; }
    public string Temp { get; }
    public string Lock { get; }
    public string OutputRoot { get; }

    // Erst beim Zugriff bestimmt: ein Lauf, der waehrend eines Aussetzers der gemeinsamen Ablage beginnt, schriebe sonst Stunden
    // spaeter noch in den lokalen Spiegel, obwohl die Ablage laengst zurueck ist.
    public string MarkDir => RelativeDir.Length == 0 ? DataStore.Marks(OutputRoot) : Path.Combine(DataStore.Marks(OutputRoot), RelativeDir);

    public LibraryPaths(string inputRoot, string outputRoot, string source)
    {
        Source = source;
        // Nicht TrimEnd('\\'): aus "M:\" würde "M:" (laufwerksrelativ), und "M:Serie" läge im aktuellen Ordner von M:.
        OutputRoot = PathText.TrimEnd(outputRoot);
        DataStore.Link(OutputRoot, inputRoot);
        Name = Path.GetFileNameWithoutExtension(source);
        var rel = Path.GetRelativePath(inputRoot, Path.GetDirectoryName(source) ?? inputRoot);
        RelativeDir = rel == "." ? "" : rel;
        TargetDir = RelativeDir.Length == 0 ? OutputRoot : Path.Combine(OutputRoot, RelativeDir);
        Output = Path.Combine(TargetDir, Name + ".mkv");
        Temp = Path.Combine(TargetDir, Name + ".part.mkv");
        Lock = Path.Combine(TargetDir, Name + ".lock");
        Problem = Check(inputRoot);
    }

    // Nicht null: die Pfade taugen nicht (Quelle ausserhalb der Quelle des Profils, Ziel ausserhalb des Zielordners,
    // Ausgabe gleich Quelle). Dann darf nichts geschrieben werden, sonst wuerde das Original ueberschrieben.
    public string? Problem { get; }

    private string? Check(string inputRoot)
    {
        try
        {
            // Windows öffnet "Serie.\Folge.mkv" als "Serie\Folge.mkv": eine andere (oder keine) Datei als die gefundene.
            if (Scanner.HasTrailingDotOrSpace(Source))
                return L.T($"Ein Ordner- oder Dateiname endet auf Punkt oder Leerzeichen, Windows öffnet dort eine andere Datei: {Source}",
                           $"A folder or file name ends with a dot or space, Windows opens a different file there: {Source}");
            if (!Scanner.IsInside(Source, inputRoot))
                return L.T($"Quelle liegt nicht im Quellordner des Profils: {Source}", $"Source is not inside the profile's source folder: {Source}");
            if (!Scanner.IsInside(TargetDir, OutputRoot) || !Scanner.IsInside(Output, OutputRoot))
                return L.T($"Zielpfad liegt nicht im Zielordner: {Output}", $"Target path is not inside the target folder: {Output}");
            var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var src = Path.GetFullPath(Source);
            if (string.Equals(Path.GetFullPath(Output), src, cmp) || string.Equals(Path.GetFullPath(Temp), src, cmp))
                return L.T($"Zieldatei wäre die Quelle selbst: {Output}", $"Target file would be the source itself: {Output}");
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public string RelativeOutput => Path.GetRelativePath(OutputRoot, Output);
}

public sealed class ScanFilter
{
    public IEnumerable<string> Extensions { get; init; } = [".mkv"];
    public string ExcludePatterns { get; init; } = "";
    public long MinBytes { get; init; }
    public TimeSpan SkipNewerThan { get; init; }
    public FileOrder Order { get; init; } = FileOrder.Name;
    public string? ExcludeDir { get; init; }

    public CancellationToken Cancel { get; init; }

    public Func<string, long, DateTime, double?>? RateOf { get; init; }

    public static ScanFilter FromProfile(Profile p, Func<string, long, DateTime, double?>? rateOf = null, CancellationToken cancel = default) => new()
    {
        RateOf = rateOf,
        Cancel = cancel,
        Extensions = p.Extensions,
        ExcludePatterns = p.ExcludePatterns,
        MinBytes = Math.Max(0, p.MinSizeMb) * 1024L * 1024L,
        SkipNewerThan = TimeSpan.FromMinutes(Math.Max(0, p.SkipNewerThanMinutes)),
        Order = p.Order,
        ExcludeDir = OutputInside(p.InputDir, p.OutputDir),
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string? Dir, DateTime CheckedUtc)> InsideCache = new(StringComparer.OrdinalIgnoreCase);

    // Liegt das Ziel im Quellbaum, auch unter anderer Schreibweise (Z:\Filme\Komprimiert und \\nas\media\Filme\Komprimiert)?
    // Dann der Zielordner in der Schreibweise der Quelle, damit der Scanner ihn auslaesst und Ausgaben nicht erneut kodiert.
    public static string? OutputInside(string inputDir, string outputDir)
    {
        if (string.IsNullOrWhiteSpace(inputDir) || string.IsNullOrWhiteSpace(outputDir)) return null;
        if (Scanner.IsInside(outputDir, inputDir)) return outputDir;
        var key = inputDir + "|" + outputDir;
        if (InsideCache.TryGetValue(key, out var c) && DateTime.UtcNow - c.CheckedUtc < TimeSpan.FromMinutes(10)) return c.Dir;
        // Gerade nicht prüfbar (NAS weg): das letzte bekannte Ergebnis, nicht zehn Minuten lang „liegt nicht darin“.
        if (!Scanner.TryRelativeInside(outputDir, inputDir, out var rel)) return c.Dir;
        var dir = rel is null ? null : rel.Length == 0 ? inputDir : Path.Combine(inputDir, rel);
        InsideCache[key] = (dir, DateTime.UtcNow);
        return dir;
    }
}

public sealed record ScanResult(List<string> Files, int Excluded, int TooSmall, int TooNew, int Duplicates = 0)
{
    public List<string> DroppedDuplicates { get; init; } = [];

    // Per Muster ausgeschlossene Dateien (die Analyse zeigt die Beispiel-Clips darunter, ohne ein zweites Mal zu suchen).
    public List<string> ExcludedFiles { get; init; } = [];

    // Pfade mit Punkt oder Leerzeichen am Ende eines Ordner- oder Dateinamens: Windows öffnet dort eine andere Datei.
    public int OddNames { get; init; }

    // Zu neue Dateien: wann die erste bzw. letzte von ihnen alt genug ist (null: keine, oder nur noch geschrieben, ohne Zeit).
    public DateTime? FreshFirstReadyUtc { get; init; }
    public DateTime? FreshLastReadyUtc { get; init; }

    public int Filtered => Excluded + TooSmall + TooNew + Duplicates + OddNames;

    public string FilterText
    {
        get
        {
            var parts = new List<string>();
            if (Excluded > 0) parts.Add(L.T($"{Excluded} per Muster", $"{Excluded} by pattern"));
            if (TooSmall > 0) parts.Add(L.T($"{TooSmall} zu klein", $"{TooSmall} too small"));
            if (TooNew > 0) parts.Add(L.T($"{TooNew} zu neu", $"{TooNew} too new"));
            if (Duplicates > 0) parts.Add(L.T($"{Duplicates} mit gleichem Namen (nur die größte Quelle zählt)", $"{Duplicates} with the same name (only the largest source counts)"));
            if (OddNames > 0) parts.Add(Scanner.OddNamesText(OddNames));
            return string.Join(", ", parts);
        }
    }
}

public static class Scanner
{
    // Arbeitsordner des Programms (Vermerke, Tests, Prüfung, Defekte, Ablage, Originale, Umbenennungsprotokolle): darin liegt
    // nie etwas zum Bearbeiten, auch nicht bei gezielt gewählten Dateien.
    public static readonly IReadOnlyList<string> ExcludedFolders = [LibraryPaths.MarkFolder, LibraryPaths.VerifyFolder, LibraryPaths.TestFolder, LibraryPaths.BrokenFolder, LibraryPaths.StatusFolder, LibraryPaths.StatsFolder, LibraryPaths.QueueFolder, DataStore.SharedFolder, "_Umbenennung", "_Originale",
        // Papierkorb und Schnappschüsse von NAS-Freigaben (Synology, QNAP): sonst würden Gelöschtes und ganze Kopien erneut kodiert.
        "#recycle", "@Recycle", "#snapshot", "@eaDir"];

    // Der erste Arbeitsordner unter den Ordnerteilen eines relativen Pfads (der Dateiname selbst zählt nicht), sonst null.
    private static bool IsExcludedFolderName(ReadOnlySpan<char> name)
    {
        foreach (var x in ExcludedFolders)
            if (name.Equals(x, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static string? ExcludedFolderOf(string relative)
    {
        if (string.IsNullOrEmpty(relative)) return null;
        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (var i = 0; i < parts.Length - 1; i++)
            if (ExcludedFolders.FirstOrDefault(x => parts[i].Equals(x, StringComparison.OrdinalIgnoreCase)) is { } hit) return hit;
        return null;
    }

    // Windows entfernt beim Öffnen Punkte und Leerzeichen am Ende jedes Pfadteils: "Serie.\Folge.mkv" öffnet "Serie\Folge.mkv".
    // Solche Pfade zeigen über die üblichen Dateifunktionen (und ffmpeg) auf eine andere oder keine Datei.
    public static bool HasTrailingDotOrSpace(string path)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(path)) return false;
        // Nachgemessen (.NET 10): Ein Punkt am Ende kürzt Windows in jedem Pfadteil weg („Serie.\a.mkv“ → „Serie\a.mkv“),
        // ein Leerzeichen am Ende nur im letzten Teil. Ordner wie „Serie \a.mkv“ funktionieren und dürfen nicht entfallen.
        var parts = path.TrimEnd('\\', '/').Split('\\', '/');
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 0 || part == "." || part == "..") continue;
            if (part[^1] == '.') return true;
            if (part[^1] == ' ' && i == parts.Length - 1) return true;
        }
        return false;
    }

    public static string OddNamesText(int n) =>
        L.T($"{n} mit Punkt oder Leerzeichen am Ende eines Ordner- oder Dateinamens (Windows öffnet dort eine andere Datei)",
            $"{n} with a dot or space at the end of a folder or file name (Windows opens a different file there)");

    // Wird gerade erst angelegt (kopiert, entpackt): vor Kurzem entstanden oder geändert und noch zum Schreiben offen.
    // Nur für junge Dateien: eine alte, die ein Player offen hält, soll nicht ewig als "zu neu" gelten.
    internal static readonly TimeSpan ArrivingWindow = TimeSpan.FromMinutes(15);

    // Zeitstempel, die weiter als das hier in der Zukunft liegen (nach der Uhr des Servers), sind nicht glaubwürdig
    // (verstellte Uhr, beim Kopieren übernommene Zeit): sie zählen nicht, sonst bliebe die Datei Tage lang "zu neu".
    internal static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(10);

    public static bool Arriving(FileInfo fi) => Young(fi) && StillBeingWritten(fi.FullName);

    // Vor Kurzem entstanden oder geändert (Erstell- oder Änderungszeit im Fenster ArrivingWindow, nach der Uhr des Servers).
    // Ohne Blick auf Sperren: ein Linux-Samba zeigt die Sperren anderer Programme oft nicht an.
    public static bool Young(FileInfo fi) => Young(fi, ServerUtcNow(fi.DirectoryName));

    internal static bool Young(FileInfo fi, DateTime now)
    {
        var since = now - ArrivingWindow;
        return Plausible(fi.CreationTimeUtc, now) > since || Plausible(fi.LastWriteTimeUtc, now) > since;
    }

    public static bool IsFresh(FileInfo fi, TimeSpan window) => IsFresh(fi, window, ServerUtcNow(fi.DirectoryName));

    internal static bool IsFresh(FileInfo fi, TimeSpan window, DateTime now)
    {
        if (window <= TimeSpan.Zero) return false;
        var newest = window.Ticks < now.Ticks ? now - window : DateTime.MinValue;
        if (Plausible(fi.LastWriteTimeUtc, now) > newest) return true;
        return Plausible(fi.CreationTimeUtc, now) > newest && StillBeingWritten(fi.FullName);
    }

    public static bool IsFresh(string file, TimeSpan window) => IsFresh(new FileInfo(file), window);

    // Zu weit in der Zukunft: zählt wie "kein Zeitstempel".
    private static DateTime Plausible(DateTime utc, DateTime now) => utc > now + FutureTolerance ? DateTime.MinValue : utc;

    // Noch zum Schreiben offen: nur eine Freigabe- oder Sperrverletzung (Windows-Fehler 32/33) heißt das. Fehlende Rechte,
    // ein zu langer Pfad oder eine fehlende Datei sind etwas anderes: die Datei käme sonst Stunden lang als "zu neu" nie dran,
    // statt regulär bearbeitet zu werden und mit einer klaren Meldung zu scheitern.
    public static bool StillBeingWritten(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            return false;
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
        {
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Die Zeitstempel einer Freigabe setzt der Server: geht seine Uhr falsch, wirkte eine frische Datei zu alt oder eine alte zu neu.
    // Eine Probedatei zeigt in ihrer Erstellzeit das "Jetzt" des Servers; nur bei Netzpfaden, je Freigabe höchstens alle zehn Minuten.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (TimeSpan Skew, DateTime CheckedUtc)> SkewCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan SkewRecheck = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan SkewIgnore = TimeSpan.FromMinutes(1);

    // Nur für Tests: Abweichung der Server-Uhr vorgeben (null: messen).
    public static Func<string, TimeSpan?>? SkewForTests { get; set; }

    // "Jetzt" nach der Uhr des Servers, auf dem dir liegt (UTC).
    public static DateTime ServerUtcNow(string? dir) => DateTime.UtcNow + ClockSkew(dir);

    // Server-Uhr minus PC-Uhr für den Ordner dir (0: lokal, nicht messbar oder kaum verschieden).
    public static TimeSpan ClockSkew(string? dir)
    {
        if (string.IsNullOrEmpty(dir)) return TimeSpan.Zero;
        if (SkewForTests?.Invoke(dir) is { } fake) return fake;
        string key;
        try
        {
            key = Path.GetPathRoot(Path.GetFullPath(dir)) ?? "";
        }
        catch
        {
            return TimeSpan.Zero;
        }
        if (key.Length == 0) return TimeSpan.Zero;
        if (SkewCache.TryGetValue(key, out var c) && DateTime.UtcNow - c.CheckedUtc < SkewRecheck) return c.Skew;
        var skew = TimeSpan.Zero;
        var measured = true;
        try
        {
            if (IsNetworkRoot(key))
            {
                measured = false;
                var probe = Path.Combine(dir, ".gimbo-uhr-" + Guid.NewGuid().ToString("N")[..8] + ".tmp");
                var before = DateTime.UtcNow;
                using var fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
                var server = File.GetCreationTimeUtc(fs.SafeFileHandle);
                var local = before + (DateTime.UtcNow - before) / 2;
                if (server.Year >= 2000 && (server - local).Duration() >= SkewIgnore) skew = server - local;
                measured = true;
            }
        }
        catch
        {
            // Nicht beschreibbar oder nicht erreichbar: PC-Uhr, die Toleranz für Zeiten in der Zukunft fängt den Rest ab.
        }
        if (!measured)
        {
            // Nicht gemessen (NAS gerade weg): den letzten Messwert behalten und nach einer Minute neu messen, nicht zehn Minuten 0.
            skew = SkewCache.TryGetValue(key, out var old) ? old.Skew : TimeSpan.Zero;
            SkewCache[key] = (skew, DateTime.UtcNow - SkewRecheck + TimeSpan.FromMinutes(1));
            return skew;
        }
        SkewCache[key] = (skew, DateTime.UtcNow);
        return skew;
    }

    private static bool IsNetworkRoot(string root)
    {
        if (!OperatingSystem.IsWindows()) return false;
        if (root.StartsWith(@"\\", StringComparison.Ordinal)) return true;
        try
        {
            return new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsTemp(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file);
        return stem.EndsWith(".part", StringComparison.Ordinal) || stem.Contains(".reparatur.tmp", StringComparison.OrdinalIgnoreCase);
    }

    public static List<string> Find(string root, IEnumerable<string> extensions) =>
        Find(root, new ScanFilter { Extensions = extensions }).Files;

    public static ScanResult Find(string root, ScanFilter filter)
    {
        var exts = new HashSet<string>(filter.Extensions.Select(e => e.StartsWith('.') ? e : "." + e), StringComparer.OrdinalIgnoreCase);
        var patterns = ParsePatterns(filter.ExcludePatterns);
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        var excludeDir = filter.ExcludeDir is { Length: > 0 } d ? PathText.TrimEnd(Path.GetFullPath(d)) : null;
        // Einmal je Suche: alle Zeiten gegen die Uhr des Servers (sie setzt die Zeitstempel), Bereitzeiten zurück in PC-Zeit.
        var skew = ClockSkew(root);
        var now = DateTime.UtcNow + skew;
        var candidates = new List<(FileInfo Fi, bool Fresh)>();
        int excluded = 0, small = 0, fresh = 0, odd = 0;
        var excludedFiles = new List<string>();
        DateTime? firstReady = null, lastReady = null;
        // FileInfo aus der Aufzählung bringt Größe und Zeiten schon mit: kein zweiter Zugriff je Datei auf dem NAS.
        // Junctions und Ordner-Links nicht betreten: sonst fände die Suche dieselben Filme doppelt oder liefe endlos.
        var entries = new System.IO.Enumeration.FileSystemEnumerable<FileInfo>(root, (ref System.IO.Enumeration.FileSystemEntry e) => (FileInfo)e.ToFileSystemInfo(), opts)
        {
            ShouldIncludePredicate = (ref System.IO.Enumeration.FileSystemEntry e) => !e.IsDirectory,
            // Ausgeschlossene Ordner gar nicht erst betreten (.gimbo bildet die Bibliothek nach, #snapshot ist eine ganze Kopie).
            ShouldRecursePredicate = (ref System.IO.Enumeration.FileSystemEntry e) =>
                !IsExcludedFolderName(e.FileName)
                && (excludeDir is null || !PathText.TrimEnd(e.ToFullPath()).Equals(excludeDir, StringComparison.OrdinalIgnoreCase))
                && ((e.Attributes & FileAttributes.ReparsePoint) == 0 || LinkLeavesRoot(e.ToFullPath(), root)),
        };
        foreach (var fi in entries)
        {
            filter.Cancel.ThrowIfCancellationRequested();
            var f = fi.FullName;
            if (!exts.Contains(Path.GetExtension(f))) continue;
            // macOS-Begleitdateien auf Samba-Freigaben („._Film.mkv“, wenige KB): keine Videos.
            if (fi.Name.StartsWith("._", StringComparison.Ordinal)) continue;
            if (IsTemp(f)) continue;
            var rel = Path.GetRelativePath(root, f);
            if (ExcludedFolderOf(rel) is not null) continue;
            if (excludeDir is not null && IsInside(f, excludeDir)) continue;
            // Die Aufzählung liefert den echten Namen ("Serie."), jedes Öffnen über ihn landet aber in "Serie" (auch
            // GetRelativePath und FileInfo kürzen ihn schon). Der Anfang (root) ist von der Aufzählung bereits bereinigt.
            if (HasTrailingDotOrSpace(f)) { odd++; continue; }
            if (patterns.Count > 0 && patterns.Any(p => WildcardMatch(Path.GetFileName(f), p))) { excluded++; excludedFiles.Add(f); continue; }
            long len;
            try { len = fi.Length; } catch { continue; }
            var tooSmall = filter.MinBytes > 0 && len < filter.MinBytes;
            // Erst "zu neu", dann "zu klein": eine Datei, die gerade kopiert wird, ist anfangs klein (über eine Freigabe oft fast 0 Byte).
            // Als "zu klein" fiele sie endgültig weg, als "zu neu" kommt sie beim nächsten Lauf dran, auch ohne sichtbare Sperre (Linux-Samba).
            bool isFresh;
            try { isFresh = IsFresh(fi, filter.SkipNewerThan, now) || (tooSmall && Young(fi, now)); } catch { continue; }
            if (!isFresh && tooSmall) { small++; continue; }
            candidates.Add((fi, isFresh));
        }

        // Wann eine zurückgehaltene Datei so weit ist (PC-Zeit). Vorhersagbar über die Schreibzeit (Zeitfenster) oder, bei einer
        // jungen, nicht mehr offenen Datei, über das Fenster ArrivingWindow; eine noch offene Datei hat keine Zeit.
        void NoteReady(FileInfo fi)
        {
            try
            {
                DateTime? ready = null;
                var w = Plausible(fi.LastWriteTimeUtc, now);
                if (filter.SkipNewerThan > TimeSpan.Zero && w > now - filter.SkipNewerThan) ready = w + filter.SkipNewerThan;
                else if (Young(fi, now) && !StillBeingWritten(fi.FullName))
                {
                    var c = Plausible(fi.CreationTimeUtc, now);
                    ready = (c > w ? c : w) + ArrivingWindow;
                }
                if (ready is not { } r) return;
                r -= skew;
                if (firstReady is null || r < firstReady) firstReady = r;
                if (lastReady is null || r > lastReady) lastReady = r;
            }
            catch
            {
            }
        }

        // Gleichnamige Quellen im selben Ordner teilen sich die Zieldatei, nur die größte zählt. Ist eine von ihnen noch zu neu
        // oder entsteht gerade ("Film.mkv" wird neben dem alten "Film.mp4" kopiert), wartet die ganze Gruppe: sonst würde die
        // kleinere kodiert und belegte das Ziel dauerhaft, bevor die größere fertig ist.
        var list = new List<FileInfo>();
        var dupes = 0;
        var dropped = new List<string>();
        foreach (var g in candidates.GroupBy(x => Path.Combine(x.Fi.DirectoryName ?? "", Path.GetFileNameWithoutExtension(x.Fi.Name)), StringComparer.OrdinalIgnoreCase))
        {
            var members = g.ToList();
            bool held;
            try { held = members.Any(x => x.Fresh) || (members.Count > 1 && members.Any(x => Young(x.Fi, now) && StillBeingWritten(x.Fi.FullName))); } catch { held = true; }
            if (held)
            {
                fresh += members.Count;
                foreach (var x in members) NoteReady(x.Fi);
                continue;
            }
            var keep = members.Select(x => x.Fi).OrderByDescending(x => x.Length).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).First();
            if (members.Count > 1)
            {
                dupes += members.Count - 1;
                dropped.AddRange(members.Where(x => x.Fi != keep).Select(x => x.Fi.FullName));
            }
            list.Add(keep);
        }

        IEnumerable<FileInfo> sorted = filter.Order switch
        {
            FileOrder.LargestFirst => list.OrderByDescending(x => x.Length).ThenBy(x => x.FullName, StringComparer.OrdinalIgnoreCase),
            FileOrder.NewestFirst => list.OrderByDescending(x => x.LastWriteTimeUtc).ThenBy(x => x.FullName, StringComparer.OrdinalIgnoreCase),
            FileOrder.OldestFirst => list.OrderBy(x => x.LastWriteTimeUtc).ThenBy(x => x.FullName, StringComparer.OrdinalIgnoreCase),
            FileOrder.HighestRateFirst => ByRate(list, filter.RateOf),
            _ => list.OrderBy(x => x.FullName, StringComparer.OrdinalIgnoreCase),
        };
        var files = sorted.Select(x => x.FullName).ToList();
        // Fällt das NAS mittendrin weg, endet die Aufzählung ohne Fehler: „nichts zu tun“ wäre falsch.
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(L.T($"Ordner nicht erreichbar: {root}", $"Folder not reachable: {root}"));
        return new ScanResult(files, excluded, small, fresh, dupes)
        {
            DroppedDuplicates = dropped, ExcludedFiles = excludedFiles, OddNames = odd, FreshFirstReadyUtc = firstReady, FreshLastReadyUtc = lastReady,
        };
    }

    private static IEnumerable<FileInfo> ByRate(List<FileInfo> list, Func<string, long, DateTime, double?>? rateOf)
    {
        var rated = list.Select(x => (F: x, R: rateOf?.Invoke(x.FullName, x.Length, x.LastWriteTimeUtc))).ToList();
        return rated.Where(x => x.R is not null).OrderByDescending(x => x.R).ThenBy(x => x.F.FullName, StringComparer.OrdinalIgnoreCase).Select(x => x.F)
            .Concat(rated.Where(x => x.R is null).OrderByDescending(x => x.F.Length).ThenBy(x => x.F.FullName, StringComparer.OrdinalIgnoreCase).Select(x => x.F));
    }

    public static List<string> ParsePatterns(string text) =>
        (text ?? "").Split(new[] { ';', ',', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Contains('*') || p.Contains('?') ? p : "*" + p + "*").ToList();

    public static bool WildcardMatch(string text, string pattern)
    {
        int t = 0, p = 0, star = -1, mark = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(text[t]))) { t++; p++; }
            else if (p < pattern.Length && pattern[p] == '*') { star = p++; mark = t; }
            else if (star >= 0) { p = star + 1; t = ++mark; }
            else return false;
        }
        while (p < pattern.Length && pattern[p] == '*') p++;
        return p == pattern.Length;
    }

    // Pfad von path relativ zu folder ("" = derselbe Ordner), auch wenn beide verschieden geschrieben sind (Laufwerksbuchstabe
    // gegen UNC, verschiedene Freigaben auf denselben Ordner): eine Markierungsdatei in folder wird von path aus aufwaerts
    // gesucht. null: liegt nicht darin oder nicht pruefbar.
    public static string? RelativeInside(string path, string folder) => TryRelativeInside(path, folder, out var rel) ? rel : null;

    // false: nicht pruefbar (folder oder das Laufwerk von path fehlt, folder ist nicht beschreibbar).
    public static bool TryRelativeInside(string path, string folder, out string? relative)
    {
        relative = null;
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(folder)) return true;
        try
        {
            if (IsInside(path, folder))
            {
                var rel = Path.GetRelativePath(folder, path);
                relative = rel == "." ? "" : rel;
                return true;
            }
            if (!Directory.Exists(folder)) return false;
            var marker = ".gimbo-ort-" + Guid.NewGuid().ToString("N") + ".tmp";
            var markerFile = Path.Combine(folder, marker);
            try
            {
                File.WriteAllText(markerFile, "");
                var below = new List<string>();
                var dir = Path.GetFullPath(path);
                for (var depth = 0; depth < 64 && !string.IsNullOrEmpty(dir); depth++)
                {
                    if (File.Exists(Path.Combine(dir, marker)))
                    {
                        below.Reverse();
                        relative = below.Count == 0 ? "" : Path.Combine([.. below]);
                        return true;
                    }
                    var trimmed = dir.TrimEnd('\\', '/');
                    var parent = Path.GetDirectoryName(trimmed.Length == 0 ? dir : trimmed);
                    if (string.IsNullOrEmpty(parent) || parent == dir) break;
                    below.Add(Path.GetFileName(trimmed));
                    dir = parent;
                }
                return File.Exists(markerFile) && Directory.Exists(Path.GetPathRoot(Path.GetFullPath(path)));
            }
            finally
            {
                try { File.Delete(markerFile); } catch { }
            }
        }
        catch
        {
            return false;
        }
    }

    // Ein Ordner-Link, der nicht in den Suchordner zurückführt (z. B. zweite Platte als Unterordner): mit durchsuchen.
    // Unlesbares Ziel: überspringen, eine Schleife wäre schlimmer als ein fehlender Ordner.
    private static bool LinkLeavesRoot(string dir, string root)
    {
        try
        {
            var target = new DirectoryInfo(dir).ResolveLinkTarget(true)?.FullName;
            return target is null || (!IsInside(target, root) && !IsInside(root, target));
        }
        catch
        {
            return false;
        }
    }

    public static bool IsInside(string path, string folder)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(folder)) return false;
        try
        {
            // Hier bewusst alle Trenner weg (auch bei "M:\"): danach kommt genau einer dazu, nur zum Vergleichen.
            var a = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var b = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return a.StartsWith(b, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }
}

public static class Sidecars
{
    // Gilt auch beim Umbenennen: auch Tonspuren (.mka), Untertitel-Container (.mks) und Schnittlisten (.edl).
    public static readonly string[] Extensions = [".nfo", ".srt", ".ass", ".ssa", ".sub", ".idx", ".sup", ".vtt", ".smi", ".ttml", ".jpg", ".jpeg", ".png", ".webp", ".tbn", ".xml", ".mka", ".mks", ".edl"];

    // Kodi-Bilder und Kapitel hinter "-": "Film-poster.jpg", "Film-clearlogo.png", "Film-chapters.xml".
    public static readonly string[] ArtworkMarks = ["thumb", "poster", "fanart", "chapters", "banner", "clearlogo", "clearart", "discart", "landscape", "keyart", "logo", "characterart"];

    public static int Copy(string source, string targetDir)
    {
        var dir = Path.GetDirectoryName(source);
        if (dir is null || !Directory.Exists(dir)) return 0;
        var name = Path.GetFileNameWithoutExtension(source);
        var n = 0;
        foreach (var f in Directory.EnumerateFiles(dir, name + "*"))
        {
            var fn = Path.GetFileName(f);
            if (!fn.StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
            var ext = Path.GetExtension(f);
            if (!Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) continue;
            var rest = fn[name.Length..];
            var artwork = rest.StartsWith('-') && ArtworkMarks.Contains(rest[1..^ext.Length], StringComparer.OrdinalIgnoreCase);
            if (!(rest.StartsWith('.') || rest.Length == 0 || artwork || rest.StartsWith("_chapters", StringComparison.OrdinalIgnoreCase))) continue;
            var target = Path.Combine(targetDir, fn);
            // Ein neuerer Untertitel der Quelle (Bazarr) ersetzt den alten; eine im Ziel später geänderte Datei bleibt.
            // 2 s Spielraum: manche NAS-Dateisysteme runden Zeitstempel, sonst käme dieselbe Datei in jedem Lauf neu.
            try
            {
                if (File.Exists(target) && File.GetLastWriteTimeUtc(target) >= File.GetLastWriteTimeUtc(f).AddSeconds(-2)) continue;
                // Über eine Hilfsdatei: eine abgebrochene Kopie trüge sonst eine neue Zeit und würde nie mehr ersetzt.
                // Fiel dabei das NAS weg, blieb die Hilfsdatei liegen: eine alte jetzt entfernen.
                foreach (var stale in Directory.EnumerateFiles(targetDir, fn + ".????????.tmp").ToList())
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(stale) > TimeSpan.FromHours(1)) DataStore.DeleteTemp(stale);
                if (DataStore.Replace(f, target)) n++;
            }
            catch { }
        }
        return n;
    }
}
