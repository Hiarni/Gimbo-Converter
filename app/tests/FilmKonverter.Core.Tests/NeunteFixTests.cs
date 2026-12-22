using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

public sealed class NeunteFixTests
{
    [Theory]
    [InlineData("Pilot H.265-Sparks", "Pilot")]
    [InlineData("Pilot HDR10-Sparks", "Pilot")]
    [InlineData("Pilot 1080p-Sparks", "Pilot")]
    [InlineData("Der MP3-Player", "Der MP3-Player")]
    [InlineData("Der HDR-Fernseher", "Der HDR-Fernseher")]
    [InlineData("WS.PDTV.XviD-GRP", "")]
    [InlineData("Der.Anfang.DSR.XviD-GRP", "Der Anfang")]
    [InlineData("Der.Anfang.UNRATED.720p", "Der Anfang")]
    [InlineData("Der.Anfang.REAL.PROPER.720p", "Der Anfang")]
    [InlineData("Der.Anfang.READ.NFO.720p", "Der Anfang")]
    [InlineData("The.Limited", "The Limited")]
    [InlineData("Keep It Real", "Keep It Real")]
    public void Release_Angaben_bleiben_nicht_im_Titel(string rest, string title) =>
        Assert.Equal(title, EpisodeParser.CleanTitle(rest));

    [Theory]
    [InlineData("[Gruppe] Show [E3A1B2C4]", null)]
    [InlineData("[Gruppe] Show E03 [E3A1B2C4]", 3)]
    [InlineData("Show Ep03v2", 3)]
    [InlineData("Show Folge 5a", 5)]
    public void Hash_ist_keine_Folgennummer(string name, int? episode) =>
        Assert.Equal(episode, EpisodeParser.Parse(name, null).Episode);

    [Fact]
    public void Zwei_Quellen_ein_Ziel_Lauf_und_Anzeige_nutzen_dieselbe_Ablage()
    {
        var root = Path.Combine(TestTemp.Root, "n9-link-" + Guid.NewGuid().ToString("N")[..8]);
        var output = Path.Combine(root, "Ziel");
        var filme = Path.Combine(root, "Filme");
        var serien = Path.Combine(root, "Serien");
        DataStore.Link(output, filme);
        DataStore.Link(output, serien);
        var shown = DataStore.SourceOf(output);
        using (DataStore.KeepLinked(output, serien))
            Assert.Equal(shown, DataStore.SourceOf(output));
        Assert.Equal(shown, DataStore.SourceOf(output));
    }
}
