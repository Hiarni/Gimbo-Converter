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
}
