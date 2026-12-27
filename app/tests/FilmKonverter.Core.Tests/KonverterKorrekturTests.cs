using System.IO.Compression;
using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

public sealed class KonverterKorrekturTests
{
    private static MediaInfo Media(params StreamInfo[] streams) => new() { Path = "x.mkv", DurationSeconds = 100, Streams = [.. streams] };

    private static StreamInfo Video(int w = 1920, int h = 1080, string codec = "h264", string pix = "yuv420p", string trc = "") =>
        new() { Index = 0, CodecType = "video", CodecName = codec, Width = w, Height = h, PixFmt = pix, ColorTransfer = trc, AvgFrameRate = "25/1" };

    private static StreamInfo Audio(int index, string codec, int ch = 2, bool isDefault = false) =>
        new() { Index = index, CodecType = "audio", CodecName = codec, Channels = ch, IsDefault = isDefault };

    private static readonly ConvertCaps Amf = new() { H264 = "h264_amf", Hevc = "hevc_amf", Hevc10 = true, Tonemap = true, DoviStrip = true, DoviSafeH264 = true };
    private static readonly ConvertCaps Cpu = new() { H264 = "libx264", Hevc = "libx265", Hevc10 = true, Mp3 = true, Tonemap = true };

    private static string After(List<string> args, string key) => args[args.IndexOf(key) + 1];

    [Fact]
    public void Amf_Hdr_fuer_Apple_ist_durchgehend_10_Bit()
    {
        var plan = ConvertPlanner.Plan(Media(Video(3840, 2160, "vp9", "yuv420p10le", "smpte2084")), ConvertTarget.Apple, Amf, "x.mkv");
        Assert.True(plan.Ok);
        Assert.Equal("p010le", After(plan.Output, "-pix_fmt"));
        Assert.Equal("main10", After(plan.Output, "-profile:v"));
        Assert.EndsWith("format=p010le", After(plan.Output, "-vf"));
        Assert.Equal("nv12", ConvertPlanner.PixFmt("hevc_amf", false));
        Assert.Equal("nv12", ConvertPlanner.PixFmt("h264_amf", false));
    }

    [Fact]
    public void Schon_AV1_wird_nicht_noch_einmal_kodiert_und_alte_Formatnamen_verschwinden()
    {
        var v = new StreamInfo { Index = 0, CodecType = "video", CodecName = "av1", PixFmt = "yuv420p10le", Width = 1920, Height = 1080 };
        var plan = ConvertPlanner.Plan(Media(v, Audio(1, "aac", 2)), ConvertTarget.Av1, new() { Av1 = "libsvtav1" }, "x.mkv");
        Assert.Equal("copy", After(plan.Output, "-c:v"));
        Assert.False(plan.Encodes);

        var dts = new StreamInfo { Index = 1, CodecType = "audio", CodecName = "dts", Channels = 8, Tags = new(StringComparer.OrdinalIgnoreCase) { ["title"] = "Deutsch DTS-HD MA 7.1" } };
        Assert.Contains("title=Deutsch", ConvertPlanner.Plan(Media(Video(), dts), ConvertTarget.Compatible, Cpu, "x.mkv").Output);
    }

    [Theory]
    [InlineData("x.vob", true)]
    [InlineData("x.MPG", true)]
    [InlineData("x.avi", true)]
    [InlineData("x.mkv", false)]
    [InlineData("x.ts", false)]
    public void Dateien_mit_fehlenden_Zeitstempeln_bekommen_genpts(string file, bool expected) =>
        Assert.Equal(expected, ConvertPlanner.Plan(Media(Video(), Audio(1, "aac", 2)), ConvertTarget.RemuxMkv, Cpu, file).PreInput.Contains("+genpts"));

    [Fact]
    public void Nicht_dekodierbarer_Ton_wird_nicht_umgewandelt_sondern_weggelassen()
    {
        var m = Media(Video(), Audio(1, "ac4", 6, isDefault: true), Audio(2, "aac", 2), Audio(3, ""));
        var plan = ConvertPlanner.Plan(m, ConvertTarget.Compatible, Cpu, "x.mkv");
        Assert.True(plan.Ok);
        Assert.DoesNotContain("0:1", plan.Output);
        Assert.DoesNotContain("0:3", plan.Output);
        Assert.Contains("0:2", plan.Output);
        Assert.Equal(1, plan.AudioCount);
        Assert.Equal("copy", After(plan.Output, "-c:a:0"));
        Assert.DoesNotContain("-c:a:1", plan.Output);
        Assert.Single(plan.Warnings, w => w.Contains("AC-4"));

        var mkv = ConvertPlanner.Plan(m, ConvertTarget.RemuxMkv, Cpu, "x.mkv");
        // Auch MKV nimmt AC-4 nicht auf („No wav codec tag found“): Spur weglassen und nennen statt scheitern.
        Assert.DoesNotContain("0:1", mkv.Output);
        Assert.Equal(1, mkv.AudioCount);
        Assert.Single(mkv.Warnings, w => w.Contains("AC-4"));

        var mobile = ConvertPlanner.Plan(m, ConvertTarget.Mobile, Cpu, "x.mkv");
        Assert.Contains("0:2", mobile.Output);
        Assert.DoesNotContain("0:1", mobile.Output);

        Assert.False(ConvertPlanner.Plan(Media(Video(), Audio(1, "mpegh_3d_audio")), ConvertTarget.AudioFlac, Cpu, "x.mkv").Ok);
        Assert.Contains("0:2", ConvertPlanner.Plan(m, ConvertTarget.AudioM4a, Cpu, "x.mkv").Output);
    }

