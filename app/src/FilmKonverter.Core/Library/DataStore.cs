using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace FilmKonverter.Core.Library;

public sealed record SyncResult(bool Restored = false, int MarksRestored = 0, int LogsRestored = 0, int Imported = 0)
{
    public static readonly SyncResult Nothing = new();
}

public enum SharingState
{
    Shared,
    Off,
    NoSource,
    NotWritable,
}

public static class DataStore
{
    public const string SharedFolder = ".gimbo";

    public const string InnerFolder = "metadata";
    private const string MarksName = "Merkliste";
    private const string VerifyName = "Pruefung";
    private const string StatusName = "Status";
    private const string StatsName = "Statistik";
    private const string QueueName = "Warteschlange";
    private const string IdFile = "kennung.txt";

    private static readonly StringComparer PathCmp = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static string LocalBase { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GimboKonverter", "Daten");

    public static string TestBase { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GimboKonverter", "Test");

    public static bool Share { get; set; } = true;

    public static void Configure(string localBase, string testBase, bool share)
    {
        LocalBase = localBase;
        TestBase = testBase;
        Share = share;
    }

    private static readonly ConcurrentDictionary<string, string[]> Sources = new(PathCmp);

    // Die Quelle wird auch als Pfad zurückgegeben (Ablage in der Quelle): "M:\" darf nicht zu "M:" (laufwerksrelativ) werden.
    private static string Norm(string path) => Util.PathText.TrimEnd(path);

    public static void Link(string outputRoot, string inputRoot)
    {
        if (string.IsNullOrWhiteSpace(outputRoot) || string.IsNullOrWhiteSpace(inputRoot)) return;
        var src = Norm(inputRoot);
        Sources.AddOrUpdate(Norm(outputRoot), _ => [src],
            (_, have) => have.Contains(src, PathCmp) ? have : [.. have, src]);
    }

    public static void Relink(IEnumerable<(string OutputRoot, string InputRoot)> pairs)
    {
        lock (ActiveLock)
        {
            _lastRelink = pairs.ToList();
            ApplyRelink();
        }
    }

    // Laufende Laeufe halten ihr Paar Ziel/Quelle fest: aendert sich das Profil waehrend eines Laufs, landeten die Vermerke sonst
    // in einem verwaisten lokalen Ordner. Die neue Zuordnung gilt, sobald der letzte Lauf das Ziel freigibt.
    private static readonly object ActiveLock = new();
    private static readonly Dictionary<string, (string Input, int Count)> Active = new(PathCmp);
    private static List<(string OutputRoot, string InputRoot)>? _lastRelink;

    public static IDisposable KeepLinked(string outputRoot, string inputRoot)
    {
        if (string.IsNullOrWhiteSpace(outputRoot) || string.IsNullOrWhiteSpace(inputRoot)) return new Holder(null);
        var key = Norm(outputRoot);
        lock (ActiveLock)
        {
            Link(outputRoot, inputRoot);
            var first = !Active.TryGetValue(key, out var a);
            // Teilen sich mehrere Quellen ein Ziel, gilt dieselbe Ablage wie für die Anzeige, nicht die Quelle dieses Laufs.
            Active[key] = first ? (SourceOf(outputRoot) ?? Norm(inputRoot), 1) : (a.Input, a.Count + 1);
            // Der Lauf legt den Zielordner kurz vorher an: eine ohne ihn ungeklärte Zuordnung jetzt neu bestimmen, nicht
            // erst nach Ablauf der Wartezeit mitten im Lauf. Danach bleibt sie bis zum Ende des Laufs fest.
            if (first) ForgetUnsettled(outputRoot);
        }
        return new Holder(key);
    }

    private sealed class Holder(string? key) : IDisposable
    {
        private string? _key = key;

        public void Dispose()
        {
            var key = Interlocked.Exchange(ref _key, null);
            if (key is null) return;
            lock (ActiveLock)
            {
                if (!Active.TryGetValue(key, out var a)) return;
                if (a.Count > 1) Active[key] = (a.Input, a.Count - 1);
                else
                {
                    Active.Remove(key);
                    if (_lastRelink is not null) ApplyRelink();
                }
            }
        }
    }

    private static void ApplyRelink()
    {
        var fresh = new Dictionary<string, List<string>>(PathCmp);
        foreach (var (o, i) in _lastRelink ?? [])
        {
            if (string.IsNullOrWhiteSpace(o) || string.IsNullOrWhiteSpace(i)) continue;
            if (!fresh.TryGetValue(Norm(o), out var list)) fresh[Norm(o)] = list = [];
            if (!list.Contains(Norm(i), PathCmp)) list.Add(Norm(i));
        }
        foreach (var key in Sources.Keys) if (!fresh.ContainsKey(key) && !Active.ContainsKey(key)) Sources.TryRemove(key, out _);
        foreach (var (key, list) in fresh)
        {
            if (Active.ContainsKey(key)) continue;
            Sources[key] = [.. list];
        }
    }

    /// <summary>Teilen sich mehrere Quellen dieses Ziel (und damit seine Vermerke)?</summary>
    public static bool HasSeveralSources(string outputRoot) => Sources.TryGetValue(Norm(outputRoot), out var list) && list.Length > 1;

    public static string? SourceOf(string outputRoot)
    {
        if (string.IsNullOrWhiteSpace(outputRoot)) return null;
        // Ein laufender Lauf hält seine Quelle fest: eine neue Analyse mit geänderter Quelle (Link hängt sie an) darf seine
        // Vermerke nicht in eine andere Ablage umleiten, deren relative Pfade nicht zu ihm passen.
        lock (ActiveLock)
            if (Active.TryGetValue(Norm(outputRoot), out var held)) return held.Input;
        if (!Sources.TryGetValue(Norm(outputRoot), out var list) || list.Length == 0) return null;
        return list.Length == 1
            ? list[0]
            : list.OrderBy(Leaf, StringComparer.OrdinalIgnoreCase).ThenBy(x => x, StringComparer.OrdinalIgnoreCase).First();
    }

    // Meint source (Quellordner, wie ihn der einreihende PC sieht) die Quelle inputRoot? Anderer Pfad: nein, wenn hier ein anderes
    // Profil genau diese Quelle hat, sonst entscheidet der Ordnername (\\nas\Serien, M:\Serien). Ohne Angabe (ältere Version) oder
    // ohne Ordnername (M:\) ist es nicht entscheidbar: ja.
    public static bool IsSource(string outputRoot, string inputRoot, string? source)
    {
        if (string.IsNullOrWhiteSpace(source) || Util.PathText.Same(source, inputRoot)) return true;
        if (Sources.TryGetValue(Norm(outputRoot), out var known) && known.Any(k => Util.PathText.Same(k, source))) return false;
        var (a, b) = (Leaf(source), Leaf(inputRoot));
        return a.Length == 0 || b.Length == 0 || a.Equals(b, StringComparison.OrdinalIgnoreCase);
    }

    private static string Leaf(string path)
    {
        var p = Norm(path);
        var cut = p.LastIndexOfAny(['\\', '/', ':']);
        return cut >= 0 ? p[(cut + 1)..] : p;
    }

    private static readonly ConcurrentDictionary<string, string> Keys = new(StringComparer.Ordinal);

    public static string Key(string path) => Keys.GetOrAdd(path ?? "", static root =>
    {
        if (string.IsNullOrWhiteSpace(root)) return "ohne-ordner";
        string full;
        try { full = Path.GetFullPath(root); } catch { full = root; }
        full = full.TrimEnd('\\', '/');
        if (OperatingSystem.IsWindows()) full = full.ToUpperInvariant();
        var hash = Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(full)))[..8].ToLowerInvariant();
        var bad = Path.GetInvalidFileNameChars();
        var leaf = new string(Leaf(root).Select(c => bad.Contains(c) || c == '.' ? '_' : c).ToArray()).Trim();
        if (leaf.Length > 40) leaf = leaf[..40];
        return leaf.Length == 0 ? hash : leaf + "-" + hash;
    });

    public static string LocalRoot(string outputRoot)
    {
        var src = SourceOf(outputRoot);
        var key = Key(src ?? outputRoot);
        return src is not null && OwnStore(outputRoot, src) is { } own ? Path.Combine(LocalBase, key + "~" + own) : Path.Combine(LocalBase, key);
    }

    public static string? SharedRoot(string outputRoot)
    {
        if (!Share || SourceOf(outputRoot) is not { } src) return null;
        return OwnStore(outputRoot, src) is { } own
            ? Path.Combine(src, SharedFolder, OtherTargets, own)
            : Path.Combine(src, SharedFolder, InnerFolder);
    }

    // Der versteckte Ordner (.gimbo) zu einer gemeinsamen Ablage: metadata liegt direkt darin, eigene Ablagen weiterer
    // Ziele unter ziele\<Kennung>.
    private static string? HiddenOfShared(string shared)
    {
        var parent = Path.GetDirectoryName(shared);
        if (parent is not null && string.Equals(Path.GetFileName(parent), OtherTargets, StringComparison.OrdinalIgnoreCase))
            parent = Path.GetDirectoryName(parent);
        return parent;
    }

    private static string? SourceOfShared(string shared) => HiddenOfShared(shared) is { } hidden ? Path.GetDirectoryName(hidden) : null;

    // Die Ablage liegt in der Quelle. Teilen sich Profile eine Quelle, schreiben aber in verschiedene Ziele, bekommt jedes Ziel eine eigene
    // Ablage, erkannt über alle PCs an seiner Kennung (<Ziel>\.gimbo\ziel.txt), da jeder PC es unter anderem Pfad sehen darf (\\nas\Filme, Z:\Filme).
    // Die bisherige Ablage (metadata) behält das erste Ziel (metadata\ziel.txt); weitere bekommen .gimbo\ziele\<Kennung> und übernehmen
    // einmal deren Vermerke, ohne Fehlversuche und Ausnahmeliste. Ältere Versionen schreiben weiter in metadata.
    public const string TargetIdName = "ziel.txt";
    private const string OtherTargets = "ziele";
    private const string CopiedFile = "uebernommen.txt";
    private const string PlacesFile = "ablage-ziele.txt";
    private const int OwnIdLength = 12;

    private sealed record Place(string? Own, bool Settled, DateTime CheckedUtc);

    private static readonly ConcurrentDictionary<string, Place> Places = new(PathCmp);
    // Je Ziel und Quelle entscheidet nur ein Thread zur Zeit: sonst überschriebe ein paralleler, unsicherer Ausgang (Zeitlimit)
    // einen eben sicher entschiedenen.
    private static readonly ConcurrentDictionary<string, object> DecideGates = new(PathCmp);
    private static readonly object PlacesFileLock = new();

