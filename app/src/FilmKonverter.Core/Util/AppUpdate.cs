using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FilmKonverter.Core.Util;

public sealed record AppRelease(Version Version, string Source, Uri? ZipUrl = null, string? LocalFile = null, string? Sha256 = null, string? Notes = null)
{
    public string VersionText => Version.ToString(3);
}

public static partial class AppUpdate
{
    public const string Repo = "Hiarni/Gimbo-Converter";
    public const string ExeName = "Gimbo Converter.exe";
    public const string OldExeName = "Gimbo Konverter.exe";
    public static readonly Uri LatestUrl = new($"https://api.github.com/repos/{Repo}/releases/latest");

    [GeneratedRegex(@"v?(?<v>\d+\.\d+(?:\.\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRx();

    public static Version? ParseVersion(string? text)
    {
        var m = VersionRx().Match(text ?? "");
        return m.Success && Version.TryParse(m.Groups["v"].Value, out var v) ? Norm(v) : null;
    }

    public static Version Norm(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    public static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GimboKonverter");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    public static async Task<AppRelease?> CheckGitHubAsync(HttpClient http, CancellationToken ct = default)
    {
        using var resp = await http.GetAsync(LatestUrl, ct).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException(L.T("Auf GitHub ist keine Version abrufbar (Seite nicht öffentlich oder noch kein Release).",
                                                    "No version can be fetched from GitHub (page not public or no release yet)."));
        resp.EnsureSuccessStatusCode();
        return ParseGitHub(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }

    public static AppRelease? ParseGitHub(string json, string publicKey = ReleasePublicKey)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) return null;
        var version = ParseVersion(root.TryGetProperty("tag_name", out var tag) ? tag.GetString() : null);
        if (version is null || !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        var notes = root.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString() : null;
        foreach (var a in assets.EnumerateArray())
        {
            var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
            var digest = a.TryGetProperty("digest", out var g) ? g.GetString() : null;
            var sha = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null;
            // Ohne gültige Prüfsumme kein Programm-Update von GitHub (wie beim ffmpeg-Update): sonst würde die EXE ungeprüft ersetzt.
            if (sha is not { Length: 64 } || !sha.All(char.IsAsciiHexDigit)) continue;
            // Die Prüfsumme zählt nur mit Gimbo-Signatur, und nur für ein Paket genau dieser Version.
            if (!name.Contains("-" + tag.GetString(), StringComparison.OrdinalIgnoreCase)
                || !IsSigned(notes, name, sha, publicKey))
                throw new InvalidOperationException(L.T($"Das Update auf Version {version.ToString(3)} hat keine gültige Gimbo-Signatur und wird darum nicht installiert.",
                                                        $"The update to version {version.ToString(3)} has no valid Gimbo signature, so it will not be installed."));
            return new AppRelease(version, "GitHub", ZipUrl: uri, Sha256: sha, Notes: notes);
        }
        return null;
    }

    /// <summary>Öffentlicher Teil des gemeinsamen Gimbo-Release-Schlüssels (ECDSA P-256). Der private bleibt am PC des Maintainers,
    /// ein übernommenes GitHub-Konto allein kann so kein Update verteilen.</summary>
    public const string ReleasePublicKey =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY17IkfehibhVpfmGC4h0kt1b6QXaCzVynZzdr0Ibz7iSvvnkT+8VSGMuR5zUBccxXTsyIMCxtP+lw90BXVDVWg==";

    /// <summary>Signatur über „&lt;Paketname&gt;\n&lt;sha256&gt;“ aus dem Block „&lt;!-- gimbo-signature“ am Ende der Release-Notizen.</summary>
    public static bool IsSigned(string? notes, string assetName, string sha256, string publicKey)
    {
        if (string.IsNullOrEmpty(notes)) return false;
        var match = Regex.Match(notes, $@"^{Regex.Escape(assetName)} ([A-Za-z0-9+/]+={{0,2}})\s*$", RegexOptions.Multiline);
        if (!match.Success) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(System.Text.Encoding.UTF8.GetBytes($"{assetName}\n{sha256.ToLowerInvariant()}"),
                Convert.FromBase64String(match.Groups[1].Value), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }

    public static AppRelease? CheckFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        try
        {
            if (!Directory.Exists(folder)) return null;
            var found = new List<AppRelease>();
            // Wird gerade hineinkopiert (noch zum Schreiben offen): nie anbieten. Die Version steht schon am Anfang der EXE,
            // eine halbe Datei startete nicht mehr.
            static bool Arriving(string f) => Library.Scanner.StillBeingWritten(f);
            foreach (var zip in Directory.EnumerateFiles(folder, "Gimbo-Converter*.zip").Concat(Directory.EnumerateFiles(folder, "Gimbo-Konverter*.zip")))
                if (ParseVersion(Path.GetFileNameWithoutExtension(zip)) is { } v && !Arriving(zip)) found.Add(new AppRelease(v, folder, LocalFile: zip));
            foreach (var exe in new[] { ExeName, OldExeName }.Select(n => Path.Combine(folder, n)))
                if (File.Exists(exe) && !Arriving(exe) && ExeVersion(exe) is { } ev) found.Add(new AppRelease(ev, folder, LocalFile: exe));
            return found.OrderByDescending(r => r.Version).FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Update-Ordner (z. B. auf einem NAS) gerade nicht erreichbar: wie "nichts gefunden".
            return null;
        }
    }

    public static Version? ExeVersion(string exe)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            return ParseVersion(info.ProductVersion) ?? ParseVersion(info.FileVersion);
        }
        catch
        {
            return null;
        }
    }

    private static InvalidOperationException StillCopying() =>
        new(L.T("Das Update wird gerade noch in den Update-Ordner kopiert. Es wurde nichts geändert, später erneut.",
                "The update is still being copied into the update folder. Nothing was changed, trying again later."));

    public static AppRelease? NewerThan(Version current, params AppRelease?[] found) =>
        found.Where(r => r is not null && r.Version > Norm(current)).OrderByDescending(r => r!.Version).FirstOrDefault();

    public static async Task<string> PrepareAsync(HttpClient? http, AppRelease release, string exePath, IProgress<double>? progress = null, CancellationToken ct = default, IProgress<string>? detail = null)
    {
        var dir = Path.GetDirectoryName(exePath)!;
        var newExe = exePath + ".new";
        var ext = release.ZipUrl is { } z && !z.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? ".exe" : ".zip";
        var download = Path.Combine(dir, $".gimbo-update-{Guid.NewGuid().ToString("N")[..6]}{ext}");
        try
        {
            string source;
            if (release.LocalFile is { } local)
            {
                // Seit der Suche können Stunden vergangen sein: wird inzwischen eine neuere Datei hineinkopiert, nicht die halbe nehmen.
                if (Library.Scanner.StillBeingWritten(local)) throw StillCopying();
                // Erst kopieren, dann Prüfsumme und Entpacken auf derselben Kopie: ersetzt ein anderer PC die Datei dazwischen,
                // würde sonst eine ungeprüfte Fassung eingesetzt.
                download = Path.Combine(dir, $".gimbo-update-{Guid.NewGuid().ToString("N")[..6]}{Path.GetExtension(local)}");
                var stamp = Jobs.FileReplace.Stamp(local);
                File.Copy(local, download);
                if (Jobs.FileReplace.Stamp(local) != stamp || new FileInfo(download).Length != stamp.Bytes) throw StillCopying();
                source = download;
            }
            else if (release.ZipUrl is { } url && http is not null)
            {
                await Download.DownloadAsync(http, url, download, st =>
                {
                    if (st.Fraction >= 0) progress?.Report(Math.Min(0.9, st.Fraction * 0.9));
                    detail?.Report(st.Text);
                }, ct: ct).ConfigureAwait(false);
                source = download;
            }
            else
            {
                throw new InvalidOperationException(L.T("Keine Quelle für das Update.", "No source for the update."));
            }

            // Update-Ordner: liegt neben der ZIP eine Prüfsumme (.sha256), muss sie passen. Fehlt sie, entscheidet die Versionsprüfung unten.
            if ((release.Sha256 ?? (release.LocalFile is { } lf ? SidecarSha256(lf) : null)) is { Length: 64 } expected)
            {
                string actual;
                await using (var fs = File.OpenRead(source)) actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false)).ToLowerInvariant();
                if (actual != expected)
                    throw new InvalidOperationException(L.T("Das heruntergeladene Update ist beschädigt (Prüfsumme stimmt nicht). Es wurde nichts geändert.",
                                                            "The downloaded update is damaged (checksum mismatch). Nothing was changed."));
            }

            DeleteFile(newExe);
            if (source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(source);
                // Nur das Programm selbst; eine beliebige andere .exe im Paket (z. B. tools/vc_redist.exe) wäre das falsche.
                var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(ExeName, StringComparison.OrdinalIgnoreCase))
                            ?? zip.Entries.FirstOrDefault(e => e.Name.Equals(OldExeName, StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidOperationException(L.T("Im Update fehlt das Programm.", "The update does not contain the program."));
                entry.ExtractToFile(newExe);
            }
            else
            {
                var before = Jobs.FileReplace.Stamp(source);
                File.Copy(source, newExe);
                if (Jobs.FileReplace.Stamp(source) != before || new FileInfo(newExe).Length != before.Bytes) throw StillCopying();
            }
            // Eine schreibgeschützte Quelle vererbt das Attribut; als EXE ließe sie sich beim nächsten Update nicht mehr löschen.
            Jobs.FileReplace.SetReadOnly(newExe, false);
            Retry(() => { using var fs = new FileStream(newExe, FileMode.Open, FileAccess.ReadWrite); fs.Flush(flushToDisk: true); });

            CheckExe(newExe);
            var got = ExeVersion(newExe);
            if (got is null || got < Norm(release.Version))
                throw new InvalidOperationException(L.T($"Das Update hat nicht die erwartete Version {release.VersionText} (gefunden: {got?.ToString(3) ?? "keine"}). Es wurde nichts geändert.",
                                                        $"The update does not have the expected version {release.VersionText} (found: {got?.ToString(3) ?? "none"}). Nothing was changed."));
            progress?.Report(1);
            return newExe;
        }
        catch
        {
            try { DeleteFile(newExe); } catch { }
            throw;
        }
        finally
        {
            try { DeleteFile(download); } catch { }
        }
    }

