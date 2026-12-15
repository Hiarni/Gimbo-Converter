using System.Text.Json;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

public sealed class TargetQualitySearchTests
{
    private static Func<int, CancellationToken, Task<double?>> Curve(Func<int, double?> f, List<int>? calls = null) => (o, _) =>
    {
        calls?.Add(o);
        return Task.FromResult(f(o));
    };

    [Fact]
    public async Task Findet_den_sparsamsten_Wert_ueber_dem_Ziel()
    {
        var calls = new List<int>();
        var r = await TargetQuality.SearchAsync(8, 0.985, Curve(o => 0.995 - 0.002 * o, calls));
        Assert.Equal(TargetQualityOutcome.Found, r.Outcome);
        Assert.Equal(5, r.Offset);
        Assert.Equal(0.985, r.Ssim!.Value, 6);
        Assert.True(calls.Count <= 4, string.Join(",", calls));
        Assert.Equal(calls.Count, r.Probes);
    }

    [Fact]
    public async Task Jede_Schwelle_wird_mit_hoechstens_vier_Proben_exakt_getroffen()
    {
        // Treppe: bis einschließlich k erreicht das Ziel, danach nicht mehr (k = -1: nie, k = 8: immer).
        for (var k = -1; k <= 8; k++)
        {
            var calls = new List<int>();
            var kk = k;
            var r = await TargetQuality.SearchAsync(8, 0.98, Curve(o => o <= kk ? 0.99 : 0.97, calls));
            Assert.True(calls.Count <= 4, $"k={k}: {string.Join(",", calls)}");
            Assert.Equal(calls.Distinct().Count(), calls.Count);
            if (k < 0)
            {
                Assert.Equal(TargetQualityOutcome.NotReached, r.Outcome);
                Assert.Equal(0, r.Offset);
                Assert.Contains(0, calls);
                Assert.Equal(0.97, r.Ssim!.Value, 6);
            }
            else
            {
                Assert.Equal(TargetQualityOutcome.Found, r.Outcome);
                Assert.Equal(k, r.Offset);
            }
        }
    }

    [Fact]
    public async Task Profilwert_verfehlt_das_Ziel()
    {
        var r = await TargetQuality.SearchAsync(8, 0.999, Curve(o => 0.99 - 0.001 * o));
        Assert.Equal(TargetQualityOutcome.NotReached, r.Outcome);
        Assert.Equal(0, r.Offset);
        Assert.Contains(r.Steps, s => s.Offset == 0);
        var text = TargetQuality.Text(Profile.Nvidia(), r, 0.999, 12);
        Assert.Contains("schon beim Profilwert verfehlt", text);
        Assert.Contains("CQ 27", text);
    }

    [Fact]
    public async Task Gescheiterte_Probe_ergibt_den_Profilwert()
    {
        var r = await TargetQuality.SearchAsync(8, 0.98, Curve(o => o >= 4 ? null : 0.99));
        Assert.Equal(TargetQualityOutcome.Failed, r.Outcome);
        Assert.Equal(0, r.Offset);

        // +4 hat das Ziel schon erreicht, erst die Probe bei +6 scheitert: dann gilt +4, nicht der Profilwert.
        var later = await TargetQuality.SearchAsync(8, 0.98, Curve(o => o >= 6 ? null : 0.99));
        Assert.Equal(TargetQualityOutcome.Found, later.Outcome);
        Assert.Equal(4, later.Offset);

        var thrown = await TargetQuality.SearchAsync(8, 0.98, (_, _) => throw new IOException("kaputt"));
        Assert.Equal(TargetQualityOutcome.Failed, thrown.Outcome);
        Assert.Contains("Suche nicht möglich", TargetQuality.Text(Profile.Nvidia(), thrown, 0.98, 1));
    }

