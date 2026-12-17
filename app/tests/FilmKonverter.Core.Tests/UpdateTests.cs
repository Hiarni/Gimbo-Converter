using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;
using Xunit;

namespace FilmKonverter.Core.Tests;

internal sealed class FakeHandler(Dictionary<string, byte[]> files) : HttpMessageHandler
{
    public List<string> Requested { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var url = request.RequestUri!.ToString();
        Requested.Add(url);
        return Task.FromResult(files.TryGetValue(url, out var body)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

// Je Test entpackt das Update den vollen ffmpeg-Build (mehrere 100 MB): nach jedem Test löschen.
public class FfmpegUpdateTests : TempDirs
{
    private string Dir() => NewTempDir("gimbo-upd-");

    private static string Exe(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;

    private static string Bin => Path.GetDirectoryName(new FfmpegTools_Locator().Ffmpeg)!;

    // Wie das Paket des Spiegels: Ordner ffmpeg-<v>-full_build-shared mit bin\ (ffmpeg, ffprobe, ffplay, DLLs), README daneben.
    // Einmal gebaut (die DLLs des shared-Builds sind groß), der Tag im Release bestimmt den Zielordner.
    private static readonly Lazy<byte[]> SharedPackage = new(() =>
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            const string top = "ffmpeg-9.9.9-full_build-shared";
            zip.CreateEntry($"{top}/README.txt").Open().Dispose();
            zip.CreateEntry($"{top}/bin/").Open().Dispose();
            zip.CreateEntryFromFile(Path.Combine(Bin, Exe("ffmpeg")), $"{top}/bin/{Exe("ffmpeg")}", CompressionLevel.Fastest);
            zip.CreateEntryFromFile(Path.Combine(Bin, Exe("ffprobe")), $"{top}/bin/{Exe("ffprobe")}", CompressionLevel.Fastest);
            using (var w = new StreamWriter(zip.CreateEntry($"{top}/bin/{Exe("ffplay")}").Open())) w.Write("kein ffplay");
            foreach (var dll in Directory.Exists(Bin) ? Directory.GetFiles(Bin, "*.dll") : [])
                zip.CreateEntryFromFile(dll, $"{top}/bin/{Path.GetFileName(dll)}", CompressionLevel.Fastest);
            using (var w = new StreamWriter(zip.CreateEntry($"{top}/lib/avcodec.lib").Open())) w.Write("nicht nötig");
        }
        return ms.ToArray();
    });

    private static byte[] SmallZip()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        using (var w = new StreamWriter(zip.CreateEntry("ffmpeg-9.9.9-full_build-shared/bin/" + Exe("ffmpeg")).Open())) w.Write("x");
        return ms.ToArray();
    }

    internal static string ZipUrl(string version) => $"https://github.com/{FfmpegUpdate.MirrorRepo}/releases/download/{version}/ffmpeg-{version}-full_build-shared.zip";

    internal static string MirrorJson(string version, string sha) => $$"""
        {"tag_name":"{{version}}","draft":false,"prerelease":false,"assets":[
          {"name":"ffmpeg-{{version}}-essentials_build.zip","browser_download_url":"https://github.com/{{FfmpegUpdate.MirrorRepo}}/releases/download/{{version}}/ffmpeg-{{version}}-essentials_build.zip","digest":"sha256:{{new string('1', 64)}}"},
          {"name":"ffmpeg-{{version}}-full_build-shared.7z","browser_download_url":"https://github.com/{{FfmpegUpdate.MirrorRepo}}/releases/download/{{version}}/ffmpeg-{{version}}-full_build-shared.7z","digest":"sha256:{{new string('2', 64)}}"},
          {"name":"ffmpeg-{{version}}-full_build.zip","browser_download_url":"https://github.com/{{FfmpegUpdate.MirrorRepo}}/releases/download/{{version}}/ffmpeg-{{version}}-full_build.zip","digest":"sha256:{{new string('3', 64)}}"},
          {"name":"ffmpeg-{{version}}-full_build-shared.zip","browser_download_url":"{{ZipUrl(version)}}","digest":"sha256:{{sha}}"}]}
        """;

    private static (HttpClient Http, FakeHandler Handler) Server(byte[] zip, string? sha = null, string version = "9.9.9")
    {
        var h = new FakeHandler(new Dictionary<string, byte[]>
        {
            [FfmpegUpdate.LatestUrl.ToString()] = System.Text.Encoding.UTF8.GetBytes(MirrorJson(version, sha ?? Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant())),
            [ZipUrl(version)] = zip,
        });
        return (new HttpClient(h), h);
    }

    private static FfmpegRelease Offer(string version) => new(version, new Uri(ZipUrl(version)), new string('a', 64));

    [Theory]
    [InlineData("9.1.0", "9.0.2-essentials_build-www.gyan.dev", true)]
    [InlineData("9.1.0", "9.0.2-full_build-www.gyan.dev", true)]
    [InlineData("9.0.2", "9.0.2-essentials_build-www.gyan.dev", true)]
    [InlineData("9.0.2", "9.0.2-full_build-www.gyan.dev", false)]
    [InlineData("8.1", "9.0.2-essentials_build-www.gyan.dev", false)]
    [InlineData("9.1.0", null, true)]
    public void Neuere_Fassung_oder_voller_Build_statt_Essentials_gilt_als_Update(string offered, string? current, bool newer) =>
        Assert.Equal(newer, FfmpegUpdate.IsNewer(Offer(offered), current));

    [Fact]
    public void Gleiche_Version_als_Essentials_ist_ein_Update_auf_den_vollen_Build()
    {
        Assert.True(FfmpegUpdate.IsUpgradeToFull(Offer("9.1"), "9.1-essentials_build-www.gyan.dev"));
        Assert.True(FfmpegUpdate.IsUpgradeToFull(Offer("9.2"), "9.1-essentials_build-www.gyan.dev"));
        Assert.False(FfmpegUpdate.IsUpgradeToFull(Offer("9.2"), "9.1-full_build-www.gyan.dev"));
        Assert.False(FfmpegUpdate.IsUpgradeToFull(Offer("9.1"), "9.1-full_build-www.gyan.dev"));
        Assert.Equal("9.1-full_build-shared", Offer("9.1").Build);
    }

    [Theory]
    // Eingebettet (Ordner aus version.txt) gegen geladenes Update (Ordnername): wann fällt der Download weg?
    [InlineData("9.1-full_build-shared", "9.1", true)]                                  // altes Essentials-Update, neue EXE mit vollem Build
    [InlineData("9.1-full_build-shared", "9.1-full_build-shared", true)]
    [InlineData("9.1-essentials_build-www.gyan.dev", "9.1-full_build-shared", false)]   // ältere EXE: geladener voller Build bleibt
    [InlineData("9.1-essentials_build-www.gyan.dev", "9.1", true)]
    [InlineData("9.1-full_build-shared", "9.2", false)]                                 // neueres Update bleibt (wird dann zum vollen Build angeboten)
    [InlineData("9.2-essentials_build-www.gyan.dev", "9.1-full_build-shared", true)]
    [InlineData("unbekannt", "9.1", false)]
    public void Eingebettet_ersetzt_Download_nach_Version_und_Variante(string embedded, string update, bool supersedes) =>
        Assert.Equal(supersedes, FfmpegUpdate.EmbeddedSupersedes(embedded, update));

    [Fact]
    public void Spiegel_nimmt_nur_den_vollen_shared_Build_als_ZIP_mit_Pruefsumme()
    {
        var sha = new string('A', 64);
        var r = FfmpegUpdate.ParseMirror(MirrorJson("9.9.9", sha))!;
        Assert.Equal("9.9.9", r.Version);
        Assert.Equal("GitHub", r.Source);
        Assert.Equal(ZipUrl("9.9.9"), r.ZipUrl.ToString());
        Assert.Equal(new string('a', 64), r.Sha256);
        Assert.Null(FfmpegUpdate.ParseMirror(MirrorJson("9.9.9", sha).Replace("\"digest\":\"sha256:AAAA", "\"x\":\"sha256:AAAA")));
        Assert.Null(FfmpegUpdate.ParseMirror(MirrorJson("9.9.9", sha).Replace(ZipUrl("9.9.9"), ZipUrl("9.9.9").Replace("https://", "http://"))));
        Assert.Null(FfmpegUpdate.ParseMirror(MirrorJson("9.9.9", new string('g', 64))));
        Assert.Null(FfmpegUpdate.ParseMirror(MirrorJson("9.9.9", sha).Replace("\"prerelease\":false", "\"prerelease\":true")));
        Assert.Null(FfmpegUpdate.ParseMirror(MirrorJson("9.9.9", sha).Replace("\"tag_name\":\"9.9.9\"", "\"tag_name\":\"9.9.8\"")));
        Assert.Null(FfmpegUpdate.ParseMirror("<html>"));
        Assert.Null(FfmpegUpdate.ParseMirror("[]"));
    }

    [Fact]
    public async Task Update_wird_geladen_geprueft_und_mit_DLLs_entpackt()
    {
        var reference = (await FfmpegTools.TryLoadAsync(Bin))!;
        var (http, _) = Server(SharedPackage.Value);
        var release = (await FfmpegUpdate.CheckAsync(http))!;
        Assert.Equal("9.9.9", release.Version);
        var root = Dir();
        var progress = new List<double>();
        var folder = await FfmpegUpdate.InstallAsync(http, release, root, reference, new SyncProgress<double>(progress.Add));
        Assert.Equal(Path.Combine(root, "9.9.9-full_build-shared"), folder);
        Assert.NotNull(await FfmpegTools.TryLoadAsync(folder));
        Assert.Equal("9.9.9-full_build-shared", File.ReadAllText(Path.Combine(folder, "version.txt")));
        Assert.False(File.Exists(Path.Combine(folder, Exe("ffplay"))));
        Assert.False(File.Exists(Path.Combine(folder, "README.txt")));
        Assert.False(File.Exists(Path.Combine(folder, "avcodec.lib")));
        foreach (var dll in Directory.GetFiles(Bin, "*.dll"))
            Assert.True(File.Exists(Path.Combine(folder, Path.GetFileName(dll))), Path.GetFileName(dll));
        Assert.Equal(1, progress[^1]);
        Assert.Equal([folder], Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public async Task Zurueck_zur_vorherigen_Fassung_behaelt_beide_Ordner_mit_DLLs()
    {
        var root = Dir();
        var (http1, _) = Server(SharedPackage.Value, version: "9.9.8");
        var older = await FfmpegUpdate.InstallAsync(http1, (await FfmpegUpdate.CheckAsync(http1))!, root, null);
        var (http2, _) = Server(SharedPackage.Value, version: "9.9.9");
        var newer = await FfmpegUpdate.InstallAsync(http2, (await FfmpegUpdate.CheckAsync(http2))!, root, null);
        Assert.NotEqual(older, newer);
        // Aktiv: newer, vorherige: older (so ruft SwitchBundledAsync das Aufräumen auf).
        FfmpegUpdate.Prune(root, newer, older);
        Assert.NotNull(await FfmpegTools.TryLoadAsync(newer));
        // „Zurück zur vorherigen“: older wird aktiv, newer fällt beim nächsten Aufräumen weg.
        FfmpegUpdate.Prune(root, older, "");
        Assert.False(Directory.Exists(newer));
        var back = (await FfmpegTools.TryLoadAsync(older))!;
        Assert.Equal(Directory.GetFiles(Bin, "*.dll").Length, Directory.GetFiles(older, "*.dll").Length);
        Assert.NotEmpty(back.Encoders);
    }

    [Fact]
    public async Task Falsche_Pruefsumme_aendert_nichts()
    {
        var (http, _) = Server(SmallZip(), sha: new string('0', 64));
        var root = Dir();
        var release = (await FfmpegUpdate.CheckAsync(http))!;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => FfmpegUpdate.InstallAsync(http, release, root, null));
        Assert.Contains("Prüfsumme", ex.Message);
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public async Task Ohne_ffprobe_im_Paket_aendert_sich_nichts()
    {
        var (http, _) = Server(SmallZip());
        var root = Dir();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () => await FfmpegUpdate.InstallAsync(http, (await FfmpegUpdate.CheckAsync(http))!, root, null));
        Assert.Contains(Exe("ffprobe"), ex.Message);
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public async Task Spiegel_nicht_erreichbar_kein_Rueckfall()
    {
        var h = new FakeHandler([]);
        using var http = new HttpClient(h);
        await Assert.ThrowsAsync<HttpRequestException>(() => FfmpegUpdate.CheckAsync(http));
        var root = Dir();
        await Assert.ThrowsAnyAsync<Exception>(() => FfmpegUpdate.InstallAsync(http, Offer("9.9.9"), root, null));
        Assert.DoesNotContain(h.Requested, u => u.Contains("gyan.dev", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public async Task Fehlt_der_neuen_Fassung_etwas_bleibt_die_bisherige()
    {
        var dir = Path.GetDirectoryName(new FfmpegTools_Locator().Ffmpeg)!;
        var reference = (await FfmpegTools.TryLoadAsync(dir))!;
        var candidate = (await FfmpegTools.TryLoadAsync(dir))!;
        Assert.Empty(await FfmpegUpdate.MissingAsync(candidate, reference));

        reference.Encoders.Add("libx264");
        reference.Encoders.Add("libsvtav1");
        reference.Bsfs.Add("hevc_metadata");
        candidate.Encoders.Remove("libx264");
        candidate.Encoders.Remove("libsvtav1");
        candidate.Bsfs.Remove("hevc_metadata");
        var missing = await FfmpegUpdate.MissingAsync(candidate, reference);
        Assert.Contains("libx264", missing);
        Assert.Contains("libsvtav1", missing);
        Assert.Contains("hevc_metadata", missing);
        // Ein Update darf nie still auf einen Build ohne SVT-AV1 oder libplacebo (Essentials) zurückfallen.
        Assert.Contains("libsvtav1", FfmpegUpdate.WantedEncoders);
        Assert.Contains("libplacebo", FfmpegUpdate.WantedFilters);

        reference.Encoders.Remove("libx264");
        reference.Encoders.Remove("libsvtav1");
        reference.Bsfs.Remove("hevc_metadata");
        Assert.Empty(await FfmpegUpdate.MissingAsync(candidate, reference));
    }

    [Fact]
    public void Aufraeumen_behaelt_aktive_und_vorherige()
    {
        var root = Dir();
        foreach (var v in new[] { "8.0", "8.1", "9.0" }) Directory.CreateDirectory(Path.Combine(root, v));
        FfmpegUpdate.Prune(root, Path.Combine(root, "9.0"), Path.Combine(root, "8.1"), null);
        Assert.Equal(["8.1", "9.0"], Directory.GetDirectories(root).Select(Path.GetFileName).OrderBy(x => x).ToArray());
    }

    [SkippableFact]
    public async Task Echte_Quelle_liefert_ein_brauchbares_Paket()
    {
        Skip.If(Environment.GetEnvironmentVariable("GIMBO_NET_TESTS") != "1" || !OperatingSystem.IsWindows(), "Nur mit GIMBO_NET_TESTS=1 unter Windows (lädt aus dem Netz).");
        using var http = FfmpegUpdate.CreateClient();
        // Im Workflow teilen sich viele Läufe eine IP; mit Token greift das Abfragelimit der GitHub-API nicht.
        if (Environment.GetEnvironmentVariable("GH_TOKEN") is { Length: > 0 } token)
            http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        var release = await FfmpegUpdate.CheckAsync(http);
        Assert.NotNull(release);
        Assert.Equal("GitHub", release!.Source);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var folder = await FfmpegUpdate.InstallAsync(http, release!, Dir(), null);
        Console.WriteLine($"ffmpeg {release.Version} von {release.Source} in {sw.Elapsed.TotalSeconds:0.0} s");
        var tools = (await FfmpegTools.TryLoadAsync(folder))!;
        Assert.Contains("hevc_nvenc", tools.Encoders);
        Assert.Contains("hevc_amf", tools.Encoders);
        Assert.Contains("libsvtav1", tools.Encoders);
        Assert.Contains("dovi_rpu", tools.Bsfs);
        Assert.Contains("libplacebo", await tools.FiltersAsync());
        Assert.NotEmpty(Directory.GetFiles(folder, "*.dll"));
    }
}

internal sealed class FfmpegTools_Locator
{
    public string Ffmpeg { get; } = Path.Combine(Environment.GetEnvironmentVariable("FFMPEG_DIR") is { Length: > 0 } d ? d : "/usr/bin", OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
}

public class AppUpdateTests : TempDirs
{
    private string Dir() => NewTempDir("gimbo-app-");

    /// <summary>Ein echtes Windows-Programm mit Versionsangabe (eine Bibliothek der Laufzeit, Version 10 oder neuer, also
    /// neuer als jede angebotene Testversion), auf mindestens 1,2 MB aufgefüllt; Byte 5 (im DOS-Kopf ohne Bedeutung) kennzeichnet die Fassung.</summary>
    internal static byte[] FakeExe(byte fill)
    {
        var pe = File.ReadAllBytes(typeof(System.Text.Json.JsonSerializer).Assembly.Location);
        var b = new byte[Math.Max(pe.Length, 1_200_000)];
        Array.Fill(b, fill);
        pe.CopyTo(b, 0);
        b[5] = fill;
        return b;
    }

    internal static byte[] Zip(byte[] exe, string name = AppUpdate.ExeName)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        using (var s = zip.CreateEntry(name).Open()) s.Write(exe);
        return ms.ToArray();
    }

    [Theory]
    [InlineData("v2.1.1", "2.1.1")]
    [InlineData("v2.2", "2.2.0")]
    [InlineData("Gimbo-Konverter-v2.10.3", "2.10.3")]
    [InlineData("2.1.1.0", "2.1.1")]
    [InlineData("keine", null)]
    public void Version_wird_erkannt(string text, string? expected) => Assert.Equal(expected, AppUpdate.ParseVersion(text)?.ToString(3));

    [Fact]
    public void GitHub_Antwort_wird_gelesen()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var json = ReleaseJson(Signed(key, ("Gimbo-Converter-v2.2.0.zip", Sha)));
        var r = AppUpdate.ParseGitHub(json, pub)!;
        Assert.Equal("2.2.0", r.VersionText);
        Assert.Equal(Sha, r.Sha256);
        Assert.StartsWith("Notizen", r.Notes);
        Assert.EndsWith("Gimbo-Converter-v2.2.0.zip", r.ZipUrl!.ToString());
        Assert.Null(AppUpdate.ParseGitHub(json.Replace("\"prerelease\":false", "\"prerelease\":true"), pub));
        Assert.Null(AppUpdate.ParseGitHub(json.Replace("https://", "http://"), pub));
        Assert.Null(AppUpdate.ParseGitHub(json.Replace("\"digest\":\"sha256:", "\"x\":\""), pub));
        Assert.Null(AppUpdate.ParseGitHub(json.Replace("sha256:ABCDEF", "sha256:ABCDE"), pub));
    }

    private const string Sha = "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789";

    private static string Signed(ECDsa key, params (string Name, string Sha)[] packages) =>
        "Notizen\n\n<!-- gimbo-signature\n" + string.Join("\n", packages.Select(p =>
            $"{p.Name} {Convert.ToBase64String(key.SignData(System.Text.Encoding.UTF8.GetBytes($"{p.Name}\n{p.Sha}"), HashAlgorithmName.SHA256))}")) + "\n-->\n";

    private static string ReleaseJson(string body, string asset = "Gimbo-Converter-v2.2.0.zip") => $$"""
        {"tag_name":"v2.2.0","draft":false,"prerelease":false,"body":{{System.Text.Json.JsonSerializer.Serialize(body)}},
         "assets":[{"name":"{{asset}}","digest":"sha256:ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef0123456789",
                    "browser_download_url":"https://github.com/Hiarni/Gimbo-Converter/releases/download/v2.2.0/{{asset}}"}]}
        """;

    [Fact]
    public void Update_zeigt_die_Neuerungen_aus_den_Release_Notizen()
    {
        const string notes = "### <img alt=\"DE\"> Deutsch\r\n\r\n* Neu: **Signatur** für [Updates](https://x)\r\n* Zweiter Punkt\r\n\r\n<details>\r\n| Bereich | Was |\r\n|---|---|\r\n"
                             + "| <picture>a</picture> | Fix eins |\r\n| <picture>b</picture> | Fix zwei |\r\n</details>\r\n\r\n**Setup** (empfohlen): …\r\n"
                             + "### <img alt=\"GB\"> English\r\n\r\n* New: signature\r\n\r\n| <picture>a</picture> | fix |\r\n\r\n<!-- gimbo-signature\r\nGimbo-Converter-v2.2.0.zip abc=\r\n-->\r\n";
        Assert.Equal("✓  Neu: Signatur für Updates\n✓  Zweiter Punkt\nund 2 Fehlerbehebungen", ReleaseNotes.Summary(notes));
        Assert.Equal("1 Fehlerbehebung", ReleaseNotes.Summary("### Deutsch\n| <picture>a</picture> | Fix |\n### English\n"));
        Assert.Equal("Keine Versionshinweise verfügbar.", ReleaseNotes.Summary(null));
        Assert.Equal("Keine Versionshinweise verfügbar.", ReleaseNotes.Summary("Nur Text"));
    }

    [Fact]
    public void Eingebauter_Changelog_liest_jede_Version_in_beiden_Sprachen()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CHANGELOG.md"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var de = ReleaseNotes.ParseChangelog(File.ReadAllText(Path.Combine(dir!.FullName, "CHANGELOG.md")));
        var en = ReleaseNotes.ParseChangelog(File.ReadAllText(Path.Combine(dir.FullName, "CHANGELOG.en.md")));
        Assert.True(de.Count > 30);
        Assert.Equal(de.Select(e => e.Version), en.Select(e => e.Version));
        Assert.Equal(de.Select(e => (e.Points.Length, e.Fixes.Length)), en.Select(e => (e.Points.Length, e.Fixes.Length)));
        Assert.All(de, e => Assert.True(e.Points.Length + e.Fixes.Length > 0, e.Version));
        var v400 = de.Single(e => e.Version == "4.0.0");
        Assert.Equal((4, 30), (v400.Points.Length, v400.Fixes.Length));
        Assert.DoesNotContain(de.SelectMany(e => e.Points.Concat(e.Fixes)), p => p.Contains("**") || p.Contains('|') || p.Contains("<picture"));
    }

    [Fact]
    public void Update_ohne_passende_Gimbo_Signatur_wird_abgelehnt()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        foreach (var json in new[]
        {
            ReleaseJson("Notizen ohne Signatur"),
            ReleaseJson(Signed(key, ("Gimbo-Converter-v2.2.0.zip", new string('e', 64)))),     // Signatur über eine andere Prüfsumme
            ReleaseJson(Signed(key, ("Gimbo-Converter-v2.1.0.zip", Sha)), "Gimbo-Converter-v2.1.0.zip"), // altes Paket unter neuem Tag
        })
            Assert.Contains("Gimbo", Assert.Throws<InvalidOperationException>(() => AppUpdate.ParseGitHub(json, pub)).Message);
        // Mit einem fremden Schlüssel signiert: der eingebaute Gimbo-Schlüssel passt nicht.
        Assert.Throws<InvalidOperationException>(() => AppUpdate.ParseGitHub(ReleaseJson(Signed(key, ("Gimbo-Converter-v2.2.0.zip", Sha)))));
    }

    [Fact]
    public async Task Privates_oder_fehlendes_Release_gibt_eine_verstaendliche_Meldung()
    {
        using var http = new HttpClient(new FakeHandler([]));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdate.CheckGitHubAsync(http));
        Assert.Contains("GitHub", ex.Message);
    }

    [Fact]
    public void Netzwerkordner_neueste_ZIP_zaehlt()
    {
        var dir = Dir();
        File.WriteAllBytes(Path.Combine(dir, "Gimbo-Konverter-v2.1.1.zip"), Zip(FakeExe(1)));
        File.WriteAllBytes(Path.Combine(dir, "Gimbo-Converter-v2.3.0.zip"), Zip(FakeExe(3)));
        File.WriteAllBytes(Path.Combine(dir, "Gimbo-Konverter-v2.2.0.zip"), Zip(FakeExe(2)));
        File.WriteAllText(Path.Combine(dir, "Notizen.zip"), "x");
        var r = AppUpdate.CheckFolder(dir)!;
        Assert.Equal("2.3.0", r.VersionText);
        Assert.Null(AppUpdate.CheckFolder(Path.Combine(dir, "gibt-es-nicht")));
        Assert.Equal("2.3.0", AppUpdate.NewerThan(new Version(2, 1, 1), r, null)!.VersionText);
        Assert.Null(AppUpdate.NewerThan(new Version(2, 3, 0), r));
    }

    [Fact]
    public async Task Update_aus_dem_Ordner_wird_geprueft_und_getauscht()
    {
        var app = Dir();
        var exe = Path.Combine(app, AppUpdate.ExeName);
        File.WriteAllBytes(exe, FakeExe(1));
        var share = Dir();
        File.WriteAllBytes(Path.Combine(share, "Gimbo-Konverter-v2.2.0.zip"), Zip(FakeExe(2)));

        var newExe = await AppUpdate.PrepareAsync(null, AppUpdate.CheckFolder(share)!, exe);
        Assert.Equal(1, File.ReadAllBytes(exe)[5]);
        AppUpdate.Swap(exe, newExe);
        Assert.Equal(2, File.ReadAllBytes(exe)[5]);
        Assert.True(File.Exists(exe + ".old"));
        AppUpdate.CleanupOld(exe);
        Assert.Equal([AppUpdate.ExeName], Directory.GetFiles(app).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public async Task Alter_Programmname_wird_erkannt_und_behalten()
    {
        var share = Dir();
        var app = Dir();
        var exe = Path.Combine(app, AppUpdate.OldExeName);
        File.WriteAllBytes(exe, FakeExe(1));
        File.WriteAllBytes(Path.Combine(share, "Gimbo-Converter-v2.5.0.zip"), Zip(FakeExe(2)));
        var newExe = await AppUpdate.PrepareAsync(null, AppUpdate.CheckFolder(share)!, exe);
        AppUpdate.Swap(exe, newExe);
        AppUpdate.CleanupOld(exe);
        Assert.Equal([AppUpdate.OldExeName], Directory.GetFiles(app).Select(Path.GetFileName).ToArray());
        Assert.Equal(2, File.ReadAllBytes(exe)[5]);
    }

    [Fact]
    public async Task Download_mit_falscher_Pruefsumme_oder_kaputter_Datei_aendert_nichts()
    {
        var app = Dir();
        var exe = Path.Combine(app, AppUpdate.ExeName);
        File.WriteAllBytes(exe, FakeExe(1));
        var zip = Zip(FakeExe(2));
        var url = new Uri("https://example.invalid/Gimbo-Konverter-v2.2.0.zip");
        using var http = new HttpClient(new FakeHandler(new() { [url.ToString()] = zip }));

        var wrong = new AppRelease(new Version(2, 2, 0), "GitHub", ZipUrl: url, Sha256: new string('0', 64));
        await Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdate.PrepareAsync(http, wrong, exe));

        var broken = Path.Combine(Dir(), "Gimbo-Konverter-v2.2.0.zip");
        File.WriteAllBytes(broken, Zip(new byte[5000]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdate.PrepareAsync(null, new AppRelease(new Version(2, 2, 0), "x", LocalFile: broken), exe));

        Assert.Equal([AppUpdate.ExeName], Directory.GetFiles(app).Select(Path.GetFileName).ToArray());
        Assert.Equal(1, File.ReadAllBytes(exe)[5]);

        var right = wrong with { Sha256 = Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant() };
        var newExe = await AppUpdate.PrepareAsync(http, right, exe);
        Assert.Equal(2, File.ReadAllBytes(newExe)[5]);
    }

    [Fact]
    public void Scheitert_der_Tausch_bleibt_die_alte_EXE_am_Platz()
    {
        var app = Dir();
        var exe = Path.Combine(app, AppUpdate.ExeName);
        File.WriteAllBytes(exe, FakeExe(1));
        Assert.ThrowsAny<IOException>(() => AppUpdate.Swap(exe, Path.Combine(app, "fehlt.new")));
        Assert.Equal(1, File.ReadAllBytes(exe)[5]);
        Assert.False(File.Exists(exe + ".old"));
    }

    [Fact]
    public void Unswap_legt_die_alte_EXE_zurueck()
    {
        var app = Dir();
        var exe = Path.Combine(app, AppUpdate.ExeName);
        File.WriteAllBytes(exe, FakeExe(1));
        File.WriteAllBytes(exe + ".new", FakeExe(2));
        AppUpdate.Swap(exe, exe + ".new");
        AppUpdate.Unswap(exe);
        Assert.Equal(1, File.ReadAllBytes(exe)[5]);
        Assert.Equal([AppUpdate.ExeName], Directory.GetFiles(app).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void Scheitert_das_Zuruecklegen_bleibt_eine_EXE_am_Platz()
    {
        var app = Dir();
        var exe = Path.Combine(app, AppUpdate.ExeName);
        File.WriteAllBytes(exe, FakeExe(1));
        File.WriteAllBytes(exe + ".new", FakeExe(2));
        AppUpdate.Swap(exe, exe + ".new");
        // .old gesperrt: der zweite Schritt (.old -> EXE) scheitert.
        using (new FileStream(exe + ".old", FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => AppUpdate.Unswap(exe));
        Assert.True(File.Exists(exe));
        Assert.Equal(2, File.ReadAllBytes(exe)[5]);
        Assert.True(File.Exists(exe + ".old"));
        Assert.False(File.Exists(exe + ".new"));
    }
}
