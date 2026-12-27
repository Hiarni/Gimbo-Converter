using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;

namespace FilmKonverter.Core.Tests;

// Statusanzeige mit geklonten PCs, Platzvorschau bei doppelter Kodierung.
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
    public void Platzvorschau_zaehlt_was_waehrend_der_Analyse_fertig_wurde()
    {
        var a = new FilmKonverter.Core.Library.LibraryAnalysis { Took = TimeSpan.FromHours(2) };
        Assert.InRange(AnalysisSnapshot.From("P", TestTemp.Root, a).CreatedUtc, DateTime.UtcNow.AddMinutes(-125), DateTime.UtcNow.AddMinutes(-115));
    }

    [Fact]
    public void Problemliste_vergisst_den_Fehler_einer_ersetzten_Quelle()
    {
        var root = TestTemp.Dir("problem-neu-");
        var p = FilmKonverter.Core.Settings.Profile.Nvidia();
        p.InputDir = Path.Combine(root, "Quelle");
        p.OutputDir = Path.Combine(root, "Ziel");
        Directory.CreateDirectory(p.InputDir);
        Directory.CreateDirectory(p.OutputDir);
        File.WriteAllBytes(Path.Combine(p.InputDir, "A.mkv"), new byte[200]);
        StatsRecord Err(long bytes) => new() { TimeUtc = DateTime.UtcNow, File = "A.mkv", Outcome = "Error", SourceBytes = bytes };
        Assert.Single(ProblemFinder.Find(p, [Err(200)]));
        Assert.Single(ProblemFinder.Find(p, [Err(0)]));
        Assert.Empty(ProblemFinder.Find(p, [Err(100)]));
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