    // Zeilen in ablage-ziele.txt (je PC): "teilen|<Ziel>|<Quelle>" bzw. "lokal|…" mit dem Kürzel der Ablage ("-" für die
    // bisherige), "kennung|<Ziel>" mit der vollen Kennung des Ziels, "besitzer|<Quelle>" mit dem Ziel, dem die lokale
    // Ablage LocalBase\Key(src) gehört (Kennung oder Pfad-Prüfsumme).
    private static string PlaceKey(bool share, string outputRoot, string src) => (share ? "teilen|" : "lokal|") + Norm(outputRoot) + "|" + Key(src);

    private static string IdKey(string outputRoot) => "kennung|" + Norm(outputRoot);

    private static string OwnerKey(string src) => "besitzer|" + Key(src);

    // Kürzel der eigenen Ablage dieses Ziels, oder null für die bisherige (metadata). Einmal sicher entschieden, bleibt es
    // für die Laufzeit fest; solange Ziel oder Quelle nicht erreichbar sind, gilt der zuletzt auf diesem PC entschiedene Stand.
    private static string? OwnStore(string outputRoot, string src)
    {
        var key = PlaceKey(Share, outputRoot, src);
        if (Known(key, outputRoot) is { } hit) return hit.Own;
        lock (DecideGates.GetOrAdd(key, _ => new object()))
        {
            // Ein anderer Thread hat inzwischen entschieden.
            if (Known(key, outputRoot) is { } again) return again.Own;
            // Ohne gemeinsame Ablage gilt, solange nichts eigenes gemerkt ist, der zuletzt gemeinsam entschiedene Stand.
            var remembered = ReadPlace(key) ?? (Share ? null : ReadPlace(PlaceKey(true, outputRoot, src)));
            // Auf eigenem Thread mit Zeitlimit wie bei der Prüfung des gemeinsamen Ordners: ein hängendes Netzlaufwerk darf
            // Zugriffe auf die Ablage nicht blockieren.
            var probe = Util.NetPath.OnOwnThread(() => Decide(outputRoot, src, remembered));
            // Ohne gemerkte Entscheidung länger warten: sonst gälte beim ersten Lauf, während die NAS-Platten aufwachen, für den
            // ganzen Lauf die Ablage des ersten Ziels (Warteschlange und Vermerke eines anderen Ziels).
            var wait = TimeSpan.FromSeconds(remembered is null ? 30 : 4);
            var done = probe.Wait(wait);
            var (own, settled) = done ? probe.Result : (remembered?.Own, false);
            if (!done && remembered is null)
                probe.ContinueWith(t =>
                {
                    if (t.Status != TaskStatus.RanToCompletion || !t.Result.Settled) return;
                    WritePlace(key, t.Result.Own);
                    // Ein laufender Lauf behält seine Ablage (sonst lägen Warteschlange und Vermerke an zwei Orten); er nimmt die
                    // Entscheidung beim nächsten Mal. Eine inzwischen sicher entschiedene bleibt.
                    lock (ActiveLock) if (Active.ContainsKey(Norm(outputRoot))) return;
                    var late = new Place(t.Result.Own, true, DateTime.UtcNow);
                    Places.AddOrUpdate(key, late, (_, old) => old.Settled ? old : late);
                }, TaskScheduler.Default);
            if (settled && (remembered is null || remembered.Own != own)) WritePlace(key, own);
            var fresh = new Place(own, settled, DateTime.UtcNow);
            // Nie eine sichere Entscheidung durch eine unsichere ersetzen.
            return Places.AddOrUpdate(key, fresh, (_, old) => old.Settled && !settled ? old : fresh).Own;
        }
    }

    // Gilt die gemerkte Zuordnung noch? Sicher entschiedene für die Laufzeit, unsichere eine Weile; hält ein Lauf das Ziel, bis zu
    // seinem Ende, sonst wechselte die Ablage mitten im Lauf.
    private static Place? Known(string key, string outputRoot)
    {
        if (!Places.TryGetValue(key, out var known)) return null;
        if (known.Settled || DateTime.UtcNow - known.CheckedUtc < RetryAfter) return known;
        lock (ActiveLock) return Active.ContainsKey(Norm(outputRoot)) ? known : null;
    }

    // Ungeklärte Zuordnungen dieses Ziels verwerfen, z. B. wenn ein Lauf den Zielordner eben erst angelegt hat: ohne
    // Zielordner galt vorläufig die bisherige Ablage, die womöglich einem anderen Ziel gehört.
    private static void ForgetUnsettled(string outputRoot)
    {
        var norm = Norm(outputRoot);
        foreach (var entry in Places)
        {
            if (entry.Value.Settled) continue;
            var parts = entry.Key.Split('|');
            if (parts.Length == 3 && PathCmp.Equals(parts[1], norm)) Places.TryRemove(entry);
        }
    }

    private static (string? Own, bool Settled) Decide(string outputRoot, string src, Place? remembered)
    {
        try
        {
            var id = TargetId(outputRoot, src, remembered);
            if (id is null) return (remembered?.Own, false);
            var own = id[..OwnIdLength];
            // Ohne gemeinsame Ablage gibt es nur diesen PC: dann entscheidet die lokale Zuordnung, ins Ziel wird nichts geschrieben.
            if (!Share) return (LocalOwns(src, id, outputRoot) ? null : own, true);
            if (!Directory.Exists(src)) return (remembered?.Own, false);
            // Wer die bisherige Ablage hat, steht in ihr selbst (metadata\ziel.txt).
            var main = Path.Combine(src, SharedFolder, InnerFolder);
            if (!Directory.Exists(main) && !Prepare(main))
            {
                // Quelle nicht beschreibbar: lokal entscheiden, sonst teilten sich alle Ziele die lokale Ablage. Unsicher (wird wieder
                // geprüft), damit ein kurzer Netzfehler nicht über die Zuordnung in der Quelle hinweggeht.
                return (remembered is not null ? remembered.Own : LocalOwns(src, id, outputRoot) ? null : own, false);
            }
            var file = Path.Combine(main, TargetIdName);
            var state = ReadId(file, folderMustExist: true, out var owner);
            if (state == IdState.Empty && HealEmpty(file)) state = IdState.Missing;
            if (state == IdState.Missing)
            {
                // Noch frei: die bisherige Ablage bekommt das Ziel, dem auf diesem PC ihr lokaler Spiegel schon gehört, sonst dieses.
                // Sonst landeten die lokal gesammelten Vermerke und die Statistik jenes Ziels in der Ablage eines anderen.
                var local = LocalOwner(src);
                if (local is null || SameTarget(local, id, outputRoot)) owner = CreateId(file, id);
                else if (Guid.TryParseExact(local, "N", out _)) owner = CreateId(file, local);
                // Der lokale Besitzer kennt nur seinen Pfad: er beansprucht sie selbst, sobald er an der Reihe ist.
                else return (own, true);
            }
            else if (state != IdState.Ok) return (remembered?.Own, false);
            if (owner is null) return (remembered?.Own, false);
            // Auch ohne gemeinsame Ablage behält das Ziel mit der bisherigen Ablage deren lokalen Spiegel.
            SetLocalOwner(src, owner);
            return (string.Equals(owner, id, StringComparison.OrdinalIgnoreCase) ? null : own, true);
        }
        catch
        {
            return (remembered?.Own, false);
        }
    }

    // Kennung des Ziels aus <Ziel>\.gimbo\ziel.txt. Mit gemeinsamer Ablage wird sie angelegt, wenn sie fehlt, mit der auf diesem PC
    // bekannten Kennung (sonst verwaiste nach einem gelöschten .gimbo die Ablage). Ohne gemeinsame Ablage wird ins Ziel nichts geschrieben.
    private static string? TargetId(string outputRoot, string src, Place? remembered)
    {
        if (!Directory.Exists(outputRoot)) return null;
        var hidden = Path.Combine(outputRoot, SharedFolder);
        var file = Path.Combine(hidden, TargetIdName);
        var state = ReadId(file, folderMustExist: false, out var id);
        if (state == IdState.Ok)
        {
            if (id!.Length < OwnIdLength) return null;
            RememberId(outputRoot, id);
            return id;
        }
        if (state != IdState.Missing) return null;
        if (!Share) return RememberedId(outputRoot) ?? PathId(outputRoot);
        // Leer (Aussetzer zwischen Anlegen und Schreiben): erst nach einer Weile neu anlegen.
        if (File.Exists(file) && !HealEmpty(file)) return null;
        var restore = RememberedId(outputRoot);
        if (restore is null && remembered is not null)
        {
            // Zugeordnet, bevor die volle Kennung gemerkt wurde: der Besitzer der bisherigen Ablage nimmt die Kennung aus
            // ihr, jedes andere Ziel eine mit denselben ersten Zeichen (dieselbe eigene Ablage).
            if (remembered.Own is { } short12) restore = short12 + Guid.NewGuid().ToString("N")[OwnIdLength..];
            else
            {
                var mainState = ReadId(Path.Combine(src, SharedFolder, InnerFolder, TargetIdName), folderMustExist: true, out var mainId);
                if (mainState == IdState.Ok) restore = mainId;
                else if (mainState != IdState.Missing) return null;
            }
        }
        Directory.CreateDirectory(hidden);
        MarkHidden(hidden);
        var made = CreateId(file, restore);
        if (made is not null) RememberId(outputRoot, made);
        return made;
    }

