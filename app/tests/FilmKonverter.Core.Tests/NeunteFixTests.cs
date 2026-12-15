using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

// Neunte Prüfung nach 3.2.7: Titel beim Umbenennen, .nfo-Staffel, Statusdateien gleichnamiger PCs.
[Collection("DataStoreLocal")]
public sealed class NeunteFixTests
{
    [Theory]
    [InlineData("S01E05 - Caught in the Web", "Caught in the Web")]
    [InlineData("S02E01 - The Complete Story", "The Complete Story")]
    [InlineData("S01E04 - Web of Lies", "Web of Lies")]
    [InlineData("S01E02 - Mr. Smith Goes to Washington", "Mr. Smith Goes to Washington")]
    [InlineData("S01E03 - Der Titel 1080p WEB-DL", "Der Titel")]
    [InlineData("S01E03 - Der Titel.1080p.WEB-DL", "Der Titel")]
    [InlineData("S01E03.Der.Titel.Web.1080p", "Der Titel")]
    public void Titel_mit_Leerzeichen_behalten_normale_Woerter_und_Punkte(string name, string title)
    {
        Assert.Equal(title, EpisodeParser.Parse(name, "Staffel 1").Title);
    }

    [Fact]
    public void Film_mit_Release_Wort_im_Titel_vor_dem_Jahr()
    {
        var i = EpisodeParser.ParseMovie("The Extended Family (2015)");
        Assert.Equal("The Extended Family", i.Title);
        Assert.Equal("2015", i.Year);
    }

    [Fact]
    public void Negative_Staffel_aus_der_nfo_wird_nicht_uebernommen()
    {
        var dir = TestTemp.Dir("nfo-neg-");
        var nfo = Path.Combine(dir, "Folge 5.nfo");
        File.WriteAllText(nfo, "<episodedetails><title>Ein Titel</title><season>-1</season><episode>5</episode></episodedetails>");
        var d = EpisodeParser.ReadNfo(nfo);
        Assert.NotNull(d);
        Assert.Null(d.Season);
    }

    [Fact]
    public void Aktuelle_Statusdatei_eines_gleichnamigen_PCs_ohne_Kennung_bleibt()
    {
        var root = TestTemp.Dir("status-gleichnamig-");
        // Wie eine ältere Version auf einem gleichnamigen PC: ohne Kennung (Write setzt für den eigenen Namen immer die Kennung).
        var other = StatusBoard.FileFor(root, FileLock.ComputerName, "");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(other, System.Text.Json.JsonSerializer.Serialize(new PeerStatus { Machine = FileLock.ComputerName, Id = "", UpdatedUtc = DateTime.UtcNow }));
        var own = StatusBoard.FileFor(root, FileLock.ComputerName, FileLock.MachineId);
        Assert.NotEqual(other, own);
        // Frisch geschrieben (älterer Version auf einem gleichnamigen PC): bleibt.
        Assert.True(StatusBoard.Write(root, new PeerStatus { Machine = FileLock.ComputerName, UpdatedUtc = DateTime.UtcNow }));
        Assert.True(File.Exists(other));
        // Veraltet: eigene Datei aus der Zeit vor der Kennung, wird entfernt.
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddHours(-2));
        Assert.True(StatusBoard.Write(root, new PeerStatus { Machine = FileLock.ComputerName, UpdatedUtc = DateTime.UtcNow }));
        Assert.False(File.Exists(other));
    }
}