    [Fact]
    public void Hochkant_wird_mit_getauschten_Grenzen_geplant()
    {
        var p = Profile.Nvidia();
        p.GpuPipeline = false; // prüft die Filter der normalen Kette
        p.MinRateMbit = 0;
        var portrait = Media(Video(1080, 1920));
        var d = Planner.Decide(portrait, p);
        Assert.NotNull(d.Plan);
        Assert.DoesNotContain("scale=", d.Plan!.VideoFilter ?? "");
        Assert.Equal((1080, 1920), d.Plan.OutputSize(p));

        var big = Planner.Decide(Media(Video(2160, 3840)), p).Plan!;
        Assert.Contains("scale=1080:1920", big.VideoFilter);
        Assert.Equal((1080, 1920), big.OutputSize(p));

        var wide = Planner.Decide(Media(Video(3840, 2160)), p).Plan!;
        Assert.Contains("scale=1920:1080", wide.VideoFilter);
        Assert.Equal((1920, 1080), wide.OutputSize(p));

        Assert.True(ConvertPlanner.IsCompatibleH264(portrait));
        Assert.False(ConvertPlanner.IsCompatibleH264(Media(Video(1440, 2560))));
        Assert.False(ConvertPlanner.IsCompatibleH264(Media(Video(1500, 1500))));
    }

    [Fact]
    public void Erste_Spur_erzwungen_behaelt_die_uebrigen_Kennzeichen()
    {
        var p = Profile.Nvidia();
        p.ForcedSubtitles = ForcedSubtitleMode.First;
        var plan = AudioPlanner.PlanSubtitles(Media(
            new StreamInfo { Index = 1, CodecType = "subtitle", CodecName = "subrip", IsHearingImpaired = true, IsDefault = true },
            new StreamInfo { Index = 2, CodecType = "subtitle", CodecName = "subrip", IsComment = true },
            new StreamInfo { Index = 3, CodecType = "subtitle", CodecName = "hdmv_pgs_subtitle", IsVisualImpaired = true }), p);
        Assert.Equal(["forced+hearing_impaired", "comment", "visual_impaired"], plan.Tracks.Select(t => t.Disposition));
    }

    [Theory]
    [InlineData("n8.0-12-g1234abcd-20250101", 8)]
    [InlineData("n7.1.1-1-gabc", 7)]
    [InlineData("8.0.1-full_build-www.gyan.dev", 8)]
    [InlineData("7.1", 7)]
    [InlineData("N-117123-g1234abcd", 99)]
    [InlineData("2025-01-15-git-4f3c9f2f03-full_build-www.gyan.dev", 2025)]
    [InlineData("unbekannt", 0)]
    [InlineData("", 0)]
    public void Ffmpeg_Hauptversion_wird_erkannt(string version, int major) => Assert.Equal(major, FfmpegTools.MajorOf(version));

    [Fact]
    public void Laufzeit_ohne_Formatdauer_kommt_aus_den_Spuren()
    {
        var a = MediaInfo.Parse("x.mkv", """{"format":{"duration":"N/A","size":"1000"},"streams":[{"index":0,"codec_type":"video","codec_name":"h264","tags":{"DURATION":"00:42:13.123456789"}},{"index":1,"codec_type":"audio","codec_name":"aac","tags":{"DURATION-eng":"00:42:14.500000000"}}]}""", 1000);
        Assert.Equal(2534.5, a.DurationSeconds, 3);
        var b = MediaInfo.Parse("x.ts", """{"format":{},"streams":[{"index":0,"codec_type":"video","codec_name":"h264","duration":"12.480000"},{"index":1,"codec_type":"audio","codec_name":"aac","duration":"N/A"}]}""", 1000);
        Assert.Equal(12.48, b.DurationSeconds, 3);
        var c = MediaInfo.Parse("x.mkv", """{"format":{"duration":"100.0"},"streams":[{"index":0,"codec_type":"video","codec_name":"h264","duration":"200"}]}""", 1000);
        Assert.Equal(100, c.DurationSeconds);
        Assert.Equal(0, MediaInfo.ParseClock("kaputt"));
        Assert.Equal(3723.25, MediaInfo.ParseClock("01:02:03.250000000"), 6);
    }

