using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Tests;

// Vierte Prüfung nach 3.2.7: Duplikate, Ausnahmeliste, Sperren, Platzvorschau.
[Collection("DataStoreLocal")]
public sealed class VierteFixTests
{
    private static MediaInfo WithSubs(params string[] subs) => new()
    {
        Path = "x.mkv",
        DurationSeconds = 2700,
        Streams =
        [
            new StreamInfo { Index = 0, CodecType = "video", CodecName = "hevc", Width = 1920, Height = 1080 },
            new StreamInfo { Index = 1, CodecType = "audio", CodecName = "ac3", Channels = 2, Tags = new(StringComparer.OrdinalIgnoreCase) { ["language"] = "ger" } },
            .. subs.Select((l, i) => new StreamInfo { Index = 10 + i, CodecType = "subtitle", CodecName = "subrip", Tags = new(StringComparer.OrdinalIgnoreCase) { ["language"] = l } }),
        ],
    };

    [Fact]
    public void Duplikat_mit_anderer_Untertitelsprache_wird_nicht_geloescht()
    {
        Assert.NotNull(DuplicateCleaner.WhyNot(WithSubs("ger"), WithSubs("eng"), 1_000, 3_000));
        Assert.Null(DuplicateCleaner.WhyNot(WithSubs("ger", "eng"), WithSubs("eng"), 1_000, 3_000));
        Assert.Null(DuplicateCleaner.WhyNot(WithSubs("deu"), WithSubs("ger"), 1_000, 3_000));
    }

    [Fact]
    public void Ausnahmeliste_gilt_nicht_mehr_fuer_eine_ersetzte_Quelle()
    {
        var root = TestTemp.Dir("ausnahme-");
        var src = Path.Combine(root, "Filme");
        var dst = Path.Combine(root, "HEVC");
        Directory.CreateDirectory(Path.Combine(src, "Film"));
        Directory.CreateDirectory(dst);
        var file = Path.Combine(src, "Film", "Film.mkv");
        File.WriteAllBytes(file, new byte[100]);
        var p = new LibraryPaths(src, dst, file);

        Assert.True(MarkList.Mark(p, "G95", "ueber der Grenze", "CQ 27", 95));
        Assert.True(MarkList.IsMarked(p, "G95"));
        // Radarr ersetzt die Datei unter demselben Namen durch eine andere Fassung.
        File.WriteAllBytes(file, new byte[200]);
        Assert.False(MarkList.IsMarked(p, "G95"));

        // Vermerke älterer Versionen ohne Größe gelten weiter.
        File.WriteAllText(MarkList.MarkFile(p, "G95"), "ueber der Grenze - CQ 27 - Grenze 95 - PC - Quelle " + file);
        Assert.True(MarkList.IsMarked(p, "G95"));
    }

    [Fact]
    public void Nur_eine_Sperre_zaehlt_als_in_Benutzung()
    {
        Assert.True(FileReplace.IsLocked(new IOException("gesperrt", unchecked((int)0x80070020))));
        Assert.True(FileReplace.IsLocked(new IOException("Bereich gesperrt", unchecked((int)0x80070021))));
        Assert.False(FileReplace.IsLocked(new UnauthorizedAccessException("Zugriff verweigert")));
        Assert.False(FileReplace.IsLocked(new IOException("anderes")));

        var file = TestTemp.Path("offen-", ".mkv");
        File.WriteAllBytes(file, new byte[10]);
        Assert.False(FileReplace.HeldOpen(file));
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.True(FileReplace.HeldOpen(file));
    }

    [Fact]
    public void Platzvorschau_zieht_nur_Kodierungen_offener_Dateien_ab()
    {
        var snap = new AnalysisSnapshot
        {
            CreatedUtc = DateTime.UtcNow.AddHours(-1),
            EstimatedOutputBytes = 1_000,
            OpenRelative = [Path.Combine("Serie", "A.mkv")],
        };
        StatsRecord Enc(string rel) => new() { TimeUtc = DateTime.UtcNow, File = rel, Outcome = "Encoded", OutputBytes = 400 };

        var v = SpaceForecast.Evaluate(snap, freeBytes: 10_000, reserveBytes: 0, [Enc(Path.Combine("Serie", "A.mkv")), Enc(Path.Combine("Neu", "B.mkv"))]);
        Assert.Equal(600, v.NeededBytes);

        // Ältere Stände ohne Liste ziehen wie bisher alles ab.
        snap.OpenRelative = [];
        Assert.Equal(200, SpaceForecast.Evaluate(snap, 10_000, 0, [Enc("x"), Enc("y")]).NeededBytes);
    }
}
