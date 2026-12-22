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
}
