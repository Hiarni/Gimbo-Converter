using System.Text.Json;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;
using Xunit;

namespace FilmKonverter.Core.Tests;

// Ablage waehrend eines Aussetzers, Sicherungen, Spiegel.
[Collection("DataStoreLocal")]
public class AblageAussetzerFixTests
{
    private static (string Source, string Target) NewLib()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-dsfix-" + Guid.NewGuid().ToString("N")[..8]);
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(Path.Combine(source, "Serie"));
        Directory.CreateDirectory(target);
        DataStore.Link(target, source);
        return (source, target);
    }

    private static LibraryPaths Paths((string Source, string Target) lib, params string[] rel) =>
        new(lib.Source, lib.Target, Path.Combine([lib.Source, .. rel]));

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
    public void Lauf_der_waehrend_eines_Aussetzers_beginnt_schreibt_danach_in_die_gemeinsame_Ablage()
    {
        var lib = NewLib();
        MarkList.Mark(Paths(lib, "Serie", "Alt.mkv"), "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target, force: true);
        var shared = DataStore.Marks(lib.Target);

        LibraryPaths? job = null;
        Outage(lib, () =>
        {
            job = Paths(lib, "Serie", "Lang.mkv");
            Assert.StartsWith(DataStore.LocalBase, job.MarkDir);
        });
        // Ein anderer Zugriff beendet den Aussetzer, der Lauf schreibt erst viel spaeter.
        Assert.Equal(shared, DataStore.Marks(lib.Target));
        Thread.Sleep(300);
        MarkList.Mark(job!, "G95", "x", "CQ 27", 95);
        ErrorMarks.Add(job!, 123, "Fehler");

        Assert.True(File.Exists(Path.Combine(shared, "Serie", "Lang.G95.txt")));
        DataStore.Sync(lib.Target, force: true);
        Assert.True(MarkList.IsMarked(Paths(lib, "Serie", "Lang.mkv"), "G95"));
        Assert.NotNull(ErrorMarks.Get(Paths(lib, "Serie", "Lang.mkv"), 123));
    }

    [Fact]
    public void Lokal_geschriebener_Vermerk_nach_Ende_des_Aussetzers_wird_trotzdem_uebernommen()
    {
        var lib = NewLib();
        MarkList.Mark(Paths(lib, "Serie", "Alt.mkv"), "G95", "x", "CQ 27", 95);
        DataStore.Sync(lib.Target, force: true);
        var shared = DataStore.Marks(lib.Target);
        var local = DataStore.LocalRoot(lib.Target);

        string? dir = null;
        Outage(lib, () => dir = Paths(lib, "Serie", "Lang.mkv").MarkDir);
        Assert.StartsWith(local, dir);
        Assert.Equal(shared, DataStore.Marks(lib.Target));
        Thread.Sleep(300);

        // Pfad vor dem Ende bestimmt, Schreiben danach (Zeit nach dem Aussetzer-Fenster).
        Directory.CreateDirectory(dir!);
        var late = Path.Combine(dir!, "Lang.G95.txt");
        File.WriteAllText(late, "spaet");
        DataStore.Backup(lib.Target, late);
        // Ebenso ein waehrend des Aussetzers umbenannter Vermerk: File.Move behaelt die alte Aenderungszeit.
        var old = Path.Combine(local, "Merkliste", "Serie", "Alt.G95.txt");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3));
        var moved = Path.Combine(local, "Merkliste", "Serie", "Neu.G95.txt");
        File.Move(old, moved);
        DataStore.Backup(lib.Target, moved);
        Assert.Contains("Lang.G95.txt", File.ReadAllText(Path.Combine(local, "abgleich-offen.txt")));

        DataStore.Sync(lib.Target, force: true);
        Assert.Equal("spaet", File.ReadAllText(Path.Combine(shared, "Serie", "Lang.G95.txt")));
        Assert.True(File.Exists(Path.Combine(shared, "Serie", "Neu.G95.txt")));
        Assert.True(File.Exists(late));
        Assert.False(File.Exists(Path.Combine(local, "abgleich-offen.txt")));
    }

    [Fact]
    public void Spiegel_erkennt_geaenderte_Vermerke_gleicher_Laenge()
    {
        var lib = NewLib();
        MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "aaaa", "CQ 27", 95);
        DataStore.Sync(lib.Target, force: true);
        var sharedFile = Path.Combine(DataStore.Marks(lib.Target), "Serie", "Folge.G95.txt");
        var localFile = Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", "Serie", "Folge.G95.txt");
        var text = File.ReadAllText(sharedFile);
        Assert.Equal(text, File.ReadAllText(localFile));

        // Ein anderer PC schreibt einen Text gleicher Laenge.
        File.WriteAllText(sharedFile, text.Replace("aaaa", "bbbb"));
        File.SetLastWriteTimeUtc(sharedFile, DateTime.UtcNow.AddMinutes(1));
        DataStore.Sync(lib.Target, force: true);
        Assert.Contains("bbbb", File.ReadAllText(localFile));
    }

    [Fact]
    public void Fehlvermerke_und_Pruefvermerke_haben_eine_lokale_Sicherung()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        DataStore.Sync(lib.Target, force: true);
        var local = DataStore.LocalRoot(lib.Target);

        ErrorMarks.Add(p, 500, "kaputt");
        var twin = Path.Combine(local, "Merkliste", "Serie", "Folge.fehler_500.txt");
        Assert.True(File.Exists(twin));
        Assert.True(ErrorMarks.Clear(p) > 0);
        Assert.False(File.Exists(twin));

        MarkList.MarkVerified(lib.Target, Path.Combine(lib.Target, "Serie", "Folge.mkv"), 7, "Test");
        Assert.True(File.Exists(Path.Combine(local, "Pruefung", "Serie", "Folge.mkv.7.ok")));
    }
}

