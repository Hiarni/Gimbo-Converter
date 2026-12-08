using System.Diagnostics;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;

namespace FilmKonverter.Core.Tests;

// L1: Zwei Profile mit derselben Quelle, aber verschiedenen Zielen teilten sich eine Ablage (Fehlversuche, Warteschlange,
// Prüfvermerke, Statistik). Jetzt hat jedes Ziel seine eigene; dasselbe Ziel unter anderem Pfad (anderer PC) teilt weiter.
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
    public void Das_weitere_Ziel_uebernimmt_einmal_die_Vermerke_der_bisherigen_Ablage_ohne_Fehlversuche()
    {
        var lib = NewLib();
        DataStore.Link(lib.First, lib.Source);
        DataStore.Sync(lib.First, force: true);
        Assert.True(MarkList.Mark(Paths(lib.Source, lib.First), "G95", "ueber der Grenze", "CQ 27", 95));
        Assert.True(MarkList.MarkVerified(lib.First, Path.Combine(lib.First, "Serie", "Folge.mkv"), 5, "Test"));
        Assert.Equal(1, ErrorMarks.Add(Paths(lib.Source, lib.First), 1234, "Kodieren fehlgeschlagen"));

        // Das zweite Profil kommt dazu: bisher schrieb es in dieselbe Ablage, seine Erledigt- und Prüfvermerke lagen dort.
        DataStore.Link(lib.Second, lib.Source);
        DataStore.Sync(lib.Second, force: true);
        var second = Paths(lib.Source, lib.Second);
        Assert.True(MarkList.IsMarked(second, "G95"));
        Assert.True(MarkList.IsVerified(lib.Second, Path.Combine(lib.Second, "Serie", "Folge.mkv"), 5));
        Assert.Null(ErrorMarks.Get(second, 1234));
        Assert.NotNull(ErrorMarks.Get(Paths(lib.Source, lib.First), 1234));
        Assert.True(File.Exists(Path.Combine(DataStore.Root(lib.Second), "uebernommen.txt")));
        // Auch im lokalen Spiegel des zweiten Ziels angekommen.
        Assert.True(File.Exists(Path.Combine(DataStore.LocalRoot(lib.Second), "Merkliste", "Serie", "Folge.G95.txt")));

        // Nur einmal: danach Gelöschtes kommt nicht aus der bisherigen Ablage zurück.
        Assert.Equal(1, MarkList.Clear(lib.Second, Path.Combine(lib.Second, "Serie", "Folge.mkv")));
        DataStore.Sync(lib.Second, force: true);
        Assert.False(MarkList.IsMarked(second, "G95"));
        Assert.True(MarkList.IsMarked(Paths(lib.Source, lib.First), "G95"));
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
}
