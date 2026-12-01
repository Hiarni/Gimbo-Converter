using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

/// <summary>Planung der Grafikkarten-Wege auf der Seite „Konvertieren“: libplacebo für HDR → SDR, CUDA-Dekodierung für NVENC.</summary>
public sealed class ConvertGpuPlanTests
{
    private static MediaInfo Video(string codec, string pix, int w, int h, string transfer = "", string fieldOrder = "progressive", int rotation = 0) => new()
    {
        Path = "x.mkv", DurationSeconds = 60,
        Streams =
        [
            new StreamInfo { Index = 0, CodecType = "video", CodecName = codec, PixFmt = pix, Width = w, Height = h, ColorTransfer = transfer, FieldOrder = fieldOrder, Rotation = rotation, AvgFrameRate = "24/1" },
            new StreamInfo { Index = 1, CodecType = "audio", CodecName = "aac", Channels = 2 },
        ],
    };

    private static MediaInfo Hdr4k(string fieldOrder = "progressive", int rotation = 0) => Video("hevc", "yuv420p10le", 3840, 2160, "smpte2084", fieldOrder, rotation);

    private static ConvertCaps Caps(string h264 = "h264_nvenc", bool gpuTonemap = true, bool cuda = true) => new()
    {
        H264 = h264, Hevc = "hevc_nvenc", Hevc10 = true, Av1 = "av1_nvenc", Mp3 = true, DoviStrip = true, DoviSafeH264 = true,
        Tonemap = true, GpuTonemap = gpuTonemap, CudaDecode = cuda,
    };

    private static string Vf(ConvertPlan p) => p.Output[p.Output.IndexOf("-vf") + 1];

    private static bool HasSeq(List<string> list, IEnumerable<string> seq)
    {
        var s = seq.ToArray();
        for (var i = 0; i + s.Length <= list.Count; i++)
            if (list.Skip(i).Take(s.Length).SequenceEqual(s)) return true;
        return false;
    }

    [Fact]
    public void Hdr_WithLibplacebo_TonemapsAndScalesOnGpu_FallbackIsZscale()
    {
        var p = ConvertPlanner.Plan(Hdr4k(), ConvertTarget.Compatible, Caps(), "x.mkv");
        Assert.True(p.Ok);
        Assert.Equal(ConvertPlanner.PlaceboTonemap(1920, 1080, "yuv420p") + "," + ConvertPlanner.DropHdrSideData(false) + ",format=yuv420p", Vf(p));
        Assert.StartsWith("libplacebo=w=1920:h=1080:force_original_aspect_ratio=decrease:force_divisible_by=2:tonemapping=bt.2390:", Vf(p));
        // HDR-Seitendaten werden hinter hwdownload (CPU-Bilder) gelöscht, die SDR-Ausgabe trägt sonst Mastering-Angaben.
        Assert.EndsWith(":format=yuv420p,hwdownload," + ConvertPlanner.DropHdrSideData(false) + ",format=yuv420p", Vf(p));
        Assert.DoesNotContain("zscale", Vf(p));
        Assert.DoesNotContain("scale=1920:1080", Vf(p));
        Assert.True(HasSeq(p.PreInput, ConvertPlanner.PlaceboDevice));
        Assert.True(HasSeq(p.PreInput, ConvertPlanner.VulkanDecode));
        Assert.DoesNotContain("cuda", p.PreInput);
        Assert.True(HasSeq(p.Output, ["-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709"]));
        Assert.Contains(p.Changes, c => c.Contains("HDR → SDR"));

        var fb = p.Fallback;
        Assert.NotNull(fb);
        Assert.Equal("scale=1920:1080:force_original_aspect_ratio=decrease:force_divisible_by=2," + ConvertPlanner.ZscaleTonemap + "," + ConvertPlanner.DropHdrSideData(false) + ",format=yuv420p", Vf(fb));
        Assert.Empty(fb.PreInput);
        Assert.Null(fb.Fallback);
    }

