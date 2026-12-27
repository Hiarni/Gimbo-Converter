using System.Text;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

public sealed class RenameCompanionTests
{
    private static string NewRoot() => Path.Combine(TestTemp.Root, "renc-" + Guid.NewGuid().ToString("N")[..8]);

    private static string Touch(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Theory]
    [InlineData("3 Ein Ärgerliches Leben", 3, "Ein Ärgerliches Leben")]
    [InlineData("03 - Bühne frei für Marge", 3, "Bühne frei für Marge")]
    [InlineData("12. Marge muss Jobben", 12, "Marge muss Jobben")]
    [InlineData("7", 7, "")]
    public void Nummer_vorne_mit_Staffel_aus_dem_Ordner(string name, int episode, string title)
    {
        var i = EpisodeParser.Parse(name, "Staffel 15");
        Assert.Equal((15, episode, title), (i.Season!.Value, i.Episode!.Value, i.Title));
        Assert.True(i.SeasonFromFolder);
    }

    [Fact]
    public void Nummer_vorne_nur_im_Staffelordner()
    {
        Assert.Null(EpisodeParser.Parse("1931", "Filme").Episode);
        Assert.Null(EpisodeParser.Parse("300 Rise of an Empire", null).Episode);
        Assert.Null(EpisodeParser.Parse("720p Testclip", "Staffel 1").Episode);
    }

    [Fact]
    public void Kapitel_xml_und_Untertitel_wandern_mit()
    {
        var dir = Path.Combine(NewRoot(), "Die Mustermanns", "Staffel 15");
        var v = Touch(Path.Combine(dir, "3 Ein Ärgerliches Leben.mkv"));
        Touch(Path.Combine(dir, "3 Ein Ärgerliches Leben.nfo"), "<episodedetails><title>Ein Ärgerliches Leben</title><season>15</season><episode>3</episode></episodedetails>");
        Touch(Path.Combine(dir, "3 Ein Ärgerliches Leben_chapters.xml"));
        Touch(Path.Combine(dir, "3 Ein Ärgerliches Leben.deu.srt"));
        Touch(Path.Combine(dir, "33 Andere Folge.mkv"));
        Touch(Path.Combine(dir, "33 Andere Folge_chapters.xml"));

        var companions = RenamePlanner.Companions(v).Select(Path.GetFileName).ToHashSet();
        Assert.True(companions.SetEquals(["3 Ein Ärgerliches Leben.deu.srt", "3 Ein Ärgerliches Leben.nfo", "3 Ein Ärgerliches Leben_chapters.xml"]));

        var opt = new RenameOptions { LocalJournalDir = Path.Combine(dir, "..", "_lokal") };
        var items = RenamePlanner.Analyze([dir], opt);
        var item = items.Single(i => i.Source == v);
        Assert.Equal("S15E03 - Ein Ärgerliches Leben", item.NewName);
        RenamePlanner.Execute([item], opt);
        foreach (var f in new[] { ".mkv", ".nfo", "_chapters.xml", ".deu.srt" })
            Assert.True(File.Exists(Path.Combine(dir, "S15E03 - Ein Ärgerliches Leben" + f)), f);
        Assert.True(File.Exists(Path.Combine(dir, "33 Andere Folge_chapters.xml")));
    }

