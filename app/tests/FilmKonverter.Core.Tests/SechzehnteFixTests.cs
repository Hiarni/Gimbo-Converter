using System.Net;
using System.Net.Http.Headers;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

// Sechzehnte Prüfung nach 3.2.8: Downloads ohne Antwort oder ohne Länge, Freigabe einer Sperre.
public sealed class SechzehnteFixTests : TempDirs
{
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct);
    }

    // Wie ein Strom ohne Content-Length (StreamContent über MemoryStream rechnet sie sonst selbst aus).
    private sealed class NoLength(byte[] data) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(data).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    [Fact]
    public async Task Server_ohne_Antwort_bricht_nach_der_Leerlaufzeit_ab()
    {
        var old = Download.IdleTimeout;
        Download.IdleTimeout = TimeSpan.FromMilliseconds(300);
        try
        {
            using var http = new HttpClient(new Handler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; })) { Timeout = TimeSpan.FromMinutes(30) };
            var started = DateTime.UtcNow;
            await Assert.ThrowsAsync<IOException>(() => Download.DownloadAsync(http, new Uri("https://example.invalid/x.zip"), Path.Combine(NewTempDir("gimbo-dl16-"), "x.zip")));
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(20));
        }
        finally
        {
            Download.IdleTimeout = old;
        }
    }

    [Fact]
    public async Task Abgebrochener_Download_ohne_Laenge_gilt_nicht_als_fertig()
    {
        var body = new byte[1000];
        using var http = new HttpClient(new Handler((req, _) =>
        {
            if (req.Headers.Range is not null)
            {
                var probe = new ByteArrayContent(body[..1]);
                probe.Headers.ContentRange = new ContentRangeHeaderValue(0, 0, body.Length);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = probe, RequestMessage = req });
            }
            // Volle Antwort ohne Content-Length, nach der Hälfte abgebrochen.
            var cut = new NoLength(body[..500]);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = cut, RequestMessage = req });
        }));
        await Assert.ThrowsAsync<IOException>(() => Download.DownloadAsync(http, new Uri("https://example.invalid/y.zip"), Path.Combine(NewTempDir("gimbo-dl16-"), "y.zip")));
    }

    [Fact]
    public void Freigabe_raeumt_auch_fremde_Dateien_im_Sperrordner_weg()
    {
        var target = Path.Combine(NewTempDir("gimbo-lock16-"), "Film.lock");
        var mine = FileLock.TryAcquire(target, 24, out _, "Test");
        Assert.NotNull(mine);
        File.WriteAllText(Path.Combine(target, "Thumbs.db"), "x");
        mine!.Dispose();
        Assert.False(Directory.Exists(target));
    }

    [Fact]
    public void Freigabe_laesst_die_Sperre_eines_neuen_Besitzers_stehen()
    {
        var dir = NewTempDir("gimbo-lock16-");
        var target = Path.Combine(dir, "Film.lock");
        var mine = FileLock.TryAcquire(target, 24, out _, "Test");
        Assert.NotNull(mine);
        // Ein anderer hat die Sperre inzwischen übernommen (z. B. nach einem Aussetzer): neue info.txt, andere Kennung.
        File.WriteAllText(Path.Combine(target, "info.txt"), "ANDERER-PC fremde-kennung");
        mine!.Dispose();
        Assert.True(File.Exists(Path.Combine(target, "info.txt")));
    }
}