    [Fact]
    public void Hdr_WithoutLibplacebo_UsesZscale_NoFallback()
    {
        var p = ConvertPlanner.Plan(Hdr4k(), ConvertTarget.Mobile, Caps(gpuTonemap: false), "x.mkv");
        Assert.True(p.Ok);
        Assert.Equal("scale=1280:720:force_original_aspect_ratio=decrease:force_divisible_by=2," + ConvertPlanner.ZscaleTonemap + "," + ConvertPlanner.DropHdrSideData(false) + ",format=yuv420p", Vf(p));
        Assert.DoesNotContain("libplacebo", string.Join(" ", p.Output));
        Assert.Empty(p.PreInput);
        Assert.Null(p.Fallback);
    }

    [Fact]
    public void Hdr_NoScaleNeeded_LibplaceboKeepsSize()
    {
        var p = ConvertPlanner.Plan(Video("hevc", "yuv420p10le", 1920, 1080, "arib-std-b67"), ConvertTarget.Compatible, Caps(), "x.mkv");
        Assert.Equal(ConvertPlanner.PlaceboTonemap(0, 0, "yuv420p") + "," + ConvertPlanner.DropHdrSideData(false) + ",format=yuv420p", Vf(p));
        Assert.StartsWith("libplacebo=tonemapping=", Vf(p));
    }

    [Fact]
    public void Hdr_Interlaced_OrRotated_KeepsCpuDecodeBeforeLibplacebo()
    {
        var i = ConvertPlanner.Plan(Hdr4k(fieldOrder: "tt"), ConvertTarget.Compatible, Caps(), "x.mkv");
        Assert.StartsWith("bwdif=mode=send_frame,libplacebo=", Vf(i));
        Assert.True(HasSeq(i.PreInput, ConvertPlanner.PlaceboDevice));
        Assert.False(HasSeq(i.PreInput, ConvertPlanner.VulkanDecode));

        var r = ConvertPlanner.Plan(Hdr4k(rotation: 90), ConvertTarget.Compatible, Caps(), "x.mkv");
        Assert.StartsWith("libplacebo=", Vf(r));
        Assert.False(HasSeq(r.PreInput, ConvertPlanner.VulkanDecode));
    }

    [Fact]
    public void Hdr_Amf_LibplaceboWritesNv12()
    {
        var p = ConvertPlanner.Plan(Hdr4k(), ConvertTarget.Compatible, Caps(h264: "h264_amf"), "x.mkv");
        Assert.EndsWith(":format=nv12,hwdownload," + ConvertPlanner.DropHdrSideData(false) + ",format=nv12", Vf(p));
    }

    [Fact]
    public void Hdr_TenBitTarget_NoTonemap_NoLibplacebo()
    {
        // AV1 bleibt 10 Bit HDR: weder libplacebo noch zscale, aber die Bilder können vom NVIDIA-Dekoder direkt zu NVENC.
        var p = ConvertPlanner.Plan(Hdr4k(), ConvertTarget.Av1, Caps(), "x.mkv");
        Assert.DoesNotContain("libplacebo", string.Join(" ", p.Output));
        Assert.DoesNotContain("-vf", p.Output);
        Assert.True(HasSeq(p.PreInput, ["-hwaccel", "cuda", "-hwaccel_output_format", "cuda"]));
    }

    [Fact]
    public void Nvenc_WithoutFilters_DecodesOnGpu_FallbackOnCpu()
    {
        var m = Video("hevc", "yuv420p", 1920, 1080);
        var p = ConvertPlanner.Plan(m, ConvertTarget.Compatible, Caps(), "x.mkv");
        Assert.True(p.Ok);
        Assert.Equal(["-hwaccel", "cuda", "-hwaccel_output_format", "cuda"], p.PreInput);
        Assert.DoesNotContain("-vf", p.Output);
        Assert.DoesNotContain("-pix_fmt", p.Output);
        Assert.Contains("h264_nvenc", p.Output);
        var fb = p.Fallback!;
        Assert.Empty(fb.PreInput);
        Assert.Equal("format=yuv420p", Vf(fb));
        Assert.Contains("-pix_fmt", fb.Output);
    }

