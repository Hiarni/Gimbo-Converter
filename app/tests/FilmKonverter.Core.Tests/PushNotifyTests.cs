using FilmKonverter.Core.Util;
using Xunit;

namespace FilmKonverter.Core.Tests;

public class PushNotifyTests
{
    [Fact]
    public void Ntfy_Adresse_wird_in_Server_und_Thema_zerlegt()
    {
        var t = PushNotify.Parse("https://ntfy.sh/gimbo-geheim_42");
        Assert.NotNull(t);
        Assert.Equal(PushNotify.Kind.Ntfy, t!.Kind);
        Assert.Equal("https://ntfy.sh/", t.Server.ToString());
        Assert.Equal("gimbo-geheim_42", t.Topic);
    }

    [Fact]
    public void Eigener_ntfy_Server_im_Unterpfad()
    {
        var t = PushNotify.Parse("http://nas:8080/ntfy/filme/");
        Assert.NotNull(t);
        Assert.Equal("http://nas:8080/ntfy/", t!.Server.ToString());
        Assert.Equal("filme", t.Topic);
    }

    [Fact]
    public void Discord_Webhook_wird_erkannt()
    {
        var t = PushNotify.Parse("https://discord.com/api/webhooks/123/abc");
        Assert.Equal(PushNotify.Kind.Discord, t!.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ntfy.sh/thema")]
    [InlineData("ftp://ntfy.sh/thema")]
    [InlineData("https://ntfy.sh/")]
    [InlineData("https://ntfy.sh/thema mit leer")]
    public void Ungueltige_Adressen(string url) => Assert.Null(PushNotify.Parse(url));

    private static string B64Url(string s) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [Fact]
    public void Ntfy_auth_Parameter_wird_zum_Authorization_Header()
    {
        var header = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("phil:geheim?"));
        var t = PushNotify.Parse($"https://ntfy.example.org/filme?auth={B64Url(header)}&x=1");
        Assert.NotNull(t);
        Assert.Equal("filme", t!.Topic);
        Assert.Equal(header, t.Authorization);
        Assert.Equal("https://ntfy.example.org/?x=1", t.Server.ToString());
        Assert.DoesNotContain("geheim", t.ToString());
        Assert.DoesNotContain(B64Url(header), t.ToString());

        var token = PushNotify.Parse($"https://ntfy.sh/thema?auth={B64Url("Bearer tk_abc123")}")!;
        Assert.Equal("Bearer tk_abc123", token.Authorization);
        Assert.Equal("https://ntfy.sh/", token.Server.ToString());
    }

    [Fact]
    public void Benutzer_und_Passwort_in_der_Adresse_werden_zu_Basic_Auth()
    {
        var t = PushNotify.Parse("https://phil:ge%3Aheim@ntfy.example.org/filme")!;
        Assert.Equal("Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("phil:ge:heim")), t.Authorization);
        Assert.Equal("https://ntfy.example.org/", t.Server.ToString());
        Assert.Equal("", t.Server.UserInfo);
        Assert.DoesNotContain("heim", t.ToString());
        Assert.Null(PushNotify.Parse("https://ntfy.sh/thema")!.Authorization);
    }

    [Fact]
    public async Task Senden_schickt_die_Anmeldung_als_Header()
    {
        var handler = new CaptureHandler();
        using var http = new HttpClient(handler);
        await PushNotify.SendAsync(http, $"https://ntfy.example.org/filme?auth={B64Url("Bearer tk_xyz")}", "Titel", "Text", warn: false);
        Assert.Equal("https://ntfy.example.org/", handler.Uri!.ToString());
        Assert.Equal("Bearer tk_xyz", handler.Authorization);
        Assert.Contains("\"topic\":\"filme\"", handler.Body);

        await PushNotify.SendAsync(http, "https://ntfy.sh/offen", "Titel", "Text", warn: true);
        Assert.Null(handler.Authorization);
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }
        public string? Authorization { get; private set; }
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            Authorization = request.Headers.TryGetValues("Authorization", out var v) ? string.Join(",", v) : null;
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        }
    }
}