    [Fact]
    public void Umlaute_in_anderer_Schreibweise_werden_erkannt()
    {
        var dir = Path.Combine(NewRoot(), "Die Mustermanns", "Staffel 15");
        var composed = "4 Anna die Schönheitskönigin";
        var decomposed = composed.Normalize(NormalizationForm.FormD);
        var v = Touch(Path.Combine(dir, composed + ".mkv"));
        Touch(Path.Combine(dir, decomposed + ".nfo"), "<episodedetails><title>Anna die Schönheitskönigin</title></episodedetails>");
        Touch(Path.Combine(dir, decomposed + "_chapters.xml"));
        Assert.Equal(2, RenamePlanner.Companions(v).Count);
        Assert.NotNull(RenamePlanner.Sibling(v, ".nfo"));
        var item = RenamePlanner.Moves(new RenameItem { Source = v, RelativeSource = "x", Info = new EpisodeInfo { Season = 15, Episode = 4 }, NewName = "S15E04 - Anna die Schönheitskönigin" });
        Assert.Contains(item, m => m.To.EndsWith("S15E04 - Anna die Schönheitskönigin_chapters.xml", StringComparison.Ordinal));
        Assert.Contains(item, m => m.To.EndsWith("S15E04 - Anna die Schönheitskönigin.nfo", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Die.Mustermanns.S07E02.Fernsehstar.wider.Willen.GERMAN.DL.1080p.BluRay.x264-TSCC.xml", ".xml")]
    [InlineData("Die.Mustermanns.S07E02.Fernsehstar.wider.Willen.GERMAN.DL.1080p.BluRay.x264-TSCC_chapters.xml", "_chapters.xml")]
    [InlineData("Die.Mustermanns.S07E02.Fernsehstar.GERMAN.DL.x264.de.forced.srt", ".de.forced.srt")]
    [InlineData("Die.Mustermanns.S07E02.Fernsehstar.GERMAN.DL.x264.deu.srt", ".deu.srt")]
    [InlineData("Die.Mustermanns.S07E02.Fernsehstar.GERMAN.DL.x264-thumb.jpg", "-thumb.jpg")]
    [InlineData("Alt.S01E01.sv.srt", ".sv.srt")]
    [InlineData("Alt.S01E01.dan.forced.srt", ".dan.forced.srt")]
    [InlineData("Alt.S01E01.fi.srt", ".fi.srt")]
    [InlineData("Show.S03E05.Let.It.Be.srt", ".srt")]
    [InlineData("Show.S01E01.Pilot.pt-BR.srt", ".pt-BR.srt")]
    [InlineData("Show.S01E01.German.forced.srt", ".German.forced.srt")]
    [InlineData("Show.S01E01.German.srt", ".German.srt")]
    public void Kennungen_alter_Dateien_bleiben(string file, string suffix) => Assert.Equal(suffix, RenamePlanner.OrphanSuffix(file));

    [Fact]
    public void Bei_Quelle_gleich_Ziel_werden_verwaiste_Begleitdateien_gefunden()
    {
        var root = NewRoot();
        var dir = Path.Combine(root, "Show", "Staffel 1");
        Touch(Path.Combine(dir, "Show.S01E01.Pilot.German.1080p.mkv"));
        Touch(Path.Combine(dir, "Show.S01E01.Alt.de.srt"));
        var opt = new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Libraries = [new RenameLibrary(root, root)] };
        var item = Assert.Single(RenamePlanner.Analyze([root], opt));
        Assert.Single(item.Orphans);
    }

    [Fact]
    public void Liegt_das_Ziel_im_Quellordner_erscheint_jede_Folge_nur_einmal()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(source, "Komprimiert");
        var file = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, file).Output);
        var opt = new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Libraries = [new RenameLibrary(source, target)] };
        Assert.Equal(file, Assert.Single(RenamePlanner.Analyze([source], opt)).Source);
        // Im Ziel selbst gewählt: dort umbenennen bleibt möglich.
        Assert.Single(RenamePlanner.Analyze([target], opt));
    }

    [Fact]
    public void Verschachtelte_Profile_ziehen_beide_Ausgaben_mit()
    {
        var root = NewRoot();
        var outer = Path.Combine(root, "Serien");
        var inner = Path.Combine(outer, "Kinder");
        var file = Touch(Path.Combine(inner, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var outOuter = Touch(new FilmKonverter.Core.Library.LibraryPaths(outer, Path.Combine(root, "Ziel-alle"), file).Output);
        var outInner = Touch(new FilmKonverter.Core.Library.LibraryPaths(inner, Path.Combine(root, "Ziel-kinder"), file).Output);
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(outer, Path.Combine(root, "Ziel-alle")), new RenameLibrary(inner, Path.Combine(root, "Ziel-kinder"))],
        };
        var items = RenamePlanner.Analyze([inner], opt);
        Assert.Equal(0, RenamePlanner.Execute(items, opt).Failed);
        Assert.False(File.Exists(outOuter) || File.Exists(outInner));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(outOuter)!, "Show - S01E01 - Pilot.mkv")));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(outInner)!, "Show - S01E01 - Pilot.mkv")));
    }

    [Fact]
    public void Verschachtelte_Profile_mit_demselben_Zielordner_sperren_sich_nicht_selbst()
    {
        var root = NewRoot();
        var outer = Path.Combine(root, "Serien");
        var inner = Path.Combine(outer, "Kinder");
        var file = Touch(Path.Combine(inner, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var output = Touch(new FilmKonverter.Core.Library.LibraryPaths(outer, Path.Combine(root, "Ziel"), file).Output);
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(outer, Path.Combine(root, "Ziel")), new RenameLibrary(inner, Path.Combine(root, "Ziel", "Kinder"))],
        };
        Assert.Equal(0, RenamePlanner.Execute(RenamePlanner.Analyze([inner], opt), opt).Failed);
        Assert.False(File.Exists(output));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(output)!, "Show - S01E01 - Pilot.mkv")));
        Assert.Empty(Directory.GetDirectories(root, "*.lock", SearchOption.AllDirectories));
    }

    [Fact]
    public void Rueckgaengig_wartet_auch_auf_die_Ausgabe_des_umfassenden_Profils()
    {
        var root = NewRoot();
        var outer = Path.Combine(root, "Serien");
        var inner = Path.Combine(outer, "Kinder");
        var file = Touch(Path.Combine(inner, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        Touch(new FilmKonverter.Core.Library.LibraryPaths(outer, Path.Combine(root, "Ziel-alle"), file).Output);
        Touch(new FilmKonverter.Core.Library.LibraryPaths(inner, Path.Combine(root, "Ziel-kinder"), file).Output);
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(outer, Path.Combine(root, "Ziel-alle")), new RenameLibrary(inner, Path.Combine(root, "Ziel-kinder"))],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([inner], opt), opt);
        Assert.Equal(1, r.Renamed);
        var renamed = Path.Combine(Path.GetDirectoryName(file)!, "Show - S01E01 - Pilot.mkv");
        // Das umfassende Profil kodiert die Datei auf einem anderen PC gerade noch unter dem alten Namen.
        var busy = new FilmKonverter.Core.Library.LibraryPaths(outer, Path.Combine(root, "Ziel-alle"), file);
        using (var lk = FilmKonverter.Core.Library.FileLock.TryAcquire(busy.Lock, 24, out _, "Test"))
        {
            Assert.NotNull(lk);
            var u = RenamePlanner.Undo(r.Journal!);
            Assert.Equal(0, u.Renamed);
            Assert.True(File.Exists(renamed));
        }
        Assert.Equal(3, RenamePlanner.Undo(r.Journal!).Renamed);
        Assert.True(File.Exists(file));
    }

    [SkippableFact]
    public void Rueckgaengig_trennt_Quelle_und_Ausgabe_nicht_wenn_die_Ausgabe_offen_ist()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Offene Dateien sperren das Umbenennen nur unter Windows.");
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Ziel");
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var b = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E02.Zwei.German.1080p.mkv"));
        Touch(Path.ChangeExtension(a, ".de.srt"));
        Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output);
        Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, b).Output);
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
        Assert.Equal(2, r.Renamed);
        var newA = Path.Combine(Path.GetDirectoryName(a)!, "Show - S01E01 - Pilot.mkv");
        var newOutA = new FilmKonverter.Core.Library.LibraryPaths(source, target, newA).Output;
        Assert.True(File.Exists(newOutA));
        // Plex spielt die Ausgabe der ersten Folge gerade ab.
        using (new FileStream(newOutA, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            RenamePlanner.Undo(r.Journal!);
            Assert.True(File.Exists(newA));
            Assert.True(File.Exists(Path.ChangeExtension(newA, ".de.srt")));
            Assert.False(File.Exists(a));
            Assert.True(File.Exists(b));
        }
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(Path.ChangeExtension(a, ".de.srt")));
        Assert.True(File.Exists(new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output));
    }

    // Lässt das Ziel beim n-ten Durchgang durch die Zielliste verschwinden, auf Wunsch nur bis zum nächsten.
    private sealed class DropAt(int n, bool comesBack, Action away, Action back) : IReadOnlyList<RenameLibrary>
    {
        private int _calls;
        public bool Dropped { get; private set; }
        public int Count => 0;
        public RenameLibrary this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
        public IEnumerator<RenameLibrary> GetEnumerator()
        {
            _calls++;
            if (_calls == n) { away(); Dropped = true; }
            else if (comesBack && _calls == n + 1) back();
            return Enumerable.Empty<RenameLibrary>().GetEnumerator();
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Faellt_das_Ziel_mitten_im_Umbenennen_weg_heissen_Quelle_und_Ausgabe_trotzdem_gleich(bool comesBack)
    {
        var dropped = 0;
        for (var n = 1; n <= 12; n++)
        {
            var root = NewRoot();
            var source = Path.Combine(root, "Serien");
            var nas = Path.Combine(root, "NAS");
            var target = Path.Combine(nas, "Ziel");
            var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
            var output = new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output;
            Touch(output);
            var opt = new RenameOptions
            {
                UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
                Libraries = [new RenameLibrary(source, target)],
            };
            var item = Assert.Single(RenamePlanner.Analyze([source], opt));
            void Back() { if (Directory.Exists(nas + "-weg")) Directory.Move(nas + "-weg", nas); }
            var drop = new DropAt(n, comesBack, () => Directory.Move(nas, nas + "-weg"), Back);
            var hooked = new RenameItem { Source = item.Source, RelativeSource = item.RelativeSource, Info = item.Info, Library = item.Library, SameSource = drop, NewName = item.NewName, Status = item.Status, Selected = true };
            RenamePlanner.Execute([hooked], opt);
            Back();
            if (drop.Dropped) dropped++;
            var newOutput = Path.Combine(Path.GetDirectoryName(output)!, "Show - S01E01 - Pilot.mkv");
            Assert.True(File.Exists(a) == File.Exists(output) && File.Exists(a) != File.Exists(newOutput), $"n={n}: Quelle alt {File.Exists(a)}, Ausgabe alt {File.Exists(output)}, neu {File.Exists(newOutput)}");
        }
        Assert.True(dropped >= 4, $"nur {dropped} Aussetzer ausgelöst");
    }

    [Fact]
    public void Rueckgaengig_bei_nicht_erreichbarem_Ziel_laesst_die_Folge_beim_neuen_Namen()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Ziel");
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var outA = new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output;
        Touch(outA);
        Touch(Path.ChangeExtension(outA, ".de.srt"));
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
        Assert.Equal(1, r.Renamed);
        Assert.False(File.Exists(Path.ChangeExtension(outA, ".de.srt")));
        var newA = Path.Combine(Path.GetDirectoryName(a)!, "Show - S01E01 - Pilot.mkv");
        // Die USB-Platte mit dem Ziel ist abgezogen.
        Directory.Move(target, target + "-weg");
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(newA));
        Assert.False(File.Exists(a));
        Directory.Move(target + "-weg", target);
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(outA));
        Assert.True(File.Exists(Path.ChangeExtension(outA, ".de.srt")));
    }

    [Fact]
    public void Rueckgaengig_bei_nicht_erreichbarer_Quelle_laesst_die_Folge_beim_neuen_Namen()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Ziel");
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var outA = new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output;
        Touch(outA);
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
        Assert.Equal(1, r.Renamed);
        var newOut = Path.Combine(Path.GetDirectoryName(outA)!, "Show - S01E01 - Pilot.mkv");
        Assert.True(File.Exists(newOut));
        // Das Quell-NAS schläft: im Protokoll liegt die Quelle auf einem Laufwerk, das es gerade nicht gibt.
        var drive = Enumerable.Range('M', 14).Select(c => $"{(char)c}:").First(d => !Directory.Exists(d + "\\"));
        var asleep = drive + "\\Serien";
        var escaped = System.Text.Json.JsonSerializer.Serialize(source)[1..^1];
        File.WriteAllText(r.Journal!, File.ReadAllText(r.Journal!).Replace(escaped, System.Text.Json.JsonSerializer.Serialize(asleep)[1..^1]));
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(newOut));
        Assert.False(File.Exists(outA));
        File.WriteAllText(r.Journal!, File.ReadAllText(r.Journal!).Replace(System.Text.Json.JsonSerializer.Serialize(asleep)[1..^1], escaped));
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(outA));
    }

    [SkippableFact]
    public void Rueckgaengig_mit_geloeschter_Ausgabe_unter_einem_Laufwerk_nimmt_die_Quelle_zurueck()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "subst nur unter Windows.");
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Directory.CreateDirectory(Path.Combine(root, "Ziel")).FullName;
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        // Ziel ist ein ganzes Laufwerk (E:\, \\nas\serien): hier per subst nachgestellt.
        var drive = Enumerable.Range('M', 14).Select(c => $"{(char)c}:").FirstOrDefault(d => !Directory.Exists(d + "\\"));
        Skip.If(drive is null, "Kein freier Laufwerksbuchstabe.");
        Subst($"{drive} \"{target}\"");
        try
        {
            Skip.IfNot(Directory.Exists(drive + "\\"), "subst nicht verfügbar.");
            var outRoot = drive + "\\";
            Touch(new FilmKonverter.Core.Library.LibraryPaths(source, outRoot, a).Output);
            var opt = new RenameOptions
            {
                UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
                Libraries = [new RenameLibrary(source, outRoot)],
            };
            var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
            Assert.Equal(1, r.Renamed);
            // Den Serienordner im Ziel hat jemand gelöscht: die Quelle muss trotzdem zurück.
            Directory.Delete(Path.Combine(outRoot, "Show"), recursive: true);
            RenamePlanner.Undo(r.Journal!);
            Assert.True(File.Exists(a));
        }
        finally
        {
            Subst($"{drive} /d");
        }
    }

    private static void Subst(string args)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("subst", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.WaitForExit();
    }

    [Fact]
    public void Rueckgaengig_nimmt_eine_erst_danach_kodierte_Ausgabe_mit()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Ziel");
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E05.Titel.German.1080p.mkv"));
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
        Assert.Equal(1, r.Renamed);
        var renamed = Path.Combine(Path.GetDirectoryName(a)!, "Show - S01E05 - Titel.mkv");
        Assert.True(File.Exists(renamed));
        // Danach kodiert ein PC die Folge unter dem neuen Namen.
        var lateOut = Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, renamed).Output);
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(a));
        Assert.False(File.Exists(lateOut));
        Assert.True(File.Exists(new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output));
    }

    [Fact]
    public void Rueckgaengig_laesst_nur_die_belegte_Folge_offen()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Ziel");
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var b = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E02.Zwei.German.1080p.mkv"));
        // Eine alte, verwaiste Sperre neben einer dritten Folge hält das Rückgängig nicht auf.
        var c = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E03.Drei.German.1080p.mkv"));
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
        Assert.Equal(3, r.Renamed);
        var dir = Path.GetDirectoryName(a)!;
        // Folge 2 kodiert gerade ein anderer PC.
        var newB = Path.Combine(dir, "Show - S01E02 - Zwei.mkv");
        var part = Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, newB).Temp);
        var stale = Directory.CreateDirectory(Path.Combine(dir, "Show - S01E03 - Drei.lock"));
        File.WriteAllText(Path.Combine(stale.FullName, "info.txt"), "pc=ALT");
        Directory.SetCreationTimeUtc(stale.FullName, DateTime.UtcNow.AddDays(-3));
        File.SetLastWriteTimeUtc(Path.Combine(stale.FullName, "info.txt"), DateTime.UtcNow.AddDays(-3));
        var u = RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(c));
        Assert.True(File.Exists(newB));
        File.Delete(part);
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(b));
    }

    [SkippableFact]
    public void Rueckgaengig_laeuft_weiter_wenn_sich_eine_Sperre_nicht_anlegen_laesst()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "icacls nur unter Windows.");
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Ziel");
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var b = Touch(Path.Combine(source, "Show", "Staffel 2", "Show.S02E01.Zwei.German.1080p.mkv"));
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
        Assert.Equal(2, r.Renamed);
        // Staffel 2 kommt beim Rückgängig zuerst dran; in ihrem Zielordner darf dieser PC nichts anlegen.
        var locked = Directory.CreateDirectory(Path.Combine(target, "Show", "Staffel 2")).FullName;
        Icacls($"\"{locked}\" /deny \"{Environment.UserName}\":(WD,AD)");
        try
        {
            var u = RenamePlanner.Undo(r.Journal!);
            Assert.Single(u.Errors);
            Assert.True(File.Exists(a));
            Assert.False(File.Exists(b));
        }
        finally
        {
            Icacls($"\"{locked}\" /remove:d \"{Environment.UserName}\"");
        }
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(b));
    }

    [Fact]
    public void Rueckgaengig_wartet_auf_ein_abgezogenes_Ziel_auch_ohne_Ausgabe_im_Protokoll()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var usb = Path.Combine(root, "usb");
        var target = Path.Combine(usb, "Ziel");
        Directory.CreateDirectory(usb);
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
        Assert.Equal(1, r.Renamed);
        // Erst nach dem Umbenennen kodiert, danach wird die Platte abgezogen.
        var newA = Path.Combine(Path.GetDirectoryName(a)!, "Show - S01E01 - Pilot.mkv");
        Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, newA).Output);
        Directory.Move(usb, usb + "-weg");
        Assert.Single(RenamePlanner.Undo(r.Journal!).Errors);
        Assert.True(File.Exists(newA));
        Directory.Move(usb + "-weg", usb);
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output));
    }

    [Fact]
    public void Rueckgaengig_sperrt_dieselbe_Folge_in_zwei_Unicode_Formen_nur_einmal()
    {
        const string composed = "Caf\u00e9", split = "Cafe\u0301";
        Assert.Equal([Path.Combine("Z", composed + ".lock")], RenamePlanner.LockFolders("Z", composed, split));
        Assert.Equal(2, RenamePlanner.LockFolders("Z", composed, "Anders").Length);
    }

    [Fact]
    public void Rueckgaengig_wird_fertig_wenn_die_Ausgabe_danach_entfernt_wurde()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Ziel");
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output);
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([source], opt), opt);
        Assert.Equal(1, r.Renamed);
        // Ein Prüflauf hat die Ausgabe nach _Defekt verschoben.
        var newSource = Path.Combine(Path.GetDirectoryName(a)!, "Show - S01E01 - Pilot.mkv");
        File.Delete(new FilmKonverter.Core.Library.LibraryPaths(source, target, newSource).Output);
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(a));
        Assert.False(File.Exists(r.Journal!));
    }

    [SkippableFact]
    public void Nicht_lesbarer_Zielordner_laesst_die_Folge_aus()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "icacls nur unter Windows.");
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Ziel");
        var a = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var outA = Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, a).Output);
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(source, target)],
        };
        var items = RenamePlanner.Analyze([source], opt);
        // NAS-Aussetzer beim Auflisten des Zielordners: hier per verweigertem Lesen nachgestellt.
        var outDir = Path.GetDirectoryName(outA)!;
        Icacls($"\"{outDir}\" /deny \"{Environment.UserName}\":(RD)");
        try
        {
            Skip.If(CanList(outDir), "Lesen ließ sich nicht verweigern.");
            var r = RenamePlanner.Execute(items, opt);
            Assert.Equal(0, r.Renamed);
            Assert.True(File.Exists(a));
        }
        finally
        {
            Icacls($"\"{outDir}\" /remove:d \"{Environment.UserName}\"");
        }
        Assert.True(File.Exists(outA));
    }

    private static bool CanList(string dir)
    {
        try { Directory.EnumerateFiles(dir).ToList(); return true; }
        catch { return false; }
    }

    private static void Icacls(string args)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("icacls", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.WaitForExit();
    }

    [Fact]
    public void Quelle_gleich_Ziel_mit_mp4_zeigt_die_Ausgabe_nicht_als_eigene_Folge()
    {
        var root = NewRoot();
        var lib = Path.Combine(root, "Serien");
        var a = Touch(Path.Combine(lib, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mp4"));
        var outA = Touch(new FilmKonverter.Core.Library.LibraryPaths(lib, lib, a).Output);
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
            Libraries = [new RenameLibrary(lib, lib)],
        };
        var item = Assert.Single(RenamePlanner.Analyze([lib], opt));
        Assert.Equal(a, item.Source);
        var r = RenamePlanner.Execute([item], opt);
        Assert.Equal(1, r.Renamed);
        Assert.False(File.Exists(outA));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(a)!, "Show - S01E01 - Pilot.mkv")));
    }

    [Fact]
    public void Verwaiste_Begleitdatei_bleibt_beim_Rueckgaengig_bei_ihrer_Folge()
    {
        var root = NewRoot();
        var dir = Path.Combine(root, "Show", "Staffel 1");
        var a = Touch(Path.Combine(dir, "Show.S01E01.Pilot.German.1080p.mkv"));
        var orphan = Touch(Path.Combine(dir, "Show.S01E01.Alt.de.srt"));
        var opt = new RenameOptions
        {
            UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Kind = RenameKind.Series, Template = "{Serie} - S{S}E{E} - {Titel}",
        };
        var r = RenamePlanner.Execute(RenamePlanner.Analyze([root], opt), opt);
        Assert.Equal(1, r.Renamed);
        var newA = Path.Combine(dir, "Show - S01E01 - Pilot.mkv");
        var newSrt = Path.Combine(dir, "Show - S01E01 - Pilot.de.srt");
        Assert.True(File.Exists(newSrt));
        using (new FileStream(newA, FileMode.Open, FileAccess.Read, FileShare.None))
            RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(newA));
        Assert.True(File.Exists(newSrt));
        Assert.False(File.Exists(orphan));
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(orphan));
    }

    [Fact]
    public void Abgebrochene_Analyse_sucht_nicht_weiter()
    {
        var root = NewRoot();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => RenamePlanner.Analyze([root], new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal") }, cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => RenamePlanner.CollectFiles([root], [".mkv"], cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => RenamePlanner.Validate([new RenameItem { Source = Path.Combine(root, "a.mkv"), RelativeSource = "a.mkv", Info = new EpisodeInfo() }], null, cts.Token));
    }

    [Fact]
    public void Ausgabe_ohne_Quelle_oder_ohne_Mitziehen_bleibt_in_der_Liste()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(source, "Komprimiert");
        var file = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var gone = Path.Combine(source, "Show", "Staffel 1", "Show.S01E02.Zweite.German.1080p.mkv");
        Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, file).Output);
        var orphan = Touch(new FilmKonverter.Core.Library.LibraryPaths(source, target, gone).Output);
        var opt = new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Libraries = [new RenameLibrary(source, target)] };
        Assert.Equal(new[] { file, orphan }.Order(), RenamePlanner.Analyze([source], opt).Select(i => i.Source).Order());
        var alone = new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), IncludeTarget = false, Libraries = opt.Libraries };
        Assert.Equal(3, RenamePlanner.Analyze([source], alone).Count);
    }

    [Fact]
    public void Belegter_Name_im_Zielordner_zeigt_schon_die_Vorschau()
    {
        var root = NewRoot();
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Komprimiert");
        var file = Touch(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.German.1080p.mkv"));
        var opt = new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Libraries = [new RenameLibrary(source, target)] };
        var output = new FilmKonverter.Core.Library.LibraryPaths(source, target, file).Output;
        Touch(output);
        var item = Assert.Single(RenamePlanner.Analyze([source], opt));
        Assert.NotEqual(RenameStatus.Conflict, item.Status);
        Touch(Path.Combine(Path.GetDirectoryName(output)!, item.NewName + Path.GetExtension(output)));
        RenamePlanner.Validate([item]);
        Assert.Equal(RenameStatus.Conflict, item.Status);
    }

    [Fact]
    public void Liegengebliebene_Dateien_mit_altem_Namen_werden_nachgezogen()
    {
        var root = NewRoot();
        var dir = Path.Combine(root, "Die Mustermanns", "Staffel 7");
        var v1 = Touch(Path.Combine(dir, "S07E02 - Fernsehstar wider Willen.mkv"));
        Touch(Path.Combine(dir, "S07E02 - Fernsehstar wider Willen.nfo"), "<episodedetails><title>Fernsehstar wider Willen</title></episodedetails>");
        var o1 = Touch(Path.Combine(dir, "Die.Mustermanns.S07E02.Fernsehstar.wider.Willen.GERMAN.DL.1080p.BluRay.x264-TSCC.xml"));
        var o2 = Touch(Path.Combine(dir, "Die.Mustermanns.S07E02.Fernsehstar.wider.Willen.GERMAN.DL.1080p.BluRay.x264-TSCC.deu.srt"));
        Touch(Path.Combine(dir, "S07E03 - Bei Mustermanns stimmt was nicht.mkv"));
        Touch(Path.Combine(dir, "S07E03 - Bei Mustermanns stimmt was nicht.nfo"), "<episodedetails><title>Bei Mustermanns stimmt was nicht</title></episodedetails>");
        var o3 = Touch(Path.Combine(dir, "Die.Mustermanns.S07E03.Bei.Mustermanns.stimmt.was.nicht.GERMAN.xml"));
        Touch(Path.Combine(dir, "S07E03 - Bei Mustermanns stimmt was nicht.xml"), "neu");
        var o4 = Touch(Path.Combine(dir, "Die.Mustermanns.S07E25.Ein.Sommer.xml"));

        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") };
        var items = RenamePlanner.Analyze([dir], opt);
        var i1 = items.Single(i => i.Source == v1);
        Assert.False(i1.NameChanges);
        Assert.Equal(2, i1.Orphans.Count);
        Assert.True(i1.Selected);

        var r = RenamePlanner.Execute(items, opt);
        Assert.Equal(0, r.Failed);
        Assert.True(File.Exists(Path.Combine(dir, "S07E02 - Fernsehstar wider Willen.xml")));
        Assert.True(File.Exists(Path.Combine(dir, "S07E02 - Fernsehstar wider Willen.deu.srt")));
        Assert.False(File.Exists(o1) || File.Exists(o2));
        Assert.True(File.Exists(o3));
        Assert.Equal("neu", File.ReadAllText(Path.Combine(dir, "S07E03 - Bei Mustermanns stimmt was nicht.xml")));
        Assert.True(File.Exists(o4));
        Assert.True(File.Exists(v1));

        RenamePlanner.Undo(Assert.Single(RenamePlanner.Journals([opt.LocalJournalDir])).File);
        Assert.True(File.Exists(o1) && File.Exists(o2));
    }
}

