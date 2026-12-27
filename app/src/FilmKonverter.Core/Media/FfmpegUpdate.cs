using System.IO.Compression;
using System.Text.Json;
using System.Security.Cryptography;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Media;

/// <summary>Ein ffmpeg-Paket des GitHub-Spiegels von gyan.dev (voller Build mit gemeinsamen DLLs), Prüfsumme aus der GitHub-API.</summary>
public sealed record FfmpegRelease(string Version, Uri ZipUrl, string Sha256)
{
    public string Source { get; init; } = "GitHub";

    /// <summary>Version mit Variante, z. B. „9.1-full_build-shared“; Name des Zielordners und Inhalt von version.txt.</summary>
    public string Build => Version + "-" + FfmpegUpdate.Variant;

    public Version? Parsed => FfmpegLocator.ParseVersion(Version);
}

public static class FfmpegUpdate
{
    public const string MirrorRepo = "GyanD/codexffmpeg";

    /// <summary>Voller Build mit gemeinsamen DLLs: hat libsvtav1, libplacebo und Vulkan (dem „Essentials“-Build fehlen sie).
    /// gyan.dev selbst bietet ihn nur als .7z an, deshalb gibt es keinen Rückfall dorthin.</summary>
    public const string Variant = "full_build-shared";

    public static readonly Uri LatestUrl = new($"https://api.github.com/repos/{MirrorRepo}/releases/latest");

    public static readonly string[] WantedEncoders = ["hevc_nvenc", "hevc_amf", "hevc_qsv", "libx265", "h264_nvenc", "h264_amf", "h264_qsv", "libx264", "av1_nvenc", "av1_amf", "av1_qsv", "libsvtav1", "libmp3lame", "aac", "ac3", "eac3", "flac"];
    public static readonly string[] WantedFilters = ["scale", "zscale", "tonemap", "bwdif", "ssim", "scale_cuda", "bwdif_cuda", "libplacebo"];
    public static readonly string[] WantedBsfs = ["dovi_rpu", "hevc_metadata", "h264_metadata"];

