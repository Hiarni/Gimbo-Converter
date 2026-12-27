using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

// Namen aus der Praxis, die falsch zerlegt wurden.
public sealed class NamenErkennungFixTests
{
    [Theory]
    [InlineData("Show S01E05 (Teil 1) - Der Fluch", "(Teil 1) - Der Fluch")]
    [InlineData("Show S01E05 (1) - Der Fluch", "Der Fluch")]
    [InlineData("Show.S01E05 (1)", "")]
    [InlineData("S01E05 (2019) - Der Fluch", "Der Fluch")]
    [InlineData("S01E05 (Pilot) GERMAN 1080p", "Pilot")]
    [InlineData("S01E05 (Pilot)-GRP", "Pilot")]
    [InlineData("S01E05 (Pilot) (2019)", "Pilot")]
    [InlineData("S01E05 (Der Fluch) [ABCD1234]", "Der Fluch")]
    public void Klammer_nach_der_Folge_verdraengt_den_Titel_nicht(string name, string title) =>
        Assert.Equal(title, EpisodeParser.Parse(name, null).Title);

    [Fact]
    public void Kopiennummer_ist_keine_Filmfassung()
    {
        var i = EpisodeParser.ParseMovie("Film (2010) (1)");
        Assert.Equal(("Film", "2010", ""), (i.Title, i.Year, i.Edition));
    }

    [Theory]
    [InlineData("Show S01E01+02 - Pilot", 2, "Pilot")]
    [InlineData("Show S01E01 & 02 - Pilot", 2, "Pilot")]
    [InlineData("Show S01E01+02+03 - Pilot", 3, "Pilot")]
    [InlineData("Show S01E01 und E02 - Pilot", 2, "Pilot")]
    [InlineData("Show.S01E01.and.E02.Pilot", 2, "Pilot")]
    [InlineData("Show S01E01 & 24 Stunden", null, "& 24 Stunden")]
    [InlineData("Show S01E01 und Elf", null, "und Elf")]
    public void Doppelfolge_mit_Plus_und_Wort(string name, int? end, string title)
    {
        var i = EpisodeParser.Parse(name, null);
        Assert.Equal((1, end, title), (i.Episode, i.EpisodeEnd, i.Title));
        if (end is not null) Assert.Equal("pilot", DuplicateNames.Episode(name).TitleKey);
    }

    [Theory]
    [InlineData("Show - S01E02 - Die.2.Chance", "Die 2 Chance")]
    [InlineData("Show - S01E02 - Der.Anna-Fall.Teil", "Der Anna-Fall Teil")]
    [InlineData("Show - S01E02 - Don't.Look.Back", "Don't Look Back")]
    [InlineData("Show - S01E02 - Das.Netz.2.0.Spiel", "Das.Netz.2.0.Spiel")]
    [InlineData("Show - S01E02 - Agent.47", "Agent.47")]
    public void Punkte_zwischen_Woertern_mit_Zahl_oder_Bindestrich(string name, string title) =>
        Assert.Equal(title, EpisodeParser.Parse(name, null).Title);

    [Theory]
    [InlineData("English.Teacher.S01E01", "English Teacher")]
    [InlineData("German.Genius.S01E02.1080p", "German Genius")]
    [InlineData("Show.German.S01E01", "Show")]
    [InlineData("Show.German.DL.S01E01", "Show")]
    [InlineData("Show.German.Dubbed.S01E01", "Show")]
    public void Sprachwort_im_Seriennamen(string name, string series) =>
        Assert.Equal(series, EpisodeParser.SeriesFromName(name).Series);

    [Fact]
    public void Jahresstaffel_und_vierstellige_Folge_auch_bei_Doppelten()
    {
        var a = DuplicateNames.Episode("Tatort.S2023E05.1080p");
        Assert.True(a.Found);
        Assert.Equal("tatort", a.SeriesKey);
        Assert.Equal(a, DuplicateNames.Episode("Tatort.S2023E05.720p"));
        Assert.Equal(("show", ""), (DuplicateNames.Episode("Show.S01E1000").SeriesKey, DuplicateNames.Episode("Show.S01E1000").TitleKey));
        Assert.Equal("", DuplicateNames.Episode("Show.S01E1000-E1001.1080p").TitleKey);
    }