[Collection("DataStoreLocal")]
public class FremdeAlteSperreFixTests
{
    private static string NewLockDir()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-lockfix-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        return Path.Combine(root, "Film.lock");
    }

    [Fact]
    public void Sperre_ohne_Kennung_mit_gleichem_Rechnernamen_gilt_nur_nach_der_Zeitregel_als_verwaist()
    {
        // Sperre einer aelteren Version (ohne mid=) von einem gleichnamigen PC: deren PID gibt es hier nicht, sie lebt aber.
        var dir = NewLockDir();
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "info.txt"), $"{FileLock.ComputerName} 2026-01-01 12:00 #abcdefabcd pid=999999:1");
        Assert.Null(FileLock.TryAcquire(dir, 24, out var owner));
        Assert.Equal(FileLock.ComputerName, owner);

        // Nach einer Stunde ohne Lebenszeichen gilt sie als verwaist.
        var old = DateTime.UtcNow.AddHours(-2);
        File.SetLastWriteTimeUtc(Path.Combine(dir, "info.txt"), old);
        Directory.SetCreationTimeUtc(dir, old);
        using var l = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(l);
    }

    [Fact]
    public void Verwaiste_Sperre_mit_DS_Store_wird_uebernommen()
    {
        var dir = NewLockDir();
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "info.txt"), "ANDERER-PC 2026-01-01 12:00 #abcdefabcd");
        File.WriteAllText(Path.Combine(dir, ".DS_Store"), "x");
        var old = DateTime.UtcNow.AddHours(-48);
        File.SetLastWriteTimeUtc(Path.Combine(dir, "info.txt"), old);
        Directory.SetCreationTimeUtc(dir, old);
        using var l = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(l);
    }

    [Fact]
    public void Sperre_dieses_Prozesses_ohne_Kennung_wird_weiter_erkannt()
    {
        var dir = NewLockDir();
        Directory.CreateDirectory(dir);
        using (var me = System.Diagnostics.Process.GetCurrentProcess())
            File.WriteAllText(Path.Combine(dir, "info.txt"), $"{FileLock.ComputerName} 2026-01-01 12:00 #abcdefabcd pid={me.Id}:{me.StartTime.ToUniversalTime().Ticks}");
        using var l = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(l);
    }
}

