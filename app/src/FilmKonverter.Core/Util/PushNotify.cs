using System.Net.Http.Json;

namespace FilmKonverter.Core.Util;

/// <summary>
/// Benachrichtigung aufs Handy: ntfy (z. B. https://ntfy.sh/mein-thema oder ein eigener ntfy-Server)
/// oder ein Discord-Webhook. Die Adresse trägt der Nutzer selbst ein, ohne Adresse wird nichts gesendet.
/// </summary>
public static class PushNotify
{
    public enum Kind { None, Ntfy, Discord }

    /// <param name="Authorization">Wert für den Authorization-Header (ntfy-Anmeldung aus ?auth=… oder benutzer:passwort@ in der Adresse).</param>
    public sealed record Target(Kind Kind, Uri Server, string Topic, string? Authorization = null)
    {
        // Zugangsdaten nie ausgeben (Log, Fehlermeldungen).
        public override string ToString() => $"{Kind} {Server} {Topic}{(Authorization is null ? "" : " (mit Anmeldung)")}";
    }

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

        // Anmeldung: ntfy nimmt ?auth=<Base64 des Authorization-Headers>; benutzer:passwort@ sendet HttpClient nicht von selbst.
        // Beides wird zum Authorization-Header, damit es beim Senden an die Server-Adresse (ohne Thema im Pfad) nicht verloren geht.
        string? authorization = null;
        var keep = new List<string>();
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var name = Uri.UnescapeDataString(eq >= 0 ? part[..eq] : part);
            if (authorization is null && eq >= 0 && name is "auth" or "authorization" && DecodeAuth(Uri.UnescapeDataString(part[(eq + 1)..])) is { } header)
                authorization = header;
            else
                keep.Add(part);
        }
        if (authorization is null && uri.UserInfo.Length > 0)
            authorization = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Uri.UnescapeDataString(uri.UserInfo)));

        var server = new UriBuilder(uri) { Path = path[..cut] + "/", Query = string.Join("&", keep), Fragment = "", UserName = "", Password = "" }.Uri;
        return new Target(Kind.Ntfy, server, topic, authorization);
    }

    /// <summary>ntfy-Parameter auth: Base64 (URL-sicher, ohne Auffüllung) des Authorization-Headers, z. B. „Basic …“ oder „Bearer tk_…“.</summary>
    private static string? DecodeAuth(string value)
    {
        var b64 = value.Trim().Replace('-', '+').Replace('_', '/');
        if (b64.Length == 0) return null;
        b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
        try
        {
            var header = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b64)).Trim();
            return header.Length > 0 && !header.Any(char.IsControl) ? header : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static bool IsValid(string? url) => Parse(url) is not null;

    public static async Task SendAsync(HttpClient http, string url, string title, string text, bool warn, CancellationToken ct = default)
    {
        var t = Parse(url) ?? throw new ArgumentException(L.T("Ungültige Adresse für die Benachrichtigung.", "Invalid notification address."));
        using var req = new HttpRequestMessage(HttpMethod.Post, t.Server)
        {
            Content = t.Kind switch
            {
                Kind.Discord => JsonContent.Create(new { content = $"**{title}**\n{text}", allowed_mentions = new { parse = Array.Empty<string>() } }),
                _ => JsonContent.Create(new
                {
                    topic = t.Topic,
                    title,
                    message = text,
                    priority = warn ? 4 : 3,
                    tags = new[] { warn ? "warning" : "clapper" },
                }),
            },
        };
        if (t.Authorization is { } auth) req.Headers.TryAddWithoutValidation("Authorization", auth);
        using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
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