    private static string PathId(string outputRoot)
    {
        string full;
        try { full = Path.GetFullPath(outputRoot); } catch { full = outputRoot; }
        full = full.TrimEnd('\\', '/');
        if (OperatingSystem.IsWindows()) full = full.ToUpperInvariant();
        return Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(full))).ToLowerInvariant();
    }

    private static bool SameTarget(string owner, string id, string outputRoot) =>
        string.Equals(owner, id, StringComparison.OrdinalIgnoreCase) || string.Equals(owner, PathId(outputRoot), StringComparison.OrdinalIgnoreCase);

    // Wem gehört auf diesem PC die lokale Ablage LocalBase\Key(src) (zugleich Spiegel der bisherigen gemeinsamen Ablage)?
    // Steht nicht im Spiegel selbst, damit beim Umschalten von "Daten teilen" nicht ein anderes Ziel dessen Daten bekommt.
    private static string? LocalOwner(string src)
    {
        if (ReadLine(OwnerKey(src)) is { } owner) return owner;
        // Bisher gemeinsam entschieden: das Ziel mit der bisherigen Ablage behält auch ihren Spiegel.
        var tail = "|" + Key(src);
        foreach (var (key, value) in ReadLines())
            if (value == "-" && key.StartsWith("teilen|", StringComparison.Ordinal) && key.EndsWith(tail, StringComparison.OrdinalIgnoreCase)
                && key.Length > "teilen|".Length + tail.Length)
                return PathId(key["teilen|".Length..^tail.Length]);
        // Ältere Versionen merkten ihn ohne gemeinsame Ablage im Spiegel selbst.
        return ReadId(Path.Combine(LocalBase, Key(src), TargetIdName), folderMustExist: false, out var old) == IdState.Ok ? old : null;
    }

    private static bool LocalOwns(string src, string id, string outputRoot)
    {
        lock (PlacesFileLock)
        {
            var owner = LocalOwner(src);
            if (owner is null) WriteLine(OwnerKey(src), owner = id);
            return SameTarget(owner, id, outputRoot);
        }
    }

    private static void SetLocalOwner(string src, string owner)
    {
        lock (PlacesFileLock)
            if (!string.Equals(ReadLine(OwnerKey(src)), owner, StringComparison.OrdinalIgnoreCase)) WriteLine(OwnerKey(src), owner);
    }

    private static string? RememberedId(string outputRoot) => ReadLine(IdKey(outputRoot)) is { Length: >= OwnIdLength } id ? id : null;

    private static void RememberId(string outputRoot, string id)
    {
        lock (PlacesFileLock)
            if (!string.Equals(ReadLine(IdKey(outputRoot)), id, StringComparison.Ordinal)) WriteLine(IdKey(outputRoot), id);
    }

    private static Place? ReadPlace(string key) =>
        ReadLine(key) is { } v ? new Place(v.Length == OwnIdLength ? v : null, false, DateTime.MinValue) : null;

    private static void WritePlace(string key, string? own) => WriteLine(key, own ?? "-");

    private static List<(string Key, string Value)> ReadLines()
    {
        string? t;
        lock (PlacesFileLock) t = ReadText(Path.Combine(LocalBase, PlacesFile));
        if (t is null) return [];
        return t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split('\t')).Where(p => p.Length == 2).Select(p => (p[0], p[1])).ToList();
    }

    private static string? ReadLine(string key)
    {
        foreach (var (k, v) in ReadLines())
            if (PathCmp.Equals(k, key)) return v;
        return null;
    }

    private static void WriteLine(string key, string value)
    {
        lock (PlacesFileLock)
        {
            var file = Path.Combine(LocalBase, PlacesFile);
            string text;
            // Vorhanden, aber nicht lesbar (z. B. von einem Sicherungsprogramm gesperrt): nicht mit nur dieser Zeile überschreiben.
            try { text = File.Exists(file) ? File.ReadAllText(file) : ""; }
            catch { return; }
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(l => l.Split('\t') is { Length: 2 } p && !PathCmp.Equals(p[0], key)).ToList();
            lines.Add(key + "\t" + value);
            WriteText(file, string.Join("\n", lines) + "\n");
        }
    }

    // Eigene Ablage eines weiteren Ziels: beim ersten Abgleich die Vermerke der bisherigen Ablage übernehmen (ohne
    // Überschreiben), damit Prüf- und Erledigt-Vermerke dieses Ziels, die bisher dort lagen, nicht verloren gehen.
    private static readonly ConcurrentDictionary<string, int> TakeOverTries = new(PathCmp);

    private static void TakeOverFromMain(string outputRoot)
    {
        if (SourceOf(outputRoot) is not { } src || OwnStore(outputRoot, src) is null) return;
        var target = Share ? UsableSharedRoot(outputRoot) : LocalRoot(outputRoot);
        if (target is null) return;
        // Erledigt wird auch lokal vermerkt: läse sich der Vermerk in der gemeinsamen Ablage nur gerade nicht, liefe die
        // Übernahme sonst erneut und brächte inzwischen gelöschte Vermerke zurück.
        var local = LocalRoot(outputRoot);
        var localDone = Path.Combine(local, CopiedFile);
        if (File.Exists(localDone)) return;
        var done = Path.Combine(target, CopiedFile);
        switch (FileThere(done))
        {
            case true:
                WriteText(localDone, DateTime.UtcNow.Ticks.ToString());
                return;
            case null:
                return;
        }
        var main = Share ? Path.Combine(src, SharedFolder, InnerFolder) : Path.Combine(LocalBase, Key(src));
        var top = Share ? src : LocalBase;
        var marks = CopyTree(Path.Combine(main, MarksName), Path.Combine(target, MarksName), top, local,
            // Nur „erfüllt die Vorgaben“: Ausnahmeliste und Fehlversuche gehörten zum anderen Ziel, oft einem anderen Encoder.
            f => Path.GetFileName(f).Contains(".ok_", StringComparison.OrdinalIgnoreCase));
        var verify = CopyTree(Path.Combine(main, VerifyName), Path.Combine(target, VerifyName), top, local, _ => true);
        // Nicht erreichbar: der nächste Abgleich versucht es erneut (vorhandene Dateien bleiben unangetastet).
        if (!marks.Listed || !verify.Listed) return;
        // Einzelne Dateien lassen sich nicht kopieren: noch zwei weitere Durchgänge, dann gilt die Übernahme als erledigt.
        // Sonst liefe sie bei jedem Abgleich und brächte jedes Mal inzwischen gelöschte Vermerke zurück.
        if (marks.Failed + verify.Failed > 0 && TakeOverTries.AddOrUpdate(target, 1, (_, n) => n + 1) < 3) return;
        TakeOverTries.TryRemove(target, out _);
        var stamp = DateTime.UtcNow.Ticks.ToString();
        WriteText(done, stamp);
        WriteText(localDone, stamp);
    }

    // Listed: der Ordner liess sich auflisten oder fehlt wirklich (ein Ordner darüber bis zur Quelle ist erreichbar).
    private static (bool Listed, int Failed) CopyTree(string from, string to, string top, string log, Func<string, bool> take)
    {
        List<string> files;
        try
        {
            if (!Directory.Exists(from)) return (Absent(from, top), 0);
            files = Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).ToList();
        }
        catch
        {
            return (false, 0);
        }
        var failed = 0;
        foreach (var f in files)
        {
            if (!take(f)) continue;
            try
            {
                var dest = Path.Combine(to, Path.GetRelativePath(from, f));
                if (File.Exists(dest)) continue;
                CopyWhole(f, dest, overwrite: false);
                File.SetLastWriteTimeUtc(dest, File.GetLastWriteTimeUtc(f));
            }
            catch (IOException) when (File.Exists(Path.Combine(to, Path.GetRelativePath(from, f))))
            {
                // Gleichzeitig von einem anderen PC übernommen.
            }
            catch (Exception ex)
            {
                failed++;
                LogSyncError(log, $"{f}: {ex.Message} (Übernahme)");
            }
        }
        return (true, failed);
    }

    // Fehlt ein Ordner, gilt er nur als leer, wenn ein Ordner darüber (bis zur Quelle) da ist: eine weggefallene Freigabe
    // sähe sonst wie eine leere Ablage aus.
    private static bool Absent(string dir, string top)
    {
        try
        {
            var stop = Norm(top);
            for (var d = Path.GetDirectoryName(dir); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
            {
                if (Directory.Exists(d)) return true;
                if (PathCmp.Equals(Norm(d), stop)) return false;
            }
        }
        catch { }
        return false;
    }

    // true: da. false: fehlt (der Ordner ist da). null: nicht feststellbar (Netzfehler).
    private static bool? FileThere(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            try { return Directory.Exists(Path.GetDirectoryName(file)) ? false : null; }
            catch { return null; }
        }
        catch
        {
            return null;
        }
    }

    public static string? UsableSharedRoot(string outputRoot) =>
        SharedRoot(outputRoot) is { } shared && Usable(shared) ? shared : null;

    public static string Root(string outputRoot)
    {
        if (UsableSharedRoot(outputRoot) is { } shared)
        {
            NoteOnline(LocalRoot(outputRoot));
            return shared;
        }
        var local = LocalRoot(outputRoot);
        // Auch „Daten teilen“ aus zählt als Aussetzer: sonst löschte das Angleichen nach dem Wiedereinschalten die lokal neuen Vermerke.
        if (SourceOf(outputRoot) is not null) NoteOffline(local);
        return local;
    }

    private const string OfflineFile = "offline-seit.txt";
    private const string PendingFile = "abgleich-offen.txt";
    // Im Aussetzer gelöschte Vermerke ("rel<TAB>UTC-Ticks" je Zeile): der Abgleich löscht sie danach auch gemeinsam,
    // sonst spielte er den alten Vermerk aus der gemeinsamen Ablage in den Spiegel zurück.
    private const string DeletedFile = "loeschen-offen.txt";
    private const string SyncErrorFile = "abgleich-fehler.log";
    private static readonly ConcurrentDictionary<string, byte> OfflineNoted = new(PathCmp);
    private static readonly ConcurrentDictionary<string, byte> OnlineNoted = new(PathCmp);
    private static readonly object OfflineLock = new();

    // Ein Aussetzer: lokal geschrieben ab Since bis Until (null: dauert noch an). Je Zeile "since[ until]" in UTC-Ticks.
    private readonly record struct Outage(DateTime Since, DateTime? Until);

    // Merkt sich (auch ueber einen Neustart hinweg), seit wann wegen eines Aussetzers lokal geschrieben wird. Was danach
    // lokal entsteht, uebernimmt der naechste Abgleich in den gemeinsamen Ordner, bevor er den lokalen Spiegel angleicht.
    private static void NoteOffline(string local)
    {
        if (!OfflineNoted.TryAdd(local, 0)) return;
        OnlineNoted.TryRemove(local, out _);
        lock (OfflineLock)
        {
            var list = ReadOutages(local);
            if (list.Count > 0 && list[^1].Until is null) return;
            list.Add(new Outage(DateTime.UtcNow, null));
            WriteOutages(local, list);
        }
    }

    // Ende des Aussetzers festhalten: ab jetzt schreibt dieser PC wieder in den gemeinsamen Ordner. Was danach lokal
    // entsteht (Sicherungen per Backup tragen die Zeit der gemeinsamen Datei), gehoert nicht mehr zum Aussetzer.
    private static void NoteOnline(string local)
    {
        if (!OnlineNoted.TryAdd(local, 0)) return;
        OfflineNoted.TryRemove(local, out _);
        lock (OfflineLock)
        {
            var list = ReadOutages(local);
            if (list.Count == 0 || list[^1].Until is not null) return;
            list[^1] = list[^1] with { Until = DateTime.UtcNow };
            WriteOutages(local, list);
        }
    }

    private static List<Outage> ReadOutages(string local)
    {
        var list = new List<Outage>();
        var t = ReadText(Path.Combine(local, OfflineFile));
        if (t is null) return list;
        foreach (var line in t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || Ticks(parts[0]) is not { } since) continue;
            list.Add(new Outage(since, parts.Length > 1 ? Ticks(parts[1]) : null));
        }
        return list;
    }

    private static DateTime? Ticks(string s) =>
        long.TryParse(s, out var ticks) && ticks > 0 && ticks < DateTime.MaxValue.Ticks ? new DateTime(ticks, DateTimeKind.Utc) : null;

    private static void WriteOutages(string local, List<Outage> list) =>
        WriteText(Path.Combine(local, OfflineFile), string.Join("\n", list.Select(o => o.Until is { } u ? $"{o.Since.Ticks} {u.Ticks}" : o.Since.Ticks.ToString())));

    private static DateTime? ReadOfflineSince(string local) => ReadOutages(local) is { Count: > 0 } l ? l.Min(o => o.Since) : null;

    // Nur die abgeglichenen (beim Lesen schon beendeten) Aussetzer entfernen: ein waehrend des Abgleichs neu begonnener
    // Aussetzer (NoteOffline laeuft ohne SyncLock) bleibt stehen, sonst gingen seine lokalen Vermerke verloren.
    private static void ClearOffline(string local, List<Outage> done)
    {
        lock (OfflineLock)
        {
            var closed = done.Where(o => o.Until is not null).ToHashSet();
            var rest = ReadOutages(local).Where(o => !closed.Contains(o)).ToList();
            if (rest.Count > 0)
            {
                WriteOutages(local, rest);
                return;
            }
            try { File.Delete(Path.Combine(local, OfflineFile)); } catch { }
            OfflineNoted.TryRemove(local, out _);
        }
    }

    public static bool Reachable(string outputRoot)
    {
        if (UsableSharedRoot(outputRoot) is not { } shared) return true;
        try { return Directory.Exists(SourceOfShared(shared)); } catch { return false; }
    }

    public static SharingState State(string outputRoot)
    {
        if (!Share) return SharingState.Off;
        if (SourceOf(outputRoot) is null) return SharingState.NoSource;
        return UsableSharedRoot(outputRoot) is null ? SharingState.NotWritable : SharingState.Shared;
    }

    public static string Marks(string outputRoot) => Path.Combine(Root(outputRoot), MarksName);

    public static string VerifyMarks(string outputRoot) => Path.Combine(Root(outputRoot), VerifyName);

    public static string Status(string outputRoot) => Path.Combine(Root(outputRoot), StatusName);

    public static string Stats(string outputRoot) => Path.Combine(Root(outputRoot), StatsName);

    public static (string Dir, string? Backup) StatsDirs(string outputRoot)
    {
        var local = Path.Combine(LocalRoot(outputRoot), StatsName);
        return UsableSharedRoot(outputRoot) is { } shared ? (Path.Combine(shared, StatsName), local) : (local, null);
    }

    // shortcut: im Aussetzer (oder bei „Daten teilen“ aus) lokal Vorgemerktes wird nicht in die gemeinsame Warteschlange übernommen
    // und taucht beim nächsten Aussetzer wieder auf (Erledigtes überspringen die Vermerke). Zusammenführen, falls das stört.
    public static string Queue(string outputRoot) => Path.Combine(Root(outputRoot), QueueName);

    public static void CleanTestClips(string keepDir, TimeSpan age)
    {
        try
        {
            if (!Directory.Exists(TestBase)) return;
            var keep = Norm(Path.GetFullPath(keepDir));
            foreach (var d in Directory.EnumerateDirectories(TestBase))
            {
                if (PathCmp.Equals(Norm(Path.GetFullPath(d)), keep)) continue;
                DeleteIfStale(d, age);
            }
        }
        catch { }
    }

    private static readonly ConcurrentDictionary<string, (bool Ok, DateTime CheckedUtc)> UsableCache = new(PathCmp);

    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromMinutes(2);

    public static TimeSpan RecheckAfter { get; set; } = TimeSpan.FromMinutes(1);

    private static bool Usable(string shared)
    {
        var now = DateTime.UtcNow;
        var known = UsableCache.TryGetValue(shared, out var c);
        if (known && c.Ok && now - c.CheckedUtc < RecheckAfter) return true;
        if (known && !c.Ok && now - c.CheckedUtc < RetryAfter) return false;
        var wasOk = known && c.Ok;
        // Auf eigenem Thread, nicht im Pool: im ausgelasteten Pool startete die Probe sonst erst nach dem Zeitlimit
        // und die Ablage galt faelschlich zwei Minuten lang als weg.
        var probe = Util.NetPath.OnOwnThread(() => (wasOk && Directory.Exists(shared)) || Prepare(shared));
        var ok = probe.Wait(TimeSpan.FromSeconds(4)) && probe.Result;
        UsableCache[shared] = (ok, DateTime.UtcNow);
        return ok;
    }

    // Für Tests: die gemeinsame Ablage gilt wie nach einer gescheiterten Probe zwei Minuten als weg.
    public static void OutageForTests(string outputRoot)
    {
        if (SharedRoot(outputRoot) is { } shared) UsableCache[shared] = (false, DateTime.UtcNow);
    }

    public static void ResetUsable()
    {
        UsableCache.Clear();
        // Auch die Zuordnung Ziel/Ablage neu bestimmen (z. B. nach dem Umschalten von "Daten teilen").
        Places.Clear();
    }

    // Beim naechsten Zugriff erneut pruefen, ob der gemeinsame Ordner dieses Ziels (wieder) da ist (z. B. am Laufende,
    // damit waehrend eines Aussetzers lokal Geschriebenes gleich uebernommen wird).
    public static void Recheck(string outputRoot)
    {
        if (SharedRoot(outputRoot) is { } shared) UsableCache.TryRemove(shared, out _);
    }

    // Liegt fuer dieses Ziel lokal etwas zum Abgleich bereit (Aussetzer oder offen vorgemerkte Vermerke)?
    public static bool HasPending(string outputRoot)
    {
        if (string.IsNullOrWhiteSpace(outputRoot) || SharedRoot(outputRoot) is null) return false;
        try
        {
            var local = LocalRoot(outputRoot);
            return File.Exists(Path.Combine(local, OfflineFile)) || File.Exists(Path.Combine(local, PendingFile));
        }
        catch
        {
            return false;
        }
    }

    // Schreibt eine Vermerkdatei in die Ablage. Faellt der gemeinsame Ordner zwischen Pfadwahl und Schreiben weg, geht der Vermerk
    // nicht verloren: geschrieben wird in den lokalen Spiegel, als Aussetzer und offen vorgemerkt.
    // write bekommt den Pfad, in den tatsaechlich geschrieben wird, und darf dort auch lesen (Fehlvermerke zaehlen weiter).
    public static bool WriteFile(string outputRoot, string file, Action<string> write)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            try { write(file); }
            catch (IOException busy) when ((busy.HResult & 0xFFFF) is 32 or 33)
            {
                // Ein anderer PC liest den Vermerk gerade: kurz warten, statt die ganze Ablage zwei Minuten als ausgefallen zu werten.
                Thread.Sleep(200);
                write(file);
            }
            Backup(outputRoot, file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (SharedRoot(outputRoot) is not { } shared || LocalTwin(outputRoot, file) is not { } local) return false;
            // Erst lokal schreiben: scheitert auch das (Name zu lang, ungültiges Zeichen), liegt es an dieser Datei, nicht am
            // gemeinsamen Ordner. Der bleibt dann für alle anderen Vermerke dieses PCs erreichbar, statt zwei Minuten lang wegzufallen.
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(local)!);
                write(local);
            }
            catch
            {
                LogSyncError(LocalRoot(outputRoot), $"{file}: {ex.Message}");
                return false;
            }
            // Platte voll trifft alle Vermerke (eine leere Testdatei ginge dort noch): Aussetzer. Sonst echter Schreibtest; erkennt
            // fehlende Rechte und Schreibschutz, und geht er, liegt es nur an dieser Datei (etwa Namensgrenze des NAS in Byte).
            var storeWide = (ex.HResult & 0xFFFF) is 39 or 112;
            UsableCache[shared] = (false, storeWide ? DateTime.UtcNow : DateTime.MinValue);
            if (!storeWide && Usable(shared))
            {
                // Kurzer Netz-Aussetzer, das NAS ist schon wieder da: einmal erneut schreiben. Scheitert es wieder, liegt es an dieser Datei.
                try
                {
                    write(file);
                    Backup(outputRoot, file);
                    return true;
                }
                catch (Exception again) when (again is IOException or UnauthorizedAccessException) { }
                LogSyncError(LocalRoot(outputRoot), $"{file}: {ex.Message}");
                return false;
            }
            // Root vermerkt den Aussetzer (lokal ab jetzt), der naechste Abgleich uebernimmt den Vermerk.
            if (!PathCmp.Equals(Root(outputRoot), LocalRoot(outputRoot))) return false;
            LogSyncError(LocalRoot(outputRoot), $"{file}: {ex.Message} (lokal geschrieben)");
            NotePending(outputRoot, local);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool Prepare(string shared)
    {
        try
        {
            var source = SourceOfShared(shared);
            var hidden = HiddenOfShared(shared);
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(hidden) || !Directory.Exists(source)) return false;
            Directory.CreateDirectory(shared);
            var test = Path.Combine(shared, ".schreibtest-" + Guid.NewGuid().ToString("N")[..8]);
            File.WriteAllText(test, "");
            File.Delete(test);
            MarkHidden(hidden);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Versteckt den Ordner .gimbo und lässt Mediaserver (Plex, Jellyfin/Kodi, Android) ihn auslassen.
    private static void MarkHidden(string hidden)
    {
        if (!File.Exists(Path.Combine(hidden, ".ignore")))
        {
            WriteText(Path.Combine(hidden, ".ignore"), "");
            WriteText(Path.Combine(hidden, ".plexignore"), "*\n");
            WriteText(Path.Combine(hidden, ".nomedia"), "");
        }
        Hide(hidden);
    }

    // Nach jedem Schreiben in die Ablage aufrufen: im gemeinsamen Ordner bekommt der lokale Spiegel eine Sicherung; liegt die Datei im
    // Spiegel, obwohl ein gemeinsamer Ordner erwartet wird, wird sie als offen vorgemerkt, statt beim Angleichen gelöscht zu werden.
    public static void Backup(string outputRoot, string file)
    {
        try
        {
            var target = LocalTwin(outputRoot, file);
            if (target is null)
            {
                NotePending(outputRoot, file);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
        catch
        {
        }
    }

    // Liegt die Datei in der Ablage (gemeinsam oder lokal) dieses Ziels?
    public static bool InStore(string outputRoot, string file)
    {
        if (string.IsNullOrWhiteSpace(outputRoot) || string.IsNullOrWhiteSpace(file)) return false;
        try
        {
            return Scanner.IsInside(file, LocalRoot(outputRoot)) || SharedRoot(outputRoot) is { } shared && Scanner.IsInside(file, shared);
        }
        catch
        {
            return false;
        }
    }

    private static readonly object PendingLock = new();
    private static readonly Dictionary<string, ((DateTime, long) Stamp, HashSet<string> Set)> PendingSeen = new(PathCmp);

    private static (DateTime, long) StampOf(string file)
    {
        try { var fi = new FileInfo(file); return fi.Exists ? (fi.LastWriteTimeUtc, fi.Length) : default; }
        catch { return default; }
    }

    // Auch bei „Daten teilen“ aus vormerken (zählt als Aussetzer), aber nur für Ziele, die schon geteilt waren: sonst wüchsen
    // die Listen bei nie geteilten Zielen ohne Ende. Offen und gelöscht immer gleich, sonst löschte das Angleichen Wiedergeschriebenes.
    private static bool NoteForLater(string outputRoot) =>
        SourceOf(outputRoot) is not null && File.Exists(Path.Combine(LocalRoot(outputRoot), IdFile));

    private static void NotePending(string outputRoot, string file)
    {
        if (!NoteForLater(outputRoot)) return;
        var local = LocalRoot(outputRoot);
        var rel = Path.GetRelativePath(local, file);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return;
        if (!rel.StartsWith(MarksName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && !rel.StartsWith(VerifyName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
        lock (PendingLock)
        {
            // Bei tausenden Vermerken im Aussetzer nicht bei jedem die ganze Liste lesen und neu schreiben: gemerkt, solange sich
            // die Datei nicht anders geändert hat, und nur anhängen (doppelte Zeilen schaden nicht).
            var path = Path.Combine(local, PendingFile);
            var stamp = StampOf(path);
            var set = stamp != default && PendingSeen.TryGetValue(local, out var seen) && seen.Stamp == stamp ? seen.Set : ReadPending(local);
            if (set.Add(rel))
            {
                File.AppendAllText(path, "\n" + rel);
                stamp = StampOf(path);
            }
            PendingSeen[local] = (stamp, set);
            // Nach dem Löschen im selben Aussetzer neu geschrieben: nicht mehr gemeinsam löschen. Fehlvermerke schon: der Abgleich
            // führt sie zeilenweise zusammen, die zurückgesetzten Fehlversuche kämen sonst wieder.
            if (ErrorMarks.TryParseName(file, out _, out _)) return;
            var deleted = CachedDeleted(local);
            if (deleted.Remove(rel))
            {
                WriteDeleted(local, deleted);
                DeletedSeen[local] = (StampOf(Path.Combine(local, DeletedFile)), deleted);
            }
        }
    }

    public static void BackupDelete(string outputRoot, string sharedFile)
    {
        try
        {
            var target = LocalTwin(outputRoot, sharedFile);
            if (target is null)
            {
                // Gelöscht wurde im lokalen Spiegel (Aussetzer): für den nächsten Abgleich vormerken.
                NoteDeleted(outputRoot, sharedFile);
                return;
            }
            if (File.Exists(target)) File.Delete(target);
        }
        catch { }
    }

    private static void NoteDeleted(string outputRoot, string file)
    {
        if (!NoteForLater(outputRoot)) return;
        var local = LocalRoot(outputRoot);
        var rel = Path.GetRelativePath(local, file);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return;
        if (!rel.StartsWith(MarksName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && !rel.StartsWith(VerifyName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
        lock (PendingLock)
        {
            // Wie bei den offenen Vermerken nur anhängen (die letzte Zeile je Datei gilt), statt bei jedem die ganze Liste zu schreiben.
            var deleted = CachedDeleted(local);
            var now = DateTime.UtcNow;
            deleted[rel] = now;
            var path = Path.Combine(local, DeletedFile);
            File.AppendAllText(path, "\n" + rel + "\t" + now.Ticks);
            DeletedSeen[local] = (StampOf(path), deleted);
            // Im Aussetzer geschrieben und wieder gelöscht: nichts mehr hochzuspielen.
            var pendingPath = Path.Combine(local, PendingFile);
            var pstamp = StampOf(pendingPath);
            var pending = pstamp != default && PendingSeen.TryGetValue(local, out var seen) && seen.Stamp == pstamp ? seen.Set : ReadPending(local);
            if (pending.Remove(rel)) WritePending(local, pending);
            PendingSeen[local] = (StampOf(pendingPath), pending);
        }
    }

    private static readonly Dictionary<string, ((DateTime, long) Stamp, Dictionary<string, DateTime> Map)> DeletedSeen = new(PathCmp);

    // Nur unter PendingLock: die gemerkte Liste gilt, solange sich die Datei nicht anders geändert hat.
    private static Dictionary<string, DateTime> CachedDeleted(string local)
    {
        var stamp = StampOf(Path.Combine(local, DeletedFile));
        return stamp != default && DeletedSeen.TryGetValue(local, out var seen) && seen.Stamp == stamp ? seen.Map : ReadDeleted(local);
    }

    private static Dictionary<string, DateTime> ReadDeleted(string local)
    {
        var map = new Dictionary<string, DateTime>(PathCmp);
        var t = ReadText(Path.Combine(local, DeletedFile));
        if (t is null) return map;
        foreach (var line in t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length != 2 || Path.IsPathRooted(parts[0]) || parts[0].StartsWith("..", StringComparison.Ordinal)) continue;
            if (long.TryParse(parts[1], out var ticks) && ticks > 0 && ticks < DateTime.MaxValue.Ticks) map[parts[0]] = new DateTime(ticks, DateTimeKind.Utc);
        }
        return map;
    }

    private static void WriteDeleted(string local, Dictionary<string, DateTime> map)
    {
        var file = Path.Combine(local, DeletedFile);
        if (map.Count == 0)
        {
            try { File.Delete(file); } catch { }
            return;
        }
        WriteText(file, string.Join("\n", map.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => m.Key + "\t" + m.Value.Ticks)));
    }

    // Vorgemerkte Löschungen in der gemeinsamen Ablage nachholen. Zurück kommen die, die nicht gingen (bleiben vorgemerkt).
    private static HashSet<string> ApplyDeleted(string local, string shared)
    {
        Dictionary<string, DateTime> deleted;
        lock (PendingLock) deleted = ReadDeleted(local);
        var failed = new HashSet<string>(PathCmp);
        if (deleted.Count == 0) return failed;
        // when stammt von der PC-Uhr, die Dateizeit vom NAS: auf eine Uhr bringen.
        var skew = Scanner.ClockSkew(shared);
        foreach (var (rel, when) in deleted)
        {
            var target = Path.Combine(shared, rel);
            try
            {
                var fi = new FileInfo(target);
                // Lange nach dem Löschen neu geschrieben (ein anderer PC, Uhren dürfen etwas abweichen): stehen lassen.
                if (fi.Exists && fi.LastWriteTimeUtc - skew <= when + TimeSpan.FromMinutes(2)) fi.Delete();
                // „Gibt es nicht“ sagt auch ein weggefallenes NAS: dann bleibt die Löschung vorgemerkt.
                else if (!fi.Exists && !Directory.Exists(shared)) failed.Add(rel);
            }
            catch (Exception ex)
            {
                failed.Add(rel);
                LogSyncError(local, $"{target}: {ex.Message} (Löschen nachholen)");
            }
        }
        lock (PendingLock)
        {
            // Während des Abgleichs neu Vorgemerktes (oder erneut Gelöschtes) bleibt stehen.
            var now = ReadDeleted(local);
            foreach (var (rel, when) in deleted)
                if (!failed.Contains(rel) && now.TryGetValue(rel, out var w) && w == when) now.Remove(rel);
            WriteDeleted(local, now);
        }
        return failed;
    }

    private static string? LocalTwin(string outputRoot, string sharedFile)
    {
        if (SharedRoot(outputRoot) is not { } shared) return null;
        var rel = Path.GetRelativePath(shared, sharedFile);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return null;
        return Path.Combine(LocalRoot(outputRoot), rel);
    }

    private static readonly object SyncLock = new();
    private static readonly ConcurrentDictionary<string, DateTime> LastMirror = new(PathCmp);

    public static TimeSpan MirrorEvery { get; set; } = TimeSpan.FromMinutes(10);

    public static SyncResult Sync(string outputRoot, bool force = false)
    {
        if (string.IsNullOrWhiteSpace(outputRoot)) return SyncResult.Nothing;
        lock (SyncLock)
        {
            try
            {
                var shared = UsableSharedRoot(outputRoot);
                TakeOverFromMain(outputRoot);
                var imported = Directory.Exists(outputRoot) ? ImportLegacy(outputRoot, shared) : 0;
                return shared is null ? new SyncResult(Imported: imported) : SyncShared(outputRoot, shared, force) with { Imported = imported };
            }
            catch (Exception ex)
            {
                LogSyncError(LocalRoot(outputRoot), ex.Message);
                return SyncResult.Nothing;
            }
        }
    }

    private static SyncResult SyncShared(string outputRoot, string shared, bool force)
    {
        var started = DateTime.UtcNow;
        if (SourceOfShared(shared) is not { Length: > 0 } source || !Directory.Exists(source))
        {
            UsableCache.TryRemove(shared, out _);
            return SyncResult.Nothing;
        }
        var local = LocalRoot(outputRoot);
        // Kennung nur neu anlegen, wenn sie wirklich fehlt. Ein kurzer Lesefehler wuerde sonst eine neue Kennung erzeugen
        // und alle PCs ihre lokalen Spiegel zurueckspielen lassen (geloeschte Vermerke kaemen zurueck).
        var sharedIdFile = Path.Combine(shared, IdFile);
        var sharedState = ReadId(sharedIdFile, folderMustExist: true, out var sharedId);
        if (sharedState == IdState.Empty && HealEmpty(sharedIdFile)) sharedState = IdState.Missing;
        if (sharedState == IdState.Missing) sharedId = CreateId(sharedIdFile);
        else if (sharedState != IdState.Ok) return SyncResult.Nothing;
        if (sharedId is null) return SyncResult.Nothing;
        EmptySince.TryRemove(sharedIdFile, out _);

        var localState = ReadId(Path.Combine(local, IdFile), folderMustExist: false, out var localId);
        if (localState == IdState.Failed) return SyncResult.Nothing;
        var restore = !string.Equals(sharedId, localId, StringComparison.Ordinal);

        var sharedMarks = Path.Combine(shared, MarksName);
        var localMarks = Path.Combine(local, MarksName);
        // Beim Zurueckspielen gescheiterte Kopien bleiben lokal (keep) und die Kennung wird nicht uebernommen: der naechste
        // Abgleich spielt sie erneut zurueck. Sonst loeschte das Angleichen des Spiegels sie endgueltig.
        var restoreFailed = new HashSet<string>(PathCmp);
        var restoreBroken = false;
        var marksRestored = restore ? CopyMissing(local, localMarks, sharedMarks, restoreFailed, out restoreBroken) : 0;
        if (restore && !restoreBroken)
        {
            // Prüfvermerke ebenso: sonst prüfte nach dem Neuanlegen jeder PC alle Dateien noch einmal.
            var verifyFailed = new HashSet<string>(PathCmp);
            marksRestored += CopyMissing(local, Path.Combine(local, VerifyName), Path.Combine(shared, VerifyName), verifyFailed, out var verifyBroken);
            restoreBroken |= verifyBroken;
            // Gescheiterte einzeln nachholen (offene Liste, wie nach einem Aussetzer). Nicht die ganze Rücksicherung bei jedem
            // Abgleich wiederholen: die holte sonst zurück, was andere PCs inzwischen gelöscht haben.
            if (restoreFailed.Count > 0 || verifyFailed.Count > 0)
                lock (PendingLock)
                {
                    var open = ReadPending(local);
                    open.UnionWith(restoreFailed.Select(r => Path.Combine(MarksName, r)));
                    open.UnionWith(verifyFailed.Select(r => Path.Combine(VerifyName, r)));
                    WritePending(local, open);
                }
        }
        int logsRestored;
        lock (StatsLock) logsRestored = SyncStats(Path.Combine(shared, StatsName), Path.Combine(local, StatsName));

        // Der gemeinsame Ordner ist (wieder) da: spaetestens jetzt endet ein Aussetzer.
        NoteOnline(local);
        var outages = ReadOutages(local);
        HashSet<string> pending;
        lock (PendingLock) pending = ReadPending(local);
        var failed = new HashSet<string>(PathCmp);
        // Zuerst löschen: danach Neugeschriebenes darf nicht mit dem Zurückgesetzten zusammengeführt werden.
        var deleteFailed = ApplyDeleted(local, shared);
        if (outages.Count > 0 || pending.Count > 0)
        {
            var now = DateTime.UtcNow;
            var windows = outages.Select(o => (o.Since, o.Until ?? now)).ToList();
            PushNewer(local, MarksName, shared, windows, pending, failed, deleteFailed);
            PushNewer(local, VerifyName, shared, windows, pending, failed, deleteFailed);
        }

        var due = force || restore || outages.Count > 0 || !LastMirror.TryGetValue(shared, out var last) || DateTime.UtcNow - last >= MirrorEvery;
        // Liess sich der lokale Spiegel beim Zurueckspielen nicht einmal auflisten, ist unbekannt, was fehlt: nicht angleichen.
        if (restoreBroken) due = false;
        if (due)
        {
            // Nicht übernommene Dateien (z. B. Rechte auf dem NAS) und während des Abgleichs neu Vorgemerktes bleiben lokal
            // unangetastet und kommen beim nächsten Abgleich dran. Alles andere gleicht sich trotzdem an.
            HashSet<string> fresh;
            lock (PendingLock) fresh = ReadPending(local);
            var cmp = PathCmp == StringComparer.Ordinal ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var keep = failed.Concat(fresh.Where(f => !pending.Contains(f)))
                .Where(f => f.StartsWith(MarksName + Path.DirectorySeparatorChar, cmp))
                .Select(f => f[(MarksName.Length + 1)..]).ToHashSet(PathCmp);
            keep.UnionWith(restoreFailed);
            // Nicht gemeinsam löschbar: auch nicht aus der gemeinsamen Ablage in den Spiegel zurückholen.
            keep.UnionWith(deleteFailed.Where(f => f.StartsWith(MarksName + Path.DirectorySeparatorChar, cmp)).Select(f => f[(MarksName.Length + 1)..]));
            Mirror(sharedMarks, localMarks, keep, started);
            // Prüfvermerke ebenso: sonst behielte jeder PC die Vermerke alter Größen für immer und spielte sie beim Neuanlegen zurück.
            var keepVerify = failed.Concat(fresh.Where(f => !pending.Contains(f))).Concat(deleteFailed)
                .Where(f => f.StartsWith(VerifyName + Path.DirectorySeparatorChar, cmp))
                .Select(f => f[(VerifyName.Length + 1)..]).ToHashSet(PathCmp);
            Mirror(Path.Combine(shared, VerifyName), Path.Combine(local, VerifyName), keepVerify, started);
            LastMirror[shared] = DateTime.UtcNow;
            if (outages.Count > 0) ClearOffline(local, outages);
        }
        if (outages.Count > 0 || pending.Count > 0)
        {
            lock (PendingLock)
            {
                // Waehrend des Abgleichs neu Vorgemerktes bleibt offen; Erledigtes faellt heraus.
                foreach (var p in ReadPending(local)) if (!pending.Contains(p)) failed.Add(p);
                WritePending(local, failed);
            }
        }
        if (restore && !restoreBroken) WriteText(Path.Combine(local, IdFile), sharedId);
        return new SyncResult(restore && (marksRestored > 0 || logsRestored > 0), marksRestored, logsRestored);
    }

    private enum IdState { Ok, Missing, Empty, Failed }

    private static readonly TimeSpan EmptyIdHeal = TimeSpan.FromMinutes(5);
    private static readonly ConcurrentDictionary<string, DateTime> EmptySince = new(PathCmp);

    private static TimeSpan EmptyFor(string file) => DateTime.UtcNow - EmptySince.GetOrAdd(file, _ => DateTime.UtcNow);

    private static IdState ReadId(string file, bool folderMustExist, out string? id)
    {
        id = null;
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs);
            var t = r.ReadToEnd().Trim();
            if (t.Length == 0) return folderMustExist ? IdState.Empty : IdState.Missing;
            id = t;
            return IdState.Ok;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            if (!folderMustExist) return IdState.Missing;
            try { return Directory.Exists(Path.GetDirectoryName(file)) && !File.Exists(file) ? IdState.Missing : IdState.Failed; }
            catch { return IdState.Failed; }
        }
        catch
        {
            return IdState.Failed;
        }
    }

    // Erst vollständig in eine Hilfsdatei schreiben, dann ohne Überschreiben an ihren Platz: ein Aussetzer beim Schreiben
    // hinterlässt so keine leere Kennungsdatei.
    private static string? CreateId(string file, string? id = null)
    {
        id ??= Guid.NewGuid().ToString("N");
        var tmp = file + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllText(tmp, id);
            File.Move(tmp, file, overwrite: false);
            return id;
        }
        catch (IOException) when (File.Exists(file))
        {
            // Ein anderer PC war schneller: dessen Kennung gilt.
            return ReadId(file, folderMustExist: true, out var other) == IdState.Ok ? other : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    // Eine leere Kennungsdatei (Aussetzer zwischen Anlegen und Schreiben bei älteren Versionen) heilt nach einer Weile,
    // sonst bliebe die Zuordnung für immer offen. Gelöscht wird sie nur, solange sie noch leer ist.
    private static bool HealEmpty(string file)
    {
        try
        {
            var fi = new FileInfo(file);
            if (!fi.Exists || fi.Length != 0) return false;
            if (EmptyFor(file) < EmptyIdHeal && DateTime.UtcNow - fi.LastWriteTimeUtc < EmptyIdHeal) return false;
            fi.Delete();
            EmptySince.TryRemove(file, out _);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public const string ResetFile = "zurueckgesetzt.txt";

    public static DateTime ReadReset(string statsDir)
    {
        var t = ReadText(Path.Combine(statsDir, ResetFile));
        return t is not null && long.TryParse(t.Trim(), out var ticks) && ticks > 0 && ticks < DateTime.MaxValue.Ticks
            ? new DateTime(ticks, DateTimeKind.Utc)
            : DateTime.MinValue;
    }

    public static bool WriteReset(string statsDir, DateTime utc) => WriteAtomic(Path.Combine(statsDir, ResetFile), f => File.WriteAllText(f, utc.Ticks.ToString()));

    private static int SyncStats(string sharedStats, string localStats)
    {
        var resetShared = ReadReset(sharedStats);
        var resetLocal = ReadReset(localStats);
        var resetFile = Path.Combine(sharedStats, ResetFile);
        // Liegt die Datei des Zurücksetzens da, ließ sich aber nicht lesen: diesmal nicht abgleichen, sonst überschrieben die alten,
        // längeren Protokolle eines PCs, der das Zurücksetzen noch nicht kennt, die neuen gemeinsamen.
        if (resetShared == DateTime.MinValue && ReadText(resetFile) is null && Directory.Exists(sharedStats) && FileThere(resetFile) is null)
            return 0;
        if (resetShared > resetLocal)
        {
            // Ein anderer PC hat zurückgesetzt. Was dieser PC seitdem nur lokal schrieb (Aussetzer, Teilen aus), kannte er nicht:
            // behalten, der Abgleich unten bringt es in die Ablage. Nur die eigene Datei: die übrigen sind Spiegel der anderen PCs.
            // Die Zeit des Zurücksetzens kommt von der NAS-Uhr, die Datensätze tragen die Uhr dieses PCs.
            var own = Path.Combine(localStats, Jobs.StatsLog.FileName(FileLock.ComputerName));
            var newer = LinesSince(own, resetShared - Scanner.ClockSkew(sharedStats));
            ArchiveLogs(localStats, resetShared.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss"));
            // Liess sich die Datei nicht archivieren, liegt sie noch ganz da: nicht auf die neuen Zeilen kürzen.
            if (newer.Count > 0 && !File.Exists(own)) WriteText(own, string.Concat(newer.Select(l => l + "\n")));
            // Blieb die alte Kopie eines anderen PCs liegen, überschriebe sie im Abgleich unten dessen neue, kürzere Datei:
            // das Zurücksetzen beim nächsten Abgleich erneut versuchen.
            if (SafeFiles(localStats, "*.jsonl").Any(f => !string.Equals(f, own, StringComparison.OrdinalIgnoreCase))) return 0;
            WriteReset(localStats, resetShared);
        }
        else if (resetLocal > resetShared)
        {
            // Nur wenn die gemeinsame Datei wirklich fehlt oder Unsinn enthält. Unlesbar (NAS-Aussetzer): diesmal gar nicht abgleichen,
            // sonst archivierte das die Protokolle aller PCs oder die alten gemeinsamen überschrieben die neuen lokalen.
            if (resetShared == DateTime.MinValue && ReadText(resetFile) is null && FileThere(resetFile) != false
                && !(Directory.Exists(Path.GetDirectoryName(sharedStats)) && !Directory.Exists(sharedStats)))
                return 0;
            // Im Aussetzer zurückgesetzt: die gemeinsamen Protokolle sind noch die alten. Archivieren, sonst überschriebe die längere
            // alte gemeinsame Datei die neue lokale samt den seither geschriebenen Datensätzen.
            ArchiveLogs(sharedStats, resetLocal.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss"));
            WriteReset(sharedStats, resetLocal);
        }

        var restored = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in SafeFiles(sharedStats, "*.jsonl")) names.Add(Path.GetFileName(f));
        foreach (var f in SafeFiles(localStats, "*.jsonl")) names.Add(Path.GetFileName(f));
        foreach (var name in names)
        {
            var s = Path.Combine(sharedStats, name);
            var l = Path.Combine(localStats, name);
            var ls = Length(s);
            var ll = Length(l, local: true);
            // Nicht lesbar (Aussetzer) ist nicht "fehlt": sonst ueberschriebe eine aeltere Fassung die neuere.
            if (ls < 0 || ll < 0) continue;
            if (ll > ls) { if (Replace(l, s)) restored++; }
            else if (ls > ll) Replace(s, l);
        }
        return restored;
    }

    private static List<string> LinesSince(string file, DateTime since)
    {
        var lines = new List<string>();
        foreach (var line in (ReadText(file) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(line);
                if (doc.RootElement.TryGetProperty("TimeUtc", out var time) && time.TryGetDateTime(out var utc) && utc.ToUniversalTime() >= since) lines.Add(line);
            }
            catch (System.Text.Json.JsonException) { }
        }
        return lines;
    }

    public static int ArchiveLogs(string statsDir, string stamp) => ArchiveLogs(statsDir, stamp, out _);

    public static int ArchiveLogs(string statsDir, string stamp, out int failed)
    {
        var n = 0;
        failed = 0;
        var target = Path.Combine(statsDir, "Archiv", stamp);
        foreach (var f in SafeFiles(statsDir, "*.jsonl"))
        {
            try
            {
                Directory.CreateDirectory(target);
                var to = Path.Combine(target, Path.GetFileName(f));
                if (File.Exists(to)) to = Path.Combine(target, Path.GetFileNameWithoutExtension(f) + "." + Guid.NewGuid().ToString("N")[..6] + ".jsonl");
                File.Move(f, to);
                n++;
            }
            catch { failed++; }
        }
        return n;
    }

    private static int ImportLegacy(string outputRoot, string? shared)
    {
        var folders = new[] { LibraryPaths.MarkFolder, LibraryPaths.VerifyFolder, LibraryPaths.StatsFolder, LibraryPaths.QueueFolder, LibraryPaths.StatusFolder, LibraryPaths.TestFolder };
        if (!folders.Any(f => Directory.Exists(Path.Combine(outputRoot, f)))) return 0;

        var move = shared is not null;
        var target = shared ?? LocalRoot(outputRoot);
        var n = 0;
        var failed = 0;
        n += Take(Path.Combine(outputRoot, LibraryPaths.MarkFolder), Path.Combine(target, MarksName), move, append: false, ref failed);
        n += Take(Path.Combine(outputRoot, LibraryPaths.VerifyFolder), Path.Combine(target, VerifyName), move, append: false, ref failed);
        n += Take(Path.Combine(outputRoot, LibraryPaths.StatsFolder), Path.Combine(target, StatsName), move, append: true, ref failed);

        var oldQueue = Path.Combine(outputRoot, LibraryPaths.QueueFolder);
        var from = Path.Combine(oldQueue, "queue.json");
        var to = Path.Combine(target, QueueName, "queue.json");
        if (File.Exists(from) && !File.Exists(to))
        {
            try
            {
                CopyWhole(from, to, overwrite: false);
                if (move) File.Delete(from);
                n++;
            }
            catch { failed++; }
        }
        // Ging etwas nicht hinüber (volle Platte, Rechte), bleiben die alten Ordner: der nächste Start versucht es erneut.
        if (failed > 0) return n;

        var othersActive = OtherPcSeen(Path.Combine(outputRoot, LibraryPaths.StatusFolder), TimeSpan.FromDays(30));
        if (move)
        {
            DeleteIfStale(oldQueue, TimeSpan.FromHours(24));
            DeleteIfStale(Path.Combine(outputRoot, LibraryPaths.StatusFolder), TimeSpan.FromMinutes(10));
            DeleteIfStale(Path.Combine(outputRoot, LibraryPaths.TestFolder), TimeSpan.FromHours(24));
        }
        else if (!othersActive)
        {
            foreach (var f in folders) DeleteIfStale(Path.Combine(outputRoot, f), TimeSpan.FromMinutes(10));
        }
        return n;
    }

    private static bool OtherPcSeen(string statusDir, TimeSpan within)
    {
        try
        {
            if (!Directory.Exists(statusDir)) return false;
            var limit = DateTime.UtcNow - within;
            var own = FileLock.ComputerName;
            return new DirectoryInfo(statusDir).EnumerateFiles("*.json")
                .Any(f => f.LastWriteTimeUtc > limit && !Path.GetFileNameWithoutExtension(f.Name).Equals(own, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return true;
        }
    }

    private static int Take(string from, string to, bool move, bool append, ref int failed)
    {
        if (!Directory.Exists(from)) return 0;
        var n = 0;
        if (move && !Directory.Exists(to))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                var count = Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).Count();
                Directory.Move(from, to);
                return count;
            }
            catch { }
        }
        foreach (var f in SafeFiles(from, "*", recursive: true))
        {
            try
            {
                var t = Path.Combine(to, Path.GetRelativePath(from, f));
                Directory.CreateDirectory(Path.GetDirectoryName(t)!);
                if (!File.Exists(t))
                {
                    if (move) File.Move(f, t); else CopyWhole(f, t, overwrite: false);
                    n++;
                }
                else if (move)
                {
                    // Das Ziel kann eine halbe Kopie eines abgebrochenen Umzugs sein (Verschieben über Laufwerke = Kopieren + Löschen).
                    if (append && f.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
                    {
                        // Ziel ist der Anfang der Quelle: nur den Rest anhängen, sonst stünden die Zeilen doppelt da.
                        if (AppendTail(f, t) || IsPrefixOf(t, f)) n++;
                        else { AppendFile(f, t); n++; }
                    }
                    else if (IsPrefixOf(t, f)) File.Copy(f, t, overwrite: true);
                    File.Delete(f);
                }
                else if (append && f.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) && AppendTail(f, t))
                {
                    // Ohne gemeinsame Ablage bleibt der alte Ordner stehen, solange ein PC mit alter Version dort weiterschreibt:
                    // dessen später angehängte Zeilen nachziehen, bevor der Ordner irgendwann gelöscht wird.
                    n++;
                }
            }
            catch { failed++; }
        }
        if (move) RemoveEmptyDirs(from);
        return n;
    }

    // Hängt an, was die Quelle über die schon übernommene Kopie hinaus hat, nur wenn die Kopie ihr unveränderter Anfang ist.
    private static bool AppendTail(string from, string to)
    {
        var src = File.ReadAllBytes(from);
        var dst = File.ReadAllBytes(to);
        if (src.Length <= dst.Length || !src.AsSpan(0, dst.Length).SequenceEqual(dst)) return false;
        using var fs = new FileStream(to, FileMode.Append, FileAccess.Write, FileShare.Read);
        fs.Write(src, dst.Length, src.Length - dst.Length);
        return true;
    }

    // a ist gleich b oder ein Anfangsstück davon.
    private static bool IsPrefixOf(string a, string b)
    {
        var x = File.ReadAllBytes(a);
        var y = File.ReadAllBytes(b);
        return x.Length <= y.Length && y.AsSpan(0, x.Length).SequenceEqual(x);
    }

    private static void AppendFile(string from, string to)
    {
        var bytes = File.ReadAllBytes(from);
        if (bytes.Length == 0) return;
        using var fs = new FileStream(to, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        if (fs.Length > 0)
        {
            fs.Seek(-1, SeekOrigin.End);
            if (fs.ReadByte() != '\n') { fs.Seek(0, SeekOrigin.End); fs.WriteByte((byte)'\n'); }
        }
        fs.Seek(0, SeekOrigin.End);
        fs.Write(bytes, 0, bytes.Length);
    }

    // Gescheiterte Dateien landen (relativ zu from) in failed; broken: from liess sich nicht auflisten.
    private static int CopyMissing(string local, string from, string to, HashSet<string> failed, out bool broken)
    {
        broken = false;
        var n = 0;
        List<string> files;
        try
        {
            files = Directory.Exists(from) ? Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).ToList() : [];
        }
        catch (Exception ex)
        {
            broken = true;
            LogSyncError(local, $"{from}: {ex.Message}");
            return 0;
        }
        foreach (var f in files)
        {
            var rel = Path.GetRelativePath(from, f);
            try
            {
                var t = Path.Combine(to, rel);
                if (File.Exists(t)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(t)!);
                CopyWhole(f, t, overwrite: false);
                n++;
            }
            catch (Exception ex)
            {
                failed.Add(rel);
                LogSyncError(local, $"{f}: {ex.Message}");
            }
        }
        return n;
    }

    // Uebernimmt lokal waehrend eines Aussetzers geschriebene Dateien in den gemeinsamen Ordner. Spaetere lokale Dateien sind Sicherungen:
    // geschoben, kaemen dort inzwischen geloeschte Vermerke anderer PCs zurueck. Eine gleich alte oder neuere gemeinsame Datei wird nie
    // ueberschrieben; was nicht klappt, landet in failed (relativ zu local).
    private static void PushNewer(string local, string name, string shared, List<(DateTime Since, DateTime Until)> windows,
        HashSet<string> pending, HashSet<string> failed, HashSet<string> notDeleted)
    {
        var from = Path.Combine(local, name);
        var to = Path.Combine(shared, name);
        if (!Directory.Exists(from)) return;
        List<FileInfo> files;
        try { files = new DirectoryInfo(from).EnumerateFiles("*", SearchOption.AllDirectories).ToList(); }
        catch (Exception ex)
        {
            // Ordner nicht lesbar: alle offenen Dateien bleiben offen.
            foreach (var p in pending.Where(p => p.StartsWith(name + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) failed.Add(p);
            LogSyncError(local, $"{from}: {ex.Message}");
            return;
        }
        // Nur eine kleine Toleranz fuer die grobe Zeitaufloesung der Dateizeiten: kurz vor dem Aussetzer entstandene
        // Sicherungen sollen nicht als dessen Vermerke gelten.
        var slack = TimeSpan.FromMilliseconds(200);
        var skew = Scanner.ClockSkew(shared);
        foreach (var fi in files)
        {
            var rel = Path.Combine(name, Path.GetRelativePath(from, fi.FullName));
            try
            {
                var w = fi.LastWriteTimeUtc;
                var ahead = skew > TimeSpan.Zero ? skew : TimeSpan.Zero;
                var inOutage = windows.Any(o => w >= o.Since + ahead - slack && w <= o.Until + ahead);
                if (!inOutage && !pending.Contains(rel)) continue;
                // Der alte Stand ließ sich noch nicht löschen: beides beim nächsten Abgleich.
                if (notDeleted.Contains(rel)) { failed.Add(rel); continue; }
                var t = new FileInfo(Path.Combine(to, Path.GetRelativePath(from, fi.FullName)));
                // Fehlvermerke zeilenweise zusammenführen statt nach Zeit zu entscheiden: die Schreibzeiten stammen von
                // zwei Uhren (NAS und PC), und ein im Aussetzer dazugekommener Fehlversuch darf nicht verloren gehen.
                if (t.Exists && ErrorMarks.TryParseName(fi.Name, out _, out _))
                {
                    MergeMarkLines(fi.FullName, t.FullName);
                    continue;
                }
                // t trägt die NAS-Zeit, w die des PCs.
                if (t.Exists && t.LastWriteTimeUtc - skew >= w) continue;
                Directory.CreateDirectory(t.DirectoryName!);
                CopyWhole(fi.FullName, t.FullName, overwrite: true);
            }
            catch (Exception ex)
            {
                failed.Add(rel);
                LogSyncError(local, $"{fi.FullName}: {ex.Message}");
            }
        }
    }

    // Zeilen "n - Zeit - PC - Grund": gemeinsame behalten, lokale ohne Gegenstück anhängen, neu durchnummerieren.
    private static void MergeMarkLines(string localFile, string sharedFile)
    {
        static string Body(string line)
        {
            var parts = line.Split(" - ", 2);
            return parts.Length == 2 && int.TryParse(parts[0].Trim(), out _) ? parts[1].Trim() : line.Trim();
        }
        var shared = File.ReadAllLines(sharedFile).Where(l => l.Trim().Length > 0).Select(Body).ToList();
        var have = new HashSet<string>(shared, StringComparer.Ordinal);
        var add = File.ReadAllLines(localFile).Where(l => l.Trim().Length > 0).Select(Body).Where(have.Add).ToList();
        if (add.Count == 0) return;
        if (!WriteAtomic(sharedFile, f => File.WriteAllLines(f, shared.Concat(add).Select((b, i) => $"{i + 1} - {b}"))))
            throw new IOException("shared error notes could not be written");
    }

    private static HashSet<string> ReadPending(string local)
    {
        var set = new HashSet<string>(PathCmp);
        var t = ReadText(Path.Combine(local, PendingFile));
        if (t is null) return set;
        foreach (var line in t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (!Path.IsPathRooted(line) && !line.StartsWith("..", StringComparison.Ordinal)) set.Add(line);
        return set;
    }

    private static void WritePending(string local, HashSet<string> failed)
    {
        var file = Path.Combine(local, PendingFile);
        if (failed.Count == 0)
        {
            try { File.Delete(file); } catch { }
            return;
        }
        WriteText(file, string.Join("\n", failed.OrderBy(f => f, StringComparer.Ordinal)));
    }

    // Fehler beim Abgleich protokollieren (lokal, klein gehalten), statt sie still zu schlucken.
    private static void LogSyncError(string local, string message)
    {
        try
        {
            Directory.CreateDirectory(local);
            var file = Path.Combine(local, SyncErrorFile);
            var fi = new FileInfo(file);
            if (fi.Exists && fi.Length > 256 * 1024) File.Move(file, file + ".alt", overwrite: true);
            File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {FileLock.ComputerName} {message}{Environment.NewLine}");
        }
        catch { }
    }

    // since: lokal danach Geschriebenes (Aussetzer während des Abgleichs) weder überschreiben noch löschen, das kommt beim nächsten dran.
    private static void Mirror(string from, string to, IReadOnlySet<string>? keep = null, DateTime? since = null)
    {
        // Lokale Kopien tragen die Zeit des NAS: geht dessen Uhr vor, sähen sie sonst alle „gerade geschrieben“ aus.
        // Nach dem Auflisten neu gesetzt (unten): das kann bei vielen Vermerken dauern, was in der Zeit lokal geschrieben wird, bleibt geschützt.
        var until = DateTime.UtcNow;
        bool Fresh(DateTime written) => written >= since && written <= until;
        if (!Directory.Exists(from)) return;
        var cmp = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        // Versteckte Ordner mit: Samba meldet „.hack“ als versteckt.
        var all = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        var source = new Dictionary<string, (long Length, DateTime Written)>(cmp);
        foreach (var fi in new DirectoryInfo(from).EnumerateFiles("*", all))
            source[Path.GetRelativePath(from, fi.FullName)] = (fi.Length, fi.LastWriteTimeUtc);
        var have = new Dictionary<string, (long Length, DateTime Written)>(cmp);
        if (Directory.Exists(to))
            foreach (var fi in new DirectoryInfo(to).EnumerateFiles("*", all))
                have[Path.GetRelativePath(to, fi.FullName)] = (fi.Length, fi.LastWriteTimeUtc);
        until = DateTime.UtcNow;

        // Gleich lang reicht nicht (ein Vermerk mit anderem Inhalt gleicher Laenge): auch die Aenderungszeit vergleichen.
        // File.Copy uebernimmt sie, eine aktuelle Sicherung hat also dieselbe.
        foreach (var (rel, src) in source)
        {
            if (have.TryGetValue(rel, out var l) && (l == src || Fresh(l.Written))) continue;
            if (keep?.Contains(rel) == true) continue;
            try
            {
                var t = Path.Combine(to, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(t)!);
                File.Copy(Path.Combine(from, rel), t, overwrite: true);
            }
            catch { }
        }
        foreach (var rel in have.Keys)
        {
            if (source.ContainsKey(rel) || keep?.Contains(rel) == true || Fresh(have[rel].Written)) continue;
            try { File.Delete(Path.Combine(to, rel)); } catch { }
        }
        RemoveEmptyDirs(to, keepRoot: true);
    }

    internal static bool Replace(string from, string to)
    {
        try
        {
            CopyWhole(from, to, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Erst daneben, dann umbenennen: bricht das Netz mittendrin ab, liegt unter dem Zielnamen nie eine halbe Datei.
    private static void CopyWhole(string from, string to, bool overwrite)
    {
        var tmp = to + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, tmp, overwrite: true);
            File.Move(tmp, to, overwrite);
        }
        finally
        {
            DeleteTemp(tmp);
        }
    }

    // Die Kopie erbt den Schreibschutz der Vorlage, und eine schreibgeschützte Datei lässt sich nicht löschen.
    internal static void DeleteTemp(string tmp)
    {
        try
        {
            if (!File.Exists(tmp)) return;
            File.SetAttributes(tmp, FileAttributes.Normal);
            File.Delete(tmp);
        }
        catch { }
    }

    // 0: existiert nicht (Ordner ist da). -1: nicht lesbar oder Ordner nicht erreichbar.
    private static long Length(string file, bool local = false)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return fs.Length;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            if (local) return 0;
            try { return Directory.Exists(Path.GetDirectoryName(file)) || ex is DirectoryNotFoundException && ParentExists(file) ? 0 : -1; }
            catch { return -1; }
        }
        catch
        {
            return -1;
        }
    }

    // Der Statistik-Ordner selbst fehlt noch (erster Abgleich): gilt als leer, wenn der Ordner darueber da ist.
    private static bool ParentExists(string file) =>
        Path.GetDirectoryName(Path.GetDirectoryName(file)) is { Length: > 0 } up && Directory.Exists(up);

    // Gemeinsam fuer Anhaengen (StatsLog) und Abgleich der Protokolle: sonst kopiert ein Abgleich zwischen den beiden
    // Schreibschritten eines Datensatzes die laengere Fassung hinueber, und der Datensatz steht doppelt.
    internal static readonly object StatsLock = new();

    private static List<string> SafeFiles(string dir, string pattern, bool recursive = false)
    {
        try
        {
            return Directory.Exists(dir)
                ? Directory.EnumerateFiles(dir, pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).ToList()
                : [];
        }
        catch
        {
            return [];
        }
    }

    private static string? ReadText(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var t = File.ReadAllText(file).Trim();
            return t.Length == 0 ? null : t;
        }
        catch
        {
            return null;
        }
    }

    // Über eine Hilfsdatei wie Replace: ein Absturz beim Schreiben darf keine leere Kennung oder Zuordnung hinterlassen.
    private static void WriteText(string file, string text) => WriteAtomic(file, f => File.WriteAllText(f, text));

    private static bool WriteAtomic(string file, Action<string> write)
    {
        var tmp = file + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            write(tmp);
            File.Move(tmp, file, overwrite: true);
            return true;
        }
        catch
        {
            try { File.Delete(tmp); } catch { }
            return false;
        }
    }

    private static void Hide(string dir)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var a = File.GetAttributes(dir);
            if ((a & FileAttributes.Hidden) == 0) File.SetAttributes(dir, a | FileAttributes.Hidden);
        }
        catch { }
    }

    private static void DeleteIfStale(string dir, TimeSpan age)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var limit = DateTime.UtcNow - age;
            var info = new DirectoryInfo(dir);
            // Nur, was die App dort selbst schrieb: ein gleichnamiger Ordner des Nutzers bleibt.
            if (info.EnumerateFiles("*", SearchOption.AllDirectories).Any(f => f.LastWriteTimeUtc > limit || !OwnLegacyFile(f.Name))) return;
            Directory.Delete(dir, recursive: true);
        }
        catch { }
    }

    private static readonly string[] LegacyExtensions = [".txt", ".ok", ".json", ".jsonl", ".tmp", ".lock"];

    private static bool OwnLegacyFile(string name) =>
        LegacyExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)
        || System.Text.RegularExpressions.Regex.IsMatch(name, @"^(?:00_Quelle|(?:CQ|QP|CRF)[0-9].*)\.(?:mkv|mp4)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static void RemoveEmptyDirs(string dir, bool keepRoot = false)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
            {
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
            }
            if (!keepRoot && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }
        catch { }
    }
}