public sealed class RenamePartTests
{
    private static string NewRoot() => Path.Combine(TestTemp.Root, "renp-" + Guid.NewGuid().ToString("N")[..8]);

    private static string Touch(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Theory]
    [InlineData("tvarchiv.meeres.held.s08e01a", 8, 1, "a", "")]
    [InlineData("tvarchiv.meeres.held.s08e01b", 8, 1, "b", "")]
    [InlineData("Familie.Muster.S06E01a.Blaue.Ernte.Teil.1.GERMAN.AC3.720p.WEB.x265-w00t", 6, 1, "a", "Blaue Ernte Teil 1")]
    [InlineData("wdc-zeitreise.2005.s13e09.teil1-720p", 13, 9, "a", "")]
    [InlineData("wdc-zeitreise.2005.s13e09.teil2-720p", 13, 9, "b", "")]
    [InlineData("wdc-zeitreise.2005.s13e09.ukfilmfassung-720p", 13, 9, "", "ukfilmfassung")]
    [InlineData("s04e04.1 Der Tag danach", 4, 4, "", "Der Tag danach")]
    [InlineData("Gute.Chemie.S02E09.Der.Anruf.German.DL.AC3.5.1.1080p.Bluray.x264-iND", 2, 9, "", "Der Anruf")]
    [InlineData("Show.S01E05-720p", 1, 5, "", "")]
    public void Teile_werden_erkannt(string name, int season, int episode, string part, string title)
    {
        var i = EpisodeParser.Parse(name, $"Staffel {season}");
        Assert.Equal((season, episode, part, title), (i.Season!.Value, i.Episode!.Value, i.PartLetter, i.Title));
    }

