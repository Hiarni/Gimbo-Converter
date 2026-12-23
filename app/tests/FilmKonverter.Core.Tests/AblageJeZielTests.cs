using System.Diagnostics;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

// Jedes Ziel hat eine eigene Ablage (Fehlversuche, Warteschlange, Prüfvermerke, Statistik), auch bei gleicher Quelle;
// dasselbe Ziel unter anderem Pfad (anderer PC) teilt sie.
[Collection("DataStoreLocal")]
public sealed class AblageJeZielTests
{
    private sealed record Lib(string Root, string Source, string First, string Second);

    private static Lib NewLib()
    {
        var root = Path.Combine(TestTemp.Root, "ziele-" + Guid.NewGuid().ToString("N")[..8]);
        var lib = new Lib(root, Path.Combine(root, "Serien"), Path.Combine(root, "HEVC"), Path.Combine(root, "AV1"));
        Directory.CreateDirectory(lib.Source);
        Directory.CreateDirectory(lib.First);
        Directory.CreateDirectory(lib.Second);
        return lib;
    }

    private static LibraryPaths Paths(string source, string target) =>
        new(source, target, Path.Combine(source, "Serie", "Folge.mkv"));

    private static StatsRecord Rec() => new()
    {
        TimeUtc = DateTime.UtcNow, Machine = "PC-A", File = "Serie/Folge.mkv", Outcome = "Encoded", SourceBytes = 100, OutputBytes = 40, GainBytes = 60,
    };

    private static string Main(Lib lib) => Path.Combine(lib.Source, DataStore.SharedFolder, DataStore.InnerFolder);