    [Theory]
    [InlineData("Show S01E05 (Pilot) (1)", "Pilot")]
    [InlineData("Show S01E05 (Pilot) - Kopie", "Pilot")]
    [InlineData("Show S01E05 (Pilot) - Kopie (2)", "Pilot")]
    [InlineData("Show S01E05 (2019) (1)", "")]
    [InlineData("Show S01E05 (2019) - Kopie", "")]
    public void Kopie_hinter_einer_Klammer_kommt_nicht_in_den_Titel(string name, string title) =>
        Assert.Equal(title, EpisodeParser.Parse(name, "Staffel 1").Title);

    [Theory]
    [InlineData("Show.German.Synced.S01E01", "Show")]
    [InlineData("Show.German.Doku.S01E01", "Show")]
    [InlineData("English.Teacher.S01E01", "English Teacher")]
    public void Sprachwort_vor_einem_Szene_Wort_gehoert_nicht_zum_Seriennamen(string name, string series) =>
        Assert.Equal(series, EpisodeParser.SeriesFromName(name).Series);

    [Fact]
    public void Doppelfolge_mit_wiederholter_Staffel_ist_auch_bei_Doppelten_eine_Kennung() =>
        Assert.Equal(DuplicateNames.Episode("Show S01E01-E02 Pilot 720p").TitleKey, DuplicateNames.Episode("Show S01E01 und S01E02 Pilot").TitleKey);

    [Theory]
    [InlineData("Show (2010) - S01E01 - Caught in the Web [WEBDL-1080p][EAC3 5.1][h264]-NTb", "Caught in the Web")]
    [InlineData("Show (2010) - S01E01 - Caught in the Web [AMZN WEBDL-1080p][EAC3 5.1][h264]-NTb", "Caught in the Web")]
    [InlineData("Show (2010) - S01E01 - Mission Complete [Bluray-1080p][DTS 5.1][x264]-GRP", "Mission Complete")]
    [InlineData("Show S01E01 The Dark Web (1080p AMZN WEB-DL x265 Silence)", "The Dark Web")]
    [InlineData("Show S01E01 Der Fluch German (1080p WEB)", "Der Fluch")]
    [InlineData("Show S01E01 Der Fluch WEB [1080p]", "Der Fluch")]
    [InlineData("Show S01E01 Der Fluch Uncut (1080p WEB)", "Der Fluch")]
    public void Titelwort_vor_einer_Klammer_mit_Qualitaet_bleibt(string name, string title) =>
        Assert.Equal(title, EpisodeParser.Parse(name, null).Title);

    [Theory]
    [InlineData("Star Trek - 1x01+02 - Pilot", 1, 2, "Pilot")]
    [InlineData("Show 1x01 & 02 - Pilot", 1, 2, "Pilot")]
    [InlineData("Show 1x01 und 1x02 - Pilot", 1, 2, "Pilot")]
    [InlineData("Show 1x01 & 1x02 - Pilot", 1, 2, "Pilot")]
    [InlineData("Show 1x01 & 24 Stunden", 1, null, "& 24 Stunden")]
    [InlineData("Folge 01-02 - Pilot", 1, 2, "Pilot")]
    [InlineData("Ep01-Ep02 Pilot", 1, 2, "Pilot")]
    [InlineData("Folge 01 & 02 - Pilot", 1, 2, "Pilot")]
    [InlineData("Folge 01 und Folge 02 - Pilot", 1, 2, "Pilot")]
    [InlineData("Folge 5-24 Stunden", 5, null, "24 Stunden")]
    [InlineData("Folge 5-10 Jahre später", 5, null, "10 Jahre später")]
    [InlineData("Folge 3-4 Freunde", 3, null, "4 Freunde")]
    [InlineData("Folge 5-6", 5, 6, "")]
    [InlineData("Folge 01-02 Pilot", 1, 2, "Pilot")]
    [InlineData("01 & 02 - Pilot", 1, 2, "Pilot")]
    [InlineData("01+02 - Pilot", 1, 2, "Pilot")]
    [InlineData("01-02 - Pilot", 1, 2, "Pilot")]
    [InlineData("01 - 02 Freunde", 1, null, "02 Freunde")]
    [InlineData("01 & 24 - Stunden", 1, null, "& 24 - Stunden")]
    public void Doppelfolge_auch_in_anderen_Schreibweisen(string name, int first, int? end, string title)
    {
        var i = EpisodeParser.Parse(name, "Staffel 1");
        Assert.Equal((1, first, end, title), (i.Season, i.Episode, i.EpisodeEnd, i.Title));
        if (title == "Pilot" && !char.IsDigit(name[0])) Assert.Equal("pilot", DuplicateNames.Episode(name).TitleKey);
    }

