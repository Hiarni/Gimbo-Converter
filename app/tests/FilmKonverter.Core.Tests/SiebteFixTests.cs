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
    public void Norwegisch_wird_mit_jedem_Kuerzel_erkannt()
    {
        Assert.True(FilmKonverter.Core.Util.Languages.Allowed("nob", FilmKonverter.Core.Util.Languages.ParseList("de, nb")));
        Assert.Equal("nor", FilmKonverter.Core.Util.Languages.Normalize("nn"));
    }

    [Fact]
    public void Gewinn_der_PCs_ergibt_die_Gesamtsumme_auch_mit_Nachbessern()
    {
        StatsRecord R(string pc, string outcome, long gain) => new() { TimeUtc = DateTime.UtcNow, Machine = pc, File = pc + ".mkv", Outcome = outcome, SourceBytes = 1000, OutputBytes = 1000 - gain, GainBytes = gain };
        var s = StatsSummary.Build([R("PC-1", "Encoded", 600), R("PC-2", "Cleaned", 100)], DateTime.Now);
        Assert.Equal(700, s.GainBytes);
        Assert.Equal(700, s.Machines.Sum(m => m.GainBytes));
        Assert.Equal(0, s.Machines.Single(m => m.Key == "PC-2").Files);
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
