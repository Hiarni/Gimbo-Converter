using System.Diagnostics;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

// Titel und Editionen beim Umbenennen, Ordnersuche mit Junctions und macOS-Begleitdateien.
public sealed class ZehnteFixTests
{
    [Fact]
    public void Dateisuche_laesst_sich_abbrechen_und_laesst_ausgeschlossene_Ordner_aus()
    {
        var root = TestTemp.Dir("suche-abbruch-");
        foreach (var dir in new[] { "Serie", ".gimbo", "#snapshot", "Ziel" })
        {
            Directory.CreateDirectory(Path.Combine(root, dir));
            File.WriteAllText(Path.Combine(root, dir, "Folge.mkv"), "x");
        }
        var files = Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], ExcludeDir = Path.Combine(root, "Ziel") }).Files;
        Assert.Equal([Path.Combine(root, "Serie", "Folge.mkv")], files);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], Cancel = cts.Token }));
    }

    [Theory]
    [InlineData("S01E01 - Pilot (German)", "Pilot")]
    [InlineData("S01E01 - Titel German 2019 1080p", "Titel")]
    [InlineData("S01E01 - Deutsch für Anfänger", "Deutsch für Anfänger")]
    [InlineData("S01E05 - Caught in the Web", "Caught in the Web")]
    [InlineData("S01E01 - Johnny English (2003)", "Johnny English (2003)")]
    public void Episodentitel_mit_Sprach_und_Klammerangaben(string name, string title)
    {
        Assert.Equal(title, EpisodeParser.Parse(name, "Staffel 1").Title);
    }

    [Theory]
    [InlineData("Film Extended Cut (2010)", "Film")]
    [InlineData("Der Herr der Ringe Extended Edition (2001)", "Der Herr der Ringe")]
    [InlineData("Film Uncut 2010", "Film")]
    [InlineData("The Extended Family (2015)", "The Extended Family")]
    [InlineData("Hybrid.2007.1080p.BluRay.x264-GRP", "Hybrid")]
    [InlineData("Hybrid (2007)", "Hybrid")]
    [InlineData("Cam.2018.1080p.WEB-GRP", "Cam")]
    [InlineData("TS.2019.1080p.WEB-GRP", "TS")]
    [InlineData("The Hybrid (2014)", "The Hybrid")]
    [InlineData("The.Hybrid.2014.1080p.WEB-GRP", "The Hybrid")]
    public void Editionen_bleiben_ausserhalb_des_Filmtitels(string name, string title)
    {
        Assert.Equal(title, EpisodeParser.ParseMovie(name).Title);
    }

    [Theory]
    [InlineData("Film.2019.Hindi.1080p.WEB-DL.x264-GRP")]
    [InlineData("Film.2019.KORSUB.HDRip")]
    [InlineData("Film.2010.PAL.DVDR-GRP")]
    [InlineData("Film.2012.TURKISH.1080p.WEB")]
    [InlineData("Film.2006.DOKU.GERMAN.1080p.WEB")]
    [InlineData("Film.2006.REPACK2.1080p.BluRay")]
    [InlineData("Film.2006.RERIP.720p")]
    [InlineData("Film.2006.LD.GERMAN.720p")]
    [InlineData("Film.2006.NETFLIX.1080p")]
    [InlineData("Film.2006.ANiME.1080p")]
    [InlineData("Film.2006.HDR10P.2160p")]
    public void Sprach_und_Szenewoerter_sind_keine_Fassung(string name)
    {
        var i = EpisodeParser.ParseMovie(name);
        Assert.Equal(("Film", ""), (i.Title, i.Edition));
    }

    [Theory]
    [InlineData("Universum.S01E01.Der.Amazonas.DOKU.GERMAN.1080p", "Der Amazonas")]
    [InlineData("Show.S01E01.Pilot.FiNAL.GERMAN.720p", "Pilot")]
    [InlineData("Show.S01E01.Pilot.REPACK2.720p", "Pilot")]
    [InlineData("Show.S01E01.Pilot.GERMAN.DisneyPlus.1080p", "Pilot")]
    [InlineData("Show.S01E01.The.Final.Battle.1080p", "The Final Battle")]
    [InlineData("Mr. Robot - S01E01 - eps1.0_hellofriend.mov", "eps1.0 hellofriend.mov")]
    [InlineData("Show - S01E02 - A.I", "A.I")]
    [InlineData("Breaking Bad - S05E07 - ...And the Bag's in the River", "...And the Bag's in the River")]
    [InlineData("Show.S01E01.Mr.Robot.720p", "Mr Robot")]
    [InlineData("The Office S01E01.Diversity.Day", "Diversity Day")]
    [InlineData("Show - S01E01 - Pilot.FRENCH", "Pilot")]
    [InlineData("Show - S01E05 - SKY HIGH", "SKY HIGH")]
    [InlineData("Show - S01E05 - Final Battle", "Final Battle")]
    [InlineData("Show - S01E01 - Der.Anfang", "Der Anfang")]
    [InlineData("Show - S01E01 - Mr.Robot", "Mr.Robot")]
    [InlineData("Show - S02E05 - Amazon.com", "Amazon.com")]
    [InlineData("Show - S01E01 - Die.Reise.zu.den.Sternen", "Die Reise zu den Sternen")]
    [InlineData("Show - S02E03 - The.End.of.It", "The End of It")]
    [InlineData("Show - S01E01 - S.H.I.E.L.D", "S.H.I.E.L.D")]
    [InlineData("Show - S02E05 - Mrs.Doubtfire", "Mrs.Doubtfire")]
    public void Folgentitel_ohne_Szene_Kennungen_und_mit_ihren_Punkten(string name, string title) =>
        Assert.Equal(title, EpisodeParser.Parse(name, null).Title);

    [Fact]
    public void Serienname_aus_Grossbuchstaben_bleibt() =>
        Assert.Equal("FINAL SPACE", EpisodeParser.SeriesFromName("FINAL.SPACE.S01E01.720p").Series);

    [Theory]
    [InlineData("Blade Runner (1982) {edition-Final Cut}", "Blade Runner", "Final Cut")]
    [InlineData("Alien (1979) {edition-Director's Cut}", "Alien", "Director's Cut")]
    [InlineData("Movie (2010) {edition-Extended}", "Movie", "Extended")]
    [InlineData("Movie (2010) {edition-Ultimate Fan Cut} {imdb-tt1234567}", "Movie", "Ultimate Fan Cut")]
    [InlineData("Movie (2010) {imdb-tt1234567}", "Movie", "")]
    [InlineData("Blade Runner (1982) - Theatrical Cut", "Blade Runner", "Theatrical Cut")]
    [InlineData("Das Boot (1981) - Kinofassung", "Das Boot", "Kinofassung")]
    [InlineData("Movie (2010) - Final Version", "Movie", "Final Version")]
    [InlineData("Watchmen (2009) {edition-Ultimate Cut}", "Watchmen", "Ultimate Cut")]
    [InlineData("Watchmen.2009.Ultimate.Cut.1080p", "Watchmen", "Ultimate Cut")]
    [InlineData("Movie (2010) {edition-Theatrical}", "Movie", "Theatrical")]
    [InlineData("Movie (2010) {edition-Extended Edition}", "Movie", "Extended Edition")]
    [InlineData("Movie (2010) {edition-directors cut}", "Movie", "Director's Cut")]
    public void Plex_Fassung_und_Kinofassung_bleiben_wie_benannt(string name, string title, string edition)
    {
        var i = EpisodeParser.ParseMovie(name);
        Assert.Equal((title, edition), (i.Title, i.Edition));
    }

    [SkippableFact]
    public void Suche_betritt_keine_Junctions_und_ueberspringt_macOS_Begleitdateien()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Junctions nur unter Windows.");
        var root = TestTemp.Dir("junction-");
        Directory.CreateDirectory(Path.Combine(root, "a"));
        File.WriteAllText(Path.Combine(root, "a", "Film.mkv"), "x");
        File.WriteAllText(Path.Combine(root, "a", "._Film.mkv"), "x");
        // Eine zweite Platte als Unterordner (Link nach außerhalb) wird weiter durchsucht.
        var outside = TestTemp.Dir("junction-aussen-");
        File.WriteAllText(Path.Combine(outside, "Serie.mkv"), "x");
        var link = Path.Combine(root, "a", "Schleife");
        var disk = Path.Combine(root, "Platte2");
        Junction(link, root);
        Junction(disk, outside);
        try
        {
            Assert.True(Directory.Exists(link));
            var files = Scanner.Find(root, new ScanFilter { Extensions = [".mkv"] }).Files.Order(StringComparer.Ordinal).ToList();
            Assert.Equal([Path.Combine(root, "Platte2", "Serie.mkv"), Path.Combine(root, "a", "Film.mkv")], files);
        }
        finally
        {
            Directory.Delete(link);
            Directory.Delete(disk);
        }
    }

    [Fact]
    public void Film_nimmt_keinen_Titel_aus_einem_allgemeinen_Ordner()
    {
        var root = TestTemp.Dir("film-ordner-");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Neu 2024")).FullName, "Oppenheimer.mkv"), "x");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Nordwind 1988")).FullName, "Nordwind.mkv"), "x");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "It 2017")).FullName, "It.mkv"), "x");
        var opt = new RenameOptions { UseNfo = false, Kind = RenameKind.Movies, LocalJournalDir = Path.Combine(root, "_lokal") };
        var items = RenamePlanner.Analyze([root], opt);
        Assert.Equal(("Oppenheimer", ""), items.Single(i => i.Source.EndsWith("Oppenheimer.mkv")).Info is var a ? (a.Title, a.Year) : default);
        Assert.Equal(("Nordwind", "1988"), items.Single(i => i.Source.EndsWith("Nordwind.mkv")).Info is var b ? (b.Title, b.Year) : default);
        Assert.Equal(("It", "2017"), items.Single(i => i.Source.EndsWith("\\It.mkv")).Info is var c ? (c.Title, c.Year) : default);
    }

    [Theory]
    [InlineData("Neuzugänge (2024)", "Oppenheimer.mkv", RenameStatus.Check)]
    [InlineData("Der Pate (1972)", "The.Godfather.1972.1080p.mkv", RenameStatus.Ready)]
    [InlineData("Der Pate (1972)", "Der Pate.mkv", RenameStatus.Ready)]
    public void Titel_aus_einem_Ordner_mit_Jahr_ist_nur_sicher_wenn_die_Datei_dazu_passt(string folder, string file, RenameStatus status)
    {
        var root = TestTemp.Dir("film-ablage-");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, folder)).FullName, file), "x");
        var opt = new RenameOptions { UseNfo = false, Kind = RenameKind.Movies, LocalJournalDir = Path.Combine(root, "_lokal") };
        var item = Assert.Single(RenamePlanner.Analyze([root], opt));
        RenamePlanner.Render([item], RenameOptions.DefaultMovieTemplate, initial: true);
        Assert.Equal(status, item.Status);
    }

    [Fact]
    public void Umbenennen_im_Zielordner_warnt_solange_die_Quelle_noch_so_heisst()
    {
        var root = TestTemp.Dir("ziel-umbenennen-");
        var (source, target) = (Path.Combine(root, "Serien"), Path.Combine(root, "Ziel"));
        foreach (var dir in new[] { source, target }) Directory.CreateDirectory(Path.Combine(dir, "Show", "Staffel 1"));
        File.WriteAllText(Path.Combine(source, "Show", "Staffel 1", "Show.S01E01.Pilot.mp4"), "x");
        File.WriteAllText(Path.Combine(target, "Show", "Staffel 1", "Show.S01E01.Pilot.mkv"), "x");
        File.WriteAllText(Path.Combine(target, "Show", "Staffel 1", "Show.S01E02.Zwei.mkv"), "x");
        var opt = new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Libraries = [new RenameLibrary(source, target)] };
        var items = RenamePlanner.Analyze([target], opt);
        Assert.Contains(items.Single(i => i.Info.Episode == 1).AnalysisNotes, n => n.Contains("neu kodiert"));
        Assert.DoesNotContain(items.Single(i => i.Info.Episode == 2).AnalysisNotes, n => n.Contains("neu kodiert"));
        Assert.DoesNotContain(Assert.Single(RenamePlanner.Analyze([source], opt)).AnalysisNotes, n => n.Contains("neu kodiert"));
    }

    [Fact]
    public void Von_Hand_benannte_Datei_ohne_erkannte_Folge_behaelt_den_Namen()
    {
        var root = TestTemp.Dir("von-hand-");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Show", "Extras")).FullName, "Making-of.mkv"), "x");
        var item = Assert.Single(RenamePlanner.Analyze([root], new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal") }));
        RenamePlanner.Render([item], "{S}", initial: true);
        Assert.Equal(RenameStatus.Unknown, item.Status);
        item.NewName = "Show - Hinter den Kulissen";
        item.Edited = true;
        RenamePlanner.Render([item], "{S}", initial: false);
        Assert.Equal(("Show - Hinter den Kulissen", RenameStatus.Ready), (item.NewName, item.Status));
        Assert.True(item.CanRename);
    }

    [Fact]
    public void Begleitdateien_in_einem_grossen_flachen_Ordner_sind_schnell_gefunden()
    {
        var root = TestTemp.Dir("flach-");
        var videos = Enumerable.Range(1, 3000).Select(i => Path.Combine(root, $"Film {i:0000}.mkv")).ToList();
        foreach (var v in videos)
        {
            File.WriteAllText(v, "");
            File.WriteAllText(Path.ChangeExtension(v, ".nfo"), "");
            File.WriteAllText(Path.ChangeExtension(v, ".de.srt"), "");
        }
        File.WriteAllText(Path.Combine(root, "Film 0001-extra.mkv"), "");
        File.WriteAllText(Path.Combine(root, "Film 0001-extra.nfo"), "");
        var folders = new RenamePlanner.FolderFiles();
        folders.Named(root, "x");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.All(videos, v => Assert.Equal(2, RenamePlanner.Companions(v, folders).Count));
        Assert.True(sw.ElapsedMilliseconds < 1000, sw.Elapsed.ToString());
    }

    [SkippableFact]
    public void Quelle_unter_anderem_Pfad_als_im_Profil_wird_gemeldet()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Junctions nur unter Windows.");
        var root = TestTemp.Dir("anderer-pfad-");
        var source = Path.Combine(root, "Serien");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(source, "Show", "Staffel 1")).FullName, "Show.S01E01.Pilot.German.1080p.mkv"), "x");
        var alias = Path.Combine(root, "Laufwerk");
        Junction(alias, source);
        try
        {
            var opt = new RenameOptions
            {
                UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Libraries = [new RenameLibrary(source, Path.Combine(root, "Ziel"))],
            };
            var item = Assert.Single(RenamePlanner.Analyze([Path.Combine(alias, "Show")], opt));
            Assert.Null(item.Library);
            Assert.Contains(item.AnalysisNotes, n => n.Contains(source));
            Assert.Empty(Assert.Single(RenamePlanner.Analyze([Path.Combine(source, "Show")], opt)).AnalysisNotes);
        }
        finally
        {
            Directory.Delete(alias);
        }
    }

    [SkippableFact]
    public void Ordner_ueber_dem_Profil_unter_anderem_Pfad_wird_gemeldet()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Junctions nur unter Windows.");
        var root = TestTemp.Dir("anderer-pfad-oben-");
        var data = Path.Combine(root, "Daten");
        var source = Path.Combine(data, "Serien");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(source, "Show", "Staffel 1")).FullName, "Show.S01E01.Pilot.German.1080p.mkv"), "x");
        // Z:\ statt \\nas\daten gewählt, das Profil zeigt auf \\nas\daten\Serien.
        var alias = Path.Combine(root, "Z");
        Junction(alias, data);
        try
        {
            var opt = new RenameOptions
            {
                UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Libraries = [new RenameLibrary(source, Path.Combine(root, "Ziel"))],
            };
            var item = Assert.Single(RenamePlanner.Analyze([alias], opt));
            Assert.Null(item.Library);
            Assert.Contains(item.AnalysisNotes, n => n.Contains(source));
        }
        finally
        {
            Directory.Delete(alias);
        }
    }

    private static void Junction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.WaitForExit();
    }
}
