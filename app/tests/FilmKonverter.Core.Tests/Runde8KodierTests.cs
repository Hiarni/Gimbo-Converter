using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

/// <summary>
/// Bugsuche Runde 8 (Kodieren): Stall-Wächter nur bei neuem Fortschrittsstand, Frühabbruch-Prognose ohne Hochrechnen der
/// Anhänge, 10-Bit-Fähigkeit bei NVENC/QSV, ungerade Bildmaße, Kennzeichen wie original/dub, BMP-Titelbilder in MKV,
/// NTSC-Bildraten beim Begrenzen.
/// </summary>
[Collection("media")]
public sealed class Runde8KodierTests(TestMedia m) : TempDirs
{
    private static MediaInfo Media(string codec, string pix, int w, int h, string extra = "", string rate = "24/1") => MediaInfo.Parse("x.mkv",
        $$"""{"format":{"duration":"100","size":"500000000"},"streams":[{"index":0,"codec_type":"video","codec_name":"{{codec}}","pix_fmt":"{{pix}}","width":{{w}},"height":{{h}},"avg_frame_rate":"{{rate}}"{{extra}}}]}""", 500_000_000);

    private const string Pq = ""","color_transfer":"smpte2084" """;

    private static Profile NvGpu()
    {
        var p = Profile.Nvidia();
        p.HardwareDecode = true;
        return p;
    }

    // ---------------- E1: Stall-Wächter ----------------

    // Attrappe wie in FfmpegRunStallTests: Windows .cmd, sonst sh-Skript; die Argumente werden ignoriert.
    private string Fake(string windowsBody, string unixBody)
    {
        var dir = NewTempDir("r8-stall-");
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(dir, "ffmpeg.cmd");
            File.WriteAllText(path, "@echo off\r\n" + windowsBody.ReplaceLineEndings("\r\n") + "\r\n");
            return path;
        }
        var sh = Path.Combine(dir, "ffmpeg");
        File.WriteAllText(sh, "#!/bin/sh\n" + unixBody.ReplaceLineEndings("\n") + "\n");
        File.SetUnixFileMode(sh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return sh;
    }

    [Fact]
    public void Fortschrittsblock_zaehlt_nur_mit_neuem_Stand()
    {
        var sign = new FfmpegRun.ProgressSign();
        var v = new Dictionary<string, string> { ["frame"] = "10", ["out_time_us"] = "400000", ["total_size"] = "1000", ["speed"] = "1.0x" };
        Assert.True(sign.Next(v, false));
        v["speed"] = "0.9x";
        v["bitrate"] = "20kbits/s";
        Assert.False(sign.Next(v, false));
        v["total_size"] = "2000";
        Assert.True(sign.Next(v, false));
        v["frame"] = "11";
        Assert.True(sign.Next(v, false));
        v["out_time_us"] = "440000";
        Assert.True(sign.Next(v, false));
        Assert.False(sign.Next(v, false));
        Assert.True(sign.Next(v, true));
    }