    [Fact]
    public void Staffel_und_Folge_mit_Strich_sind_keine_Doppelfolge()
    {
        Assert.Null(EpisodeParser.Parse("1-02 - Pilot", "Staffel 1").EpisodeEnd);
        Assert.Equal(2, EpisodeParser.Parse("1-02 - Pilot", "Staffel 3").EpisodeEnd);
    }

    [Theory]
    [InlineData("WCW.Uncensored.1996.DVDRip.x264", "WCW Uncensored", "1996")]
    [InlineData("WCW Uncensored (1996)", "WCW Uncensored", "1996")]
    [InlineData("Titanic.UNCENSORED.1997.1080p", "Titanic", "1997")]
    [InlineData("Titanic Uncensored Edition (1997)", "Titanic", "1997")]
    [InlineData("Titanic.1997.Uncensored.1080p", "Titanic", "1997")]
    [InlineData("The.Extended.Family.2015.1080p.WEB-GRP", "The Extended Family", "2015")]
    [InlineData("An.Unrated.Story.2012.DVDRip", "An Unrated Story", "2012")]
    [InlineData("The.Directors.Chair.2010.1080p", "The Directors Chair", "2010")]
    [InlineData("Titanic.Uncut.1997.1080p", "Titanic", "1997")]
    [InlineData("Titanic.Extended.Cut.1997.1080p", "Titanic", "1997")]
    [InlineData("Titanic.Extended.German.1997.1080p", "Titanic", "1997")]
    [InlineData("Titanic.Extended.Collectors.Edition.1997.1080p", "Titanic", "1997")]
    [InlineData("Titanic.Extended.Remastered.1997.1080p", "Titanic", "1997")]
    [InlineData("Titanic.EXTENDED.Proper.1997.1080p", "Titanic", "1997")]
    [InlineData("Titanic.1997.Extended.Fanfassung.2015.1080p", "Titanic", "1997")]
    public void Fassungswort_vor_dem_Jahr_kann_zum_Titel_gehoeren(string name, string title, string year)
    {
        var i = EpisodeParser.ParseMovie(name);
        Assert.Equal((title, year), (i.Title, i.Year));
    }

    [Theory]
    [InlineData("1. Staffel", 1)]
    [InlineData("02. Staffel", 2)]
    [InlineData("Season 1 1080p", 1)]
    [InlineData("Staffel 1 Komplett", 1)]
    [InlineData("S01.German.DD5.1.1080p.BluRay.x264-GRP", 1)]
    [InlineData("Season 1 [Bluray]", 1)]
    [InlineData("Staffel 2 (2009)", 2)]
    [InlineData("Season 1-3", null)]
    [InlineData("Season 1 - 3", null)]
    [InlineData("Staffel 1 - Der Anfang", null)]
    [InlineData("24", null)]
    public void Staffelordner_mit_Zusatz_oder_Nummer_vorn(string folder, int? season) =>
        Assert.Equal(season, EpisodeParser.SeasonFromFolderName(folder));

