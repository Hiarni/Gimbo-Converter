using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;

namespace FilmKonverter.Core.Tests;

// Siebte Prüfung nach 3.2.7: Statusanzeige mit geklonten PCs, Platzvorschau bei doppelter Kodierung.
[Collection("DataStoreLocal")]
public sealed class SiebteFixTests
{
    [Fact]
    public void Geklonter_PC_mit_gleicher_Kennung_erscheint_in_der_Statusanzeige()
    {
        var root = TestTemp.Dir("status-klon-");
        Assert.True(StatusBoard.Write(root, new PeerStatus { Machine = FileLock.ComputerName, UpdatedUtc = DateTime.UtcNow }));
        // Klon: dieselbe Kennung der Installation, anderer Rechnername.
        Assert.True(StatusBoard.Write(root, new PeerStatus { Machine = "KLON-" + FileLock.ComputerName, Id = FileLock.MachineId, UpdatedUtc = DateTime.UtcNow }));
        var others = StatusBoard.ReadOthers(root, FileLock.ComputerName);
        Assert.Equal("KLON-" + FileLock.ComputerName, Assert.Single(others).Machine);
    }

    [Fact]
    public void Platzvorschau_zaehlt_eine_zweimal_kodierte_Datei_einmal()
    {
        var rel = Path.Combine("Serie", "A.mkv");
        var snap = new AnalysisSnapshot { CreatedUtc = DateTime.UtcNow.AddHours(-2), EstimatedOutputBytes = 1_000, OpenRelative = [rel] };
        StatsRecord Enc(int minutesAgo, long bytes) => new() { TimeUtc = DateTime.UtcNow.AddMinutes(-minutesAgo), File = rel, Outcome = "Encoded", OutputBytes = bytes };
        // Auf der Platte liegt nur die letzte Kodierung (300), nicht beide.
        Assert.Equal(700, SpaceForecast.Evaluate(snap, 10_000, 0, [Enc(60, 400), Enc(10, 300)]).NeededBytes);
    }
}