    [Fact]
    public async Task Gleichbleibende_Fortschrittsbloecke_sind_kein_Lebenszeichen()
    {
        // ffmpeg ab 7 bei hängendem NAS: jede Sekunde derselbe Block (frame/out_time_us/total_size unverändert).
        var path = Fake(
            ":loop\r\necho frame=10\r\necho out_time_us=400000\r\necho total_size=1000\r\necho progress=continue\r\nping -n 2 127.0.0.1 >nul\r\ngoto loop",
            "while true; do printf 'frame=10\\nout_time_us=400000\\ntotal_size=1000\\nprogress=continue\\n'; sleep 0.5; done");
        var infos = new List<ProgressInfo>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var res = await new FfmpegRun(path, [], new RunOptions { StallTimeout = TimeSpan.FromSeconds(3), DurationSeconds = 10 })
            .RunAsync(new SyncProgress<ProgressInfo>(infos.Add), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(90));
        Assert.True(res.Stalled, string.Join(" | ", res.ErrorLines));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(60), sw.Elapsed.ToString());
        Assert.True(infos.Count >= 2, infos.Count.ToString());
        Assert.True(infos[0].Advanced);
        Assert.All(infos.Skip(1), i => Assert.False(i.Advanced));
    }

    [Fact]
    public async Task Wachsender_Fortschritt_laeuft_durch()
    {
        var path = Fake(
            "for /L %%i in (1,1,6) do (\r\n  echo frame=%%i\r\n  echo out_time_us=%%i00000\r\n  echo total_size=%%i000\r\n  echo progress=continue\r\n  ping -n 2 127.0.0.1 >nul\r\n)\r\necho progress=end\r\nexit /b 0",
            "for i in 1 2 3 4 5 6; do printf 'frame=%s\\nout_time_us=%s00000\\ntotal_size=%s000\\nprogress=continue\\n' $i $i $i; sleep 1; done\nprintf 'progress=end\\n'\nexit 0");
        var infos = new List<ProgressInfo>();
        // Großzügige Frist: auf langsamen CI-Rechnern brauchen cmd und ping gelegentlich über 3 s je Zeile.
        var res = await new FfmpegRun(path, [], new RunOptions { StallTimeout = TimeSpan.FromSeconds(10), DurationSeconds = 1 })
            .RunAsync(new SyncProgress<ProgressInfo>(infos.Add), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(90));
        Assert.False(res.Stalled, string.Join(" | ", res.ErrorLines));
        Assert.Equal(0, res.ExitCode);
        Assert.All(infos, i => Assert.True(i.Advanced));
        Assert.True(infos.Last().Final);
    }

    // ---------------- E5: Frühabbruch-Prognose ----------------

    [Fact]
    public void Prognose_rechnet_feste_Bytes_nicht_hoch()
    {
        var v = new Dictionary<string, string> { ["out_time_us"] = "10000000", ["total_size"] = "60000000" };
        // 10 % der Laufzeit, 60 MB geschrieben, davon 50 MB Schriften im Kopf: 10 MB / 0,1 + 50 MB = 150 MB (nicht 600 MB).
        Assert.Equal(600_000_000d, FfmpegRun.Compute(v, 10, false, 100, 24).EstimatedFinalBytes, 0);
        Assert.Equal(150_000_000d, FfmpegRun.Compute(v, 10, false, 100, 24, 50_000_000).EstimatedFinalBytes, 0);
        // Mehr fest als geschrieben (Kopf noch nicht ganz da): nie unter die feste Größe hochgerechnet.
        Assert.Equal(60_000_000d, FfmpegRun.Compute(v, 10, false, 100, 24, 90_000_000).EstimatedFinalBytes, 0);
    }

    [Fact]
    public void Angehaengte_Dateien_und_Anhaenge_der_Quelle_zaehlen_als_fest()
    {
        var dir = NewTempDir("r8-attach-");
        var a = Path.Combine(dir, "a.png");
        var b = Path.Combine(dir, "b.jpg");
        File.WriteAllBytes(a, new byte[1234]);
        File.WriteAllBytes(b, new byte[100]);
        Assert.Equal(1334, FfmpegRun.AttachedFileBytes(["-i", "x.mkv", "-attach", a, "-metadata:s:t:0", "mimetype=image/png", "-attach", b, "-attach", Path.Combine(dir, "fehlt.png"), "out.mkv"]));
        Assert.Equal(0, FfmpegRun.AttachedFileBytes(["-i", "x.mkv", "-attach"]));

        var media = MediaInfo.Parse("x.mkv",
            """{"format":{"duration":"100","size":"500000000"},"streams":[{"index":0,"codec_type":"video","codec_name":"h264","pix_fmt":"yuv420p","width":1920,"height":1080,"avg_frame_rate":"24/1"},{"index":1,"codec_type":"attachment","codec_name":"ttf","extradata_size":300000,"tags":{"mimetype":"application/x-truetype-font","filename":"a.ttf"}},{"index":2,"codec_type":"attachment","codec_name":"ttf","extradata_size":200000,"tags":{"mimetype":"font/otf","filename":"b.otf"}}]}""", 500_000_000);
        Assert.Equal(300_000, media.Streams[1].ExtradataSize);
        var p = Profile.Cpu();
        var plan = Planner.Decide(media, p).Plan!;
        Assert.Equal(500_000, plan.AttachmentBytes);
        p.KeepAttachments = false;
        Assert.Equal(0, Planner.Decide(media, p).Plan!.AttachmentBytes);
    }

    [Fact]
    public async Task Anhangsgroesse_kommt_aus_ffprobe()
    {
        var dir = NewTempDir("r8-font-");
        var font = Path.Combine(dir, "font.ttf");
        File.WriteAllBytes(font, new byte[54321]);
        var mkv = Path.Combine(dir, "f.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=64x48:rate=24", "-t", "1", "-c:v", "libx264", "-preset", "ultrafast",
            "-attach", font, "-metadata:s:t:0", "mimetype=application/x-truetype-font", mkv]);
        var info = (await m.Tools.ProbeAsync(mkv))!;
        Assert.Equal(54321, Assert.Single(info.Attachments).ExtradataSize);
    }

    // ---------------- E6: 10 Bit bei NVENC/QSV ----------------

    [Fact]
    public void NVENC_und_QSV_ohne_10_Bit_kodieren_SDR_in_8_Bit_und_ueberspringen_HDR()
    {
        var noTen = new EncodeCaps { HwTenBit = false };
        foreach (var p in new[] { Profile.Nvidia(), Profile.Intel() })
        {
            p.GpuPipeline = false;
            p.SkipHevc = false;
            p.SkipHdr = false;
            p.AudioOnlyForSkipped = false;
            var name = p.Encoder.ToString();
            // Ohne Prüfung wie bisher: 10 Bit.
            Assert.Equal(10, Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080), p).Plan!.BitDepth);

            var sdr = Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080), p, noTen).Plan!;
            Assert.Equal((8, "main"), (sdr.BitDepth, sdr.CodecProfile));
            Assert.Equal(p.Encoder == EncoderKind.Qsv ? "nv12" : "yuv420p", sdr.PixFmtOut);
            Assert.Contains("kein 10 Bit", sdr.ScaleText);

            var hdr = Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080, Pq), p, noTen);
            Assert.True(hdr.Skip == SkipReason.Hdr, name + ": " + hdr.Message);
            Assert.Contains("kein 10 Bit", hdr.Message);

            // 10 Bit im Profil gewünscht, 8-Bit-Quelle: bleibt 8 Bit.
            p.TenBit = true;
            Assert.Equal(8, Planner.Decide(Media("h264", "yuv420p", 1920, 1080), p, noTen).Plan!.BitDepth);
            Assert.Equal(10, Planner.Decide(Media("h264", "yuv420p", 1920, 1080), p).Plan!.BitDepth);
        }

        // GPU-Kette: NVDEC liefert p010le, scale_cuda wandelt nach nv12.
        var gpu = Planner.Decide(Media("hevc", "yuv420p10le", 1920, 1080), NvGpu(), noTen).Plan!;
        Assert.Equal("cuda", gpu.HwFrames);
        Assert.Equal("scale_cuda=format=nv12", gpu.VideoFilter);
        Assert.Equal(8, gpu.BitDepth);
    }

    // ---------------- E7: ungerade Bildmaße ----------------

    [Fact]
    public void Ungerade_Bildmasse_werden_auf_gerade_beschnitten()
    {
        var cpu = Profile.Cpu();
        var plan = Planner.Decide(Media("h264", "yuv420p", 1919, 1079), cpu).Plan!;
        Assert.Equal(Planner.EvenCropFilter, plan.VideoFilter);
        Assert.Contains("1918x1078", plan.ScaleText);
        Assert.Null(Planner.Decide(Media("h264", "yuv420p", 1920, 1080), cpu).Plan!.VideoFilter);

        // Mit Verkleinerung rundet scale selbst (force_divisible_by=2): kein zusätzliches crop.
        var big = Planner.Decide(Media("h264", "yuv420p", 3841, 2161), cpu).Plan!;
        Assert.DoesNotContain("crop", big.VideoFilter);

        // AMF: crop vor format=nv12.
        var amd = Profile.Amd();
        amd.SkipHevc = false;
        Assert.Equal(Planner.EvenCropFilter + ",format=nv12", Planner.Decide(Media("h264", "yuv420p", 1281, 720), amd).Plan!.VideoFilter);

        // GPU-Kette: ohne Verkleinerung auf den Prozessor-Weg mit crop, mit Verkleinerung bleibt sie auf der Karte.
        var gpu = Planner.Decide(Media("h264", "yuv420p", 1279, 719), NvGpu()).Plan!;
        Assert.Null(gpu.HwFrames);
        Assert.Equal(Planner.EvenCropFilter, gpu.VideoFilter);
        Assert.Equal("cuda", Planner.Decide(Media("hevc", "yuv420p", 3841, 2161), NvGpu()).Plan!.HwFrames);
    }

    [Fact]
    public async Task Ungerade_Quelle_laesst_sich_mit_libx265_kodieren()
    {
        var dir = NewTempDir("r8-odd-");
        var src = Path.Combine(dir, "odd.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc=size=161x91:rate=24", "-t", "1", "-pix_fmt", "yuv420p", "-c:v", "ffv1", src]);
        var info = (await m.Tools.ProbeAsync(src))!;
        Assert.Equal((161, 91), (info.Video!.Width, info.Video.Height));
        var p = Profile.Cpu();
        p.CpuPreset = "ultrafast";
        p.MinRateMbit = 0;
        var plan = Planner.Decide(info, p).Plan!;
        var output = Path.Combine(dir, "out.mkv");
        var args = ArgsBuilder.BuildEncode(p, plan, src, output);
        var r = await ProcessRunner.RunAsync(m.Tools.FfmpegPath, ["-v", "error", "-nostdin", .. args], TimeSpan.FromMinutes(2));
        Assert.True(r.ExitCode == 0, r.StdErr);
        var o = (await m.Tools.ProbeAsync(output))!;
        Assert.Equal((160, 90), (o.Video!.Width, o.Video.Height));
    }

    // ---------------- E8: Kennzeichen original, dub … ----------------

    [Fact]
    public void Weitere_Kennzeichen_der_Quelle_bleiben_im_Aufruf()
    {
        var media = MediaInfo.Parse("x.mkv",
            """{"format":{"duration":"100"},"streams":[{"index":0,"codec_type":"video","codec_name":"h264","pix_fmt":"yuv420p","width":640,"height":360,"avg_frame_rate":"24/1"},""" +
            """{"index":1,"codec_type":"audio","codec_name":"ac3","channels":2,"disposition":{"default":1,"original":1,"dub":0,"attached_pic":0},"tags":{"language":"eng"}},""" +
            """{"index":2,"codec_type":"audio","codec_name":"ac3","channels":2,"disposition":{"default":0,"dub":1,"descriptions":1},"tags":{"language":"ger"}},""" +
            """{"index":3,"codec_type":"subtitle","codec_name":"subrip","disposition":{"default":0,"hearing_impaired":1,"captions":1},"tags":{"language":"ger"}}]}""", 0);
        Assert.Equal(["original"], media.Streams[1].OtherDispositions);
        Assert.Equal(["dub", "descriptions"], media.Streams[2].OtherDispositions);
        Assert.Equal("default+original", AudioPlanner.CurrentDisposition(media.Streams[1]));
        Assert.Equal("dub+descriptions", AudioPlanner.CurrentDisposition(media.Streams[2]));
        Assert.Equal("hearing_impaired+captions", AudioPlanner.CurrentDisposition(media.Streams[3]));

        // Gewollte Änderung (Standard nach Sprache): default wechselt, original/dub bleiben.
        var p = Profile.Cpu();
        p.DefaultAudioLanguage = "de";
        var audio = AudioPlanner.Plan(media, p);
        Assert.Equal(["default+dub+descriptions", "original"], audio.Tracks.Select(t => t.Disposition));
        p.DefaultAudioLanguage = "";
        p.AudioLanguages = "";
        var a = AudioPlanner.Plan(media, p).Args().ToList();
        Assert.Equal("default+original", a[a.IndexOf("-disposition:a:0") + 1]);
        var s = AudioPlanner.PlanSubtitles(media, p).Args().ToList();
        Assert.Equal("hearing_impaired+captions", s[s.IndexOf("-disposition:s:0") + 1]);
    }

    [Fact]
    public async Task Umwandeln_behaelt_original_und_dub()
    {
        var dir = NewTempDir("r8-disp-");
        var src = Path.Combine(dir, "disp.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=64x48:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-f", "lavfi", "-i", "sine=550:sample_rate=48000",
            "-t", "1", "-map", "0", "-map", "1", "-map", "2", "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "ac3",
            "-disposition:a:0", "default+original", "-disposition:a:1", "dub", src]);
        var info = (await m.Tools.ProbeAsync(src))!;
        Assert.Equal(["original"], info.Audio.First().OtherDispositions);

        var r = await new FileConverter(m.Tools, new ConvertCaps()).ConvertAsync(new ConvertJob(1, src),
            new ConvertOptions { Target = ConvertTarget.RemuxMkv, OutputDir = Path.Combine(dir, "out") }, null, CancellationToken.None);
        Assert.True(r.Outcome == Outcome.Encoded, r.Message);
        var o = (await m.Tools.ProbeAsync(r.OutputPath!))!;
        var audio = o.Audio.ToList();
        Assert.True(audio[0].IsDefault);
        Assert.Equal(["original"], audio[0].OtherDispositions);
        Assert.False(audio[1].IsDefault);
        Assert.Equal(["dub"], audio[1].OtherDispositions);
    }

    // ---------------- E9: BMP-Titelbild in MKV ----------------

    [Fact]
    public void Nur_JPEG_PNG_GIF_TIFF_bleiben_unveraendert()
    {
        foreach (var mime in new[] { "image/jpeg", "image/png", "image/gif", "image/tiff" })
            Assert.Contains(mime, CleanupRun.MkvCoverMimes);
        foreach (var mime in new[] { "image/bmp", "image/webp", "" })
            Assert.DoesNotContain(mime, CleanupRun.MkvCoverMimes);
    }

    [Fact]
    public async Task BMP_Titelbild_wird_in_MKV_als_PNG_zum_Titelbild()
    {
        var dir = NewTempDir("r8-bmp-");
        var bmp = Path.Combine(dir, "cover.bmp");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=96x96", "-frames:v", "1", "-pix_fmt", "bgr24", bmp]);
        var mp4 = Path.Combine(dir, "bmp.mp4");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-i", bmp, "-t", "1",
            "-map", "0:v", "-map", "1", "-c:v:0", "libx264", "-preset", "ultrafast", "-c:v:1", "copy", "-disposition:v:1", "attached_pic", mp4]);
        var info = (await m.Tools.ProbeAsync(mp4))!;
        var pic = info.Streams.Single(s => s.CodecType == "video" && s.AttachedPic);
        Assert.Equal("bmp", pic.CodecName);

        var r = await new FileConverter(m.Tools, new ConvertCaps()).ConvertAsync(new ConvertJob(1, mp4),
            new ConvertOptions { Target = ConvertTarget.RemuxMkv, OutputDir = Path.Combine(dir, "out") }, null, CancellationToken.None);
        Assert.True(r.Outcome == Outcome.Encoded, r.Message);
        var o = (await m.Tools.ProbeAsync(r.OutputPath!))!;
        var cover = Assert.Single(o.Streams, s => s.CodecType == "video" && s.AttachedPic);
        Assert.Equal("png", cover.CodecName);
        Assert.Equal("image/png", cover.MimeType);
        Assert.EndsWith(".png", cover.Tags["filename"]);
        Assert.Empty(o.Attachments);
    }

    // ---------------- E11: NTSC-Bildraten ----------------

    [Theory]
    [InlineData(59.94, 30, 30000, 1001)]
    [InlineData(60000 / 1001d, 30, 30000, 1001)]
    [InlineData(60, 30, 30, 1)]
    [InlineData(120, 30, 30, 1)]
    [InlineData(119.88, 30, 30000, 1001)]
    [InlineData(119.88, 60, 60000, 1001)]
    [InlineData(50, 25, 25, 1)]
    [InlineData(50, 30, 30, 1)]
    [InlineData(59.94, 24, 24000, 1001)]
    [InlineData(59.94, 25, 25, 1)]
    [InlineData(47.952, 24, 24000, 1001)]
    public void Begrenzte_Bildrate_passt_zur_Quelle(double src, int max, long num, long den)
    {
        Assert.Equal((num, den), Planner.LimitedRate(src, max));
    }

    [Fact]
    public void Bildrate_59_94_wird_29_97_statt_30()
    {
        var p = Profile.Cpu();
        p.MaxFps = 30;
        var plan = Planner.Decide(Media("h264", "yuv420p", 1920, 1080, rate: "60000/1001"), p).Plan!;
        Assert.Equal("fps=30000/1001", plan.VideoFilter);
        Assert.Equal(30000 / 1001d, plan.OutputFps, 6);
        Assert.Contains("29,97 fps", plan.ScaleText);
        // Ganze Raten wie bisher.
        Assert.Equal("fps=30", Planner.Decide(Media("h264", "yuv420p", 1920, 1080, rate: "60/1"), p).Plan!.VideoFilter);
    }
}
