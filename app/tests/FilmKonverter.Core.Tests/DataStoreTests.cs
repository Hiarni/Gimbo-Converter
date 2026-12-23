using System.Text.Json;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using Xunit;

namespace FilmKonverter.Core.Tests;

// Alle Tests, die DataStore (statische Ablage, Freigabe, Erreichbarkeits-Zwischenspeicher) anfassen, laufen in einer
// Sammlung ohne Parallelität: ResetUsable und Share wirken auf alle gleichzeitig laufenden Tests.
[Collection("DataStoreLocal")]
public class DataStoreTests
{
    private static (string Source, string Target) NewLib()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-ds-" + Guid.NewGuid().ToString("N")[..8]);
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);
        DataStore.Link(target, source);
        return (source, target);
    }

    private static StatsRecord Rec(string file, DateTime? utc = null, string machine = "PC-A") => new()
    {
        TimeUtc = utc ?? DateTime.UtcNow, Machine = machine, File = file, Outcome = "Encoded", SourceBytes = 100, OutputBytes = 40, GainBytes = 60,
    };

    private static string Line(StatsRecord r) => JsonSerializer.Serialize(r) + "\n";

    private static LibraryPaths Paths((string Source, string Target) lib, params string[] rel) =>
        new(lib.Source, lib.Target, Path.Combine([lib.Source, .. rel]));

    private static string[] Entries(string dir) =>
        Directory.GetFileSystemEntries(dir).Select(e => Path.GetFileName(e)!).OrderBy(x => x, StringComparer.Ordinal).ToArray();

    [Fact]
    public void Leere_gemeinsame_Kennung_wird_nach_einer_Weile_neu_angelegt()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        var idFile = Path.Combine(lib.Source, ".gimbo", "metadata", "kennung.txt");
        Assert.True(File.Exists(idFile));
        File.WriteAllText(idFile, "");
        File.SetLastWriteTimeUtc(idFile, DateTime.UtcNow.AddMinutes(-10));
        DataStore.Sync(lib.Target, force: true);
        Assert.Equal(32, File.ReadAllText(idFile).Trim().Length);
    }

    [Fact]
    public void Im_Zielordner_liegt_nur_die_versteckte_Kennung_alles_andere_versteckt_im_Quellordner()
    {
        var lib = NewLib();
        MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "ueber der Grenze", "CQ 27", 95);
        MarkList.MarkVerified(lib.Target, Path.Combine(lib.Target, "Serie", "Folge.mkv"), 123, "Test");
        StatsLog.Append(lib.Target, Rec("Serie/Folge.mkv"));
        StatusBoard.Write(lib.Target, new PeerStatus { Machine = "PC-A", UpdatedUtc = DateTime.UtcNow });
        WorkQueue.Add(lib.Target, lib.Source, [Path.Combine(lib.Source, "Serie")], "PC-A");
        DataStore.Sync(lib.Target);

        // Im Ziel nur die Kennung (versteckt, Mediaserver lassen den Ordner aus), damit mehrere Ziele derselben Quelle
        // getrennte Ablagen haben und jeder PC das Ziel auch unter anderem Pfad wiedererkennt.
        Assert.Equal([".gimbo"], Entries(lib.Target));
        Assert.Equal([".ignore", ".nomedia", ".plexignore", "ziel.txt"], Entries(Path.Combine(lib.Target, ".gimbo")));
        var hidden = Path.Combine(lib.Source, ".gimbo");
        var store = Path.Combine(hidden, "metadata");
        Assert.Equal(SharingState.Shared, DataStore.State(lib.Target));
        Assert.True(File.Exists(Path.Combine(store, "Merkliste", "Serie", "Folge.G95.txt")));
        Assert.True(File.Exists(Path.Combine(store, "Statistik", "PC-A.jsonl")));
        Assert.True(File.Exists(Path.Combine(store, "Status", "PC-A.json")));
        Assert.True(File.Exists(Path.Combine(store, "Warteschlange", "queue.json")));
        Assert.True(Directory.Exists(Path.Combine(store, "Pruefung")));
        Assert.True(File.Exists(Path.Combine(hidden, ".ignore")));
        Assert.True(File.Exists(Path.Combine(hidden, ".plexignore")));
        Assert.True(File.Exists(Path.Combine(hidden, ".nomedia")));
        Assert.Equal([".ignore", ".nomedia", ".plexignore", "metadata"], Entries(hidden));
        Assert.Equal([".gimbo"], Entries(lib.Source));
    }

    [Fact]
    public void Zielordner_loeschen_aendert_nichts_an_Listen_und_Statistik()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        MarkList.Mark(p, "G95", "ueber der Grenze", "CQ 27", 95);
        StatsLog.Append(lib.Target, Rec("Serie/Folge.mkv"));
        WorkQueue.Add(lib.Target, lib.Source, [Path.Combine(lib.Source, "Serie")], "PC-A");

        Directory.Delete(lib.Target, recursive: true);

        Assert.True(MarkList.IsMarked(p, "G95"));
        Assert.Single(StatsLog.ReadAll([lib.Target]));
        Assert.Single(WorkQueue.Read(lib.Target));
        Assert.False(DataStore.Sync(lib.Target).Restored);
        Assert.False(Directory.Exists(lib.Target));
    }

    [Fact]
    public void Verschwindet_der_gemeinsame_Ordner_kommt_alles_aus_der_Sicherung_zurueck()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        DataStore.Sync(lib.Target);
        MarkList.Mark(p, "G95", "ueber der Grenze", "CQ 27", 95);
        MarkList.MarkOk(Paths(lib, "Serie", "Zwei.mkv"), "G95", 100, 40);
        StatsLog.Append(lib.Target, Rec("Serie/Folge.mkv"));
        StatsLog.Append(lib.Target, Rec("Serie/Zwei.mkv"));

        Directory.Delete(Path.Combine(lib.Source, ".gimbo"), recursive: true);
        DataStore.ResetUsable();
        Assert.False(MarkList.IsMarked(Paths(lib, "Serie", "Folge.mkv"), "G95"));

        var r = DataStore.Sync(lib.Target);
        Assert.True(r.Restored);
        Assert.Equal(2, r.MarksRestored);
        Assert.Equal(1, r.LogsRestored);
        Assert.True(MarkList.IsMarked(Paths(lib, "Serie", "Folge.mkv"), "G95"));
        Assert.True(MarkList.IsOk(Paths(lib, "Serie", "Zwei.mkv"), "G95", 100, 40));
        Assert.Equal(2, StatsLog.ReadAll([lib.Target]).Count);
    }

    [Fact]
    public void Nicht_erreichbare_Quelle_ist_kein_geloeschter_Ordner()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        MarkList.Mark(p, "G95", "x", "CQ 27", 95);
        StatsLog.Append(lib.Target, Rec("a.mkv"));
        DataStore.Sync(lib.Target);

        var away = lib.Source + "-weg";
        Directory.Move(lib.Source, away);
        DataStore.ResetUsable();
        Assert.Equal(SharingState.NotWritable, DataStore.State(lib.Target));
        Assert.Equal(SyncResult.Nothing, DataStore.Sync(lib.Target));
        Assert.False(Directory.Exists(lib.Source));
        Assert.True(MarkList.IsMarked(Paths(lib, "Serie", "Folge.mkv"), "G95"));
        Assert.Single(StatsLog.ReadAll([lib.Target]));

        Directory.Move(away, lib.Source);
        DataStore.ResetUsable();
        Assert.Equal(SharingState.Shared, DataStore.State(lib.Target));
        Assert.False(DataStore.Sync(lib.Target).Restored);
        Assert.Single(StatsLog.ReadAll([lib.Target]));
    }

    [Fact]
    public void Statistik_ohne_Netzwerk_wird_gesichert_und_spaeter_nachgetragen()
    {
        var lib = NewLib();
        StatsLog.Append(lib.Target, Rec("a.mkv"));
        DataStore.Sync(lib.Target);
        var shared = Path.Combine(DataStore.Stats(lib.Target), "PC-A.jsonl");
        using (new FileStream(shared, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.True(StatsLog.Append(lib.Target, Rec("b.mkv")));
        Assert.Single(StatsLog.ReadAll([lib.Target]));
        DataStore.Sync(lib.Target);
        Assert.Equal(2, StatsLog.ReadAll([lib.Target]).Count);
    }

    [Fact]
    public void Geloeschter_Vermerk_verschwindet_auch_aus_der_Sicherung()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        DataStore.Sync(lib.Target);
        MarkList.Mark(p, "G95", "x", "CQ 27", 95);
        Assert.Equal(1, MarkList.Clear(lib.Target, Path.Combine(lib.Target, "Serie", "Folge.mkv")));
        Directory.Delete(Path.Combine(lib.Source, ".gimbo"), recursive: true);
        DataStore.ResetUsable();
        DataStore.Sync(lib.Target);
        Assert.False(MarkList.IsMarked(Paths(lib, "Serie", "Folge.mkv"), "G95"));
    }

    [Fact]
    public void Vermerke_anderer_PCs_werden_beim_Abgleich_gesichert_und_Geloeschtes_entfernt()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target);
        var foreign = Path.Combine(DataStore.Marks(lib.Target), "Serie", "Fremd.G95.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(foreign)!);
        File.WriteAllText(foreign, "von PC-B");
        DataStore.Sync(lib.Target, force: true);
        var backup = Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", "Serie", "Fremd.G95.txt");
        Assert.True(File.Exists(backup));
        File.Delete(foreign);
        DataStore.Sync(lib.Target, force: true);
        Assert.False(File.Exists(backup));
    }

    [Fact]
    public void Zuruecksetzen_gilt_fuer_alle_PCs_auch_nach_dem_Zurueckspielen()
    {
        var lib = NewLib();
        var old = DateTime.UtcNow.AddDays(-3);
        StatsLog.Append(lib.Target, Rec("alt.mkv", old));
        DataStore.Sync(lib.Target);
        File.WriteAllText(Path.Combine(DataStore.Stats(lib.Target), "PC-B.jsonl"), Line(Rec("b-alt.mkv", old, "PC-B")));
        DataStore.Sync(lib.Target);
        Assert.Equal(2, StatsLog.ReadAll([lib.Target]).Count);

        Assert.Equal(2, StatsLog.Archive([lib.Target]).Archived);
        Assert.Empty(StatsLog.ReadAll([lib.Target]));
        StatsLog.Append(lib.Target, Rec("neu.mkv"));

        Directory.Delete(Path.Combine(lib.Source, ".gimbo"), recursive: true);
        DataStore.ResetUsable();
        DataStore.Sync(lib.Target);
        Assert.Equal(["neu.mkv"], StatsLog.ReadAll([lib.Target]).Select(r => r.File).ToArray());

        File.WriteAllText(Path.Combine(DataStore.Stats(lib.Target), "PC-C.jsonl"), Line(Rec("c-alt.mkv", old, "PC-C")));
        Assert.Equal(["neu.mkv"], StatsLog.ReadAll([lib.Target]).Select(r => r.File).ToArray());
    }

    [Fact]
    public void Gleichnamiger_eigener_Ordner_des_Nutzers_im_Zielordner_bleibt()
    {
        var lib = NewLib();
        var t = lib.Target;
        Directory.CreateDirectory(Path.Combine(t, "_Test"));
        File.WriteAllText(Path.Combine(t, "_Test", "Urlaub.jpg"), "bild");
        File.SetLastWriteTimeUtc(Path.Combine(t, "_Test", "Urlaub.jpg"), DateTime.UtcNow.AddDays(-30));
        Directory.CreateDirectory(Path.Combine(t, "_Status"));
        File.WriteAllText(Path.Combine(t, "_Status", "PC-B.json"), "{}");
        File.SetLastWriteTimeUtc(Path.Combine(t, "_Status", "PC-B.json"), DateTime.UtcNow.AddHours(-2));
        DataStore.Sync(t);
        Assert.True(File.Exists(Path.Combine(t, "_Test", "Urlaub.jpg")));
        Assert.False(Directory.Exists(Path.Combine(t, "_Status")));

        // Alte Testausschnitte samt Referenz „00_Quelle“ sind eigene Dateien und werden weiter weggeräumt.
        var t2 = NewLib().Target;
        var run = Path.Combine(t2, "_Test", "2026-01-01_10-00-00");
        Directory.CreateDirectory(run);
        foreach (var name in new[] { "00_Quelle.mkv", "CQ24.mkv", "CRF28.mkv" })
        {
            File.WriteAllText(Path.Combine(run, name), "clip");
            File.SetLastWriteTimeUtc(Path.Combine(run, name), DateTime.UtcNow.AddDays(-30));
        }
        DataStore.Sync(t2);
        Assert.False(Directory.Exists(Path.Combine(t2, "_Test")));
    }

    [Fact]
    public void Alte_Ordner_im_Zielordner_werden_uebernommen_danach_liegen_dort_nur_Videos()
    {
        var lib = NewLib();
        var t = lib.Target;
        Directory.CreateDirectory(Path.Combine(t, "_Merkliste", "Serie"));
        File.WriteAllText(Path.Combine(t, "_Merkliste", "Serie", "Folge.QP22-24_G95.txt"), "Fruehabbruch");
        Directory.CreateDirectory(Path.Combine(t, "_Pruefung", "Serie"));
        File.WriteAllText(Path.Combine(t, "_Pruefung", "Serie", "Folge.mkv.5.ok"), "x");
        Directory.CreateDirectory(Path.Combine(t, "_Statistik", "Archiv", "2026-01-01_00-00-00"));
        File.WriteAllText(Path.Combine(t, "_Statistik", "PC-A.jsonl"), Line(Rec("a.mkv")));
        File.WriteAllText(Path.Combine(t, "_Statistik", "Archiv", "2026-01-01_00-00-00", "PC-A.jsonl"), "{}\n");
        Directory.CreateDirectory(Path.Combine(t, "_Warteschlange"));
        File.WriteAllText(Path.Combine(t, "_Warteschlange", "queue.json"), "[]");
        File.SetLastWriteTimeUtc(Path.Combine(t, "_Warteschlange", "queue.json"), DateTime.UtcNow.AddDays(-2));
        Directory.CreateDirectory(Path.Combine(t, "_Status"));
        File.WriteAllText(Path.Combine(t, "_Status", "PC-B.json"), "{}");
        File.SetLastWriteTimeUtc(Path.Combine(t, "_Status", "PC-B.json"), DateTime.UtcNow.AddHours(-2));
        Directory.CreateDirectory(Path.Combine(t, "_Test", "Film"));
        File.WriteAllText(Path.Combine(t, "_Test", "Film", "CQ27.mkv"), "x");
        File.SetLastWriteTimeUtc(Path.Combine(t, "_Test", "Film", "CQ27.mkv"), DateTime.UtcNow.AddDays(-3));
        Directory.CreateDirectory(Path.Combine(t, "Serie"));
        File.WriteAllText(Path.Combine(t, "Serie", "Folge.mkv"), "video");

        var r = DataStore.Sync(t);
        Assert.True(r.Imported >= 4);
        Assert.Equal([".gimbo", "Serie"], Entries(t));
        Assert.True(MarkList.IsMarked(Paths(lib, "Serie", "Folge.mkv"), "G95"));
        Assert.True(MarkList.IsVerified(t, Path.Combine(t, "Serie", "Folge.mkv"), 5));
        Assert.Single(StatsLog.ReadAll([t]));
        Assert.True(File.Exists(Path.Combine(DataStore.Stats(t), "Archiv", "2026-01-01_00-00-00", "PC-A.jsonl")));
        Assert.Empty(WorkQueue.Read(t));

        Directory.CreateDirectory(Path.Combine(t, "_Statistik"));
        File.WriteAllText(Path.Combine(t, "_Statistik", "PC-A.jsonl"), Line(Rec("b.mkv")));
        Directory.CreateDirectory(Path.Combine(t, "_Merkliste", "Serie"));
        File.WriteAllText(Path.Combine(t, "_Merkliste", "Serie", "Neu.G95.txt"), "x");
        DataStore.Sync(t);
        Assert.Equal(2, StatsLog.ReadAll([t]).Count);
        Assert.True(MarkList.IsMarked(Paths(lib, "Serie", "Neu.mkv"), "G95"));
        Assert.Equal([".gimbo", "Serie"], Entries(t));
    }

    [Fact]
    public void Der_versteckte_Ordner_wird_beim_Durchsuchen_nie_als_Quelle_gelesen()
    {
        var lib = NewLib();
        Directory.CreateDirectory(Path.Combine(lib.Source, ".gimbo", "metadata", "Merkliste"));
        File.WriteAllText(Path.Combine(lib.Source, ".gimbo", "metadata", "Merkliste", "x.mkv"), "x");
        File.WriteAllText(Path.Combine(lib.Source, "echt.mkv"), "x");
        Assert.Equal(["echt.mkv"], Scanner.Find(lib.Source, [".mkv"]).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void Sicherung_haengt_an_der_Quelle_und_mehrere_Quellen_in_ein_Ziel_teilen_sich_einen_Ort()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-ds-" + Guid.NewGuid().ToString("N")[..8]);
        var target = Path.Combine(root, "Komprimiert");
        var serien = Path.Combine(root, "Serien");
        var filme = Path.Combine(root, "Filme");
        Assert.Null(DataStore.SourceOf(target));
        Assert.Equal(SharingState.NoSource, DataStore.State(target));
        Assert.StartsWith(DataStore.LocalBase, DataStore.Marks(target));

        DataStore.Link(target, serien);
        DataStore.Link(target + Path.DirectorySeparatorChar, serien + Path.DirectorySeparatorChar);
        Assert.Equal(serien, DataStore.SourceOf(target));
        DataStore.Link(target, filme);
        Assert.Equal(filme, DataStore.SourceOf(target));
        Assert.StartsWith("Filme-", Path.GetFileName(DataStore.LocalRoot(target)));
        Assert.StartsWith(DataStore.LocalBase, DataStore.LocalRoot(target));
    }
}

