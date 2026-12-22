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
}
