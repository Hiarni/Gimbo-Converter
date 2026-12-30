using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

// Umbenennen: Serienfolgen im Modus Filme, verlorene Fassungen, Teile, Jahr zuerst, flache Ordner,
// Samples, Gedankenstriche, Doppelfolgen mit &/+, Begleitdateien, fehlende Folgen gemischter Ordner.
public sealed class UmbenennenRunde4Tests
{
    private static string NewDir()
    {
        var d = Path.Combine(TestTemp.Root, "fk-ren4-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static string Touch(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static RenameOptions Opt(RenameKind k, string root, string? template = null) =>
        new() { Kind = k, Template = template ?? RenameOptions.DefaultFor(k), LocalJournalDir = Path.Combine(root, "_log") };

    [Fact]
    public void Serienfolgen_im_Modus_Filme_werden_nie_umbenannt()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Agent from Above", "Staffel 1", "S01E01 - Der Sünder.mkv"));
        Touch(Path.Combine(root, "Agent from Above", "Staffel 1", "S01E02 - Die Falle.mkv"));
        Touch(Path.Combine(root, "Serie (2019)", "S01E01 - Pilot.mkv"));
        Touch(Path.Combine(root, "Show (2020)", "Show.1x03.Titel.mkv"));
        Touch(Path.Combine(root, "Staffelordner", "Staffel 2", "01 - Anfang.mkv"));
        Touch(Path.Combine(root, "Mit nfo (2021)", "folge.mkv"));
        Touch(Path.Combine(root, "Mit nfo (2021)", "folge.nfo"), "<episodedetails><title>Eins</title></episodedetails>");
        Touch(Path.Combine(root, "Echter Film (2001)", "echter.film.2001.mkv"));

        var items = RenamePlanner.Analyze([root], Opt(RenameKind.Movies, root));
        foreach (var it in items.Where(i => i.OldName != "echter.film.2001"))
        {
            Assert.Equal(RenameStatus.Unknown, it.Status);
            Assert.Equal(it.OldName, it.NewName);
            Assert.True(it.OtherKind);
            Assert.Contains(it.Notes, n => n.Contains("Serienfolge") || n.Contains("TV episode"));
        }
        Assert.Equal("Echter Film (2001)", items.Single(i => i.OldName == "echter.film.2001").NewName);
        Assert.Equal(RenameKind.Series, RenamePlanner.SuggestedKind(items, RenameKind.Movies));

        var res = RenamePlanner.Execute(items.Where(i => i.Status != RenameStatus.Ready).Select(i => { i.Selected = true; return i; }).ToList(), Opt(RenameKind.Movies, root));
        Assert.Equal(0, res.Renamed);
        Assert.True(File.Exists(Path.Combine(root, "Serie (2019)", "S01E01 - Pilot.mkv")));
    }

    [Fact]
    public void Gescheiterter_Lauf_hinterlaesst_kein_Protokoll_fuer_Rueckgaengig()
    {
        var root = NewDir();
        var opt = Opt(RenameKind.Series, root);
        Touch(Path.Combine(root, "Serie", "Staffel 1", "S01E01.Pilot.mkv"));
        Assert.Equal(1, RenamePlanner.Execute(RenamePlanner.Analyze([Path.Combine(root, "Serie")], opt), opt).Renamed);
        var good = Assert.Single(RenamePlanner.Journals([opt.LocalJournalDir]));

        Touch(Path.Combine(root, "Serie", "Staffel 1", "S01E02.Zwei.mkv"));
        var items = RenamePlanner.Analyze([Path.Combine(root, "Serie")], opt).Where(i => i.Selected).ToList();
        Touch(Path.Combine(root, "Serie", "Staffel 1", Assert.Single(items).NewName + ".mkv"));
        var res = RenamePlanner.Execute(items, opt);
        Assert.Equal((0, 1), (res.Renamed, res.Failed));
        Assert.Null(res.Journal);
        Assert.Equal(good.File, Assert.Single(RenamePlanner.Journals([opt.LocalJournalDir])).File);
    }

    [Fact]
    public void Schon_richtig_benannte_Begleitdatei_bleibt_nicht_liegen()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Serie", "Staffel 1", "S01E01.Pilot.mkv"));
        Touch(Path.Combine(root, "Serie", "Staffel 1", "S01E01 - Pilot.de.srt"));
        var item = Assert.Single(RenamePlanner.Analyze([Path.Combine(root, "Serie")], Opt(RenameKind.Series, root)));
        Assert.Equal("S01E01 - Pilot", item.NewName);
        Assert.DoesNotContain(item.Notes, n => n.Contains("Begleitdatei") || n.Contains("companion"));
    }