// Welche Dateien unterhalb von root angelegt oder dorthin umbenannt werden, während act läuft.
internal static class StoreWatch
{
    public static List<(WatcherChangeTypes Kind, string Name)> Names(string watch, string root, Action act)
    {
        Directory.CreateDirectory(watch);
        var seen = new List<(WatcherChangeTypes, string)>();
        var end = Path.Combine(watch, "ende-" + Guid.NewGuid().ToString("N"));
        using var done = new ManualResetEventSlim();
        using var w = new FileSystemWatcher(watch) { IncludeSubdirectories = true, InternalBufferSize = 65536 };
        void On(object _, FileSystemEventArgs e)
        {
            if (e.FullPath == end) { done.Set(); return; }
            if (e.FullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) lock (seen) seen.Add((e.ChangeType, Path.GetFileName(e.FullPath)));
        }
        w.Created += On;
        w.Renamed += On;
        w.EnableRaisingEvents = true;
        act();
        File.WriteAllText(end, "");
        Assert.True(done.Wait(TimeSpan.FromSeconds(20)));
        File.Delete(end);
        lock (seen) return [.. seen];
    }
}

[CollectionDefinition("DataStoreLocal", DisableParallelization = true)]
public class DataStoreLocalCollection;

[Collection("DataStoreLocal")]
public class DataStoreLocalTests
{
    private static (string Source, string Target) NewLib()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-ds-" + Guid.NewGuid().ToString("N")[..8]);
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);
        DataStore.Link(target, source);
        return (source, target);
    }

    private static void Legacy(string target, string? otherPcStatus)
    {
        Directory.CreateDirectory(Path.Combine(target, "_Merkliste", "Serie"));
        File.WriteAllText(Path.Combine(target, "_Merkliste", "Serie", "Folge.G95.txt"), "x");
        Directory.CreateDirectory(Path.Combine(target, "_Statistik"));
        File.WriteAllText(Path.Combine(target, "_Statistik", "PC-A.jsonl"),
            JsonSerializer.Serialize(new StatsRecord { TimeUtc = DateTime.UtcNow, Machine = "PC-A", File = "alt.mkv", Outcome = "Encoded" }) + "\n");
        foreach (var f in Directory.GetFiles(target, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-1));
        if (otherPcStatus is null) return;
        Directory.CreateDirectory(Path.Combine(target, "_Status"));
        File.WriteAllText(Path.Combine(target, "_Status", otherPcStatus + ".json"), "{}");
        File.SetLastWriteTimeUtc(Path.Combine(target, "_Status", otherPcStatus + ".json"), DateTime.UtcNow.AddDays(-2));
    }

    // Direkt unter dem Zielnamen angelegt, bliebe bei einem Abbruch eine halbe Datei, die später als vorhanden gilt.
    [Fact]
    public void Uebernommene_Dateien_erscheinen_erst_vollstaendig_unter_ihrem_Namen()
    {
        var lib = NewLib();
        Legacy(lib.Target, otherPcStatus: "PC-B");
        Directory.CreateDirectory(Path.Combine(lib.Target, "_Warteschlange"));
        File.WriteAllText(Path.Combine(lib.Target, "_Warteschlange", "queue.json"), "[]");
        DataStore.Share = false;
        try
        {
            var events = StoreWatch.Names(DataStore.LocalBase, DataStore.LocalRoot(lib.Target), () => DataStore.Sync(lib.Target));
            foreach (var name in new[] { "Folge.G95.txt", "PC-A.jsonl", "queue.json" })
            {
                Assert.Contains((WatcherChangeTypes.Renamed, name), events);
                Assert.DoesNotContain((WatcherChangeTypes.Created, name), events);
            }
        }
        finally
        {
            DataStore.Share = true;
        }
    }

    [Fact]
    public void Nur_dieser_PC_weder_im_Ziel_noch_in_der_Quelle_landet_etwas()
    {
        var lib = NewLib();
        Legacy(lib.Target, otherPcStatus: null);
        DataStore.Share = false;
        try
        {
            Assert.Equal(SharingState.Off, DataStore.State(lib.Target));
            DataStore.Sync(lib.Target);
            var p = new LibraryPaths(lib.Source, lib.Target, Path.Combine(lib.Source, "Serie", "Folge.mkv"));
            Assert.True(MarkList.IsMarked(p, "G95"));
            Assert.Single(StatsLog.ReadAll([lib.Target]));

            MarkList.Mark(new LibraryPaths(lib.Source, lib.Target, Path.Combine(lib.Source, "Serie", "Neu.mkv")), "G95", "x", "CQ 27", 95);
            StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = DateTime.UtcNow, Machine = "PC-A", File = "neu.mkv", Outcome = "Encoded" });
            WorkQueue.Add(lib.Target, lib.Source, [Path.Combine(lib.Source, "Serie")], "PC-A");
            Assert.Equal(2, StatsLog.ReadAll([lib.Target]).Count);
            Assert.StartsWith(DataStore.LocalBase, DataStore.Marks(lib.Target));
            Assert.Empty(Directory.GetFileSystemEntries(lib.Target));
            Assert.Empty(Directory.GetFileSystemEntries(lib.Source));
        }
        finally
        {
            DataStore.Share = true;
            DataStore.ResetUsable();
        }
    }

    [Fact]
    public void Teilen_aus_und_wieder_an_behaelt_die_Vermerke_von_dazwischen()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        var p = Paths(lib, "Serie", "Zwischen.mkv");
        DataStore.Share = false;
        try
        {
            MarkList.Mark(p, "G95", "x", "CQ 27", 95);
        }
        finally
        {
            DataStore.Share = true;
            DataStore.ResetUsable();
        }
        DataStore.Sync(lib.Target, force: true);
        Assert.True(MarkList.IsMarked(p, "G95"));
        Assert.True(File.Exists(Path.Combine(lib.Source, ".gimbo", "metadata", "Merkliste", "Serie", "Zwischen.G95.txt")));
    }

    [Fact]
    public void Unlesbarer_Zuruecksetz_Vermerk_archiviert_die_gemeinsame_Statistik_nicht()
    {
        var lib = NewLib();
        StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = DateTime.UtcNow, Machine = "PC-A", File = "Serie/Folge.mkv", Outcome = "Encoded" });
        DataStore.Sync(lib.Target, force: true);
        var shared = Path.Combine(lib.Source, ".gimbo", "metadata", "Statistik");
        var when = DateTime.UtcNow.AddHours(-1);
        DataStore.WriteReset(shared, when);
        DataStore.WriteReset(Path.Combine(DataStore.LocalRoot(lib.Target), "Statistik"), when);
        using (new FileStream(Path.Combine(shared, DataStore.ResetFile), FileMode.Open, FileAccess.Read, FileShare.None))
            DataStore.Sync(lib.Target, force: true);
        Assert.True(File.Exists(Path.Combine(shared, "PC-A.jsonl")));
    }

    [Fact]
    public void Neuer_Pruefvermerk_ersetzt_den_der_alten_Groesse()
    {
        var lib = NewLib();
        var f = Path.Combine(lib.Target, "Serie", "Folge.mkv");
        Assert.True(MarkList.MarkVerified(lib.Target, f, 100, "Test"));
        Assert.True(MarkList.MarkVerified(lib.Target, f, 80, "Test"));
        Assert.False(MarkList.IsVerified(lib.Target, f, 100));
        Assert.True(MarkList.IsVerified(lib.Target, f, 80));
    }

    [Fact]
    public void Nur_dieser_PC_alte_Ordner_bleiben_solange_ein_anderer_PC_sie_noch_braucht()
    {
        var lib = NewLib();
        Legacy(lib.Target, otherPcStatus: "PC-B");
        DataStore.Share = false;
        try
        {
            DataStore.Sync(lib.Target);
            var p = new LibraryPaths(lib.Source, lib.Target, Path.Combine(lib.Source, "Serie", "Folge.mkv"));
            Assert.True(MarkList.IsMarked(p, "G95"));
            Assert.True(File.Exists(Path.Combine(lib.Target, "_Merkliste", "Serie", "Folge.G95.txt")));
            Assert.True(File.Exists(Path.Combine(lib.Target, "_Statistik", "PC-A.jsonl")));
        }
        finally
        {
            DataStore.Share = true;
            DataStore.ResetUsable();
        }
    }

    [Fact]
    public void Vermerk_waehrend_eines_Aussetzers_geht_beim_naechsten_Abgleich_nicht_verloren()
    {
        var lib = NewLib();
        MarkList.Mark(new LibraryPaths(lib.Source, lib.Target, Path.Combine(lib.Source, "Serie", "Alt.mkv")), "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target);
        var shared = DataStore.Marks(lib.Target);

        var away = lib.Source + "-weg";
        Directory.Move(lib.Source, away);
        DataStore.ResetUsable();
        try
        {
            var offline = new LibraryPaths(lib.Source, lib.Target, Path.Combine(lib.Source, "Serie", "Offline.mkv"));
            Assert.StartsWith(DataStore.LocalBase, offline.MarkDir);
            MarkList.Mark(offline, "G95", "x", "CQ 27", 95);
            MarkList.MarkVerified(lib.Target, Path.Combine(lib.Target, "Serie", "Offline.mkv"), 7, "Test");
        }
        finally
        {
            Directory.Move(away, lib.Source);
            DataStore.ResetUsable();
        }

        DataStore.Sync(lib.Target, force: true);
        var back = new LibraryPaths(lib.Source, lib.Target, Path.Combine(lib.Source, "Serie", "Offline.mkv"));
        Assert.Equal(shared, DataStore.Marks(lib.Target));
        Assert.True(File.Exists(Path.Combine(shared, "Serie", "Offline.G95.txt")));
        Assert.True(MarkList.IsMarked(back, "G95"));
        Assert.True(MarkList.IsVerified(lib.Target, Path.Combine(lib.Target, "Serie", "Offline.mkv"), 7));
        Assert.True(File.Exists(Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", "Serie", "Offline.G95.txt")));
        Assert.False(File.Exists(Path.Combine(DataStore.LocalRoot(lib.Target), "offline-seit.txt")));

        // Danach gilt wieder der gemeinsame Ordner: dort Geloeschtes verschwindet auch lokal.
        File.Delete(Path.Combine(shared, "Serie", "Offline.G95.txt"));
        DataStore.Sync(lib.Target, force: true);
        Assert.False(File.Exists(Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", "Serie", "Offline.G95.txt")));
    }

    private static LibraryPaths Paths((string Source, string Target) lib, params string[] rel) =>
        new(lib.Source, lib.Target, Path.Combine([lib.Source, .. rel]));

    // Gemeinsamen Ordner voruebergehend wegnehmen, in der Zeit 'during' ausfuehren, danach wieder anbieten.
    private static void Outage((string Source, string Target) lib, Action during)
    {
        var away = lib.Source + "-weg";
        Directory.Move(lib.Source, away);
        DataStore.ResetUsable();
        try
        {
            during();
        }
        finally
        {
            Directory.Move(away, lib.Source);
            DataStore.ResetUsable();
        }
    }

    [Fact]
    public void Sicherungen_nach_dem_Aussetzer_holen_anderswo_geloeschte_Vermerke_nicht_zurueck()
    {
        var lib = NewLib();
        MarkList.Mark(Paths(lib, "Serie", "Alt.mkv"), "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target);
        var shared = DataStore.Marks(lib.Target);
        var localMarks = Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste");

        Outage(lib, () => MarkList.Mark(Paths(lib, "Serie", "Offline.mkv"), "G95", "x", "CQ 27", 95));

        // Der gemeinsame Ordner ist zurueck (das merkt sich Root als Ende des Aussetzers): ein neuer Vermerk landet dort und
        // lokal als Sicherung (mit der Zeit der gemeinsamen Datei).
        Assert.Equal(shared, DataStore.Marks(lib.Target));
        Thread.Sleep(100);
        MarkList.Mark(Paths(lib, "Serie", "Danach.mkv"), "G95", "x", "CQ 27", 95);
        Assert.True(File.Exists(Path.Combine(shared, "Serie", "Danach.G95.txt")));
        Assert.True(File.Exists(Path.Combine(localMarks, "Serie", "Danach.G95.txt")));

        // Ein anderer PC loescht ihn, bevor hier abgeglichen wird.
        File.Delete(Path.Combine(shared, "Serie", "Danach.G95.txt"));
        DataStore.Sync(lib.Target, force: true);

        Assert.True(File.Exists(Path.Combine(shared, "Serie", "Offline.G95.txt")));
        Assert.False(File.Exists(Path.Combine(shared, "Serie", "Danach.G95.txt")));
        Assert.False(File.Exists(Path.Combine(localMarks, "Serie", "Danach.G95.txt")));
        Assert.False(File.Exists(Path.Combine(DataStore.LocalRoot(lib.Target), "offline-seit.txt")));
    }

    [Fact]
    public void Abgebrochenes_Nachreichen_laesst_die_gemeinsame_Datei_unversehrt()
    {
        // Nur unter Windows verweigert eine Bereichssperre auch das Kopieren.
        if (!OperatingSystem.IsWindows()) return;
        var lib = NewLib();
        MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "alt", "CQ 27", 95);
        DataStore.Sync(lib.Target);
        var shared = Path.Combine(DataStore.Marks(lib.Target), "Serie", "Folge.G95.txt");
        File.SetLastWriteTimeUtc(shared, DateTime.UtcNow.AddDays(-1));
        var before = File.ReadAllText(shared);
        var local = Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", "Serie", "Folge.G95.txt");
        Thread.Sleep(400);
        Outage(lib, () =>
        {
            MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "neu", "CQ 27", 95);
            File.AppendAllText(local, new string(' ', 8 << 20));
        });
        // Das Kopieren bricht mittendrin ab, wie bei einem weggefallenen NAS.
        using (var fs = new FileStream(local, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            fs.Lock(6 << 20, 1 << 20);
            DataStore.Sync(lib.Target, force: true);
            Assert.Equal(before, File.ReadAllText(shared));
        }
        DataStore.Sync(lib.Target, force: true);
        Assert.Contains("neu", File.ReadAllText(shared));
    }

    [Fact]
    public void Offline_geloeschter_Vermerk_bleibt_geloescht_auch_wenn_das_NAS_beim_Nachholen_wegfaellt()
    {
        var dropped = 0;
        for (var n = 1; n <= 5; n++)
        {
            var lib = NewLib();
            var file = Path.Combine("Serie", "Folge.G95.txt");
            MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "x", "CQ 27", 95);
            DataStore.Sync(lib.Target);
            var shared = Path.Combine(DataStore.Marks(lib.Target), file);
            Outage(lib, () =>
            {
                var local = Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", file);
                File.Delete(local);
                DataStore.BackupDelete(lib.Target, local);
            });
            // Die Uhr der Ablage wird an festen Stellen des Abgleichs gefragt: bei der n-ten Frage fällt das NAS weg.
            var calls = 0;
            Scanner.SkewForTests = d =>
            {
                if (d.StartsWith(lib.Source, StringComparison.OrdinalIgnoreCase) && ++calls == n) { Directory.Move(lib.Source, lib.Source + "-weg"); dropped++; }
                return TimeSpan.Zero;
            };
            try { DataStore.Sync(lib.Target, force: true); }
            finally
            {
                Scanner.SkewForTests = null;
                if (Directory.Exists(lib.Source + "-weg"))
                {
                    if (Directory.Exists(lib.Source)) Directory.Delete(lib.Source, true);
                    Directory.Move(lib.Source + "-weg", lib.Source);
                }
                DataStore.ResetUsable();
            }
            DataStore.Sync(lib.Target, force: true);
            Assert.False(File.Exists(shared), $"n={n}");
        }
        Assert.True(dropped > 0);
    }

    [Fact]
    public void Neuere_gemeinsame_Datei_wird_vom_Aussetzer_nicht_ueberschrieben()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        MarkList.Mark(p, "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target);
        var sharedFile = Path.Combine(DataStore.Marks(lib.Target), "Serie", "Folge.G95.txt");

        Outage(lib, () => MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "lokal waehrend des Aussetzers", "CQ 27", 95));

        // Inzwischen hat ein anderer PC die gemeinsame Datei neu geschrieben.
        File.WriteAllText(sharedFile, "neu von PC-B");
        File.SetLastWriteTimeUtc(sharedFile, DateTime.UtcNow.AddMinutes(1));
        DataStore.Sync(lib.Target, force: true);
        Assert.Equal("neu von PC-B", File.ReadAllText(sharedFile));
    }

    [Fact]
    public void Kurzer_Netz_Aussetzer_beim_Schreiben_verliert_den_Vermerk_nicht()
    {
        var lib = NewLib();
        MarkList.Mark(Paths(lib, "Serie", "Alt.mkv"), "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target);
        var file = Path.Combine(DataStore.Marks(lib.Target), "Serie", "Blip.G95.txt");
        var calls = 0;
        // Erster Versuch: „Netzwerkname nicht mehr verfügbar“ (64), Sekunden später ist das NAS wieder da.
        Assert.True(DataStore.WriteFile(lib.Target, file, path =>
        {
            if (path == file && calls++ == 0) throw new IOException("Der angegebene Netzwerkname ist nicht mehr verfügbar.", unchecked((int)0x80070040));
            File.WriteAllText(path, "x");
        }));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Verlorene_Antwort_beim_Fehlervermerk_zaehlt_den_Fehler_nicht_doppelt()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        MarkList.Mark(Paths(lib, "Serie", "Alt.mkv"), "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target);
        var calls = 0;
        // Geschrieben, aber die Antwort des NAS ging verloren („Netzwerkname nicht mehr verfügbar“, 64).
        ErrorMarks.AfterWriteForTests = path =>
        {
            if (calls++ == 0) throw new IOException("Der angegebene Netzwerkname ist nicht mehr verfügbar.", unchecked((int)0x80070040));
        };
        try
        {
            Assert.Equal(1, ErrorMarks.Add(p, 500, "kaputt"));
        }
        finally
        {
            ErrorMarks.AfterWriteForTests = null;
            DataStore.ResetUsable();
        }
        Assert.Equal(1, ErrorMarks.Get(p, 500)!.Count);
    }

    [Fact]
    public void Eine_nicht_uebertragbare_Datei_haelt_den_Abgleich_nicht_dauerhaft_an()
    {
        var lib = NewLib();
        MarkList.Mark(Paths(lib, "Serie", "Alt.mkv"), "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target);
        var shared = DataStore.Marks(lib.Target);
        var local = DataStore.LocalRoot(lib.Target);
        var localMarks = Path.Combine(local, "Merkliste");
        Thread.Sleep(400);

        Outage(lib, () =>
        {
            MarkList.Mark(Paths(lib, "Serie", "Kaputt.mkv"), "G95", "x", "CQ 27", 95);
            MarkList.Mark(Paths(lib, "Serie", "Gut.mkv"), "G95", "x", "CQ 27", 95);
        });
        // Auf dem NAS steht dem einen Vermerk etwas im Weg (wie fehlende Rechte), und ein anderer PC hat "Alt" geloescht.
        var blocker = Path.Combine(shared, "Serie", "Kaputt.G95.txt");
        Directory.CreateDirectory(blocker);
        File.Delete(Path.Combine(shared, "Serie", "Alt.G95.txt"));

        DataStore.Sync(lib.Target, force: true);
        Assert.True(File.Exists(Path.Combine(shared, "Serie", "Gut.G95.txt")));
        Assert.False(File.Exists(Path.Combine(local, "offline-seit.txt")));
        Assert.False(File.Exists(Path.Combine(localMarks, "Serie", "Alt.G95.txt")));
        Assert.True(File.Exists(Path.Combine(localMarks, "Serie", "Kaputt.G95.txt")));
        Assert.Contains("Kaputt.G95.txt", File.ReadAllText(Path.Combine(local, "abgleich-offen.txt")));
        Assert.Contains("Kaputt.G95.txt", File.ReadAllText(Path.Combine(local, "abgleich-fehler.log")));

        // Ist das Hindernis weg, wird die Datei beim naechsten Abgleich nachgereicht.
        Directory.Delete(blocker);
        DataStore.Sync(lib.Target, force: true);
        Assert.True(File.Exists(Path.Combine(shared, "Serie", "Kaputt.G95.txt")));
        Assert.False(File.Exists(Path.Combine(local, "abgleich-offen.txt")));
    }

    [Fact]
    public void Lesefehler_der_Kennung_erzeugt_keine_neue_und_spielt_nichts_zurueck()
    {
        var lib = NewLib();
        MarkList.Mark(new LibraryPaths(lib.Source, lib.Target, Path.Combine(lib.Source, "Serie", "Bleibt.mkv")), "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target);
        var idFile = Path.Combine(lib.Source, ".gimbo", "metadata", "kennung.txt");
        var id = File.ReadAllText(idFile);
        var local = Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", "Serie", "Geloescht.G95.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        File.WriteAllText(local, "auf einem anderen PC geloescht");

        using (new FileStream(idFile, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(SyncResult.Nothing, DataStore.Sync(lib.Target, force: true));
        Assert.Equal(id, File.ReadAllText(idFile));

        File.WriteAllText(idFile, "");
        Assert.Equal(SyncResult.Nothing, DataStore.Sync(lib.Target, force: true));
        Assert.Equal("", File.ReadAllText(idFile));
        Assert.True(File.Exists(local));

        File.WriteAllText(idFile, id);
        Assert.False(DataStore.Sync(lib.Target, force: true).Restored);
        Assert.False(File.Exists(Path.Combine(DataStore.Marks(lib.Target), "Serie", "Geloescht.G95.txt")));
        Assert.False(File.Exists(local));
    }
}

[Collection("DataStoreLocal")]
public class ErrorMarkPerPcTests
{
    [Fact]
    public void Zwei_Fehlversuche_eines_anderen_PCs_sperren_diesen_PC_nicht()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-ds-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(root, "Serien", "S"));
        var p = new LibraryPaths(Path.Combine(root, "Serien"), Path.Combine(root, "Komprimiert"), Path.Combine(root, "Serien", "S", "Folge.mkv"));
        Directory.CreateDirectory(p.MarkDir);
        File.WriteAllLines(ErrorMarks.FileFor(p, 500),
        [
            "1 - 2026-11-01 10:00 - ANDERER-PC - Encoder lässt sich nicht starten",
            "2 - 2026-11-01 11:00 - ANDERER-PC - Encoder lässt sich nicht starten",
        ]);
        var mark = ErrorMarks.Get(p, 500)!;
        Assert.Equal((2, 0, false), (mark.Count, mark.OwnCount, mark.Blocks));

        Assert.Equal(3, ErrorMarks.Add(p, 500, "hier auch"));
        Assert.False(ErrorMarks.Get(p, 500)!.Blocks);
        ErrorMarks.Add(p, 500, "hier wieder");
        mark = ErrorMarks.Get(p, 500)!;
        Assert.Equal((4, 2, true), (mark.Count, mark.OwnCount, mark.Blocks));
    }
}

[Collection("media")]
public sealed class SampleInAnalysisTests(TestMedia m)
{
    [Fact]
    public async Task Sample_neben_dem_Original_steht_bei_den_Doppelten_und_wird_nie_kodiert()
    {
        var root = Path.Combine(m.Dir, "smp-" + Guid.NewGuid().ToString("N")[..6]);
        var dir = Path.Combine(root, "Serien", "Neustart", "Staffel 3");
        Directory.CreateDirectory(dir);
        var original = Path.Combine(dir, "neustart.s03e01.german.dl.1080p.web.h265-rile.mkv");
        var sample = Path.Combine(dir, "neustart.s03e01.german.dl.1080p.web.h265-rile-sample.mkv");
        File.Copy(m.Long720, original);
        File.Copy(m.Sdr8, sample);
        var p = FilmKonverter.Core.Settings.Profile.Nvidia();
        p.InputDir = Path.Combine(root, "Serien");
        p.OutputDir = Path.Combine(root, "Komprimiert");
        p.MinSizeMb = 0;
        p.SkipNewerThanMinutes = 0;
        Assert.Contains("sample", p.ExcludePatterns);

        var a = await LibraryAnalyzer.AnalyzeAsync(p, m.Tools, new FilmKonverter.Core.Media.ProbeCache(), null, CancellationToken.None);
        Assert.DoesNotContain(a.Files, f => f.Path == sample);
        var set = Assert.Single(a.Duplicates);
        Assert.Contains(set.Files, f => f.Path == sample);
        Assert.Contains(set.Files, f => f.Path == original);
    }
}