    public static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GimboKonverter");
        return http;
    }

    /// <summary>Neuestes Release des Spiegels; nicht erreichbar wirft, null heißt erreichbar, aber ohne passendes Paket mit Prüfsumme.</summary>
    public static async Task<FfmpegRelease?> CheckAsync(HttpClient http, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(30));
        using var req = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var resp = await http.SendAsync(req, cts.Token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        return ParseMirror(await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false));
    }

    /// <summary>Liest ein Release der GitHub-API: genau „ffmpeg-&lt;tag&gt;-full_build-shared.zip“, nur über https und mit sha256-Digest.</summary>
    public static FfmpegRelease? ParseMirror(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("draft", out var dr) && dr.ValueKind == JsonValueKind.True) return null;
            if (root.TryGetProperty("prerelease", out var pr) && pr.ValueKind == JsonValueKind.True) return null;
            var tag = root.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? (t.GetString() ?? "").Trim() : "";
            if (tag.Length is 0 or >= 40 || FfmpegLocator.ParseVersion(tag) is null || tag.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))) return null;
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            var wanted = $"ffmpeg-{tag}-{Variant}.zip";
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (!name.Equals(wanted, StringComparison.OrdinalIgnoreCase)) continue;
                var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                var digest = a.TryGetProperty("digest", out var d) ? d.GetString() : null;
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
                if (digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) || digest.Length != 71
                    || !digest[7..].All(char.IsAsciiHexDigit)) continue;
                return new FfmpegRelease(tag, uri, digest[7..].ToLowerInvariant());
            }
        }
        catch (JsonException)
        {
        }
        return null;
    }

    /// <summary>Voller Build (gyan.dev „full_build“, statisch oder shared)? Erkannt an Versionstext oder Ordnername.</summary>
    public static bool IsFullBuild(string? versionOrFolder) =>
        (versionOrFolder ?? "").Contains("full_build", StringComparison.OrdinalIgnoreCase);

    /// <summary>Neuere Version oder gleiche Version, aber bisher nur der Essentials-Build (dann ist der volle Build das Update).</summary>
    public static bool IsNewer(FfmpegRelease release, string? current) =>
        release.Parsed is { } r && (FfmpegLocator.ParseVersion(current) is not { } c || r > c || (r == c && !IsFullBuild(current)));

    public static readonly TimeSpan LaterFor = TimeSpan.FromDays(7);

    /// <summary>Soll nach diesem Update gefragt werden? Nicht bei der Version, von der zurückgestellt oder die übersprungen wurde (erst eine neuere), und nicht vor Ablauf von „Später“.</summary>
    public static bool ShouldAsk(FfmpegRelease release, string rolledBack, string skipped, DateTime laterUntilUtc, DateTime nowUtc)
    {
        bool Left(string version) => version.Length > 0 && !(release.Parsed is { } r && FfmpegLocator.ParseVersion(version) is { } v && r > v);
        if (Left(rolledBack) || Left(skipped)) return false;
        // Stand die Uhr einmal in der Zukunft, liegt das Ende weiter weg als „Später“ je reicht: dann doch fragen.
        return laterUntilUtc <= nowUtc || laterUntilUtc - nowUtc > LaterFor;
    }

    /// <summary>Das Angebot bringt den vollen Build, die aktive Fassung ist keiner (z. B. das bisher eingebettete Essentials).</summary>
    public static bool IsUpgradeToFull(FfmpegRelease release, string? current) =>
        IsNewer(release, current) && !IsFullBuild(current);

    /// <summary>Macht das eingebettete ffmpeg einen geladenen Stand überflüssig? Bei gleicher Version zählt die Variante: ein voller Build
    /// geht vor Essentials (alte Update-Ordner heißen nur „9.1“).</summary>
    public static bool EmbeddedSupersedes(string embeddedFolderName, string updateFolderName)
    {
        if (FfmpegLocator.ParseVersion(embeddedFolderName) is not { } emb || FfmpegLocator.ParseVersion(updateFolderName) is not { } upd) return false;
        return emb > upd || (emb == upd && (IsFullBuild(embeddedFolderName) || !IsFullBuild(updateFolderName)));
    }

    private static async Task DownloadCheckedAsync(HttpClient http, FfmpegRelease release, string zipFile, IProgress<double>? progress, IProgress<string>? detail, CancellationToken ct)
    {
        await Download.DownloadAsync(http, release.ZipUrl, zipFile, s =>
        {
            if (s.Fraction >= 0) progress?.Report(Math.Min(0.95, s.Fraction * 0.95));
            detail?.Report(s.Text);
        }, ct: ct).ConfigureAwait(false);

        string actual;
        await using (var fs = File.OpenRead(zipFile)) actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false)).ToLowerInvariant();
        if (actual != release.Sha256.ToLowerInvariant())
            throw new InvalidOperationException(L.T("Die heruntergeladene Datei ist beschädigt (Prüfsumme stimmt nicht). Es wurde nichts geändert.",
                                                    "The downloaded file is damaged (checksum mismatch). Nothing was changed."));
    }

    /// <summary>Alle Dateien aus dem ffmpeg-Ordner im Paket (ffmpeg, ffprobe und die gemeinsamen DLLs), ohne ffplay.</summary>
    public static List<ZipArchiveEntry> BinEntries(ZipArchive zip)
    {
        var exe = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        var probe = OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe";
        static string DirOf(ZipArchiveEntry e) { var f = e.FullName.Replace('\\', '/'); return f[..(f.Length - e.Name.Length)]; }
        var ff = zip.Entries.FirstOrDefault(e => e.Name.Equals(exe, StringComparison.OrdinalIgnoreCase) && DirOf(e).EndsWith("bin/", StringComparison.OrdinalIgnoreCase))
                 ?? zip.Entries.FirstOrDefault(e => e.Name.Equals(exe, StringComparison.OrdinalIgnoreCase))
                 ?? throw new InvalidOperationException(L.T($"{exe} fehlt im Paket.", $"{exe} is missing in the package."));
        var dir = DirOf(ff);
        var invalid = Path.GetInvalidFileNameChars();
        var files = zip.Entries.Where(e => e.Name.Length > 0 && e.Name is not ("." or "..") && !e.Name.Any(c => invalid.Contains(c))
                                           && string.Equals(DirOf(e), dir, StringComparison.OrdinalIgnoreCase)
                                           && !Path.GetFileNameWithoutExtension(e.Name).Equals("ffplay", StringComparison.OrdinalIgnoreCase)
                                           && !e.Name.Equals("version.txt", StringComparison.OrdinalIgnoreCase))
                               .ToList();
        if (!files.Any(e => e.Name.Equals(probe, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(L.T($"{probe} fehlt im Paket.", $"{probe} is missing in the package."));
        return files;
    }

    public static async Task<string> InstallAsync(HttpClient http, FfmpegRelease release, string root, FfmpegTools? reference,
        IProgress<double>? progress = null, CancellationToken ct = default, IProgress<string>? detail = null)
    {
        Directory.CreateDirectory(root);
        var stamp = Guid.NewGuid().ToString("N")[..6];
        var zipFile = Path.Combine(root, $"download-{stamp}.zip");
        var temp = Path.Combine(root, $"{Safe(release.Build)}.tmp-{stamp}");
        try
        {
            await DownloadCheckedAsync(http, release, zipFile, progress, detail, ct).ConfigureAwait(false);

            Directory.CreateDirectory(temp);
            using (var zip = ZipFile.OpenRead(zipFile))
            {
                foreach (var entry in BinEntries(zip))
                {
                    ct.ThrowIfCancellationRequested();
                    var dest = Path.Combine(temp, entry.Name);
                    entry.ExtractToFile(dest, overwrite: true);
                    if (!OperatingSystem.IsWindows() && entry.Name is "ffmpeg" or "ffprobe")
                        File.SetUnixFileMode(dest, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }
            await File.WriteAllTextAsync(Path.Combine(temp, "version.txt"), release.Build, ct).ConfigureAwait(false);

            var tools = await FfmpegTools.TryLoadAsync(temp, ct).ConfigureAwait(false)
                        ?? throw new InvalidOperationException(L.T("Die neue Fassung startet nicht. Es wurde nichts geändert.", "The new version does not start. Nothing was changed."));
            var missing = await MissingAsync(tools, reference, ct).ConfigureAwait(false);
            if (missing.Count > 0)
                throw new InvalidOperationException(L.T($"Der neuen Fassung fehlt, was Gimbo braucht: {string.Join(", ", missing)}. Es bleibt die bisherige.",
                                                        $"The new version lacks what Gimbo needs: {string.Join(", ", missing)}. The current one stays."));

            var target = Path.Combine(root, Safe(release.Build));
            target = Place(temp, target, stamp);
            progress?.Report(1);
            return target;
        }
        finally
        {
            try { if (File.Exists(zipFile)) File.Delete(zipFile); } catch { }
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch { }
        }
    }

    /// <summary>Legt den geprüften Ordner <paramref name="temp"/> unter <paramref name="target"/> ab. Ein vorhandener gleicher Ordner wird
    /// beiseitegelegt statt gelöscht (läuft ffmpeg daraus, bliebe er sonst halb gelöscht), notfalls kommt die neue Fassung unter eigenen Namen.</summary>
    public static string Place(string temp, string target, string stamp)
    {
        // Frisch entpackt hält der Virenscanner die Dateien oft kurz fest: mehrmals versuchen.
        if (!Directory.Exists(target))
        {
            AppUpdate.Retry(() => Directory.Move(temp, target));
            return target;
        }
        var aside = $"{target}.alt-{stamp}";
        try
        {
            Directory.Move(target, aside);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var other = $"{target}-{stamp}";
            AppUpdate.Retry(() => Directory.Move(temp, other));
            return other;
        }
        try
        {
            AppUpdate.Retry(() => Directory.Move(temp, target));
        }
        catch
        {
            try { Directory.Move(aside, target); } catch { }
            throw;
        }
        try { Directory.Delete(aside, recursive: true); } catch { }
        return target;
    }

    public static async Task<List<string>> MissingAsync(FfmpegTools candidate, FfmpegTools? reference, CancellationToken ct = default)
    {
        var missing = new List<string>();
        var refEnc = reference?.Encoders ?? new HashSet<string>(["libx265", "libx264"], StringComparer.OrdinalIgnoreCase);
        missing.AddRange(WantedEncoders.Where(e => refEnc.Contains(e) && !candidate.Encoders.Contains(e)));
        var refBsf = reference?.Bsfs ?? new HashSet<string>(["hevc_metadata"], StringComparer.OrdinalIgnoreCase);
        missing.AddRange(WantedBsfs.Where(b => refBsf.Contains(b) && !candidate.Bsfs.Contains(b)));
        var candFilters = await candidate.FiltersAsync(ct).ConfigureAwait(false);
        var refFilters = reference is null ? new HashSet<string>(["scale"], StringComparer.OrdinalIgnoreCase) : await reference.FiltersAsync(ct).ConfigureAwait(false);
        missing.AddRange(WantedFilters.Where(f => refFilters.Contains(f) && !candFilters.Contains(f)));
        return missing;
    }

    public static void Prune(string root, params string?[] keep)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            var keepSet = keep.Where(k => !string.IsNullOrEmpty(k)).Select(k => Path.GetFullPath(k!).TrimEnd('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var d in Directory.GetDirectories(root))
            {
                if (keepSet.Contains(Path.GetFullPath(d).TrimEnd('\\', '/'))) continue;
                try { Directory.Delete(d, recursive: true); } catch { }
            }
            CleanupDownloads(root, TimeSpan.Zero);
        }
        catch { }
    }

    /// <summary>Entfernt Reste abgebrochener Updates („download-*.zip“, „*.tmp-*“, „*.alt-*“) älter als <paramref name="olderThan"/>; gerade geschriebene Dateien sind gesperrt und bleiben.</summary>
    // asideOlderThan: „*.alt-*“ ist nach einem Abbruch mitten im Tausch womöglich die einzige Kopie der bisherigen Version.
    public static void CleanupDownloads(string root, TimeSpan olderThan, TimeSpan? asideOlderThan = null)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            var cut = DateTime.UtcNow - olderThan;
            var asideCut = DateTime.UtcNow - (asideOlderThan ?? olderThan);
            foreach (var f in Directory.GetFiles(root, "download-*.zip"))
            {
                try { if (File.GetLastWriteTimeUtc(f) <= cut) File.Delete(f); } catch { }
            }
            foreach (var d in Directory.GetDirectories(root, "*.tmp-*"))
            {
                try { if (Directory.GetLastWriteTimeUtc(d) <= cut) Directory.Delete(d, recursive: true); } catch { }
            }
            foreach (var d in Directory.GetDirectories(root, "*.alt-*"))
            {
                try { if (Directory.GetLastWriteTimeUtc(d) <= asideCut) Directory.Delete(d, recursive: true); } catch { }
            }
        }
        catch { }
    }

    internal static string Safe(string version)
    {
        var s = string.Concat(version.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ' ' ? '_' : c));
        return s.Length == 0 ? "ffmpeg" : s;
    }
}