public class SerienGruppenFixTests
{
    private static AnalyzedFile F(string rel, long size)
    {
        var parts = rel.Split('\\');
        var info = EpisodeParser.Parse(Path.GetFileNameWithoutExtension(rel), parts[^2]);
        return new AnalyzedFile(@"X:\Medien\" + rel, rel, parts[0], size, 1300, "H.264", 1080, AnalysisState.Open, 0, 0, "")
            { Season = info.Season, Episode = info.Episode, EpisodeEnd = info.EpisodeEnd };
    }

    [Fact]
    public void Doppelte_und_Luecken_je_Serie_auch_wenn_die_Quelle_eine_Ebene_hoeher_liegt()
    {
        var files = new List<AnalyzedFile>
        {
            F(@"Serien\Show A\Staffel 1\S01E01.mkv", 100), F(@"Serien\Show A\Staffel 1\S01E02.mkv", 100), F(@"Serien\Show A\Staffel 1\S01E05.mkv", 100),
            F(@"Serien\Show B\Staffel 1\S01E01.mkv", 200), F(@"Serien\Show B\Staffel 1\S01E03.mkv", 200), F(@"Serien\Show B\Staffel 1\S01E04.mkv", 200),
        };
        Assert.Empty(LibraryAnalyzer.FindDuplicates(files));
        var missing = LibraryAnalyzer.FindMissing(files);
        Assert.Equal(2, missing.Count);
        Assert.Equal((@"Serien\Show A", "E03–E04"), (missing[0].Group, missing[0].MissingText));
        Assert.Equal((@"Serien\Show B", "E02"), (missing[1].Group, missing[1].MissingText));

        // Echte Doppelte derselben Serie werden weiter gefunden, mit der Serie als Gruppe.
        files.Add(F(@"Serien\Show A\Staffel 1\Show.A.S01E02.German.720p.mkv", 300));
        var set = Assert.Single(LibraryAnalyzer.FindDuplicates(files));
        Assert.Equal(@"Serien\Show A", set.Group);
        Assert.Equal(2, set.Files.Count);
    }

    [Fact]
    public void Quelle_ist_die_Serie_selbst_Staffeln_bleiben_eine_Serie()
    {
        var files = new List<AnalyzedFile> { F(@"Staffel 1\S01E01.mkv", 100), F(@"Staffel 1\S01E04.mkv", 100), F(@"Staffel 1\S01E03.mkv", 100) };
        var m = Assert.Single(LibraryAnalyzer.FindMissing(files));
        Assert.Equal("Medien", m.Group);
        Assert.Equal("E02", m.MissingText);
    }
}

public class FolgenNamenFixTests
{
    [Theory]
    [InlineData("S01E01e - Titel", 1, null, "e", "Titel")]
    [InlineData("S01E01i - Titel", 1, null, "i", "Titel")]
    [InlineData("S01E01-E02a - Titel", 1, 2, "a", "Titel")]
    [InlineData("S01E01 - E10 Pilot", 1, null, "", "E10 Pilot")]
    [InlineData("S01E01 - E02 - Titel", 1, 2, "", "Titel")]
    [InlineData("Show.S01E01E02.German", 1, 2, "", "")]
    [InlineData("Show.S01E01h264", 1, null, "", "")]
    [InlineData("1x01-E02 - Titel", 1, 2, "", "Titel")]
    [InlineData("1x01e - Titel", 1, null, "e", "Titel")]
    public void Eigene_Namen_werden_zurueckgelesen(string name, int episode, int? end, string part, string title)
    {
        var i = EpisodeParser.Parse(name, null);
        Assert.Equal((episode, end, part, title), (i.Episode!.Value, i.EpisodeEnd, i.PartLetter, i.Title));
    }

    [Theory]
    [InlineData("S01E01 Teil 5 - Titel")]
    [InlineData("Show S01E01-E02 Teil 9 - Titel")]
    [InlineData("Show S01E01-E02a - X")]
    public void Teil_Buchstaben_sind_stabil(string name)
    {
        var first = RenamePlanner.BuildName(RenameOptions.DefaultTemplate, EpisodeParser.Parse(name, null));
        var again = RenamePlanner.BuildName(RenameOptions.DefaultTemplate, EpisodeParser.Parse(first, null));
        Assert.Equal(first, again);
        Assert.Matches("^S01E01(-E02)?[a-i] - ", first);
    }

