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
}