    /// <summary>Prüfsumme aus „&lt;Datei&gt;.sha256“ oder „&lt;Name&gt;.sha256“ neben der Datei (erstes Wort aus 64 Hex-Zeichen).
    /// null, wenn keine solche Datei daneben liegt; liegt eine da, die keine Prüfsumme enthält, gilt das Update als beschädigt.</summary>
    public static string? SidecarSha256(string file)
    {
        foreach (var side in new[] { file + ".sha256", Path.ChangeExtension(file, ".sha256") })
        {
            if (!File.Exists(side)) continue;
            var hash = File.ReadAllText(side).Split([' ', '\t', '\r', '\n', '*'], StringSplitOptions.RemoveEmptyEntries)
                           .FirstOrDefault(w => w.Length == 64 && w.All(char.IsAsciiHexDigit));
            return hash?.ToLowerInvariant()
                   ?? throw new InvalidOperationException(L.T($"Die Prüfsummendatei {Path.GetFileName(side)} enthält keine Prüfsumme. Es wurde nichts geändert.",
                                                             $"The checksum file {Path.GetFileName(side)} contains no checksum. Nothing was changed."));
        }
        return null;
    }

    /// <summary>Löscht auch schreibgeschützte Dateien (sonst bliebe z. B. eine .exe.old liegen, und jedes weitere Update scheiterte).</summary>
    private static void DeleteFile(string file)
    {
        if (!File.Exists(file)) return;
        Jobs.FileReplace.SetReadOnly(file, false);
        File.Delete(file);
    }

