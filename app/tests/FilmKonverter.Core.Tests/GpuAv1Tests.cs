using System.Text.Json;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// GPU-Kette, AV1-Ziel, AMF 10 Bit und HDR-Prüfung auf Argument-Ebene (ohne Grafikkarte).
public sealed class GpuAv1PlanTests
{
    private static MediaInfo Media(string codec, string pix, int w, int h, string extra = "") => MediaInfo.Parse("x.mkv",
        $$"""{"format":{"duration":"100","size":"500000000"},"streams":[{"index":0,"codec_type":"video","codec_name":"{{codec}}","pix_fmt":"{{pix}}","width":{{w}},"height":{{h}},"avg_frame_rate":"24/1"{{extra}}}]}""", 500_000_000);

    private static Profile NvGpu()
    {
        var p = Profile.Nvidia();
        p.HardwareDecode = true;
        return p;
    }

    private static int Index(List<string> a, string s) => a.IndexOf(s);

    [Fact]
    public void GPU_Kette_4K_HEVC_10_Bit_auf_1080p()
    {
        var p = NvGpu();
        var plan = Planner.Decide(Media("hevc", "yuv420p10le", 3840, 2160), p).Plan!;
        Assert.Equal("cuda", plan.HwFrames);
        Assert.Equal("scale_cuda=w=1920:h=1080:interp_algo=lanczos:format=p010le:force_original_aspect_ratio=decrease:force_divisible_by=2", plan.VideoFilter);
        Assert.Contains("(Grafikkarte)", plan.ScaleText);
        var a = ArgsBuilder.BuildEncode(p, plan, "IN", "OUT");
        Assert.Equal(new[] { "-hide_banner", "-y", "-hwaccel", "cuda", "-hwaccel_output_format", "cuda", "-i", "IN" }, a.Take(8).ToArray());
        Assert.DoesNotContain("-pix_fmt", a);
        Assert.DoesNotContain("auto", a);
        Assert.Equal("main10", a[Index(a, "-profile:v") + 1]);
        Assert.Equal("hevc_metadata=level=123", a[Index(a, "-bsf:v") + 1]);
    }

    [Fact]
    public void GPU_Kette_8_auf_10_Bit_braucht_scale_cuda_auch_ohne_Groessenaenderung()
    {
        var p = NvGpu();
        Assert.Null(Planner.Decide(Media("h264", "yuv420p", 1920, 1080), p).Plan!.VideoFilter);
        p.TenBit = true;
        var plan = Planner.Decide(Media("h264", "yuv420p", 1920, 1080), p).Plan!;
        Assert.Equal("scale_cuda=format=p010le", plan.VideoFilter);
        Assert.Equal((10, "main10"), (plan.BitDepth, plan.CodecProfile));
    }

    [Fact]
    public void GPU_Kette_Deinterlacing_und_Bildrate_auf_der_Karte()
    {
        var p = NvGpu();
        p.MaxFps = 25;
        var plan = Planner.Decide(Media("h264", "yuv420p", 1920, 1080, ""","field_order":"tt","r_frame_rate":"50/1" """).Rebase(50), p).Plan!;
        Assert.Equal("cuda", plan.HwFrames);
        Assert.Equal(Planner.CudaDeinterlaceFilter(false) + ",fps=25", plan.VideoFilter);
    }

    [Fact]
    public void GPU_Kette_Hochkant_tauscht_die_Grenzen()
    {
        var plan = Planner.Decide(Media("h264", "yuv420p", 2160, 3840), NvGpu()).Plan!;
        Assert.Equal(Planner.CudaScaleFilter(1080, 1920, "nv12"), plan.VideoFilter);
    }

    [Fact]
    public void Ohne_NVDEC_Format_oder_Schalter_normale_Kette()
    {
        var p = NvGpu();
        // H.264 10 Bit, gedrehtes Video und abgeschaltete GPU-Kette: CPU-Filter, -hwaccel auto wie bisher.
        foreach (var m in new[]
                 {
                     Media("h264", "yuv420p10le", 3840, 2160),
                     Media("hevc", "yuv420p", 3840, 2160, ""","side_data_list":[{"side_data_type":"Display Matrix","rotation":-90}]"""),
                 })
        {
            var plan = Planner.Decide(m, p).Plan!;
            Assert.Null(plan.HwFrames);
            var a = ArgsBuilder.BuildEncode(p, plan, "IN", "OUT");
            Assert.Equal("auto", a[Index(a, "-hwaccel") + 1]);
            Assert.Contains("-pix_fmt", a);
        }
        p.GpuPipeline = false;
        var off = Planner.Decide(Media("hevc", "yuv420p10le", 3840, 2160), p).Plan!;
        Assert.Null(off.HwFrames);
        Assert.Equal(string.Format(Planner.ScaleFilterTemplate, 1920, 1080), off.VideoFilter);
        // Nicht NVIDIA: GPU-Kette wirkt nicht.
        var cpu = Profile.Cpu();
        cpu.HardwareDecode = true;
        Assert.Null(Planner.Decide(Media("hevc", "yuv420p10le", 3840, 2160), cpu).Plan!.HwFrames);
        // Ohne CUDA-Filter im ffmpeg und für den Rückfall.
        Assert.Null(Planner.Decide(Media("hevc", "yuv420p10le", 3840, 2160), NvGpu(), new EncodeCaps { CudaFilters = false }).Plan!.HwFrames);
        Assert.Null(Planner.DecideWithoutGpu(Media("hevc", "yuv420p10le", 3840, 2160), NvGpu()).Plan!.HwFrames);
    }