    [Fact]
    public void GpuDecode_OnlyWhenNothingRunsOnTheCpuInBetween()
    {
        // verkleinern nötig
        Assert.DoesNotContain("cuda", ConvertPlanner.Plan(Video("hevc", "yuv420p", 3840, 2160), ConvertTarget.Compatible, Caps(), "x.mkv").PreInput);
        // Halbbilder
        Assert.DoesNotContain("cuda", ConvertPlanner.Plan(Video("hevc", "yuv420p", 1920, 1080, fieldOrder: "tt"), ConvertTarget.Compatible, Caps(), "x.mkv").PreInput);
        // gedreht
        Assert.DoesNotContain("cuda", ConvertPlanner.Plan(Video("hevc", "yuv420p", 1080, 1920, rotation: 90), ConvertTarget.Compatible, Caps(), "x.mkv").PreInput);
        // Prozessor-Encoder
        Assert.DoesNotContain("cuda", ConvertPlanner.Plan(Video("hevc", "yuv420p", 1920, 1080), ConvertTarget.Compatible, Caps(h264: "libx264"), "x.mkv").PreInput);
        // ffmpeg ohne CUDA
        Assert.DoesNotContain("cuda", ConvertPlanner.Plan(Video("hevc", "yuv420p", 1920, 1080), ConvertTarget.Compatible, Caps(cuda: false), "x.mkv").PreInput);
        // Pixelformat müsste umgewandelt werden (8 Bit → 10-Bit-AV1, 4:2:2)
        Assert.DoesNotContain("cuda", ConvertPlanner.Plan(Video("h264", "yuv420p", 1920, 1080), ConvertTarget.Av1, Caps(), "x.mkv").PreInput);
        Assert.DoesNotContain("cuda", ConvertPlanner.Plan(Video("hevc", "yuv422p", 1920, 1080), ConvertTarget.Compatible, Caps(), "x.mkv").PreInput);
        // H.264 10 Bit kann NVDEC nicht
        Assert.DoesNotContain("cuda", ConvertPlanner.Plan(Video("h264", "yuv420p10le", 1920, 1080), ConvertTarget.Av1, Caps(), "x.mkv").PreInput);
        // passt: HEVC 10 Bit → AV1 10 Bit
        Assert.Contains("cuda", ConvertPlanner.Plan(Video("hevc", "yuv420p10le", 1920, 1080), ConvertTarget.Av1, Caps(), "x.mkv").PreInput);
    }

    [Fact]
    public void Copy_NeverGetsGpuArgs()
    {
        var p = ConvertPlanner.Plan(Hdr4k(), ConvertTarget.Apple, Caps(), "x.mkv");
        Assert.Contains("copy", p.Output);
        Assert.Empty(p.PreInput);
        Assert.Null(p.Fallback);
    }

    [Fact]
    public void WithoutGpuPaths_KeepsEverythingElse()
    {
        var c = Caps().WithoutGpuPaths();
        Assert.False(c.GpuTonemap);
        Assert.False(c.CudaDecode);
        Assert.Equal("h264_nvenc", c.H264);
        Assert.True(c.Tonemap && c.Hevc10 && c.DoviStrip && c.DoviSafeH264 && c.Mp3);
    }

    [Fact]
    public void Libplacebo_WithoutZscale_NoFallbackThatLosesColours()
    {
        // ffmpeg mit libplacebo, aber ohne zscale: der Prozessor-Weg könnte HDR nicht umrechnen.
        var caps = new ConvertCaps { H264 = "h264_nvenc", Hevc = "hevc_nvenc", Tonemap = false, GpuTonemap = true, DoviSafeH264 = true, DoviStrip = true };
        var p = ConvertPlanner.Plan(Hdr4k(), ConvertTarget.Compatible, caps, "x.mkv");
        Assert.True(p.Ok);
        Assert.Contains("libplacebo", Vf(p));
        Assert.Null(p.Fallback);
        Assert.False(string.IsNullOrEmpty(p.NoFallbackReason));
        Assert.Contains("zscale", p.NoFallbackReason);

        Assert.Null(ConvertPlanner.Plan(Hdr4k(), ConvertTarget.Compatible, Caps(), "x.mkv").NoFallbackReason);
    }