    [Fact]
    public void Remux_Laufzeit_wird_enger_geprueft_als_Kodierung()
    {
        var copy = new ConvertPlan { Encodes = false };
        var enc = new ConvertPlan { Encodes = true };
        MediaInfo M(double d, double start = 0, string format = "matroska,webm") => new() { DurationSeconds = d, StartSeconds = start, FormatName = format };
        Assert.Null(FileConverter.DurationMismatch(M(100), M(100.3), copy));
        Assert.NotNull(FileConverter.DurationMismatch(M(100), M(100.8), copy));
        Assert.Null(FileConverter.DurationMismatch(M(100), M(100.8), enc));
        Assert.NotNull(FileConverter.DurationMismatch(M(2700), M(2690), enc));
        Assert.Null(FileConverter.DurationMismatch(M(13, 2.995), M(10.02), copy));
        Assert.Null(FileConverter.DurationMismatch(M(2700, format: "mpegts"), M(2698), copy));
        Assert.Null(FileConverter.DurationMismatch(M(0), M(10), copy));
    }

    [Fact]
    public void Analyse_Zwischenspeicher_verwirft_Eintraege_alter_Fassung()
    {
        var dir = Path.Combine(TestTemp.Root, "fk-cache-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "probe.json.gz");
            using (var fs = File.Create(file))
            using (var gz = new GZipStream(fs, CompressionLevel.Fastest))
            using (var w = new StreamWriter(gz))
                w.Write("""{"C:\\a.mkv":{"Size":1,"MtimeTicks":2,"Media":{"Path":"C:\\a.mkv","DurationSeconds":0,"Streams":[]}}}""");
            Assert.Equal(0, ProbeCache.Load(file).Count);
            using (var fs = File.Create(file))
            using (var gz = new GZipStream(fs, CompressionLevel.Fastest))
            using (var w = new StreamWriter(gz))
                w.Write("""{"C:\\a.mkv":{"Version":""" + ProbeCache.CurrentVersion + ""","Size":1,"MtimeTicks":2,"Media":{"Path":"C:\\a.mkv","DurationSeconds":0,"Streams":[]}}}""");
            Assert.Equal(1, ProbeCache.Load(file).Count);

            var c = new ProbeCache(file);
            var when = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            c.Put(@"C:\b.mkv", new MediaInfo { Path = @"C:\b.mkv", DurationSeconds = 5 }, 10, when);
            c.Save();
            var back = ProbeCache.Load(file);
            Assert.Equal(1, back.Count);
            Assert.Equal(5, back.Get(@"C:\b.mkv", 10, when)!.DurationSeconds);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}

[Collection("media")]
public sealed class KonverterKorrekturMediaTests(TestMedia m)
{
    [Fact]
    public async Task Geaenderte_Quelle_wird_vor_dem_Umwandeln_neu_gelesen()
    {
        var dir = Path.Combine(m.Dir, "neu-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);
        var src = Path.Combine(dir, "quelle.mkv");
        File.Copy(m.Sdr8, src);
        var stale = (await m.Tools.ProbeAsync(src))!;
        Assert.True(FileConverter.Unchanged(stale, src));
        Assert.False(FileConverter.Unchanged(new MediaInfo { SizeBytes = stale.SizeBytes }, src));

        File.Copy(m.Long720, src, overwrite: true);
        File.SetLastWriteTimeUtc(src, DateTime.UtcNow.AddMinutes(1));
        Assert.False(FileConverter.Unchanged(stale, src));

        var conv = new FileConverter(m.Tools, new ConvertCaps { H264 = "libx264", Hevc = "libx265" });
        var r = await conv.ConvertAsync(new ConvertJob(1, src, null, stale), new ConvertOptions { Target = ConvertTarget.RemuxMkv, OutputDir = Path.Combine(dir, "o") }, null, CancellationToken.None);
        Assert.Equal(Outcome.Encoded, r.Outcome);
        var o = (await m.Tools.ProbeAsync(r.OutputPath!))!;
        Assert.Equal(24, o.DurationSeconds, 0);
    }

    [SkippableFact]
    public async Task Quelle_die_noch_geschrieben_wird_wird_nicht_umgewandelt()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var dir = Path.Combine(m.Dir, "offen-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);
        var src = Path.Combine(dir, "quelle.mkv");
        File.Copy(m.Sdr8, src);
        var info = (await m.Tools.ProbeAsync(src))!;
        using var writer = new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        var conv = new FileConverter(m.Tools, new ConvertCaps { H264 = "libx264", Hevc = "libx265" });
        var r = await conv.ConvertAsync(new ConvertJob(1, src, null, info), new ConvertOptions { Target = ConvertTarget.RemuxMkv, OutputDir = Path.Combine(dir, "o") }, null, CancellationToken.None);
        Assert.Equal(Outcome.Error, r.Outcome);
        Assert.True(r.Message.Contains("geschrieben") || r.Message.Contains("written"), r.Message);
    }
}