    public static void CheckExe(string file)
    {
        var fi = new FileInfo(file);
        if (!fi.Exists || fi.Length < 1_000_000)
            throw new InvalidOperationException(L.T("Das Update ist unvollständig.", "The update is incomplete."));
        using var fs = fi.OpenRead();
        if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z')
            throw new InvalidOperationException(L.T("Das Update ist kein Windows-Programm.", "The update is not a Windows program."));
    }

    public static void Swap(string exePath, string newExe)
    {
        var old = exePath + ".old";
        DeleteFile(old);
        // Virenscanner halten die frisch entpackte Datei oft kurz fest: mehrmals versuchen.
        MoveWithRetry(exePath, old);
        try
        {
            MoveWithRetry(newExe, exePath);
        }
        catch
        {
            MoveWithRetry(old, exePath);
            throw;
        }
    }

    /// <summary>Macht <see cref="Swap"/> rückgängig: die neue Datei wird wieder zu .new, die alte (laufende) wieder zur EXE.
    /// Scheitert der zweite Schritt, kommt die neue Datei zurück an den Platz der EXE, damit nie gar keine EXE dasteht;
    /// die Ausnahme wird danach weitergereicht (Zustand dann wie nach <see cref="Swap"/>).</summary>
    public static void Unswap(string exePath)
    {
        var old = exePath + ".old";
        if (!File.Exists(old)) return;
        var newExe = exePath + ".new";
        DeleteFile(newExe);
        // Neue EXE weg (Virenscanner-Quarantäne): nur die alte zurücklegen.
        if (!File.Exists(exePath))
        {
            MoveWithRetry(old, exePath);
            return;
        }
        MoveWithRetry(exePath, newExe);
        try
        {
            MoveWithRetry(old, exePath);
        }
        catch
        {
            // Ohne diese Rücknahme fehlte die EXE, und nach dem Beenden startete nichts mehr.
            try { MoveWithRetry(newExe, exePath); } catch { }
            throw;
        }
        try { DeleteFile(newExe); } catch { }
    }

    private static void MoveWithRetry(string from, string to) => Retry(() => File.Move(from, to));

    internal static void Retry(Action move, int attempts = 4)
    {
        for (var i = 1; ; i++)
        {
            try
            {
                move();
                return;
            }
            catch (Exception ex) when (i < attempts && ex is IOException or UnauthorizedAccessException)
            {
                // Virenscanner oder Explorer halten die Datei oft nur kurz fest.
                Thread.Sleep(150 * i);
            }
        }
    }

    public static void CleanupOld(string exePath)
    {
        foreach (var f in new[] { exePath + ".old", exePath + ".new" })
        {
            try { DeleteFile(f); } catch { }
        }
        // Reste abgebrochener Downloads (Absturz, Beenden während des Ladens). Eine gerade geschriebene Datei ist gesperrt und bleibt.
        try
        {
            if (Path.GetDirectoryName(exePath) is { Length: > 0 } dir && Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, ".gimbo-update-*").Concat(Directory.GetFiles(dir, ".gimbo-schreibtest-*")))
                {
                    try { DeleteFile(f); } catch { }
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static bool CanWrite(string exePath)
    {
        try
        {
            var test = Path.Combine(Path.GetDirectoryName(exePath)!, $".gimbo-schreibtest-{Guid.NewGuid().ToString("N")[..6]}");
            File.WriteAllText(test, "");
            File.Delete(test);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