    [Fact]
    public void Fallback_AlsoAfterStallOrDiscardedResult_NeverAfterUserCancel()
    {
        var gpu = ConvertPlanner.Plan(Hdr4k(), ConvertTarget.Compatible, Caps(), "x.mkv");
        Assert.NotNull(gpu.Fallback);
        Assert.True(FileConverter.ShouldUseFallback(gpu, FileConverter.AttemptEnd.FfmpegFailed, userCancelled: false));
        Assert.True(FileConverter.ShouldUseFallback(gpu, FileConverter.AttemptEnd.Stalled, userCancelled: false));
        Assert.True(FileConverter.ShouldUseFallback(gpu, FileConverter.AttemptEnd.Discarded, userCancelled: false));
        Assert.False(FileConverter.ShouldUseFallback(gpu, FileConverter.AttemptEnd.Stalled, userCancelled: true));
        Assert.False(FileConverter.ShouldUseFallback(gpu, FileConverter.AttemptEnd.Cancelled, userCancelled: false));
        Assert.False(FileConverter.ShouldUseFallback(gpu, FileConverter.AttemptEnd.ReadError, userCancelled: false));
        Assert.False(FileConverter.ShouldUseFallback(gpu, FileConverter.AttemptEnd.Ok, userCancelled: false));
        Assert.False(FileConverter.ShouldUseFallback(gpu.Fallback!, FileConverter.AttemptEnd.FfmpegFailed, userCancelled: false));
    }
}

[Collection("media")]
public sealed class ConvertGpuRunTests(TestMedia m)
{
    private static ConvertCaps? _caps;
    private async Task<ConvertCaps> Caps() => _caps ??= await ConvertCaps.DetectAsync(m.Tools);