    [SkippableFact]
    public void Ordner_mit_Punkt_am_Ende_werden_gezaehlt_statt_still_ausgelassen()
    {
        Skip.IfNot(OperatingSystem.IsWindows());
        var root = NewDir();
        var real = @"\\?\" + Path.Combine(root, "Show.");
        Directory.CreateDirectory(real);
        File.WriteAllText(real + @"\S01E01.mkv", "x");
        try
        {
            var opt = Opt(RenameKind.Series, root);
            Assert.Empty(RenamePlanner.Analyze([root], opt));
            Assert.Equal(1, opt.OddNames);
        }
        finally { Directory.Delete(real, true); }
    }

    [Theory]
    [InlineData("Digger.2026.GERMAN.DL.2160p.WEB.H265-MGE/digger.2026.german.dl.2160p.web.h265-mge.mkv")]
    [InlineData("Digger.2026.GERMAN.DL.2160p.WEB.H265-MGE/mge-digger.mkv")]
    [InlineData("Digger (2026)/Digger.mkv")]
    public void Ein_Film_mit_Sample_im_Modus_Serien_ergibt_den_Hinweis_auf_Filme(string film)
    {
        var root = NewDir();
        var file = Path.Combine(root, film.Replace('/', Path.DirectorySeparatorChar));
        Touch(file);
        Touch(Path.Combine(Path.GetDirectoryName(file)!, "Sample", "digger-sample.mkv"));
        var items = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root));
        Assert.Equal(2, items.Count);
        Assert.Equal(RenameKind.Movies, RenamePlanner.SuggestedKind(items, RenameKind.Series));
    }

    [Fact]
    public void Folge_mit_Sample_im_Modus_Filme_ergibt_den_Hinweis_auf_Serien()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Show.S01E01.German.1080p-GRP", "show.s01e01.german.1080p-grp.mkv"));
        Touch(Path.Combine(root, "Show.S01E01.German.1080p-GRP", "Sample", "grp-sample.mkv"));
        var items = RenamePlanner.Analyze([root], Opt(RenameKind.Movies, root));
        Assert.Equal(RenameKind.Series, RenamePlanner.SuggestedKind(items, RenameKind.Movies));
    }

    [Fact]
    public void Unerkannte_Dateien_einer_Serie_mit_Jahr_ergeben_keinen_Hinweis_auf_Filme()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Serie (2019)", "Staffel 1", "Making-of.mkv"));
        Touch(Path.Combine(root, "Serie (2019)", "Pilot.mkv"));
        Touch(Path.Combine(root, "Serie (2019)", "Finale.mkv"));
        Touch(Path.Combine(root, "Serie (2020)", "tvshow.nfo"), "<tvshow><title>Serie</title></tvshow>");
        Touch(Path.Combine(root, "Serie (2020)", "Pilot.mkv"));
        Assert.Null(RenamePlanner.SuggestedKind(RenamePlanner.Analyze([root], Opt(RenameKind.Series, root)), RenameKind.Series));
    }

    [Fact]
    public void Filme_im_Modus_Serien_ergeben_den_Hinweis_auf_Filme()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Filme", "1917 (2019)", "1917.2019.German.DL.1080p.mkv"));
        Touch(Path.Combine(root, "Filme", "Sammlung", "Apollo 13 (1995).mkv"));
        Touch(Path.Combine(root, "Filme", "Sammlung", "Se7en (1995).mkv"));
        Touch(Path.Combine(root, "Filme", "10x10 (2018)", "10x10 (2018).mkv"));
        var items = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root));
        Assert.Equal(RenameKind.Movies, RenamePlanner.SuggestedKind(items, RenameKind.Series));

        // "10x10 (2018)" ist kein sicheres S10E10, und "2018" ist kein Folgentitel.
        var tenByTen = items.Single(i => i.OldName == "10x10 (2018)");
        Assert.Equal(RenameStatus.Check, tenByTen.Status);
        Assert.Equal("S10E10", tenByTen.NewName);
        Assert.Equal("", EpisodeParser.EpisodeMarker("10x10 (2018)"));
        Assert.Equal("1x02", EpisodeParser.EpisodeMarker("Zeit Reise (2005) - 1x02 - Das Ende"));
    }

    [Theory]
    [InlineData("Avatar (2009) - 3D", "Avatar", "3D")]
    [InlineData("Der Herr der Ringe - Die Gefährten (2001) - Langfassung", "Der Herr der Ringe - Die Gefährten", "Langfassung")]
    [InlineData("Kill Bill (2003) - Vol. 1", "Kill Bill", "Vol. 1")]
    [InlineData("Snatch (2000) - Open Matte", "Snatch", "Open Matte")]
    [InlineData("The Thing (1982) 4K Remaster", "The Thing", "4K Remaster")]
    [InlineData("Film (2001) - Director’s Cut", "Film", "Director's Cut")]
    [InlineData("Film (2010) - Extended Collector's Edition", "Film", "Extended Collector's Edition")]
    [InlineData("Film (2020) - Unrated Extended", "Film", "Unrated Extended")]
    [InlineData("Film (2010) - Remastered - German", "Film", "Remastered")]
    [InlineData("Film (2001) - Teil 2", "Film", "Teil 2")]
    [InlineData("Film (2005) [Extended]", "Film", "Extended")]
    [InlineData("[GRP] Film (2005) [1080p]", "Film", "")]
    [InlineData("Film 2001 German DL 1080p", "Film", "")]
    [InlineData("Film.2001.German.DL.AC3.5.1.1080p.BluRay.x264-GRP", "Film", "")]
    [InlineData("Film.2001.LIMITED.German.1080p", "Film", "")]
    [InlineData("Kill.Bill.2003.Vol.1.German.1080p", "Kill Bill", "Vol 1")]
    [InlineData("Snatch.2000.Open.Matte.1080p.BluRay", "Snatch", "Open Matte")]
    [InlineData("Film.2001.German.Extended.DL.1080p", "Film", "Extended")]
    [InlineData("Inception (2010) {imdb-tt1375666}", "Inception", "")]
    public void Fassungen_nach_dem_Jahr_bleiben_erhalten(string name, string title, string edition)
    {
        var i = EpisodeParser.ParseMovie(name);
        Assert.Equal((title, edition), (i.Title, i.Edition));
        // Rundlauf: der neue Name wird wieder genauso gelesen.
        var built = RenamePlanner.BuildName(RenameOptions.DefaultMovieTemplate, i);
        Assert.Equal(built, RenamePlanner.BuildName(RenameOptions.DefaultMovieTemplate, EpisodeParser.ParseMovie(built)));
    }

    [Fact]
    public void Part_und_Teil_sind_kein_CD()
    {
        var hp = EpisodeParser.ParseMovie("Harry.Potter.and.the.Deathly.Hallows.Part1.2010.1080p");
        Assert.Null(hp.Part);
        Assert.Equal("Harry Potter and the Deathly Hallows Part 1 (2010)", RenamePlanner.BuildName(RenameOptions.DefaultMovieTemplate, hp));
        Assert.Equal("Film (1999) - Part 1", RenamePlanner.BuildName(RenameOptions.DefaultMovieTemplate, EpisodeParser.ParseMovie("Film (1999) pt1")));
        Assert.Equal(2, EpisodeParser.ParseMovie("Film E (1972) CD2").Part);
        Assert.Equal(1, EpisodeParser.ParseMovie("Film.E.1972.German.disc1").Part);
    }

    [Theory]
    [InlineData("2020 - Wonder Woman 1984", "Wonder Woman 1984", "2020", "", null)]
    [InlineData("1981 - Das Boot - Director's Cut", "Das Boot", "1981", "Director's Cut", null)]
    [InlineData("1972 - Film E - CD1", "Film E", "1972", "", 1)]
    [InlineData("2019 - 1917", "1917", "2019", "", null)]
    [InlineData("2001 - Odyssee im Weltraum (1968)", "2001 - Odyssee im Weltraum", "1968", "", null)]
    public void Jahr_zuerst_wird_wieder_gelesen(string name, string title, string year, string edition, int? part)
    {
        var i = EpisodeParser.ParseMovie(name);
        Assert.Equal((title, year, edition, part), (i.Title, i.Year, i.Edition, i.Part));
        if (year != "1968") Assert.Equal(name, RenamePlanner.BuildName("{Jahr} - {Titel} - {Edition}", i));
    }

    [Fact]
    public void Serie_mit_Jahr_im_Ordner_doppelt_das_Jahr_nicht()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Doctor Who (2005)", "Staffel 1", "Doctor.Who.2005.S01E01.Rose.German.mkv"));
        var withYear = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root, "{Serie} ({Jahr}) - S{S}E{E} - {Titel}")).Single();
        Assert.Equal("Doctor Who (2005) - S01E01 - Rose", withYear.NewName);
        var series = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root, "{Serie} - S{S}E{E} - {Titel}")).Single();
        Assert.Equal("Doctor Who (2005) - S01E01 - Rose", series.NewName);
    }

    [Fact]
    public void Kennungen_im_Serienordner_kommen_nicht_in_den_Namen()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Doctor Who (2005) [tvdbid-78804]", "Staffel 1", "Doctor.Who.2005.S01E01.Rose.German.mkv"));
        var item = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root, "{Serie} ({Jahr}) - S{S}E{E} - {Titel}")).Single();
        Assert.Equal("Doctor Who (2005) - S01E01 - Rose", item.NewName);
    }

    [Fact]
    public void Staffelordner_mit_Zusatz_und_Staffelpaket_ergeben_den_Seriennamen()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Breaking Bad", "Season 1 [Bluray]", "S01E01 - Pilot.mkv"));
        Touch(Path.Combine(root, "Dark.S01.1080p.BluRay-GRP", "Dark.S01E01.Geheimnisse.1080p.BluRay-GRP.mkv"));
        var items = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root, "{Serie} - S{S}E{E} - {Titel}"));
        Assert.Contains(items, i => i.NewName == "Breaking Bad - S01E01 - Pilot");
        Assert.Contains(items, i => i.NewName == "Dark - S01E01 - Geheimnisse");
    }

    [Fact]
    public void Staffelpaket_mit_Series_ergibt_den_Seriennamen()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Sherlock.Series.1.1080p.BluRay.x264-GRP", "Sherlock.S01E01.A.Study.in.Pink.1080p.BluRay.x264-GRP.mkv"));
        var items = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root, "{Serie} - S{S}E{E} - {Titel}"));
        Assert.Equal("Sherlock - S01E01 - A Study in Pink", Assert.Single(items).NewName);
    }

    [Fact]
    public void Mehrere_Serien_flach_im_Ordner()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Downloads", "Breaking.Bad.S01E01.Pilot.German.DL.1080p.mkv"));
        Touch(Path.Combine(root, "Downloads", "Dark.S01E01.Geheimnisse.German.1080p.mkv"));
        var std = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root));
        Assert.All(std, i => Assert.Equal(RenameStatus.Check, i.Status));
        Assert.All(std, i => Assert.True(i.MixedSeries));

        var named = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root, "{Serie} - S{S}E{E} - {Titel}"));
        Assert.Equal(["Breaking Bad - S01E01 - Pilot", "Dark - S01E01 - Geheimnisse"], named.Select(i => i.NewName).Order().ToArray());

        // Eine Serie im eigenen Ordner bleibt beim Ordnernamen und sicher.
        var own = NewDir();
        Touch(Path.Combine(own, "Show A", "Show.A.S01E01.Pilot.mkv"));
        Touch(Path.Combine(own, "Show A", "S01E02 - Zwei.mkv"));
        var items = RenamePlanner.Analyze([own], Opt(RenameKind.Series, own, "{Serie} - S{S}E{E} - {Titel}"));
        Assert.All(items, i => Assert.Equal(RenameStatus.Ready, i.Status));
        Assert.Contains(items, i => i.NewName == "Show A - S01E01 - Pilot");
    }

    [Fact]
    public void Samples_im_Modus_Serien_werden_nicht_umbenannt()
    {
        var root = NewDir();
        var dir = Path.Combine(root, "Show", "Staffel 1");
        Touch(Path.Combine(dir, "Show.S01E01.Pilot.German.mkv"), "video");
        Touch(Path.Combine(dir, "Show.S01E01.Pilot.German-sample.mkv"), "sample");
        Touch(Path.Combine(dir, "Sample", "show.s01e02.sample.mkv"), "sample2");
        Touch(Path.Combine(dir, "S01E03 - Trailer Park.mkv"), "folge3");
        var items = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root)).ToDictionary(i => i.OldName);
        Assert.Equal(RenameStatus.Ready, items["Show.S01E01.Pilot.German"].Status);
        Assert.Equal(RenameStatus.Unknown, items["Show.S01E01.Pilot.German-sample"].Status);
        Assert.Equal(RenameStatus.Unknown, items["show.s01e02.sample"].Status);
        Assert.Equal(RenameStatus.Unchanged, items["S01E03 - Trailer Park"].Status);
    }

    [Theory]
    [InlineData("S01E04 – Titel", 4, null, "Titel")]
    [InlineData("Show S01E01 — Titel", 1, null, "Titel")]
    [InlineData("S01E02 & E03 - Titel", 2, 3, "Titel")]
    [InlineData("S01E01+E02 - Titel", 1, 2, "Titel")]
    [InlineData("Staffel 1 Folge 3", 3, null, "")]
    public void Gedankenstrich_und_Verbinder(string name, int episode, int? end, string title)
    {
        var i = EpisodeParser.Parse(name, null);
        Assert.Equal((1, episode, end, title), (i.Season!.Value, i.Episode!.Value, i.EpisodeEnd, i.Title));
        Assert.True(DuplicateNames.Episode(name).Found);
    }

    [Fact]
    public void Ungueltiger_nfo_Titel_hinterlaesst_keinen_Strich()
    {
        Assert.Equal("S01E07", RenamePlanner.BuildName(RenameOptions.DefaultTemplate, new EpisodeInfo { Season = 1, Episode = 7, Title = "?" }));
        Assert.Equal("S01E08 - Ende", RenamePlanner.BuildName(RenameOptions.DefaultTemplate, new EpisodeInfo { Season = 1, Episode = 8, Title = "Ende —" }));
    }

    [Fact]
    public void Ordner_Fassung_und_abweichendes_Jahr()
    {
        var root = NewDir();
        Touch(Path.Combine(root, "Filme", "Avatar (2009) [Extended]", "Avatar.mkv"));
        Touch(Path.Combine(root, "Filme", "Der Pate II (1974)", "Der.Pate.1972.German.mkv"));
        var items = RenamePlanner.Analyze([root], Opt(RenameKind.Movies, root)).ToDictionary(i => i.OldName);
        Assert.Equal("Avatar (2009) - Extended", items["Avatar"].NewName);
        Assert.Equal(RenameStatus.Check, items["Der.Pate.1972.German"].Status);
        Assert.Contains(items["Der.Pate.1972.German"].Notes, n => n.Contains("1974"));
    }

    [Fact]
    public void Kodi_Bilder_und_Tonspuren_wandern_mit()
    {
        var root = NewDir();
        var b = Path.Combine(root, "Filme", "Film (2001)", "Film.2001.German.DL.1080p");
        Touch(b + ".mkv", "video");
        string[] extra = ["-banner.jpg", "-clearlogo.png", "-clearart.png", "-discart.png", "-landscape.jpg", "-keyart.jpg", ".de.mka", ".mks", ".edl"];
        foreach (var s in extra) Touch(b + s, s);
        var opt = Opt(RenameKind.Movies, root);
        var items = RenamePlanner.Analyze([root], opt);
        var res = RenamePlanner.Execute(items, opt);
        Assert.Equal(1, res.Renamed);
        foreach (var s in extra) Assert.True(File.Exists(Path.Combine(root, "Filme", "Film (2001)", "Film (2001)" + s)), s);
        Assert.Equal("-clearlogo.png", RenamePlanner.OrphanSuffix("Alt.S01E01-clearlogo.png"));
        Assert.Equal(".de.mka", RenamePlanner.OrphanSuffix("Alt.S01E01.de.mka"));
    }

    [Fact]
    public void Belegter_Zielname_einer_Begleitdatei_ist_ein_Konflikt()
    {
        var root = NewDir();
        var dir = Path.Combine(root, "Show", "Staffel 1");
        Touch(Path.Combine(dir, "Show.S01E01.Pilot.German.mkv"), "v");
        Touch(Path.Combine(dir, "Show.S01E01.Pilot.German.de.srt"), "eigene");
        Touch(Path.Combine(dir, "S01E01 - Pilot.de.srt"), "fremde");
        var item = RenamePlanner.Analyze([root], Opt(RenameKind.Series, root)).Single();
        Assert.Equal(RenameStatus.Conflict, item.Status);
        Assert.False(item.Selected);
        Assert.Equal("fremde", File.ReadAllText(Path.Combine(dir, "S01E01 - Pilot.de.srt")));
    }

    [Fact]
    public void Rueckgaengig_verschiebt_nichts_ausserhalb_und_uebersteht_kaputte_Zeilen()
    {
        var root = NewDir();
        var dir = Path.Combine(root, "Show", "Staffel 1");
        Touch(Path.Combine(dir, "Show.S01E01.Pilot.German.mkv"), "v1");
        Touch(Path.Combine(dir, "Show.S01E02.Zwei.German.mkv"), "v2");
        var opt = Opt(RenameKind.Series, root);
        var res = RenamePlanner.Execute(RenamePlanner.Analyze([root], opt), opt);
        Assert.Equal(2, res.Renamed);
        var journal = res.Journal!;
        Assert.NotEmpty(RenamePlanner.Journals([Path.GetDirectoryName(journal)]));

        // Fremd eingefügte Zeilen: Ziel außerhalb des Laufs, Ordnerwechsel, abgeschnittene Zeile.
        var outside = NewDir();
        var victim = Touch(Path.Combine(outside, "wichtig.txt"), "nicht anfassen");
        var lines = File.ReadAllLines(journal).ToList();
        lines.Add(System.Text.Json.JsonSerializer.Serialize(new FileMove(Path.Combine(outside, "weg.txt"), victim)));
        lines.Add(System.Text.Json.JsonSerializer.Serialize(new FileMove(Path.Combine(outside, "x.mkv"), Path.Combine(dir, "S01E01 - Pilot.mkv"))));
        lines.Add("{\"From\":\"C:\\\\abgeschn");
        File.WriteAllLines(journal, lines);

        var u = RenamePlanner.Undo(journal);
        Assert.Equal(2, u.Renamed);
        Assert.Equal(3, u.Failed);
        Assert.Equal("nicht anfassen", File.ReadAllText(victim));
        Assert.True(File.Exists(Path.Combine(dir, "Show.S01E01.Pilot.German.mkv")));
        Assert.True(File.Exists(Path.Combine(dir, "Show.S01E02.Zwei.German.mkv")));
        // Die nicht ausgeführten Zeilen bleiben im Protokoll, es gilt nicht als erledigt.
        Assert.True(File.Exists(journal));
        Assert.Equal(4, File.ReadAllLines(journal).Length);
        Assert.NotNull(RenameGuard.JournalFiles(journal));
    }

    [Fact]
    public void Fehlende_Folgen_je_Serie_im_gemischten_Ordner()
    {
        static AnalyzedFile F(string rel)
        {
            var parts = rel.Split('\\');
            var info = EpisodeParser.Parse(Path.GetFileNameWithoutExtension(rel), parts[^2]);
            return new AnalyzedFile(@"X:\Medien\" + rel, rel, parts[0], 1000, 1300, "H.264", 1080, AnalysisState.Open, 0, 0, "")
            {
                Season = info.Season, Episode = info.Episode, EpisodeEnd = info.EpisodeEnd,
            };
        }
        var files = new[]
        {
            F(@"Gemischt\Show.B.S01E01.German.mkv"), F(@"Gemischt\Show.B.S01E02.German.mkv"),
            F(@"Gemischt\Show.C.S01E04.German.mkv"), F(@"Gemischt\Show.C.S01E06.German.mkv"),
            F(@"Show D\Staffel 1\01 - Pilot.mkv"), F(@"Show D\Staffel 1\02 - Zwei.mkv"), F(@"Show D\Staffel 1\05 - Fünf.mkv"),
        };
        var missing = LibraryAnalyzer.FindMissing(files);
        Assert.DoesNotContain(missing, m => m.Group.StartsWith("Gemischt", StringComparison.Ordinal) && m.Missing.Contains(3));
        Assert.Contains(missing, m => m.Group == "Show D" && m.Missing.SequenceEqual([3, 4]));

        var mixed = new[]
        {
            F(@"Gemischt\Show.B.S01E01.German.mkv"), F(@"Gemischt\Show.B.S01E03.German.mkv"), F(@"Gemischt\Show.B.S01E04.German.mkv"),
            F(@"Gemischt\Show.C.S01E01.German.mkv"), F(@"Gemischt\Show.C.S01E02.German.mkv"),
        };
        var m2 = Assert.Single(LibraryAnalyzer.FindMissing(mixed));
        Assert.Equal("Gemischt · Show B", m2.Group);
        Assert.Equal([2], m2.Missing);
    }
}