    [Fact]
    public void NVDEC_Groessengrenzen()
    {
        Assert.True(Planner.NvdecSizeOk("vc1", 1920, 1080));   // 8160 Makroblöcke
        Assert.False(Planner.NvdecSizeOk("vc1", 2560, 1440));  // 14400 Makroblöcke
        Assert.True(Planner.NvdecSizeOk("h264", 4096, 2160));
        Assert.False(Planner.NvdecSizeOk("h264", 5120, 2160));
        Assert.False(Planner.NvdecSizeOk("hevc", 128, 128));   // unter 144
        Assert.True(Planner.NvdecSizeOk("hevc", 7680, 4320));
        Assert.False(Planner.NvdecSizeOk("mpeg2video", 4096, 2160));
        Assert.True(Planner.NvdecSizeOk("av1", 0, 0));         // unbekannt: erlaubt
    }

    [Fact]
    public void Verkleinern_behaelt_Seitenverhaeltnis_und_gerade_Masse()
    {
        Assert.Equal((1920, 1080), HevcLevel.Fit(1920, 1080, 1920, 1080));
        Assert.Equal((1920, 1080), HevcLevel.Fit(3840, 2160, 1920, 1080));
        Assert.Equal((1920, 804), HevcLevel.Fit(3840, 1606, 1920, 1080));
        Assert.Equal((608, 1080), HevcLevel.Fit(1080, 1920, 1920, 1080));
        Assert.Equal((3840, 2160), HevcLevel.Fit(3840, 2160, 0, 0));
    }

    [Fact]
    public void NVDEC_Formate()
    {
        StreamInfo V(string c, string pix, int rot = 0) => new() { CodecType = "video", CodecName = c, PixFmt = pix, Rotation = rot };
        Assert.True(Planner.NvdecCanDecode(V("h264", "yuvj420p")));
        Assert.False(Planner.NvdecCanDecode(V("h264", "yuv420p10le")));
        Assert.False(Planner.NvdecCanDecode(V("h264", "yuv422p")));
        Assert.True(Planner.NvdecCanDecode(V("hevc", "p010le")));
        Assert.True(Planner.NvdecCanDecode(V("av1", "yuv420p10le")));
        Assert.True(Planner.NvdecCanDecode(V("vp9", "yuv420p")));
        Assert.True(Planner.NvdecCanDecode(V("mpeg2video", "yuv420p")));
        Assert.True(Planner.NvdecCanDecode(V("vc1", "yuv420p")));
        Assert.False(Planner.NvdecCanDecode(V("mpeg4", "yuv420p")));
        Assert.False(Planner.NvdecCanDecode(V("hevc", "yuv420p", 90)));
    }

    [Fact]
    public void NVDEC_Bildgroessen_je_Codec()
    {
        StreamInfo V(string c, int w, int h) => new() { CodecType = "video", CodecName = c, PixFmt = "yuv420p", Width = w, Height = h };
        // H.264 über 4096: "Video width 5120 not within range from 48 to 4096".
        Assert.True(Planner.NvdecCanDecode(V("h264", 4096, 2160)));
        Assert.False(Planner.NvdecCanDecode(V("h264", 5120, 2880)));
        Assert.False(Planner.NvdecCanDecode(V("h264", 4352, 2176)));
        Assert.False(Planner.NvdecCanDecode(V("h264", 32, 32)));
        Assert.True(Planner.NvdecCanDecode(V("hevc", 7680, 4320)));
        Assert.False(Planner.NvdecCanDecode(V("hevc", 8704, 4352)));
        Assert.False(Planner.NvdecCanDecode(V("hevc", 128, 96)));
        Assert.True(Planner.NvdecCanDecode(V("av1", 5120, 2880)));
        Assert.True(Planner.NvdecCanDecode(V("vp9", 8192, 4320)));
        Assert.False(Planner.NvdecCanDecode(V("mpeg2video", 4096, 2160)));
        Assert.True(Planner.NvdecCanDecode(V("mpeg2video", 1920, 1080)));
        // VC-1: Blu-ray 1080p bleibt auf der Karte (8160 Makroblöcke), größer nicht.
        Assert.True(Planner.NvdecCanDecode(V("vc1", 1920, 1080)));
        Assert.True(Planner.NvdecCanDecode(V("vc1", 2048, 1024)));
        Assert.False(Planner.NvdecCanDecode(V("vc1", 2048, 1088)));
        Assert.False(Planner.NvdecCanDecode(V("vc1", 2560, 1440)));
        // Unbekannte Größe: wie bisher erlaubt.
        Assert.True(Planner.NvdecCanDecode(V("h264", 0, 0)));

        // Der Planner nimmt dann gleich die normale Kette (kein Abbruch und Rückfall).
        var plan = Planner.Decide(Media("h264", "yuv420p", 5120, 2880), NvGpu()).Plan!;
        Assert.Null(plan.HwFrames);
        Assert.Equal(string.Format(Planner.ScaleFilterTemplate, 1920, 1080), plan.VideoFilter);
        Assert.Equal("cuda", Planner.Decide(Media("hevc", "yuv420p", 5120, 2880), NvGpu()).Plan!.HwFrames);
    }