    [Fact]
    public void Teil_steht_im_neuen_Namen()
    {
        var i = EpisodeParser.Parse("tvarchiv.meeres.held.s08e01b", "Staffel 8") with { Title = "Titel" };
        Assert.Equal("S08E01b - Titel", RenamePlanner.BuildName(RenameOptions.DefaultTemplate, i));
        Assert.Equal("8x01b - Titel", RenamePlanner.BuildName("{Staffel}x{E} - {Titel}", i));
    }

    [Fact]
    public void Teile_und_Fassungen_ergeben_verschiedene_Namen()
    {
        var root = NewRoot();
        var sb = Path.Combine(root, "SpongeBob", "Staffel 8");
        Touch(Path.Combine(sb, "tvarchiv.meeres.held.s08e01a.mkv"));
        Touch(Path.Combine(sb, "tvarchiv.meeres.held.s08e01a.nfo"), "<episodedetails><title>Teil eins</title></episodedetails>");
        Touch(Path.Combine(sb, "tvarchiv.meeres.held.s08e01b.mkv"));
        Touch(Path.Combine(sb, "tvarchiv.meeres.held.s08e01b.nfo"), "<episodedetails><title>Teil zwei</title></episodedetails>");

        var dw = Path.Combine(root, "Zeit Reise (2005)", "Staffel 14");
        foreach (var t in new[] { "das.lachen", "in.weiter.ferne", "vom.himmel.hoch" })
        {
            Touch(Path.Combine(dw, $"zeit.reise.2005.s14e00.{t}.german.dl.1080p.web.h264-wayne.mkv"));
            Touch(Path.Combine(dw, $"zeit.reise.2005.s14e00.{t}.german.dl.1080p.web.h264-wayne.nfo"), "<episodedetails><title>zeit.reise</title></episodedetails>");
        }

        var hl = Path.Combine(root, "Horvathslos", "Staffel 4");
        Touch(Path.Combine(hl, "s04e04 Alles live.mkv"));
        Touch(Path.Combine(hl, "s04e04 Alles live.nfo"), "<episodedetails><title>Reingelegt</title></episodedetails>");
        Touch(Path.Combine(hl, "s04e04.1 Der Tag danach.mkv"));
        Touch(Path.Combine(hl, "s04e04.1 Der Tag danach.nfo"), "<episodedetails><title>Reingelegt</title></episodedetails>");

        var items = RenamePlanner.Analyze([root], new RenameOptions());
        string Name(string file) => items.Single(i => Path.GetFileName(i.Source) == file).NewName;
        Assert.Equal("S08E01a - Teil eins", Name("tvarchiv.meeres.held.s08e01a.mkv"));
        Assert.Equal("S08E01b - Teil zwei", Name("tvarchiv.meeres.held.s08e01b.mkv"));
        Assert.Equal("S14E00 - das lachen", Name("zeit.reise.2005.s14e00.das.lachen.german.dl.1080p.web.h264-wayne.mkv"));
        Assert.Equal("S14E00 - in weiter ferne", Name("zeit.reise.2005.s14e00.in.weiter.ferne.german.dl.1080p.web.h264-wayne.mkv"));
        Assert.Equal("S04E04 - Alles live", Name("s04e04 Alles live.mkv"));
        Assert.Equal("S04E04 - Der Tag danach", Name("s04e04.1 Der Tag danach.mkv"));
        Assert.DoesNotContain(items, i => i.Status == RenameStatus.Conflict);
    }
}

public sealed class RenameJournalDeleteTests
{
    [Fact]
    public void Protokolle_loeschen_laesst_Dateien_und_Fremdes_in_Ruhe()
    {
        var root = Path.Combine(TestTemp.Root, "renj-" + Guid.NewGuid().ToString("N")[..8]);
        var dir = Path.Combine(root, "Insel", "Staffel 1");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Insel.S01E04.German.DL.720p.mkv"), "x");
        var local = Path.Combine(root, "_lokal");
        var opt = new RenameOptions { LocalJournalDir = local };
        var items = RenamePlanner.Analyze([dir], opt);
        foreach (var i in items) i.Selected = true;
        var r = RenamePlanner.Execute(items, opt);
        var foreign = Path.Combine(local, "fremd.jsonl");
        File.WriteAllText(foreign, "kein Protokoll");

        Assert.Equal(1, RenamePlanner.DeleteJournals([r.Journal!, foreign]));
        Assert.False(File.Exists(r.Journal));
        Assert.True(File.Exists(foreign));
        Assert.Empty(RenamePlanner.Journals([local]));
        Assert.True(File.Exists(Path.Combine(dir, "S01E04.mkv")));
    }
}
