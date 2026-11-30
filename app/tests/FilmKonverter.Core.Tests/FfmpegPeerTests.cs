using FilmKonverter.Core.Jobs;

namespace FilmKonverter.Core.Tests;

public sealed class FfmpegVersionPeerTests
{
    private static PeerStatus Peer(string name, string ffmpeg, PeerState state = PeerState.Running, int minutesAgo = 0) => new()
    {
        Machine = name, Ffmpeg = ffmpeg, State = state, UpdatedUtc = DateTime.UtcNow.AddMinutes(-minutesAgo),
    };

    [Fact]
    public void Abweichende_Hauptversion_aktiver_PCs_gibt_einen_Hinweis()
    {
        var now = DateTime.UtcNow;
        var list = new[]
        {
            Peer("PC-2", "7.1-full_build-www.gyan.dev"),
            Peer("PC-3", "9.0.1"),                                   // gleiche Hauptversion
            Peer("PC-4", ""),                                        // ältere Programmversion ohne Feld
            Peer("PC-5", "6.0", PeerState.Idle),                     // nicht aktiv
            Peer("PC-6", "5.1", PeerState.Running, minutesAgo: 30),  // keine frische Meldung
        };
        var mm = StatusBoard.FfmpegMismatches(list, "9.1-full_build-www.gyan.dev", now);
        Assert.Equal(["PC-2"], mm.Select(p => p.Machine).ToArray());
        Assert.Equal("PC-2 nutzt ffmpeg 7.1, dieser PC 9.1 – Ergebnisse können sich unterscheiden (HDR-Angaben, Dolby Vision). Empfehlung: integriertes ffmpeg auf allen PCs.",
            StatusBoard.FfmpegNotice(mm, "9.1-full_build-www.gyan.dev"));
        Assert.Empty(StatusBoard.FfmpegMismatches(list, "", now));
        Assert.Equal("", StatusBoard.FfmpegNotice([], "9.1"));
    }

    [Fact]
    public void Status_alter_Versionen_ohne_ffmpeg_Feld_laesst_sich_lesen()
    {
        var dir = Path.Combine(Path.GetTempPath(), "fk-peer-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(StatusBoard.Folder(dir));
            File.WriteAllText(StatusBoard.FileFor(dir, "ALT"), """{"Machine":"ALT","UpdatedUtc":"2026-11-30T10:00:00Z","State":1,"Version":"2.4.0"}""");
            Assert.True(StatusBoard.Write(dir, new PeerStatus { Machine = "NEU", UpdatedUtc = DateTime.UtcNow, Ffmpeg = "7.1" }));
            var all = StatusBoard.ReadOthers(dir, "ICH");
            Assert.Equal("", all.Single(p => p.Machine == "ALT").Ffmpeg);
            Assert.Equal("7.1", all.Single(p => p.Machine == "NEU").Ffmpeg);
            Assert.Contains("\"Ffmpeg\"", File.ReadAllText(StatusBoard.FileFor(dir, "NEU")));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