    [Fact]
    public void Bittiefe_aus_dem_Pixelformat()
    {
        Assert.Equal(8, Planner.PixelDepth("yuv420p"));
        Assert.Equal(8, Planner.PixelDepth("nv12"));
        Assert.Equal(8, Planner.PixelDepth("yuv422p"));
        Assert.Equal(10, Planner.PixelDepth("yuv420p10le"));
        Assert.Equal(10, Planner.PixelDepth("yuv422p10le"));
        Assert.Equal(10, Planner.PixelDepth("yuv444p10le"));
        Assert.Equal(10, Planner.PixelDepth("yuv420p12le"));
        Assert.Equal(10, Planner.PixelDepth("p010le"));
        Assert.Equal(10, Planner.PixelDepth("p016le"));
        Assert.Equal(10, Planner.PixelDepth("gray10le"));
        Assert.Equal(8, Planner.PixelDepth("rgb565le"));
        Assert.Equal(0, Planner.PixelDepth(""));
        Assert.Equal((8, 10, 0, 0), (Planner.SupportedSourceDepth("yuvj420p"), Planner.SupportedSourceDepth("p010le"),
            Planner.SupportedSourceDepth("yuv422p10le"), Planner.SupportedSourceDepth("yuv420p12le")));
    }

    [Fact]
    public void Dekodiertest_mit_Grafikkarte_und_Fehlstart_Erkennung()
    {
        Assert.Equal(new[] { "-hide_banner", "-v", "error", "-hwaccel", "cuda", "-hwaccel_output_format", "cuda", "-i", "F", "-map", "0:v:0", "-f", "null", "NUL" },
            ArgsBuilder.BuildDecodeTest("F", true, "NUL", "cuda").ToArray());
        Assert.Equal(new[] { "-hide_banner", "-v", "error", "-i", "F", "-map", "0:v:0", "-f", "null", "NUL" }, ArgsBuilder.BuildDecodeTest("F", true, "NUL").ToArray());
        Assert.True(ArgsBuilder.IsHwaccelFailure(["[h264 @ 0x1] Hardware is lacking required capabilities", "[h264 @ 0x1] Failed setup for format cuda: hwaccel initialisation returned error."]));
        Assert.True(ArgsBuilder.IsHwaccelFailure(["Device creation failed: -542398533."]));
        Assert.False(ArgsBuilder.IsHwaccelFailure(["[hevc @ 0x6] Could not find ref with POC 12"]));
    }

    // ---------------- AV1 ----------------

    [Fact]
    public void AV1_mit_NVENC_ohne_Profil_und_ohne_HEVC_Level()
    {
        var p = Profile.Nvidia();
        p.GpuPipeline = false; // prüft die Argumente der normalen Kette
        p.TargetCodec = VideoCodec.Av1;
        var plan = Planner.Decide(Media("h264", "yuv420p", 1920, 1080), p).Plan!;
        Assert.Equal((8, "yuv420p", "main"), (plan.BitDepth, plan.PixFmtOut, plan.CodecProfile));
        var a = ArgsBuilder.BuildEncode(p, plan, "IN", "OUT");
        Assert.Equal("av1_nvenc", a[Index(a, "-c:v") + 1]);
        Assert.DoesNotContain("-profile:v", a);
        Assert.Equal("yuv420p", a[Index(a, "-pix_fmt") + 1]);
        Assert.Equal("27", a[Index(a, "-cq") + 1]);
        Assert.Equal("p7", a[Index(a, "-preset") + 1]);
        Assert.Equal(new[] { "-tune", "hq", "-rc", "vbr" }, a.Skip(Index(a, "-tune")).Take(4).ToArray());
        Assert.Contains("-spatial-aq", a);
        Assert.DoesNotContain(a, x => x.Contains("hevc_metadata"));
        Assert.Equal("NVENC AV1 CQ 27", p.QualityText);
        Assert.Equal("av1_nvenc", FfmpegTools.EncoderName(p));
    }

    [Fact]
    public void AV1_mit_GPU_Kette_und_Dolby_Vision_Bereinigung()
    {
        var p = NvGpu();
        p.TargetCodec = VideoCodec.Av1;
        var dv = Media("hevc", "yuv420p10le", 3840, 2160, ""","color_transfer":"smpte2084","side_data_list":[{"side_data_type":"DOVI configuration record","dv_profile":8,"dv_bl_signal_compatibility_id":1}]""");
        var plan = Planner.Decide(dv, p).Plan!;
        Assert.Equal("cuda", plan.HwFrames);
        var a = ArgsBuilder.BuildEncode(p, plan, "IN", "OUT");
        Assert.DoesNotContain("-pix_fmt", a);
        Assert.Equal("dovi_rpu=strip=1", a[Index(a, "-bsf:v") + 1]);
    }