    [Fact]
    public void Zwei_Ziele_derselben_Quelle_haben_getrennte_Ablagen()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.First, force: true);
        DataStore.Sync(lib.Second, force: true);

        // Das erste Ziel behält die bisherige Ablage, das zweite bekommt eine eigene neben ihr.
        Assert.Equal(Main(lib), DataStore.Root(lib.First));
        Assert.StartsWith(Path.Combine(lib.Source, DataStore.SharedFolder, "ziele") + Path.DirectorySeparatorChar, DataStore.Root(lib.Second));
        Assert.NotEqual(DataStore.LocalRoot(lib.First), DataStore.LocalRoot(lib.Second));

        // Fehlversuche des einen Ziels (anderer Encoder) gelten nicht für das andere.
        Assert.Equal(1, ErrorMarks.Add(Paths(lib.Source, lib.First), 1234, "Kodieren fehlgeschlagen"));
        Assert.Null(ErrorMarks.Get(Paths(lib.Source, lib.Second), 1234));
        Assert.Equal(1, ErrorMarks.Add(Paths(lib.Source, lib.Second), 1234, "Kodieren fehlgeschlagen"));
        Assert.Equal(1, ErrorMarks.Get(Paths(lib.Source, lib.First), 1234)!.Count);

        // Warteschlange und Statistik ebenso, zusammengezählt wird nichts doppelt.
        WorkQueue.Add(lib.Second, lib.Source, [Path.Combine(lib.Source, "Serie")], "PC-A");
        Assert.Empty(WorkQueue.Read(lib.First));
        Assert.Single(WorkQueue.Read(lib.Second));
        StatsLog.Append(lib.First, Rec());
        Assert.Single(StatsLog.ReadAll([lib.First]));
        Assert.Empty(StatsLog.ReadAll([lib.Second]));
        Assert.Single(StatsLog.ReadAll([lib.First, lib.Second]));

        // Die Kennung liegt versteckt im Ziel, die Zuordnung in der bisherigen Ablage.
        var id = File.ReadAllText(Path.Combine(lib.First, DataStore.SharedFolder, DataStore.TargetIdName)).Trim();
        Assert.Equal(id, File.ReadAllText(Path.Combine(Main(lib), DataStore.TargetIdName)).Trim());
        Assert.True(File.Exists(Path.Combine(lib.Second, DataStore.SharedFolder, ".plexignore")));
    }

    [Fact]
    public void Ein_neuer_Ok_Vermerk_ersetzt_den_fuer_fruehere_Groessen()
    {
        var lib = NewLib();
        var p = Paths(lib.Source, lib.First);
        Assert.True(MarkList.MarkOk(p, "G95", 100, 50));
        Assert.True(MarkList.MarkOk(p, "G90", 100, 60));
        Assert.True(MarkList.MarkOk(p, "G95", 200, 80));
        Assert.False(MarkList.IsOk(p, "G95", 100, 50));
        Assert.True(MarkList.IsOk(p, "G95", 200, 80));
        Assert.True(MarkList.IsOk(p, "G90", 100, 60));
    }

    [Fact]
    public void Das_weitere_Ziel_uebernimmt_einmal_die_Vermerke_der_bisherigen_Ablage_ohne_Fehlversuche()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Sync(lib.First, force: true);
        Assert.True(MarkList.Mark(Paths(lib.Source, lib.First), "G95", "ueber der Grenze", "CQ 27", 95));
        Assert.True(MarkList.MarkOk(Paths(lib.Source, lib.First), "G95", 100, 50));
        Assert.True(MarkList.MarkVerified(lib.First, Path.Combine(lib.First, "Serie", "Folge.mkv"), 5, "Test"));
        Assert.Equal(1, ErrorMarks.Add(Paths(lib.Source, lib.First), 1234, "Kodieren fehlgeschlagen"));

        // Das zweite Profil kommt dazu: bisher schrieb es in dieselbe Ablage, seine Erledigt- und Prüfvermerke lagen dort.
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.Second, force: true);
        var second = Paths(lib.Source, lib.Second);
        Assert.True(MarkList.IsOk(second, "G95", 100, 50));
        // Die Ausnahmeliste gehörte zum anderen Ziel (anderer Encoder): sonst würde hier nie kodiert.
        Assert.False(MarkList.IsMarked(second, "G95"));
        Assert.True(MarkList.IsMarked(Paths(lib.Source, lib.First), "G95"));
        Assert.True(MarkList.IsVerified(lib.Second, Path.Combine(lib.Second, "Serie", "Folge.mkv"), 5));
        Assert.Null(ErrorMarks.Get(second, 1234));
        Assert.NotNull(ErrorMarks.Get(Paths(lib.Source, lib.First), 1234));
        Assert.True(File.Exists(Path.Combine(DataStore.Root(lib.Second), "uebernommen.txt")));
        // Auch im lokalen Spiegel des zweiten Ziels angekommen.
        Assert.True(File.Exists(Path.Combine(DataStore.LocalRoot(lib.Second), "Merkliste", "Serie", "Folge.ok_G95_100_50.txt")));

        // Nur einmal: danach Gelöschtes kommt nicht aus der bisherigen Ablage zurück.
        Assert.Equal(1, MarkList.Clear(lib.Second, Path.Combine(lib.Second, "Serie", "Folge.mkv")));
        DataStore.Sync(lib.Second, force: true);
        Assert.False(MarkList.IsOk(second, "G95", 100, 50));
        Assert.True(MarkList.IsOk(Paths(lib.Source, lib.First), "G95", 100, 50));
    }

    [Fact]
    public void Das_weitere_Ziel_uebernimmt_Vermerke_erst_vollstaendig_unter_ihrem_Namen()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Sync(lib.First, force: true);
        Assert.True(MarkList.MarkOk(Paths(lib.Source, lib.First), "G95", 100, 50));
        DataStore.Link(lib.Second, lib.Source);
        var events = StoreWatch.Names(lib.Source, DataStore.Root(lib.Second), () => DataStore.Sync(lib.Second, force: true));
        const string name = "Folge.ok_G95_100_50.txt";
        Assert.Contains((WatcherChangeTypes.Renamed, name), events);
        Assert.DoesNotContain((WatcherChangeTypes.Created, name), events);
    }

    [Fact]
    public void Die_Zuordnung_gilt_auch_wenn_das_Ziel_gerade_nicht_erreichbar_ist()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.First, force: true);
        DataStore.Sync(lib.Second, force: true);
        var shared = DataStore.Root(lib.Second);
        var local = DataStore.LocalRoot(lib.Second);

        var away = lib.Second + "-weg";
        Directory.Move(lib.Second, away);
        try
        {
            // Neu bestimmt (wie nach einem Neustart): ohne Kennung im Ziel gilt die auf diesem PC gemerkte Zuordnung.
            DataStore.ResetUsable();
            Assert.Equal(shared, DataStore.Root(lib.Second));
            Assert.Equal(local, DataStore.LocalRoot(lib.Second));
            Assert.Equal(Main(lib), DataStore.Root(lib.First));
        }
        finally
        {
            Directory.Move(away, lib.Second);
            DataStore.ResetUsable();
        }
        Assert.Equal(shared, DataStore.Root(lib.Second));
    }

    [SkippableFact]
    public void Dasselbe_Ziel_unter_anderem_Pfad_teilt_die_Ablage_wie_ein_zweiter_PC()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Verzeichnisverknüpfung nur unter Windows");
        var lib = NewLib();
        // Ein zweiter PC sieht das Ziel unter anderem Pfad (\\nas\... statt Z:\...): hier über eine Verzeichnisverknüpfung.
        var alias = Path.Combine(lib.Root, "HEVC-anderer-Pfad");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{alias}\" \"{lib.First}\"")
               { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!)
            p.WaitForExit(10000);
        Skip.IfNot(Directory.Exists(alias), "Verzeichnisverknüpfung ließ sich nicht anlegen");
        try
        {
            DataStore.Link(lib.First, lib.Source);
            DataStore.Link(lib.Second, lib.Source);
            DataStore.Link(alias, lib.Source);
            DataStore.Sync(lib.First, force: true);
            DataStore.Sync(lib.Second, force: true);
            DataStore.Sync(alias, force: true);

            Assert.Equal(DataStore.Root(lib.First), DataStore.Root(alias));
            Assert.NotEqual(DataStore.Root(lib.First), DataStore.Root(lib.Second));
            Assert.True(MarkList.Mark(Paths(lib.Source, alias), "G95", "ueber der Grenze", "CQ 27", 95));
            Assert.True(MarkList.IsMarked(Paths(lib.Source, lib.First), "G95"));
            Assert.False(MarkList.IsMarked(Paths(lib.Source, lib.Second), "G95"));
        }
        finally
        {
            try { Directory.Delete(alias); } catch { }
        }
    }

    [Fact]
    public void Nur_dieser_PC_getrennte_Ablagen_und_im_Ziel_landet_nichts()
    {
        var lib = NewLib();
        DataStore.Share = false;
        DataStore.ResetUsable();
        try
        {
            DataStore.Link(lib.First, lib.Source);
            DataStore.Link(lib.Second, lib.Source);
            Assert.NotEqual(DataStore.Marks(lib.First), DataStore.Marks(lib.Second));
            Assert.StartsWith(DataStore.LocalBase, DataStore.Marks(lib.Second));
            Assert.Equal(1, ErrorMarks.Add(Paths(lib.Source, lib.First), 1234, "Kodieren fehlgeschlagen"));
            Assert.Null(ErrorMarks.Get(Paths(lib.Source, lib.Second), 1234));
            DataStore.Sync(lib.First);
            DataStore.Sync(lib.Second);
            Assert.Empty(Directory.GetFileSystemEntries(lib.First));
            Assert.Empty(Directory.GetFileSystemEntries(lib.Second));
            Assert.Empty(Directory.GetFileSystemEntries(lib.Source));
        }
        finally
        {
            DataStore.Share = true;
            DataStore.ResetUsable();
        }
    }

    private static string Others(Lib lib) => Path.Combine(lib.Source, DataStore.SharedFolder, "ziele") + Path.DirectorySeparatorChar;

    private static string TargetIdFile(string target) => Path.Combine(target, DataStore.SharedFolder, DataStore.TargetIdName);

    // Fehlt der Zielordner beim ersten Zugriff, gilt vorläufig die bisherige Ablage; legt der Lauf ihn an, gilt sofort
    // die richtige, nicht erst nach zwei Minuten mitten im Lauf.
    [Fact]
    public void Legt_der_Lauf_den_Zielordner_an_gilt_sofort_die_eigene_Ablage()
    {
        var lib = NewLib();
        Directory.Delete(lib.Second);
        DataStore.Link(lib.First, lib.Source);
        DataStore.Sync(lib.First, force: true);
        DataStore.Link(lib.Second, lib.Source);
        Assert.Equal(Main(lib), DataStore.Root(lib.Second));

        Directory.CreateDirectory(lib.Second);
        using (DataStore.KeepLinked(lib.Second, lib.Source))
        {
            Assert.StartsWith(Others(lib), DataStore.Root(lib.Second));
            Assert.Equal(Main(lib), DataStore.Root(lib.First));
        }
    }

    // Bleibt die Zuordnung zu Beginn eines Laufs ungeklärt, wechselt die Ablage nicht mitten im Lauf, sondern danach.
    [Fact]
    public void Eine_ungeklaerte_Zuordnung_wechselt_nicht_mitten_im_Lauf()
    {
        var lib = NewLib();
        Directory.Delete(lib.Second);
        DataStore.Link(lib.First, lib.Source);
        DataStore.Sync(lib.First, force: true);
        var retry = DataStore.RetryAfter;
        DataStore.RetryAfter = TimeSpan.Zero;
        try
        {
            using (DataStore.KeepLinked(lib.Second, lib.Source))
            {
                var during = DataStore.Root(lib.Second);
                Directory.CreateDirectory(lib.Second);
                Assert.Equal(during, DataStore.Root(lib.Second));
            }
            // Das Ende des Laufs wendet die Profilliste eines früheren Relink an (in der App alle Profile): neu verknüpfen.
            DataStore.Link(lib.Second, lib.Source);
            Assert.StartsWith(Others(lib), DataStore.Root(lib.Second));
        }
        finally
        {
            DataStore.RetryAfter = retry;
            DataStore.ResetUsable();
        }
    }

    // Viele Zugriffe gleichzeitig entscheiden einmal und alle gleich.
    [Fact]
    public void Gleichzeitige_Zugriffe_bekommen_dieselbe_Ablage()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.First, force: true);
        DataStore.ResetUsable();
        var roots = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 16, _ => roots.Add(DataStore.Root(lib.Second)));
        Assert.Single(roots.Distinct());
        Assert.StartsWith(Others(lib), roots.First());
    }

    // Eine leere Kennungsdatei (Aussetzer beim Anlegen) heilt nach einer Weile, im Ziel wie in der bisherigen Ablage.
    [Fact]
    public void Leere_Kennungsdateien_heilen()
    {
        var lib = NewLib();
        var idFile = TargetIdFile(lib.First);
        Directory.CreateDirectory(Path.GetDirectoryName(idFile)!);
        File.WriteAllText(idFile, "");
        File.SetLastWriteTimeUtc(idFile, DateTime.UtcNow.AddMinutes(-10));
        Directory.CreateDirectory(Main(lib));
        var owner = Path.Combine(Main(lib), DataStore.TargetIdName);
        File.WriteAllText(owner, "");
        File.SetLastWriteTimeUtc(owner, DateTime.UtcNow.AddMinutes(-10));

        DataStore.Link(lib.First, lib.Source);
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.First, force: true);
        DataStore.Sync(lib.Second, force: true);
        var id = File.ReadAllText(idFile).Trim();
        Assert.Equal(32, id.Length);
        Assert.Equal(id, File.ReadAllText(owner).Trim());
        Assert.Equal(Main(lib), DataStore.Root(lib.First));
        Assert.StartsWith(Others(lib), DataStore.Root(lib.Second));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(idFile)!, "*.tmp"));
    }

    // Quelle nicht beschreibbar (hier: .gimbo ist eine Datei): dieser PC entscheidet lokal, die Ziele teilen trotzdem
    // keine Ablage.
    [Fact]
    public void Schreibgeschuetzte_Quelle_die_Ziele_bekommen_trotzdem_getrennte_lokale_Ablagen()
    {
        var lib = NewLib();
        File.WriteAllText(Path.Combine(lib.Source, DataStore.SharedFolder), "");
        DataStore.Link(lib.First, lib.Source);
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.First, force: true);
        DataStore.Sync(lib.Second, force: true);

        Assert.Equal(DataStore.LocalRoot(lib.First), DataStore.Root(lib.First));
        Assert.Equal(DataStore.LocalRoot(lib.Second), DataStore.Root(lib.Second));
        Assert.NotEqual(DataStore.LocalRoot(lib.First), DataStore.LocalRoot(lib.Second));
        Assert.Equal(1, ErrorMarks.Add(Paths(lib.Source, lib.First), 1234, "Kodieren fehlgeschlagen"));
        Assert.Null(ErrorMarks.Get(Paths(lib.Source, lib.Second), 1234));
    }

    // Umbenennen zieht die Vermerke in den Ablagen aller Ziele derselben Quelle mit.
    [Fact]
    public void Umbenennen_zieht_die_Vermerke_aller_Ziele_derselben_Quelle_mit()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.First, force: true);
        DataStore.Sync(lib.Second, force: true);
        var file = Path.Combine(lib.Source, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
        foreach (var target in new[] { lib.First, lib.Second })
            Assert.True(MarkList.Mark(new LibraryPaths(lib.Source, target, file), "G95", "ueber der Grenze", "CQ 27", 95));
        Assert.Equal(1, ErrorMarks.Add(new LibraryPaths(lib.Source, lib.Second, file), 1234, "Kodieren fehlgeschlagen"));
        // In beiden Zielen liegt schon eine Ausgabe: beide werden mit umbenannt, nicht nur die im ersten Ziel.
        foreach (var target in new[] { lib.First, lib.Second })
        {
            var output = new LibraryPaths(lib.Source, target, file).Output;
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, "hevc");
        }

        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(lib.Root, "_lokal"),
            Libraries = [new RenameLibrary(lib.Source, lib.First), new RenameLibrary(lib.Source, lib.Second)],
        };
        var item = Assert.Single(RenamePlanner.Analyze([lib.Source], opt));
        Assert.Single(item.SameSource);
        item.Selected = true;
        Assert.Equal(1, RenamePlanner.Execute([item], opt).Renamed);

        var renamed = Path.Combine(Path.GetDirectoryName(file)!, item.NewName + ".mkv");
        Assert.True(File.Exists(renamed));
        foreach (var target in new[] { lib.First, lib.Second })
        {
            Assert.True(MarkList.IsMarked(new LibraryPaths(lib.Source, target, renamed), "G95"));
            Assert.False(MarkList.IsMarked(new LibraryPaths(lib.Source, target, file), "G95"));
        }
        Assert.NotNull(ErrorMarks.Get(new LibraryPaths(lib.Source, lib.Second, renamed), 1234));
        foreach (var target in new[] { lib.First, lib.Second })
        {
            Assert.True(File.Exists(new LibraryPaths(lib.Source, target, renamed).Output), target);
            Assert.False(File.Exists(new LibraryPaths(lib.Source, target, file).Output), target);
        }

        // Rückgängig zieht sie in beiden Ablagen zurück, ebenso beide Ausgaben.
        var journal = Assert.Single(RenamePlanner.Journals([opt.LocalJournalDir])).File;
        Assert.Empty(RenamePlanner.Undo(journal).Errors);
        foreach (var target in new[] { lib.First, lib.Second })
        {
            Assert.True(MarkList.IsMarked(new LibraryPaths(lib.Source, target, file), "G95"));
            Assert.True(File.Exists(new LibraryPaths(lib.Source, target, file).Output), target);
        }
    }

    // Das Ziel mit der bisherigen Ablage behält ihren lokalen Spiegel auch ohne gemeinsame Ablage, auch wenn zuerst
    // ein anderes Ziel fragt; jedes Ziel behält beim Umschalten seinen lokalen Ordner.
    [Fact]
    public void Umschalten_von_Daten_teilen_laesst_jedem_Ziel_seinen_lokalen_Ordner()
    {
        var lib = NewLib();
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Link(lib.First, lib.Source);
        DataStore.Sync(lib.Second, force: true);
        DataStore.Sync(lib.First, force: true);
        var ownerLocal = DataStore.LocalRoot(lib.Second);
        var otherLocal = DataStore.LocalRoot(lib.First);
        Assert.Equal(Path.Combine(DataStore.LocalBase, DataStore.Key(lib.Source)), ownerLocal);

        DataStore.Share = false;
        DataStore.ResetUsable();
        try
        {
            Assert.Equal(otherLocal, DataStore.LocalRoot(lib.First));
            Assert.Equal(ownerLocal, DataStore.LocalRoot(lib.Second));
            // Ein neues Ziel bekommt eine eigene lokale Ablage, nicht den Spiegel.
            var third = Path.Combine(lib.Root, "H264");
            Directory.CreateDirectory(third);
            DataStore.Link(third, lib.Source);
            Assert.NotEqual(ownerLocal, DataStore.LocalRoot(third));
            Assert.False(Directory.Exists(Path.Combine(third, DataStore.SharedFolder)));
        }
        finally
        {
            DataStore.Share = true;
            DataStore.ResetUsable();
        }
        Assert.Equal(otherLocal, DataStore.LocalRoot(lib.First));
        Assert.Equal(ownerLocal, DataStore.LocalRoot(lib.Second));
    }

    // Fehlt .gimbo im Ziel (gelöscht), stellt dieser PC die bekannte Kennung wieder her, statt die Ablage verwaisen zu
    // lassen; auch mit einer älteren Zuordnung, die nur das Kürzel kennt.
    [Fact]
    public void Geloeschte_Kennung_im_Ziel_wird_wiederhergestellt()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.First, force: true);
        DataStore.Sync(lib.Second, force: true);
        var first = DataStore.Root(lib.First);
        var second = DataStore.Root(lib.Second);
        var id1 = File.ReadAllText(TargetIdFile(lib.First)).Trim();

        Directory.Delete(Path.Combine(lib.First, DataStore.SharedFolder), recursive: true);
        Directory.Delete(Path.Combine(lib.Second, DataStore.SharedFolder), recursive: true);
        DataStore.ResetUsable();
        Assert.Equal(first, DataStore.Root(lib.First));
        Assert.Equal(second, DataStore.Root(lib.Second));
        Assert.Equal(id1, File.ReadAllText(TargetIdFile(lib.First)).Trim());

        // Ältere Zuordnung: die volle Kennung ist auf diesem PC nicht gemerkt.
        var places = Path.Combine(DataStore.LocalBase, "ablage-ziele.txt");
        File.WriteAllLines(places, File.ReadAllLines(places).Where(l => !l.StartsWith("kennung|", StringComparison.Ordinal)));
        Directory.Delete(Path.Combine(lib.First, DataStore.SharedFolder), recursive: true);
        Directory.Delete(Path.Combine(lib.Second, DataStore.SharedFolder), recursive: true);
        DataStore.ResetUsable();
        Assert.Equal(first, DataStore.Root(lib.First));
        Assert.Equal(second, DataStore.Root(lib.Second));
        Assert.Equal(id1, File.ReadAllText(TargetIdFile(lib.First)).Trim());
    }

    // Die Übernahme gilt auch lokal als erledigt (ein gerade nicht lesbarer Vermerk in der gemeinsamen Ablage bringt
    // gelöschte Vermerke nicht zurück), und eine dauerhaft nicht kopierbare Datei hält sie nicht für immer offen.
    [Fact]
    public void Uebernahme_auch_lokal_erledigt_und_nicht_endlos_wiederholt()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Sync(lib.First, force: true);
        Assert.True(MarkList.MarkOk(Paths(lib.Source, lib.First), "G95", 100, 50));
        var other = Paths(lib.Source, lib.First);
        var stuckFile = Path.Combine(lib.Source, "Serie", "Andere.mkv");
        Assert.True(MarkList.MarkOk(new LibraryPaths(lib.Source, lib.First, stuckFile), "G95", 100, 50));
        var stuck = MarkList.OkFile(new LibraryPaths(lib.Source, lib.First, stuckFile), "G95", 100, 50);

        DataStore.Link(lib.Second, lib.Source);
        var second = Paths(lib.Source, lib.Second);
        using (new FileStream(stuck, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            DataStore.Sync(lib.Second, force: true);
            Assert.True(MarkList.IsOk(second, "G95", 100, 50));
            var done = Path.Combine(DataStore.Root(lib.Second), "uebernommen.txt");
            Assert.False(File.Exists(done));
            DataStore.Sync(lib.Second, force: true);
            DataStore.Sync(lib.Second, force: true);
            Assert.True(File.Exists(done));
        }
        Assert.True(File.Exists(Path.Combine(DataStore.LocalRoot(lib.Second), "uebernommen.txt")));

        // Der Vermerk in der gemeinsamen Ablage fehlt (hier gelöscht, sonst ein Lesefehler): kein zweiter Durchgang.
        File.Delete(Path.Combine(DataStore.Root(lib.Second), "uebernommen.txt"));
        Assert.Equal(1, MarkList.Clear(lib.Second, Path.Combine(lib.Second, "Serie", "Folge.mkv")));
        DataStore.Sync(lib.Second, force: true);
        Assert.False(MarkList.IsOk(second, "G95", 100, 50));
        Assert.True(MarkList.IsOk(other, "G95", 100, 50));
    }
}