    private string NewDir()
    {
        var d = Path.Combine(m.Dir, "gpu-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    private async Task<(ConvertResult R, MediaInfo? O)> Convert(ConvertCaps caps, string src, ConvertTarget t)
    {
        var conv = new FileConverter(m.Tools, caps);
        var r = await conv.ConvertAsync(new ConvertJob(1, src), new ConvertOptions { Target = t, OutputDir = NewDir() }, null, CancellationToken.None);
        var o = r.OutputPath is not null && File.Exists(r.OutputPath) ? await m.Tools.ProbeAsync(r.OutputPath) : null;
        return (r, o);
    }

    private async Task<double> AverageLuma(string file)
    {
        var r = await ProcessRunner.RunAsync(m.Tools.FfmpegPath, ["-hide_banner", "-nostdin", "-i", file, "-vf", "signalstats,metadata=print:key=lavfi.signalstats.YAVG:file=-", "-an", "-f", "null", "-"]);
        var values = r.StdOut.Split('\n').Where(l => l.Contains("YAVG=")).Select(l => double.Parse(l[(l.IndexOf("YAVG=", StringComparison.Ordinal) + 5)..].Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.NotEmpty(values);
        return values.Average();
    }

    [SkippableFact]
    public async Task Hdr10_Libplacebo_And_Zscale_BothGiveSdr()
    {
        var caps = await Caps();
        Skip.If(!caps.Tonemap || caps.H264 is null, "Kein Tonemapping oder kein H.264-Encoder.");
        foreach (var gpu in caps.GpuTonemap ? new[] { true, false } : [false])
        {
            var c = new ConvertCaps { H264 = caps.H264, Hevc = caps.Hevc, Av1 = caps.Av1, Tonemap = true, GpuTonemap = gpu, DoviSafeH264 = true, DoviStrip = true };
            var plan = ConvertPlanner.Plan((await m.Tools.ProbeAsync(m.Hdr10))!, ConvertTarget.Compatible, c, m.Hdr10);
            Assert.Equal(gpu, string.Join(" ", plan.Output).Contains("libplacebo"));
            var (r, o) = await Convert(c, m.Hdr10, ConvertTarget.Compatible);
            Assert.Equal(Outcome.Encoded, r.Outcome);
            Assert.Equal("yuv420p", o!.Video!.PixFmt);
            Assert.Equal("bt709", o.Video.ColorTransfer);
            Assert.Equal(HdrKind.None, o.Hdr);
            var luma = await AverageLuma(r.OutputPath!);
            Assert.InRange(luma, 40, 235);
        }
    }

    [SkippableFact]
    public async Task Libplacebo_FailsAtRuntime_RetriesWithZscale()
    {
        var caps = await Caps();
        Skip.If(!caps.Tonemap || caps.H264 is null, "Kein Tonemapping oder kein H.264-Encoder.");
        var c = new ConvertCaps { H264 = caps.H264, Hevc = caps.Hevc, Av1 = caps.Av1, Tonemap = true, GpuTonemap = true, DoviSafeH264 = true, DoviStrip = true };
        string[] names = ["VK_DRIVER_FILES", "VK_ICD_FILENAMES"];
        var old = names.Select(n => Environment.GetEnvironmentVariable(n)).ToArray();
        var bogus = Path.Combine(m.Dir, "kein-vulkan.json");
        try
        {
            foreach (var n in names) Environment.SetEnvironmentVariable(n, bogus);
            // Ohne Vulkan-Treiber scheitert der libplacebo-Lauf wirklich, das Ergebnis kommt also aus dem zscale-Ersatzplan.
            var direct = await ProcessRunner.RunAsync(m.Tools.FfmpegPath, ["-hide_banner", "-nostdin", "-v", "error", .. ConvertPlanner.PlaceboDevice,
                "-f", "lavfi", "-i", "testsrc2=size=320x180:rate=1:duration=1,format=yuv420p10le", "-vf", ConvertPlanner.PlaceboTonemap(0, 0, "yuv420p") + ",format=yuv420p",
                "-frames:v", "1", "-f", "null", "-"]);
            Assert.NotEqual(0, direct.ExitCode);
            var (r, o) = await Convert(c, m.Hdr10, ConvertTarget.Compatible);
            Assert.Equal(Outcome.Encoded, r.Outcome);
            Assert.Equal("h264", o!.Video!.CodecName);
            Assert.Equal(HdrKind.None, o.Hdr);
            // Der Rückfall steht im Ergebnis, mit den Änderungen des Ersatzplans (zscale statt Grafikkarte).
            Assert.True(r.UsedFallback);
            Assert.Contains(FileConverter.FallbackNote("").Split('(')[0].Trim(), r.Message);
            Assert.NotNull(r.Changes);
            Assert.Contains(r.Changes!, ch => ch.Contains("HDR → SDR"));
            Assert.DoesNotContain(r.Changes!, ch => ch.Contains("Grafikkarte") || ch.Contains("GPU"));
        }
        finally
        {
            for (var i = 0; i < names.Length; i++) Environment.SetEnvironmentVariable(names[i], old[i]);
        }
    }

    [SkippableFact]
    public async Task Nvenc_GpuDecode_Works()
    {
        var caps = await Caps();
        Skip.If(!caps.CudaDecode || caps.H264 != "h264_nvenc", "Keine NVIDIA-Karte mit CUDA-Dekodierung.");
        var plan = ConvertPlanner.Plan((await m.Tools.ProbeAsync(m.Hevc8))!, ConvertTarget.Compatible, caps, m.Hevc8);
        Assert.Contains("cuda", plan.PreInput);
        var (r, o) = await Convert(caps, m.Hevc8, ConvertTarget.Compatible);
        Assert.Equal(Outcome.Encoded, r.Outcome);
        Assert.Equal("h264", o!.Video!.CodecName);
        Assert.Equal("yuv420p", o.Video.PixFmt);

        if (caps.Av1 == "av1_nvenc")
        {
            var (r2, o2) = await Convert(caps, m.Hdr10, ConvertTarget.Av1);
            Assert.Equal(Outcome.Encoded, r2.Outcome);
            Assert.Equal("av1", o2!.Video!.CodecName);
            Assert.Equal("yuv420p10le", o2.Video.PixFmt);
            Assert.Equal(HdrKind.Pq, o2.Hdr);
        }
    }
}