    [Fact]
    public void AV1_Prozessor_Intel_AMD()
    {
        var cpu = Profile.Cpu();
        cpu.TargetCodec = VideoCodec.Av1;
        cpu.CpuPreset = "slow";
        var plan = Planner.Decide(Media("h264", "yuv420p", 1920, 1080), cpu).Plan!;
        Assert.Equal((10, "yuv420p10le"), (plan.BitDepth, plan.PixFmtOut));
        var a = ArgsBuilder.BuildEncode(cpu, plan, "IN", "OUT");
        Assert.Equal(new[] { "-c:v", "libsvtav1", "-preset", "6", "-crf", "24", "-pix_fmt", "yuv420p10le" }, a.Skip(Index(a, "-c:v")).Take(8).ToArray());
        Assert.DoesNotContain("-x265-params", a);

        var qsv = Profile.Intel();
        qsv.TargetCodec = VideoCodec.Av1;
        var q = ArgsBuilder.BuildEncode(qsv, Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080), qsv).Plan!, "IN", "OUT");
        Assert.Equal(new[] { "-c:v", "av1_qsv", "-preset", "slower", "-global_quality", "25", "-pix_fmt", "p010le" }, q.Skip(Index(q, "-c:v")).Take(8).ToArray());

        var amd = Profile.Amd();
        amd.TargetCodec = VideoCodec.Av1;
        var m = ArgsBuilder.BuildEncode(amd, Planner.Decide(Media("h264", "yuv420p", 1920, 1080), amd).Plan!, "IN", "OUT");
        Assert.Equal("av1_amf", m[Index(m, "-c:v") + 1]);
        Assert.Equal(("115", "125"), (m[Index(m, "-qp_i") + 1], m[Index(m, "-qp_p") + 1]));
        Assert.Equal("cqp", m[Index(m, "-rc") + 1]);
        Assert.DoesNotContain("-level:v", m);
        Assert.DoesNotContain(m, x => x.StartsWith("-bsf", StringComparison.Ordinal));
    }

    [Fact]
    public void AV1_Ueberspringen()
    {
        var p = Profile.Nvidia();
        p.TargetCodec = VideoCodec.Av1;
        p.SkipAv1 = false;
        p.SkipHevc = false;
        Assert.Equal(SkipReason.Av1, Planner.Decide(Media("av1", "yuv420p10le", 1920, 1080), p).Skip);
        Assert.True(Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080), p).Encode);
        p.SkipHevc = true;
        Assert.Equal(SkipReason.Hevc, Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080), p).Skip);
        // Ziel HEVC: AV1-Quellen wie bisher nach SkipAv1.
        var h = Profile.Nvidia();
        h.SkipAv1 = false;
        Assert.True(Planner.Decide(Media("av1", "yuv420p10le", 1920, 1080), h).Encode);
    }

    [Fact]
    public void AV1_Platzschaetzung_etwa_vier_Fuenftel()
    {
        var m = Media("h264", "yuv420p", 1920, 1080);
        var p = Profile.Nvidia();
        var hevc = LibraryAnalyzer.Estimate(m, Planner.Decide(m, p).Plan!, p);
        p.TargetCodec = VideoCodec.Av1;
        var av1 = LibraryAnalyzer.Estimate(m, Planner.Decide(m, p).Plan!, p);
        Assert.InRange(av1 / (double)hevc, 0.75, 0.85);
    }

    [Fact]
    public void Alte_Einstellungen_bekommen_HEVC_und_GPU_Kette()
    {
        var p = JsonSerializer.Deserialize<Profile>("""{"Name":"Alt","Encoder":"Nvenc","HardwareDecode":true}""", JsonOptions.Default)!;
        Assert.Equal(VideoCodec.Hevc, p.TargetCodec);
        Assert.True(p.GpuPipeline);
        Assert.True(p.UsesGpuPipeline);
        var ohneHw = JsonSerializer.Deserialize<Profile>("""{"Name":"Alt","Encoder":"Nvenc","HardwareDecode":false}""", JsonOptions.Default)!;
        Assert.True(ohneHw.UsesGpuPipeline);
        var bad = JsonSerializer.Deserialize<Profile>("""{"TargetCodec":"Vvc"}""", JsonOptions.Default)!;
        Assert.Equal(VideoCodec.Hevc, bad.TargetCodec);
        var round = JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(new Profile { TargetCodec = VideoCodec.Av1, GpuPipeline = false }, JsonOptions.Default), JsonOptions.Default)!;
        Assert.Equal((VideoCodec.Av1, false), (round.TargetCodec, round.GpuPipeline));
    }

    // ---------------- AMD ----------------

    [Fact]
    public void AMF_ohne_erkannte_Faehigkeiten_wie_bisher()
    {
        var amd = Profile.Amd();
        amd.SkipHdr = false;
        amd.SkipHevc = false;
        amd.TenBit = true;
        var hdr = Media("hevc", "yuv420p10le", 1920, 1080, ""","color_transfer":"smpte2084" """);
        var d = Planner.Decide(hdr, amd);
        Assert.Equal(SkipReason.Hdr, d.Skip);
        Assert.Contains("AMD kann HDR nicht erhalten", d.Message);
        var plan = Planner.Decide(Media("h264", "yuv420p", 1920, 1080), amd).Plan!;
        Assert.Equal((8, "nv12", "format=nv12"), (plan.BitDepth, plan.PixFmtOut, plan.VideoFilter));
        var a = ArgsBuilder.BuildEncode(amd, plan, "IN", "OUT");
        Assert.Equal(("main", "nv12", "0"), (a[Index(a, "-profile:v") + 1], a[Index(a, "-pix_fmt") + 1], a[Index(a, "-bf") + 1]));
    }

    [Fact]
    public void AMF_mit_10_Bit_HDR_und_B_Frames()
    {
        var caps = new EncodeCaps { AmfTenBit = true, AmfHdr = true, AmfBFrames = true };
        var amd = Profile.Amd();
        amd.SkipHdr = false;
        amd.SkipHevc = false;
        var hdr = Media("hevc", "yuv420p10le", 3840, 2160, ""","color_transfer":"smpte2084" """);
        var plan = Planner.Decide(hdr, amd, caps).Plan!;
        Assert.Equal((10, "p010le"), (plan.BitDepth, plan.PixFmtOut));
        Assert.EndsWith(",format=p010le", plan.VideoFilter);
        Assert.False(plan.AmfBFrames);
        var a = ArgsBuilder.BuildEncode(amd, plan, "IN", "OUT");
        // hevc_amf hat keine B-Frame-Optionen: auch mit erkannter Fähigkeit -bf 0, kein -qp_b/-max_b_frames.
        Assert.Equal(("main10", "p010le", "0"), (a[Index(a, "-profile:v") + 1], a[Index(a, "-pix_fmt") + 1], a[Index(a, "-bf") + 1]));
        Assert.DoesNotContain("-qp_b", a);
        Assert.DoesNotContain("-max_b_frames", a);
        // Rate-Control der Nutzer bleibt.
        Assert.Equal(("cqp", "23", "25"), (a[Index(a, "-rc") + 1], a[Index(a, "-qp_i") + 1], a[Index(a, "-qp_p") + 1]));

        // SkipHdr des Profils gilt weiter; 10 Bit ohne ffmpeg 8: HDR übersprungen, SDR in 10 Bit möglich.
        amd.SkipHdr = true;
        Assert.Equal(SkipReason.Hdr, Planner.Decide(hdr, amd, caps).Skip);
        amd.SkipHdr = false;
        var old = caps with { AmfHdr = false, AmfBFrames = false };
        Assert.Equal(SkipReason.Hdr, Planner.Decide(hdr, amd, old).Skip);
        amd.TenBit = true;
        var sdr = Planner.Decide(Media("h264", "yuv420p", 1920, 1080), amd, old).Plan!;
        Assert.Equal((10, "p010le", false), (sdr.BitDepth, sdr.PixFmtOut, sdr.AmfBFrames));
    }

    [Fact]
    public void AMF_AV1_B_Frames_mit_eigenem_QP_nur_nach_bestaetigtem_Test()
    {
        var amd = Profile.Amd();
        amd.TargetCodec = VideoCodec.Av1;
        var src = Media("h264", "yuv420p", 1920, 1080);
        var plan = Planner.Decide(src, amd, new EncodeCaps { AmfBFrames = true }).Plan!;
        Assert.True(plan.AmfBFrames);
        var a = ArgsBuilder.BuildEncode(amd, plan, "IN", "OUT");
        // QP 23/25 → 115/125, B-Frames zwei Stufen gröber als P: (25 + 2) × 5 = 135.
        Assert.Equal(new[] { "-qp_b", "135", "-max_b_frames", "3", "-bf", "3" }, a.Skip(Index(a, "-qp_b")).Take(6).ToArray());
        Assert.Equal(("115", "125"), (a[Index(a, "-qp_i") + 1], a[Index(a, "-qp_p") + 1]));
        Assert.Single(a, x => x == "-bf");
        // Zielqualität/Auflösungsregel wirken auch auf die B-Frames.
        var b = ArgsBuilder.BuildEncode(amd.WithQualityOffset(4), plan, "IN", "OUT");
        Assert.Equal("155", b[Index(b, "-qp_b") + 1]);

        // Ohne bestätigten Test: wie bisher -bf 0, kein -qp_b.
        var off = ArgsBuilder.BuildEncode(amd, Planner.Decide(src, amd).Plan!, "IN", "OUT");
        Assert.Equal("0", off[Index(off, "-bf") + 1]);
        Assert.DoesNotContain("-qp_b", off);
        Assert.DoesNotContain("-max_b_frames", off);
    }

    [Fact]
    public void AMF_B_Frame_Test_prueft_die_echten_Optionen()
    {
        var args = FfmpegTools.AmfBFramesTestArgs("av1_amf", "NUL");
        Assert.Equal("warning", args[args.IndexOf("-v") + 1]);
        Assert.Equal(new[] { "-rc", "cqp", "-qp_i", "115", "-qp_p", "125", "-qp_b", "135", "-max_b_frames", "3", "-bf", "3" },
            args.Skip(args.IndexOf("-rc")).Take(12).ToArray());
        Assert.True(FfmpegTools.AmfBFramesRejected("[av1_amf @ 0x1] B-frames=3 is not supported by this GPU, switched to 0"));
        Assert.False(FfmpegTools.AmfBFramesRejected(""));
    }

    [Fact]
    public void AMF_ueberspringt_nicht_unterstuetzte_Pixelformate_wie_die_anderen()
    {
        var amd = Profile.Amd();
        amd.SkipHdr = false;
        amd.SkipHevc = false;
        amd.AudioOnlyForSkipped = false;
        var caps = new EncodeCaps { AmfTenBit = true, AmfHdr = true };
        foreach (var pix in new[] { "yuv422p10le", "yuv420p12le", "yuv444p10le", "yuv422p" })
        {
            var d = Planner.Decide(Media("hevc", pix, 1920, 1080, ""","color_transfer":"smpte2084" """), amd, caps);
            Assert.Equal(SkipReason.PixelFormat, d.Skip);
            Assert.Equal(SkipReason.PixelFormat, Planner.Decide(Media("h264", pix, 1920, 1080), amd, caps).Skip);
            Assert.Equal(SkipReason.PixelFormat, Planner.Decide(Media("h264", pix, 1920, 1080), Profile.Nvidia()).Skip);
        }
        // HDR in 10 Bit ohne erkannte 10-Bit-Fähigkeit nie in 8 Bit.
        var noTen = new EncodeCaps { AmfTenBit = false, AmfHdr = true };
        var hdr = Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080, ""","color_transfer":"smpte2084" """), amd, noTen);
        Assert.Equal(SkipReason.Hdr, hdr.Skip);
        Assert.Contains("AMD kann HDR nicht erhalten", hdr.Message);
        // SDR 10 Bit ohne Fähigkeit weiter in 8 Bit (wie bisher).
        Assert.Equal(8, Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080), amd, noTen).Plan!.BitDepth);
    }

    [Fact]
    public void Nur_Video_kopieren_nimmt_die_Tiefe_aus_dem_Pixelformat()
    {
        var p = Profile.Nvidia();
        p.SkipHevc = true;
        var m = MediaInfo.Parse("x.mkv",
            """{"format":{"duration":"100","size":"500000000"},"streams":[{"index":0,"codec_type":"video","codec_name":"hevc","pix_fmt":"yuv420p12le","width":1920,"height":1080,"avg_frame_rate":"24/1"},{"index":1,"codec_type":"audio","codec_name":"truehd","channels":8,"tags":{"language":"ger"}}]}""", 500_000_000);
        var d = Planner.Decide(m, p);
        Assert.True(d.Plan?.VideoCopy, d.Message);
        Assert.Equal(10, d.Plan!.BitDepth);
    }

    [Fact]
    public void HDR_Angaben_aus_ffprobe_lesen()
    {
        var both = HdrMetadata.Parse("""{"frames":[{"color_transfer":"smpte2084","side_data_list":[{"side_data_type":"Mastering display metadata"},{"side_data_type":"Content light level metadata"}]}]}""");
        Assert.Equal(new HdrMetadata("smpte2084", true, true), both);
        var stream = HdrMetadata.Parse("""{"frames":[{"color_transfer":"smpte2084"}],"streams":[{"side_data_list":[{"side_data_type":"Mastering display metadata"}]}]}""");
        Assert.Equal(new HdrMetadata("smpte2084", true, false), stream);
        Assert.Equal(new HdrMetadata("", false, false), HdrMetadata.Parse("{}"));
    }
}