    [Fact]
    public async Task Abbruch_wird_weitergereicht()
    {
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TargetQuality.SearchAsync(8, 0.98, (_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<double?>(0.99);
        }, ct: cts.Token));
    }

    [Fact]
    public void Ausschnitte_verteilt_und_bei_kurzen_Dateien_weniger()
    {
        var full = TargetQuality.Clips(3600);
        Assert.Equal(3, full.Count);
        Assert.All(full, c => Assert.Equal(10, c.Length));
        Assert.Equal(new double[] { 895, 1795, 2695 }, full.Select(c => c.Start).ToArray());
        Assert.Equal(2, TargetQuality.Clips(50).Count);
        var one = Assert.Single(TargetQuality.Clips(20));
        Assert.True(one.Start >= 0 && one.Start + one.Length <= 20);
        var tiny = Assert.Single(TargetQuality.Clips(7));
        Assert.True(tiny.Length >= 3 && tiny.Start + tiny.Length <= 7);
        Assert.Empty(TargetQuality.Clips(3));
        Assert.Empty(TargetQuality.Clips(0));
    }

    [Fact]
    public void Offset_verschiebt_Quality_bzw_beide_QP_und_bleibt_im_Bereich()
    {
        var nv = Profile.Nvidia();
        Assert.Same(nv, nv.WithQualityOffset(0));
        Assert.Equal(31, nv.WithQualityOffset(4).Quality);
        Assert.Equal("CQ 31", nv.WithQualityOffset(4).QualityValueText);
        Assert.Equal(27, nv.Quality);

        var amd = Profile.Amd();
        var a = amd.WithQualityOffset(3);
        Assert.Equal((26, 28), (a.QpI, a.QpP));
        Assert.Equal("QP 26/28", a.QualityValueText);

        var cpu = Profile.Cpu();
        cpu.Quality = 49;
        Assert.Equal(51, cpu.WithQualityOffset(8).Quality);
        Assert.Equal("CRF 51", cpu.WithQualityOffset(8).QualityValueText);
        cpu.TargetCodec = VideoCodec.Av1;
        Assert.Equal(57, cpu.WithQualityOffset(8).Quality);

        // av1_nvenc -cq geht wie SVT-AV1 bis 63, av1_qsv bleibt bei 51.
        var nvAv1 = Profile.Nvidia();
        nvAv1.TargetCodec = VideoCodec.Av1;
        nvAv1.Quality = 49;
        Assert.Equal(57, nvAv1.WithQualityOffset(8).Quality);
        nvAv1.Quality = 60;
        Assert.Equal(63, nvAv1.WithQualityOffset(8).Quality);
        var qsvAv1 = Profile.Intel();
        qsvAv1.TargetCodec = VideoCodec.Av1;
        qsvAv1.Quality = 49;
        Assert.Equal(51, qsvAv1.WithQualityOffset(8).Quality);
    }

    [Fact]
    public void Alte_Profile_ohne_Zielqualitaet_bleiben_beim_festen_Wert()
    {
        var p = JsonSerializer.Deserialize<Profile>("""{"Name":"Alt","Encoder":"Nvenc","Quality":28}""", JsonOptions.Default)!;
        Assert.False(p.TargetQualityMode);
        Assert.Equal(0.985, p.TargetSsim);
        var c = new Profile { TargetQualityMode = true, TargetSsim = 0.99 }.Clone();
        Assert.True(c.TargetQualityMode);
        Assert.Equal(0.99, c.TargetSsim);
    }

    [Fact]
    public void SSIM_Vergleich_bildet_die_GPU_Kette_auf_dem_Prozessor_nach()
    {
        Assert.Equal("", QualityCheck.PreFilter(null));
        Assert.Equal("bwdif=mode=send_frame:parity=auto:deint=interlaced,fps=25",
            QualityCheck.PreFilter("bwdif_cuda=mode=send_frame:parity=auto:deint=interlaced,fps=25,scale_cuda=w=1920:h=1080:interp_algo=lanczos:format=p010le:force_original_aspect_ratio=decrease:force_divisible_by=2"));
        Assert.Equal("", QualityCheck.PreFilter("scale_cuda=format=p010le"));
        Assert.Equal("scale=1920:1080:flags=lanczos,null", QualityCheck.PreFilter("scale=1920:1080:flags=lanczos,format=nv12"));
    }
}

