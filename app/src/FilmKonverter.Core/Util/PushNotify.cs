using System.Net.Http.Json;

namespace FilmKonverter.Core.Util;

/// <summary>
/// Benachrichtigung aufs Handy: ntfy (z. B. https://ntfy.sh/mein-thema oder ein eigener ntfy-Server)
/// oder ein Discord-Webhook. Die Adresse trägt der Nutzer selbst ein, ohne Adresse wird nichts gesendet.
/// </summary>
public static class PushNotify
{
    public enum Kind { None, Ntfy, Discord }

    public sealed record Target(Kind Kind, Uri Server, string Topic);

    public static Target? Parse(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) return null;
        if ((uri.Host.EndsWith("discord.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("discordapp.com", StringComparison.OrdinalIgnoreCase))
            && uri.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.OrdinalIgnoreCase))
            return new Target(Kind.Discord, uri, "");
        // ntfy: das letzte Pfadstück ist das Thema, davor liegt der Server (auch in einem Unterpfad).
        var path = uri.AbsolutePath.TrimEnd('/');
        var cut = path.LastIndexOf('/');
        var topic = cut >= 0 ? path[(cut + 1)..] : "";
        if (topic.Length == 0 || topic.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))) return null;
        var server = new UriBuilder(uri) { Path = path[..cut] + "/", Query = "", Fragment = "" }.Uri;
        return new Target(Kind.Ntfy, server, topic);
    }

    public static bool IsValid(string? url) => Parse(url) is not null;

    public static async Task SendAsync(HttpClient http, string url, string title, string text, bool warn, CancellationToken ct = default)
    {
        var t = Parse(url) ?? throw new ArgumentException(L.T("Ungültige Adresse für die Benachrichtigung.", "Invalid notification address."));
        using var resp = t.Kind switch
        {
            Kind.Discord => await http.PostAsJsonAsync(t.Server, new { content = $"**{title}**\n{text}" }, ct).ConfigureAwait(false),
            _ => await http.PostAsJsonAsync(t.Server, new
            {
                topic = t.Topic,
                title,
                message = text,
                priority = warn ? 4 : 3,
                tags = new[] { warn ? "warning" : "clapper" },
            }, ct).ConfigureAwait(false),
        };
        resp.EnsureSuccessStatusCode();
    }

    private static readonly HttpClient Shared = new() { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>Sendet im Hintergrund, Fehler landen nur im Rückruf (z. B. Log), nie als Ausnahme.</summary>
    public static void Fire(string url, string title, string text, bool warn, Action<string>? onError = null)
    {
        if (!IsValid(url)) return;
        _ = Task.Run(async () =>
        {
            try { await SendAsync(Shared, url, title, text, warn).ConfigureAwait(false); }
            catch (Exception ex) { onError?.Invoke(ex.Message); }
        });
    }
}