internal static class MediaTestExtensions
{
    // Interlaced-Testquelle mit 50 fps (avg_frame_rate) für den fps-Filter.
    public static MediaInfo Rebase(this MediaInfo m, int fps)
    {
        var v = m.Video!;
        var nv = new StreamInfo
        {
            Index = v.Index, CodecType = v.CodecType, CodecName = v.CodecName, PixFmt = v.PixFmt, Width = v.Width, Height = v.Height,
            AvgFrameRate = fps + "/1", RFrameRate = fps + "/1", FieldOrder = v.FieldOrder,
        };
        return new MediaInfo { Path = m.Path, DurationSeconds = m.DurationSeconds, SizeBytes = m.SizeBytes, Streams = [nv] };
    }
}

// Fähigkeiten-Cache: Erfolge dauerhaft, Fehlschläge nur bis FfmpegTools.CapsRetryAfter.
[Collection("media")]
public sealed class EncodeCapsCacheTests(TestMedia m)
{
    [Fact]
    public async Task Erfolge_bleiben_gemerkt_Fehlschlaege_werden_spaeter_neu_geprueft()
    {
        var tools = (await FfmpegTools.TryLoadAsync(m.Tools.Folder))!;
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        tools.Clock = () => now;
        // HEVC mit NVENC prüft die Filterliste und 10 Bit: mit 10-Bit-Karte oder ganz ohne NVIDIA-Karte (dann scheitert auch
        // 8 Bit, es bleibt beim alten Verhalten) ist das Ergebnis endgültig und bleibt gemerkt.
        var nv = Profile.Nvidia();
        var first = await tools.EncodeCapsAsync(nv);
        now += TimeSpan.FromHours(1);
        // NVIDIA-Karte ohne 10 Bit: wird nach CapsRetryAfter neu geprüft (wie AMF unten).
        if (first.HwTenBit) Assert.Same(first, await tools.EncodeCapsAsync(nv));

        // AMF ohne AMD-Karte: der 10-Bit-Test scheitert, das Ergebnis gilt nur bis CapsRetryAfter.
        if (!tools.Encoders.Contains("hevc_amf")) return;
        var amd = Profile.Amd();
        var a1 = await tools.EncodeCapsAsync(amd);
        if (a1.AmfTenBit) return; // mit AMD-Karte: Erfolg, bleibt gemerkt
        now += TimeSpan.FromMinutes(5);
        Assert.Same(a1, await tools.EncodeCapsAsync(amd));
        now += FfmpegTools.CapsRetryAfter;
        var a2 = await tools.EncodeCapsAsync(amd);
        Assert.NotSame(a1, a2);
        Assert.Equal(a1, a2);
        Assert.Same(a2, await tools.EncodeCapsAsync(amd));
    }
}