    [Fact]
    public void Doppelte_lesen_den_Teil_auch_nach_der_letzten_Folge()
    {
        Assert.Equal("a", DuplicateNames.Episode("S01E01-E02a - Titel").Part);
        Assert.Equal("e", DuplicateNames.Episode("S01E01e - Titel").Part);
    }

    private static string Touch(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void Teil_1_ohne_weitere_Teile_bleibt_Titel()
    {
        var root = Path.Combine(TestTemp.Root, "renfix-" + Guid.NewGuid().ToString("N")[..8]);
        var dir = Path.Combine(root, "Show", "Staffel 2");
        var single = Touch(Path.Combine(dir, "S02E01 - Teil 1.mkv"));
        var von = Touch(Path.Combine(dir, "Show.S02E03.Teil.1.von.2.German.mkv"));
        var a = Touch(Path.Combine(dir, "Show S02E02 Teil 1 - Anfang.mkv"));
        var b = Touch(Path.Combine(dir, "Show S02E02 Teil 2 - Ende.mkv"));
        var items = RenamePlanner.Analyze([root], new RenameOptions { UseNfo = false });
        RenameItem I(string f) => items.Single(i => i.Source == f);

        Assert.Equal(("S02E01 - Teil 1", RenameStatus.Unchanged), (I(single).NewName, I(single).Status));
        Assert.Equal("S02E03 - Teil 1 von 2", I(von).NewName);
        Assert.Equal("S02E02a - Anfang", I(a).NewName);
        Assert.Equal("S02E02b - Ende", I(b).NewName);
    }
}

public class UmbenennenSperrenFixTests
{
    private static string Touch(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void Reparatur_oder_Aufraeumen_im_Quellordner_blockiert_das_Umbenennen()
    {
        var root = Path.Combine(TestTemp.Root, "renfix-" + Guid.NewGuid().ToString("N")[..8]);
        var dir = Path.Combine(root, "Insel", "Staffel 1");
        var a = Touch(Path.Combine(dir, "Insel.S01E04.German.DL.720p.mkv"));
        var b = Touch(Path.Combine(dir, "Insel.S01E05.German.DL.720p.mkv"));
        Directory.CreateDirectory(Path.Combine(dir, "Insel.S01E04.German.DL.720p.lock"));
        var tmp = Touch(Path.Combine(dir, "Insel.S01E05.German.DL.720p.mkv.gimbo-tmp"));
        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") };
        var items = RenamePlanner.Analyze([root], opt);
        Assert.All(items, i => Assert.Equal(RenameStatus.Conflict, i.Status));

        // Auch Execute prueft selbst (die Pruefung koennte veraltet sein).
        File.Delete(tmp);
        foreach (var i in items) { i.Status = RenameStatus.Ready; i.Selected = true; }
        var r = RenamePlanner.Execute(items, opt);
        Assert.Equal((1, 1), (r.Renamed, r.Failed));
        Assert.True(File.Exists(a));
        Assert.False(File.Exists(b));
    }

    [Fact]
    public void Rueckgaengig_prueft_und_sperrt_den_Zielordner()
    {
        var root = Path.Combine(TestTemp.Root, "renfix-" + Guid.NewGuid().ToString("N")[..8]);
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var src = Touch(Path.Combine(input, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv"));
        var target = Path.Combine(output, "Insel", "Staffel 1");
        Directory.CreateDirectory(target);
        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "Protokolle") };
        var items = RenameTestHelp.Analyze(input, opt, output);
        Assert.Equal("S01E04", Assert.Single(items).NewName);
        items[0].Selected = true;
        Assert.Equal(1, RenamePlanner.Execute(items, opt).Renamed);
        var journal = Assert.Single(RenamePlanner.Journals([opt.LocalJournalDir])).File;

        // Im Zielordner kodiert gerade jemand unter dem jetzigen Namen (noch keine Ausgabe da).
        var busy = Path.Combine(target, "S01E04.lock");
        Directory.CreateDirectory(busy);
        File.WriteAllText(Path.Combine(busy, "info.txt"), "ANDERERPC 2026-01-01 10:00 #fremd1234 pid=1:1");
        var u = RenamePlanner.Undo(journal);
        Assert.Equal(0, u.Renamed);
        Assert.Contains("ANDERERPC", u.Errors[0]);
        Assert.False(File.Exists(src));

        // Unter dem alten Namen (nach dem Zurueckbenennen) ebenso.
        Directory.Delete(busy, recursive: true);
        var part = Touch(Path.Combine(target, "Insel.S01E04.German.DL.720p.part.mkv"));
        Assert.Equal(0, RenamePlanner.Undo(journal).Renamed);
        File.Delete(part);

        Assert.Equal(1, RenamePlanner.Undo(journal).Renamed);
        Assert.True(File.Exists(src));
        Assert.Empty(Directory.GetDirectories(target));
    }

    [Fact]
    public void Zwei_Laeufe_in_derselben_Sekunde_bekommen_eigene_Protokolle()
    {
        var root = Path.Combine(TestTemp.Root, "renfix-" + Guid.NewGuid().ToString("N")[..8]);
        var a = Touch(Path.Combine(root, "Insel", "Staffel 1", "Insel.S01E04.German.mkv"));
        var b = Touch(Path.Combine(root, "Insel", "Staffel 1", "Insel.S01E05.German.mkv"));
        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") };
        var items = RenamePlanner.Analyze([root], opt);
        foreach (var i in items) i.Selected = true;
        var r1 = RenamePlanner.Execute(items.Where(i => i.Source == a), opt);
        var r2 = RenamePlanner.Execute(items.Where(i => i.Source == b), opt);
        Assert.NotEqual(r1.Journal, r2.Journal);
        Assert.Equal(2, RenamePlanner.Journals([opt.LocalJournalDir]).Count);
    }

    [Fact]
    public void Kopie_und_Ergebnis_uebernehmen()
    {
        var root = Path.Combine(TestTemp.Root, "renfix-" + Guid.NewGuid().ToString("N")[..8]);
        Touch(Path.Combine(root, "Insel", "Staffel 1", "Insel.S01E04.German.mkv"));
        var item = Assert.Single(RenamePlanner.Analyze([root], new RenameOptions()));
        var copy = item.Clone();
        copy.NewName = "S01E04 - Neu";
        copy.Edited = true;
        RenamePlanner.Render([copy], RenameOptions.DefaultTemplate);
        Assert.Equal("S01E04", item.NewName);
        item.TakeResult(copy);
        Assert.Equal(("S01E04 - Neu", RenameStatus.Ready), (item.NewName, item.Status));
        Assert.False(item.Edited);
    }
}

public class RueckgaengigListeTests
{
    [Fact]
    public void Die_Rueckgaengig_Liste_zeigt_nur_die_neuesten_Protokolle()
    {
        var dir = Path.Combine(TestTemp.Root, "journals-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var start = DateTime.UtcNow.AddDays(-1);
        for (var i = 0; i <= RenamePlanner.MaxJournals; i++)
        {
            var f = Path.Combine(dir, $"lauf-{i:000}.jsonl");
            File.WriteAllText(f, JsonSerializer.Serialize(new RenamePlanner.JournalHeader("in", "out", "PC", start.AddMinutes(i), 1)) + "\n");
            File.SetLastWriteTimeUtc(f, start.AddMinutes(i));
        }
        var list = RenamePlanner.Journals([dir]);
        Assert.Equal(RenamePlanner.MaxJournals, list.Count);
        Assert.DoesNotContain(list, j => j.File.EndsWith("lauf-000.jsonl", StringComparison.Ordinal));
        Assert.Contains(list, j => j.File.EndsWith($"lauf-{RenamePlanner.MaxJournals:000}.jsonl", StringComparison.Ordinal));
    }
}
