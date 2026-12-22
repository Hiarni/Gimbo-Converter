using System.Net;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

// Serien-Titel und -Teile, Bonusordner, Nachbessern-Vermerk, Discord-Pings.
[Collection("DataStoreLocal")]
public sealed class FuenfzehnteFixTests
{
    [Theory]
    [InlineData("Show (2015) - S01E01 (1080p BluRay x265 Silence)", "")]
    [InlineData("Show S01E05 (1080p)", "")]
    [InlineData("Folge 10 (Prost!)", "Prost!")]
    public void Release_Angaben_in_Klammern_sind_kein_Folgentitel(string name, string title)
    {
        Assert.Equal(title, EpisodeParser.Parse(name, "Staffel 1").Title);
    }

    [Fact]
    public void Teil_hinter_1x02_ergibt_a_und_b()
    {
        var a = EpisodeParser.Parse("Show 1x02 Teil 1 - Anfang", null);
        var b = EpisodeParser.Parse("Show 1x02 Teil 2 - Ende", null);
        Assert.Equal((1, 2, "a"), (a.Season!.Value, a.Episode!.Value, a.PartLetter));
        Assert.Equal((1, 2, "b"), (b.Season!.Value, b.Episode!.Value, b.PartLetter));
        Assert.Equal("Anfang", a.Title);
    }

    [Fact]
    public void Extras_ist_keine_Staffel()
    {
        Assert.Null(EpisodeParser.SeasonFromFolderName("Extras"));
        Assert.Equal(0, EpisodeParser.SeasonFromFolderName("Specials"));
    }

    [Fact]
    public void Nachbessern_zieht_den_Vermerk_der_kodierten_Quelle_mit_nicht_der_ersten_gleichnamigen()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-v15-" + Guid.NewGuid().ToString("N")[..8]);
        var input = Path.Combine(root, "Filme");
        var output = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
        File.WriteAllBytes(Path.Combine(input, "Film.avi"), new byte[3000]);
        var mkv = Path.Combine(input, "Film.mkv");
        File.WriteAllBytes(mkv, new byte[5000]);
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.OutputDir = output;
        var paths = new LibraryPaths(input, output, mkv);
        MarkList.MarkOk(paths, p.MarkTag, 5000, 1000);

        CleanupRun.UpdateMarks(p, "Film.mkv", 1000, 900);
        Assert.True(MarkList.IsOk(paths, p.MarkTag, 5000, 900));
        Assert.False(MarkList.IsOk(paths, p.MarkTag, 5000, 1000));
    }

    [Fact]
    public void Wenige_Fehlerzeilen_mehr_als_im_Original_sind_kein_neuer_Schaden()
    {
        // Wie die Vermerke älterer Versionen: eine zusammengefasste Zeile zählt als eine.
        var text = "[hevc @ 0x1] Could not find ref with POC 3\n    Last message repeated 5 times\n[hevc @ 0x1] Error constructing the frame RPS.\n[null @ 0x2] ignored\n";
        FilmKonverter.Core.Media.FfmpegRun.ReadErrorLines(new StringReader(text), out var count);
        Assert.Equal(3, count);
        Assert.True(VerifyRun.SameDamage(12, 14));
        Assert.True(VerifyRun.SameDamage(400, 430));
        Assert.False(VerifyRun.SameDamage(12, 40));
        Assert.False(VerifyRun.SameDamage(0, 39));
    }

    [Fact]
    public void Nachbessern_nimmt_den_Vermerk_Quelle_beschaedigt_mit()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-v15-" + Guid.NewGuid().ToString("N")[..8]);
        var p = Profile.Nvidia();
        p.InputDir = Path.Combine(root, "Filme");
        p.OutputDir = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(p.InputDir);
        Directory.CreateDirectory(p.OutputDir);
        var output = Path.Combine(p.OutputDir, "Film.mkv");
        Assert.True(MarkList.MarkSourceDamaged(p.OutputDir, output, 1000, 12));

        CleanupRun.UpdateMarks(p, "Film.mkv", 1000, 900);
        Assert.Equal(12, MarkList.SourceErrors(p.OutputDir, output, 900));
        Assert.Null(MarkList.SourceErrors(p.OutputDir, output, 1000));
    }

    [Fact]
    public async Task Discord_pingt_niemanden_aus_Dateinamen()
    {
        var handler = new Capture();
        using var http = new HttpClient(handler);
        await PushNotify.SendAsync(http, "https://discord.com/api/webhooks/123/abc", "Fertig", "Film @everyone.mkv", warn: false);
        Assert.Contains("\"allowed_mentions\":{\"parse\":[]}", handler.Body);
    }

    private sealed class Capture : HttpMessageHandler
    {
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