// Auf echter NVIDIA-Hardware (ohne NVENC, z. B. in GitHub Actions, enden die Tests sofort ohne Prüfung).
[Collection("media")]
public sealed class GpuHardwareTests(TestMedia m)
{
    private async Task<bool> NvidiaAsync(string encoder = "hevc_nvenc") =>
        m.Tools.Encoders.Contains(encoder) && (await m.Tools.TestCodecAsync(encoder)).Ok;

    private (Profile P, string Root) Setup(string name, string file, Action<Profile>? tweak = null)
    {
        var root = Path.Combine(m.Dir, "gpu-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(Path.Combine(root, "in"));
        File.Copy(file, Path.Combine(root, "in", name + ".mkv"));
        var p = Profile.Nvidia();
        p.HardwareDecode = true;
        p.InputDir = Path.Combine(root, "in");
        p.OutputDir = Path.Combine(root, "out");
        p.MinSizeMb = 0;
        p.SkipNewerThanMinutes = 0;
        p.MinFreeSpaceGb = 0;
        p.EarlyAbortPercent = 0;
        p.NvencPreset = "p4";
        tweak?.Invoke(p);
        return (p, root);
    }

    private async Task<(FileEnd End, Recorder Rec, MediaInfo? Out)> RunAsync(string name, string file, Action<Profile>? tweak = null)
    {
        var (p, _) = Setup(name, file, tweak);
        File.SetLastWriteTime(Path.Combine(p.InputDir, name + ".mkv"), DateTime.Now.AddHours(-1));
        var rec = new Recorder();
        await new LibraryRun(p, m.Tools, rec) { Cache = null, WriteStatsLog = false }.RunAsync(CancellationToken.None);
        var end = rec.EndOf(name);
        var outFile = Path.Combine(p.OutputDir, name + ".mkv");
        return (end, rec, File.Exists(outFile) ? await m.Tools.ProbeAsync(outFile) : null);
    }

    private static string Log(Recorder r) => string.Join(" / ", r.Lines.Select(l => l.Label + ": " + l.Text));

    private async Task<string> MakeAsync(string name, params string[] args)
    {
        var f = Path.Combine(m.Dir, name);
        if (!File.Exists(f)) await m.Ff([.. args, f]);
        return f;
    }

    [SkippableFact]
    public async Task GPU_Kette_4K_10_Bit_wird_1080p_auf_der_Karte()
    {
        Skip.IfNot(await NvidiaAsync(), "Keine NVIDIA-Karte.");
        var src = await MakeAsync("gpu-uhd10.mkv", "-f", "lavfi", "-i", "testsrc2=size=3840x2160:rate=24", "-t", "2", "-pix_fmt", "p010le", "-c:v", "hevc_nvenc", "-profile:v", "main10", "-cq", "18");
        var (end, rec, o) = await RunAsync("Uhd", src);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        Assert.Equal((1920, 1080, "yuv420p10le", "hevc"), (o!.Video!.Width, o.Video.Height, o.Video.PixFmt, o.Video.CodecName));
        Assert.Contains(rec.Lines, l => l.Text.Contains("(Grafikkarte)"));
        Assert.DoesNotContain(rec.Lines, l => l.Text.Contains("GPU-Kette nicht möglich"));
        Assert.DoesNotContain(rec.Lines, l => l.Text.Contains("Hardware-Dekodierung nicht möglich"));
    }

    [SkippableFact]
    public async Task GPU_Kette_Deinterlacing_Bildrate_und_10_Bit()
    {
        Skip.IfNot(await NvidiaAsync(), "Keine NVIDIA-Karte.");
        var src = await MakeAsync("gpu-i1080.mkv", "-f", "lavfi", "-i", "testsrc2=size=1920x1080:rate=50", "-t", "2",
            "-vf", "format=yuv420p,tinterlace=interleave_top,fieldorder=tff,format=yuv420p", "-c:v", "libx264", "-preset", "ultrafast", "-flags", "+ilme+ildct", "-pix_fmt", "yuv420p");
        var (end, rec, o) = await RunAsync("Tv", src, p => { p.TenBit = true; p.MaxFps = 25; });
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        Assert.Equal("yuv420p10le", o!.Video!.PixFmt);
        Assert.False(o.Video.IsInterlaced);
        Assert.InRange(o.Fps, 24.5, 25.5);
        Assert.Contains(rec.Lines, l => l.Text.Contains("Deinterlacing (bwdif) (Grafikkarte)"));
    }

    [SkippableFact]
    public async Task GPU_Kette_Hochkant()
    {
        Skip.IfNot(await NvidiaAsync(), "Keine NVIDIA-Karte.");
        var src = await MakeAsync("gpu-portrait.mkv", "-f", "lavfi", "-i", "testsrc2=size=2160x3840:rate=30", "-t", "1", "-c:v", "h264_nvenc", "-cq", "20");
        var (end, rec, o) = await RunAsync("Hoch", src);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        Assert.Equal((1080, 1920), (o!.Video!.Width, o.Video.Height));
        Assert.Contains(rec.Lines, l => l.Text.Contains("(Grafikkarte)"));
    }

    [SkippableFact]
    public async Task GPU_Kette_H264_breiter_als_4096_gleich_normale_Kette()
    {
        Skip.IfNot(await NvidiaAsync(), "Keine NVIDIA-Karte.");
        // H.264 breiter als 4096 kann NVDEC nicht: der Planner erkennt das, kein Abbruch mit Rückfall.
        var src = await MakeAsync("gpu-wide.mkv", "-f", "lavfi", "-i", "testsrc2=size=4352x2176:rate=24", "-t", "1", "-c:v", "libx264", "-preset", "ultrafast");
        var (end, rec, o) = await RunAsync("Breit", src);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        Assert.DoesNotContain(rec.Lines, l => l.Text.Contains("GPU-Kette nicht möglich"));
        Assert.DoesNotContain(rec.Lines, l => l.Text.Contains("(Grafikkarte)"));
        Assert.Equal(1920, o!.Video!.Width);
    }

    [SkippableFact]
    public async Task GPU_Kette_faellt_auf_die_normale_Kette_zurueck()
    {
        Skip.IfNot(await NvidiaAsync(), "Keine NVIDIA-Karte.");
        // Auflösung wechselt mitten im Strom auf über 4096 (ffprobe sieht nur den Anfang): NVDEC scheitert erst beim Kodieren.
        var src = Path.Combine(m.Dir, "gpu-switch.mkv");
        if (!File.Exists(src))
        {
            var a = await MakeAsync("gpu-switch-a.ts", "-f", "lavfi", "-i", "testsrc2=size=1920x1080:rate=24", "-t", "1", "-c:v", "libx264", "-preset", "ultrafast", "-f", "mpegts");
            var b = await MakeAsync("gpu-switch-b.ts", "-f", "lavfi", "-i", "testsrc2=size=4352x2176:rate=24", "-t", "1", "-c:v", "libx264", "-preset", "ultrafast", "-f", "mpegts");
            var ab = Path.Combine(m.Dir, "gpu-switch-ab.ts");
            await File.WriteAllBytesAsync(ab, [.. await File.ReadAllBytesAsync(a), .. await File.ReadAllBytesAsync(b)]);
            await m.Ff(["-i", ab, "-c", "copy", src]);
        }
        // Ohne "Hardware-Dekodierung" (-hwaccel auto): DXVA2 scheitert am Größenwechsel genauso, hier geht es um den Rückfall der GPU-Kette.
        var (end, rec, o) = await RunAsync("Wechsel", src, p => p.HardwareDecode = false);
        Assert.Contains(rec.Lines, l => l.Text.Contains("GPU-Kette nicht möglich, normale Kette"));
        Assert.True(end.Outcome == Outcome.Encoded, end.Message + " | " + Log(rec));
        Assert.Equal(1920, o!.Video!.Width);
    }

    [SkippableFact]
    public async Task AV1_mit_NVENC_und_HDR_Angaben()
    {
        Skip.IfNot(await NvidiaAsync("av1_nvenc"), "Keine NVIDIA-Karte mit AV1.");
        var (end, rec, o) = await RunAsync("Hdr", m.Hdr10, p => { p.TargetCodec = VideoCodec.Av1; p.Quality = 30; p.EarlyAbortPercent = 0; });
        Assert.True(end.Outcome is Outcome.Encoded or Outcome.Skipped, end.Message + " | " + Log(rec));
        Assert.Contains(rec.Lines, l => l.Text.StartsWith("AV1 main", StringComparison.Ordinal));
        Assert.Contains(rec.Lines, l => l.Label == "HDR" && l.Text.Contains("übernommen"));
        Assert.Contains(rec.Lines, l => l.Label == "Test" && l.Text.Contains("keine Fehler"));
        if (end.Outcome == Outcome.Encoded) Assert.Equal(("av1", HdrKind.Pq), (o!.Video!.CodecName, o.Hdr));
    }

    [SkippableFact]
    public async Task Dekodiertest_auf_der_Karte_findet_Fehler_und_laeuft_bei_Fehlstart_mit_dem_Prozessor()
    {
        Skip.IfNot(await NvidiaAsync(), "Keine NVIDIA-Karte.");
        var ok = await MakeAsync("gpu-dec.mkv", "-f", "lavfi", "-i", "testsrc2=size=1920x1080:rate=24", "-t", "2", "-c:v", "hevc_nvenc", "-cq", "30");
        var r = await ProcessRunnerRun(ArgsBuilder.BuildDecodeTest(ok, true, FfmpegTools.NullTarget, "cuda"));
        Assert.Equal(0, r.ExitCode);
        Assert.Empty(ArgsBuilder.DecodeErrors(r.Lines));
        // 4:2:2 kann NVDEC nicht: ffmpeg meldet die Hardware, das ist der Fall für den zweiten Versuch ohne Karte.
        var yuv422 = await MakeAsync("gpu-422.mkv", "-f", "lavfi", "-i", "testsrc2=size=640x360:rate=24", "-t", "1", "-pix_fmt", "yuv422p", "-c:v", "libx264", "-preset", "ultrafast");
        var hw = await ProcessRunnerRun(ArgsBuilder.BuildDecodeTest(yuv422, true, FfmpegTools.NullTarget, "cuda"));
        Assert.True(ArgsBuilder.IsHwaccelFailure(hw.Lines), string.Join(" / ", hw.Lines));
        var cpu = await ProcessRunnerRun(ArgsBuilder.BuildDecodeTest(yuv422, true, FfmpegTools.NullTarget));
        Assert.Equal(0, cpu.ExitCode);
        Assert.Empty(ArgsBuilder.DecodeErrors(cpu.Lines));
    }

    private async Task<(int ExitCode, List<string> Lines)> ProcessRunnerRun(List<string> args)
    {
        var r = await Util.ProcessRunner.RunAsync(m.Tools.FfmpegPath, ["-nostdin", .. args], TimeSpan.FromMinutes(2));
        return (r.ExitCode, r.StdErr.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList());
    }
}