[Collection("media")]
public sealed class TargetQualityRunTests(TestMedia m)
{
    private (Profile P, string Root) Setup(string name, string file, Action<Profile> tweak)
    {
        var root = Path.Combine(m.Dir, "tq-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(Path.Combine(root, "in"));
        File.Copy(file, Path.Combine(root, "in", name + ".mkv"));
        var p = Profile.Cpu();
        p.Name = "Ziel";
        p.InputDir = Path.Combine(root, "in");
        p.OutputDir = Path.Combine(root, "out");
        p.CpuPreset = "ultrafast";
        p.Quality = 26;
        p.MinSizeMb = 0; p.SkipNewerThanMinutes = 0; p.MinFreeSpaceGb = 0;
        p.EarlyAbortPercent = 0;
        p.TargetQualityMode = true;
        tweak(p);
        return (p, root);
    }

    private static string Log(Recorder rec) => string.Join(" | ", rec.Lines.Select(l => l.Label + ": " + l.Text));

    [Fact]
    public async Task x265_sucht_den_Wert_an_Ausschnitten_und_raeumt_auf()
    {
        var (p, root) = Setup("Ziel", m.Long720, p => p.TargetSsim = 0.95);
        // Eigener Probenordner: der gemeinsame unter %TEMP% gehört auch anderen Läufen (App, parallele Tests).
        var probes = Path.Combine(root, "proben");
        Directory.CreateDirectory(probes);
        var rec = new Recorder();
        var (end, _) = await new LibraryRun(p, m.Tools, rec) { Cache = null, WriteStatsLog = false, TargetQualityTempDir = probes }
            .ProcessFileAsync(Path.Combine(root, "in", "Ziel.mkv"), CancellationToken.None);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        var final = rec.Lines.Last(l => l.Label == "Zielqualität");
        Assert.Matches(@"^CRF (2[6-9]|3[0-4]) gewählt \(SSIM 0,\d{3} ≥ 0,950\)", final.Text);
        Assert.Contains(rec.Lines, l => l.Label == "Zielqualität" && l.Text.StartsWith("Suche ab CRF 26"));
        Assert.True(rec.Lines.Count(l => l.Label == "Zielqualität" && l.Text.Contains(": SSIM ")) <= 4, Log(rec));
        Assert.Empty(Directory.GetFileSystemEntries(probes));
    }

    [Fact]
    public async Task Unerreichbares_Ziel_nimmt_den_Profilwert()
    {
        var (p, root) = Setup("Streng", m.Long720, p => p.TargetSsim = 0.99999);
        var rec = new Recorder();
        var (end, _) = await new LibraryRun(p, m.Tools, rec) { Cache = null, WriteStatsLog = false, TargetQualityTempDir = Path.Combine(root, "proben") }
            .ProcessFileAsync(Path.Combine(root, "in", "Streng.mkv"), CancellationToken.None);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        var final = rec.Lines.Last(l => l.Label == "Zielqualität");
        Assert.Contains("schon beim Profilwert verfehlt", final.Text);
        Assert.Contains("CRF 26", final.Text);
        Assert.Equal(LineKind.Warn, final.Kind);
    }

    [Fact]
    public async Task Zu_kurze_Datei_und_nur_Ton_suchen_nicht()
    {
        var (p, root) = Setup("Kurz", m.Hevc8, p => p.TargetSsim = 0.95);
        var rec = new Recorder();
        var (end, _) = await new LibraryRun(p, m.Tools, rec) { Cache = null, WriteStatsLog = false, TargetQualityTempDir = Path.Combine(root, "proben") }
            .ProcessFileAsync(Path.Combine(root, "in", "Kurz.mkv"), CancellationToken.None);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        Assert.Contains(rec.Lines, l => l.Label == "Zielqualität" && l.Text.StartsWith("Datei zu kurz"));

        var (pa, roota) = Setup("Ton", m.Hevc8, p => { p.SkipHevc = true; p.AudioOnlyForSkipped = true; });
        var reca = new Recorder();
        await new LibraryRun(pa, m.Tools, reca) { Cache = null, WriteStatsLog = false, TargetQualityTempDir = Path.Combine(roota, "proben") }
            .ProcessFileAsync(Path.Combine(roota, "in", "Ton.mkv"), CancellationToken.None);
        Assert.DoesNotContain(reca.Lines, l => l.Label == "Zielqualität");
    }

    [SkippableFact]
    public async Task NVENC_mit_GPU_Kette_sucht_ebenfalls()
    {
        Skip.If(!m.Tools.Encoders.Contains("hevc_nvenc") || !(await m.Tools.TestCodecAsync("hevc_nvenc")).Ok, "Keine NVIDIA-Karte.");
        var src = Path.Combine(m.Dir, "tq-1080.mkv");
        if (!File.Exists(src))
            await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=1920x1080:rate=24", "-t", "24", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "14", src]);
        var (p, root) = Setup("Gpu", src, p =>
        {
            p.Encoder = EncoderKind.Nvenc;
            p.Quality = 27;
            p.HardwareDecode = true;
            p.GpuPipeline = true;
            p.MaxWidth = 1280; p.MaxHeight = 720;
            p.TargetSsim = 0.97;
        });
        var rec = new Recorder();
        var (end, _) = await new LibraryRun(p, m.Tools, rec) { Cache = null, WriteStatsLog = false, TargetQualityTempDir = Path.Combine(root, "proben") }
            .ProcessFileAsync(Path.Combine(root, "in", "Gpu.mkv"), CancellationToken.None);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        var final = rec.Lines.Last(l => l.Label == "Zielqualität");
        Assert.Matches(@"^CQ \d+ (gewählt|bleibt)|verfehlt", final.Text);
        Assert.DoesNotContain(rec.Lines, l => l.Label == "Zielqualität" && l.Text.Contains("fehlgeschlagen"));
        Assert.DoesNotContain(rec.Lines, l => l.Label == "Zielqualität" && l.Text.Contains("nicht messbar"));
    }
}
