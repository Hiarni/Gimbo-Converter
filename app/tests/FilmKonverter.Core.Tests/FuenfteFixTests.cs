using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Tests;

// Fünfte Prüfung nach 3.2.7: Warteschlange und HDR10+.
[Collection("DataStoreLocal")]
public sealed class FuenfteFixTests
{
    [Fact]
    public void Erneut_eingereihter_Ordner_bekommt_eine_neue_Id()
    {
        var root = TestTemp.Dir("warteschlange-");
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "HEVC");
        Directory.CreateDirectory(Path.Combine(input, "Serie"));
        Directory.CreateDirectory(output);
        var serie = Path.Combine(input, "Serie");

        Assert.Equal(1, WorkQueue.Add(output, input, [serie], "PC-A"));
        var first = Assert.Single(WorkQueue.Read(output)).Id;
        // Neue Folge, der Ordner wird noch einmal eingereiht: der PC, der ihn gerade abarbeitet, soll ihn neu auflösen.
        Assert.Equal(0, WorkQueue.Add(output, input, [serie], "PC-B"));
        var again = Assert.Single(WorkQueue.Read(output));
        Assert.NotEqual(first, again.Id);
    }

    [Fact]
    public void HDR10plus_wird_erkannt()
    {
        var m = HdrMetadata.Parse("""{"frames":[{"color_transfer":"smpte2084","side_data_list":[{"side_data_type":"HDR Dynamic Metadata SMPTE2094-40 (HDR10+)"}]}]}""");
        Assert.True(m.Dynamic);
        Assert.False(HdrMetadata.Parse("""{"frames":[{"side_data_list":[{"side_data_type":"Mastering display metadata"}]}]}""").Dynamic);
    }
}