    [Theory]
    [InlineData("Titanic.1997.German.AC3.DVDRip.XviD.CD1-GRP", "", 1)]
    [InlineData("Titanic.1997.German.AC3.DVDRip.XviD.CD2-GRP", "", 2)]
    [InlineData("Titanic.1997.UNCENSORED.1080p.BluRay", "Uncensored", null)]
    [InlineData("Titanic.1997.SUBFRENCH.1080p.BluRay", "", null)]
    public void Filmnamen_mit_CD_Nummer_vor_der_Gruppe_und_Kuerzeln(string name, string edition, int? part)
    {
        var i = EpisodeParser.ParseMovie(name);
        Assert.Equal(("Titanic", "1997", edition, part), (i.Title, i.Year, i.Edition, i.Part));
    }

    [Theory]
    [InlineData("Rick.and.Morty.S07E01.UNCENSORED.1080p.WEB.h264-GRP")]
    [InlineData("Show.S01E01.SUBFRENCH.1080p.WEB")]
    public void Kuerzel_sind_kein_Folgentitel(string name) => Assert.Equal("", EpisodeParser.Parse(name, null).Title);

    [Theory]
    [InlineData("Show - S02E05 - Internal", "Internal")]
    [InlineData("Show - S02E05 - Complete", "Complete")]
    [InlineData("Show - S02E05 - German", "")]
    [InlineData("Show - S02E05 - WEBRip", "")]
    [InlineData("Show.S02E05.Internal", "")]
    [InlineData("Show - S02E05 - INTERNAL", "")]
    public void Ein_Wort_nach_dem_Trennstrich_ist_der_Titel(string name, string title) => Assert.Equal(title, EpisodeParser.Parse(name, null).Title);

    private static string NameAus(string folder, string file, string nfo, string template)
    {
        var root = Path.Combine(Path.GetTempPath(), "gimbo-namen-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dir = Path.Combine(root, folder);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, file + ".mkv"), "x");
            if (nfo.Length > 0) File.WriteAllText(Path.Combine(dir, file + ".nfo"), nfo);
            return Assert.Single(RenamePlanner.Analyze([root], new RenameOptions { Template = template, UseNfo = true, IncludeTarget = false, Extensions = [".mkv"] })).NewName;
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static string Block(string title, int e) => $"<episodedetails><title>{title}</title><season>1</season><episode>{e}</episode></episodedetails>";

    [Fact]
    public void Nfo_mit_zwei_Folgen_oder_Platzhalter_verdraengt_den_Titel_nicht()
    {
        const string t = "S{S}E{E} - {Titel}";
        Assert.Equal("S01E01-E02 - Pilot + Second", NameAus("Show/Season 1", "Show - S01E01-E02 - Pilot + Second", Block("Pilot", 1) + Block("Second", 2), t));
        Assert.Equal("S01E01-E02 - Pilot + Second", NameAus("Show/Season 1", "Show - S01E01-E02", Block("Pilot", 1) + Block("Second", 2), t));
        Assert.Equal("S01E05 - Der Verrat", NameAus("Show/Season 1", "Show - S01E05 - Der Verrat", Block("Episode 5", 5), t));
        Assert.Equal("S01E05 - Echter Titel", NameAus("Show/Season 1", "Show - S01E05 - Der Verrat", Block("Echter Titel", 5), t));
    }

    [Fact]
    public void Serienname_bei_Staffelordner_mit_Nummer_vorn_und_Jahresstaffelpaket()
    {
        const string t = "{Serie} - S{S}E{E}";
        Assert.Equal("Breaking Bad - S01E01", NameAus("Breaking Bad/1. Staffel", "S01E01 - Pilot", "", t));
        Assert.StartsWith("Tatort - S2023E05", NameAus("Tatort.S2023.1080p.WEB-GRP", "S2023E05", "", t));
    }
}
