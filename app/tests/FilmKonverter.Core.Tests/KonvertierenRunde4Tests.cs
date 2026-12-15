using System.Buffers.Binary;
using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

/// <summary>
/// Konvertieren und Qualitätsmessung (Bugsuche Runde 4): Titelbilder, Untertitel-Standard in MP4, Ausgabenamen neben
/// gleichnamigen Quellen, kein Ersatzplan bei nicht beschreibbarem Ziel, SSIM-Paarung über Bildnummern, Suche in TS-Quellen.
/// </summary>
[Collection("media")]
public sealed class KonvertierenRunde4Tests(TestMedia m)
{
    private static ConvertCaps? _caps;
    private async Task<ConvertCaps> Caps() => _caps ??= await ConvertCaps.DetectAsync(m.Tools);

    private string NewDir()
    {
        var d = Path.Combine(m.Dir, "r4-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    private async Task<(ConvertResult R, MediaInfo? O)> Convert(string src, ConvertTarget t, ConvertCaps? caps = null, string? outDir = null)
    {
        var conv = new FileConverter(m.Tools, caps ?? await Caps());
        var r = await conv.ConvertAsync(new ConvertJob(1, src), new ConvertOptions { Target = t, OutputDir = outDir ?? NewDir() }, null, CancellationToken.None);
        var o = r.OutputPath is not null && File.Exists(r.OutputPath) ? await m.Tools.ProbeAsync(r.OutputPath) : null;
        return (r, o);
    }

    private static int Pictures(MediaInfo o) => o.Streams.Count(s => s.CodecType == "video" && s.AttachedPic);
    private static int RealVideos(MediaInfo o) => o.Streams.Count(s => s.CodecType == "video" && !s.AttachedPic);

    // ---------------- 1. Titelbilder ----------------

    private async Task<(string Mp4, string Mkv)> CoverSourcesAsync(string dir)
    {
        var png = Path.Combine(dir, "cover.png");
        var jpg = Path.Combine(dir, "cover.jpg");
        var font = Path.Combine(dir, "font.ttf");
        File.WriteAllBytes(font, new byte[2048]);
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=96x96", "-frames:v", "1", png]);
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=96x96", "-frames:v", "1", jpg]);
        var mp4 = Path.Combine(dir, "titel.mp4");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-i", png, "-t", "3",
            "-map", "0:v", "-map", "1:a", "-map", "2", "-c:v:0", "libx264", "-preset", "ultrafast", "-c:v:1", "png", "-disposition:v:1", "attached_pic",
            "-c:a", "aac", mp4]);
        var mkv = Path.Combine(dir, "titel.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-t", "3",
            "-map", "0:v", "-map", "1:a", "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac",
            "-attach", font, "-metadata:s:t:0", "mimetype=application/x-truetype-font", "-metadata:s:t:0", "filename=Schrift.ttf",
            "-attach", jpg, "-metadata:s:t:1", "mimetype=image/jpeg", "-metadata:s:t:1", "filename=cover.jpg", mkv]);
        return (mp4, mkv);
    }

    [Fact]
    public async Task Titelbild_bleibt_in_allen_Zielen_erhalten()
    {
        var dir = NewDir();
        var (mp4, mkv) = await CoverSourcesAsync(dir);
        var srcMkv = (await m.Tools.ProbeAsync(mkv))!;
        Assert.Equal(1, Pictures(srcMkv));
        Assert.Single(srcMkv.Attachments);

        foreach (var src in new[] { mp4, mkv })
        {
            foreach (var target in new[] { ConvertTarget.RemuxMkv, ConvertTarget.RemuxMp4, ConvertTarget.Apple, ConvertTarget.Mobile })
            {
                var (r, o) = await Convert(src, target);
                var what = $"{Path.GetFileName(src)} → {target}: {r.Message}";
                Assert.True(r.Outcome == Outcome.Encoded, what);
                Assert.Equal(1, RealVideos(o!));
                Assert.True(Pictures(o!) == 1, what);
                Assert.Contains(r.Changes!, c => c.Contains("Titelbild") || c.Contains("cover"));
                var pic = o!.Streams.Single(s => s.CodecType == "video" && s.AttachedPic);
                if (ConvertPlanner.Extension(target) == ".mkv")
                {
                    // MKV: als Anhang mit MIME-Typ, nicht als zweite Videospur; die Schriftart bleibt davor.
                    Assert.StartsWith("image/", pic.MimeType);
                    if (src == mkv) Assert.Equal("Schrift.ttf", o.Attachments.Single().Tags["filename"]);
                }
                else Assert.Contains(pic.CodecName, new[] { "png", "mjpeg" });
                if (target == ConvertTarget.Apple) Assert.Equal("hevc", o.Video!.CodecName);
                if (target == ConvertTarget.Mobile) Assert.Equal("h264", o.Video!.CodecName);
            }
        }
    }

    [Fact]
    public void Titelbild_Mp4_Videoangaben_gelten_nur_fuer_das_Hauptvideo()
    {
        var info = new MediaInfo
        {
            Path = "x.mkv", DurationSeconds = 10,
            Streams =
            [
                new StreamInfo { Index = 0, CodecType = "video", CodecName = "hevc", PixFmt = "yuv420p", Width = 1920, Height = 1080, AvgFrameRate = "24/1" },
                new StreamInfo { Index = 1, CodecType = "audio", CodecName = "aac", Channels = 2 },
                new StreamInfo { Index = 2, CodecType = "video", CodecName = "mjpeg", AttachedPic = true },
                new StreamInfo { Index = 3, CodecType = "video", CodecName = "webp", AttachedPic = true },
            ],
        };
        var caps = new ConvertCaps { H264 = "h264_nvenc", Hevc = "hevc_nvenc", Hevc10 = true, Tonemap = true, DoviStrip = true, DoviSafeH264 = true };
        var plan = ConvertPlanner.Plan(info, ConvertTarget.Compatible, caps, "x.mkv");
        Assert.True(plan.Ok);
        Assert.Contains("0:2", plan.Output);
        Assert.DoesNotContain("0:3", plan.Output);
        Assert.Contains(plan.Warnings, w => w.Contains("Titelbild") || w.Contains("cover"));
        Assert.DoesNotContain("-c:v", plan.Output);
        Assert.DoesNotContain("-vf", plan.Output);
        Assert.Equal("h264_nvenc", plan.Output[plan.Output.IndexOf("-c:v:0") + 1]);
        Assert.Equal("copy", plan.Output[plan.Output.IndexOf("-c:v:1") + 1]);
        Assert.Equal("attached_pic", plan.Output[plan.Output.IndexOf("-disposition:v:1") + 1]);
        Assert.Contains("-filter:v:0", plan.Output);
        Assert.Contains("-preset:v:0", plan.Output);
        Assert.Empty(plan.CoverAttachments);

        var remux = ConvertPlanner.Plan(info, ConvertTarget.RemuxMp4, caps, "x.mkv");
        Assert.Equal("hvc1", remux.Output[remux.Output.IndexOf("-tag:v:0") + 1]);
        Assert.DoesNotContain("-tag:v", remux.Output);

        // MKV: Titelbilder werden Anhänge (webp hat einen MIME-Typ), keine Videospur.
        var mkv = ConvertPlanner.Plan(info, ConvertTarget.RemuxMkv, caps, "x.mkv");
        Assert.DoesNotContain("0:2", mkv.Output);
        Assert.Equal(new[] { 2, 3 }, mkv.CoverAttachments.Select(s => s.Index));
        Assert.Contains("-c:t", mkv.Output);
    }

    // ---------------- 4. Untertitel-Standard in MP4 ----------------

    private async Task<string> TwoSubsAsync(string dir, bool secondDefault)
    {
        var srt = Path.Combine(dir, "a.srt");
        File.WriteAllText(srt, "1\n00:00:00,500 --> 00:00:02,000\nHallo\n\n");
        var src = Path.Combine(dir, secondDefault ? "zwei_ut_std.mkv" : "zwei_ut.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-i", srt, "-i", srt, "-t", "3",
            "-map", "0:v", "-map", "1:a", "-map", "2", "-map", "3", "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-c:s", "srt",
            "-metadata:s:s:0", "language=ger", "-metadata:s:s:1", "language=eng",
            "-disposition:s:0", "0", "-disposition:s:1", secondDefault ? "default" : "0", src]);
        return src;
    }

    [Fact]
    public async Task Mp4_erster_Untertitel_wird_nicht_ungewollt_Standard()
    {
        var dir = NewDir();
        foreach (var secondDefault in new[] { false, true })
        {
            var src = await TwoSubsAsync(dir, secondDefault);
            foreach (var target in new[] { ConvertTarget.RemuxMp4, ConvertTarget.Mobile })
            {
                var (r, o) = await Convert(src, target);
                Assert.Equal(Outcome.Encoded, r.Outcome);
                var subs = o!.Subtitles.ToList();
                Assert.Equal(2, subs.Count);
                Assert.False(subs[0].IsDefault, $"{target}: erster Untertitel ist Standard");
                Assert.Equal(secondDefault, subs[1].IsDefault);
                Assert.Equal(new[] { false, secondDefault }, Mp4TrackFlags.SubtitleEnabled(r.OutputPath!));
                Assert.DoesNotContain(r.Warnings!, w => w.Contains("Untertitel-Kennzeichen") || w.Contains("subtitle flags"));
            }
        }
    }

    [Fact]
    public async Task Mp4TrackFlags_liest_64_Bit_Boxgroessen_und_laesst_andere_Spuren_in_Ruhe()
    {
        var dir = NewDir();
        var src = await TwoSubsAsync(dir, secondDefault: false);
        // Ohne faststart liegt moov am Ende: der Kopf lässt sich auf die 64-Bit-Form umschreiben, ohne Datenoffsets zu verschieben.
        var mp4 = Path.Combine(dir, "gross.mp4");
        await m.Ff(["-i", src, "-map", "0", "-c:v", "copy", "-c:a", "copy", "-c:s", "mov_text", "-disposition:s:0", "0", "-disposition:s:1", "0", mp4]);
        var bytes = File.ReadAllBytes(mp4);
        var pos = 0;
        while (System.Text.Encoding.ASCII.GetString(bytes, pos + 4, 4) != "moov") pos += (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos));
        var size = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos));
        var large = new byte[bytes.Length + 8];
        bytes.AsSpan(0, pos).CopyTo(large);
        BinaryPrimitives.WriteUInt32BigEndian(large.AsSpan(pos), 1);
        "moov"u8.CopyTo(large.AsSpan(pos + 4));
        BinaryPrimitives.WriteUInt64BigEndian(large.AsSpan(pos + 8), size + 8UL);
        bytes.AsSpan(pos + 8).CopyTo(large.AsSpan(pos + 16));
        File.WriteAllBytes(mp4, large);

        Assert.Equal(new[] { true, false }, Mp4TrackFlags.SubtitleEnabled(mp4));
        var before = (await m.Tools.ProbeAsync(mp4))!;
        Assert.True(before.Subtitles.First().IsDefault);
        Assert.False(Mp4TrackFlags.ApplySubtitleEnabled(mp4, [false]));
        Assert.True(Mp4TrackFlags.ApplySubtitleEnabled(mp4, [false, false]));
        var after = (await m.Tools.ProbeAsync(mp4))!;
        Assert.All(after.Subtitles, s => Assert.False(s.IsDefault));
        Assert.Equal(before.Video!.IsDefault, after.Video!.IsDefault);
        Assert.Equal(before.Audio.Single().IsDefault, after.Audio.Single().IsDefault);
        Assert.Equal(large.Length, new FileInfo(mp4).Length);
        var dec = await ProcessRunner.RunAsync(m.Tools.FfmpegPath, ["-v", "error", "-i", mp4, "-map", "0:v", "-map", "0:a", "-f", "null", "-"]);
        Assert.Equal(0, dec.ExitCode);
        Assert.Null(Mp4TrackFlags.SubtitleEnabled(src));
    }

    // ---------------- 5. Ausgabenamen neben gleichnamigen Quellen ----------------

    [Fact]
    public async Task Gleichnamige_Quellen_mkv_und_mp4_bekommen_eigene_Ausgaben()
    {
        var dir = NewDir();
        var mkv = Path.Combine(dir, "Film.mkv");
        var mp4 = Path.Combine(dir, "Film.mp4");
        File.Copy(m.Sdr8, mkv);
        await m.Ff(["-i", m.Sdr8, "-t", "2", "-c", "copy", mp4]);
        var mp4Bytes = new FileInfo(mp4).Length;
        var opt = new ConvertOptions { Target = ConvertTarget.Compatible, OutputDir = null };
        ConvertJob[] jobs = [new(1, mkv), new(2, mp4)];
        var reserved = FileConverter.ReserveOutputs(jobs, opt);
        Assert.NotEqual(Path.GetFullPath(mp4), Path.GetFullPath(reserved[1]), StringComparer.OrdinalIgnoreCase);
        Assert.NotEqual(reserved[1], reserved[2], StringComparer.OrdinalIgnoreCase);
        Assert.Equal(Path.Combine(dir, "Film (2).mp4"), reserved[1]);

        var obs = new Obs();
        await new FileConverter(m.Tools, await Caps()).RunAsync(jobs, opt, obs, CancellationToken.None);
        Assert.Equal(Outcome.Encoded, obs.Results[1].Outcome);
        Assert.Equal(Outcome.Encoded, obs.Results[2].Outcome);
        Assert.Equal(4, (await m.Tools.ProbeAsync(obs.Results[1].OutputPath!))!.DurationSeconds, 0);
        Assert.Equal(2, (await m.Tools.ProbeAsync(obs.Results[2].OutputPath!))!.DurationSeconds, 0);
        Assert.Equal(mp4Bytes, new FileInfo(mp4).Length);
    }

    [Fact]
    public async Task Zweiter_Lauf_mit_nur_der_zweiten_gleichnamigen_Datei_behaelt_ihren_eigenen_Namen()
    {
        var dir = NewDir();
        var a = Path.Combine(dir, "A", "Film.mkv");
        var b = Path.Combine(dir, "B", "Film.mkv");
        var outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        Directory.CreateDirectory(Path.GetDirectoryName(b)!);
        File.Copy(m.Sdr8, a);
        File.Copy(m.Sdr8, b);
        var opt = new ConvertOptions { Target = ConvertTarget.RemuxMkv, OutputDir = outDir, KeepStructure = false };
        ConvertJob[] all = [new(1, a), new(2, b)];
        var reserved = FileConverter.ReserveOutputs(all, opt);
        // Lauf 1 hat nur A fertig gemacht: dessen Ausgabe liegt schon da.
        Directory.CreateDirectory(outDir);
        File.WriteAllBytes(reserved[1], [1, 2, 3]);

        var obs = new Obs();
        await new FileConverter(m.Tools, await Caps()).RunAsync([all[1]], opt, obs, CancellationToken.None, reserved);
        Assert.Equal(Outcome.Encoded, obs.Results[2].Outcome);
        Assert.Equal(Path.Combine(outDir, "Film (2).mkv"), obs.Results[2].OutputPath);
        Assert.Equal(3, new FileInfo(reserved[1]).Length);
    }

    [Fact]
    public void Zielnamen_bleiben_in_der_Sitzung_auch_ohne_die_andere_Zeile()
    {
        var dir = NewDir();
        var a = Path.Combine(dir, "A", "Film.mkv");
        var b = Path.Combine(dir, "B", "Film.mkv");
        var opt = new ConvertOptions { Target = ConvertTarget.RemuxMkv, OutputDir = Path.Combine(dir, "out"), KeepStructure = false };
        var given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var first = FileConverter.ReserveOutputs([new(1, a), new(2, b)], opt, given);
        Assert.EndsWith("Film.mkv", first[1]);
        Assert.EndsWith("Film (2).mkv", first[2]);
        // Zeile A entfernt („Fertige entfernen“): B behält sein Ziel und bekommt nicht das von A.
        Assert.Equal(first[2], FileConverter.ReserveOutputs([new(7, b)], opt, given)[7]);
        // A kommt wieder dazu: wieder das eigene Ziel.
        Assert.Equal(first[1], FileConverter.ReserveOutputs([new(8, b), new(9, a)], opt, given)[9]);
    }

    // ---------------- 6. Ziel nicht beschreibbar ----------------

    [Fact]
    public void Ausgabefehler_fuehren_nicht_zum_Ersatzplan()
    {
        Assert.True(FileConverter.IsOutputError(["[out#0/mp4 @ 0000] Error opening output C:\\x\\y.mp4.abc123.gimbo-tmp: Permission denied", "Error opening output files: Permission denied"]));
        Assert.True(FileConverter.IsOutputError(["[mp4 @ 0000] Error writing trailer: No space left on device"]));
        Assert.False(FileConverter.IsOutputError(["Error opening input file x.mkv.", "Error opening input files: Permission denied"]));
        Assert.False(FileConverter.IsOutputError(["[vist#0:0/hevc @ 0] Error while decoding: Invalid data"]));
        var info = new MediaInfo
        {
            Path = "x.mkv", DurationSeconds = 10,
            Streams = [new StreamInfo { Index = 0, CodecType = "video", CodecName = "hevc", PixFmt = "yuv420p", Width = 1920, Height = 1080, AvgFrameRate = "24/1" }],
        };
        var gpu = ConvertPlanner.Plan(info, ConvertTarget.Compatible, new ConvertCaps { H264 = "h264_nvenc", Hevc = "hevc_nvenc", CudaDecode = true }, "x.mkv");
        Assert.NotNull(gpu.Fallback);
        Assert.False(FileConverter.ShouldUseFallback(gpu, FileConverter.AttemptEnd.OutputError, userCancelled: false));
        Assert.DoesNotContain("umgewandelt", FileConverter.FallbackFailedNote("x"));
    }

    [SkippableFact]
    public async Task Ziel_nicht_beschreibbar_meldet_keinen_Ersatzweg()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var caps = await Caps();
        var outDir = NewDir();
        var user = Environment.UserDomainName + "\\" + Environment.UserName;
        var deny = await ProcessRunner.RunAsync("icacls", [outDir, "/deny", user + ":(OI)(CI)(W,AD)"], TimeSpan.FromSeconds(30));
        Assert.Equal(0, deny.ExitCode);
        try
        {
            var plan = ConvertPlanner.Plan((await m.Tools.ProbeAsync(m.Hevc8))!, ConvertTarget.Compatible, caps, m.Hevc8);
            var (r, _) = await Convert(m.Hevc8, ConvertTarget.Compatible, caps, outDir);
            Assert.Equal(Outcome.Error, r.Outcome);
            Assert.True(r.Message.Contains("nicht beschreibbar") || r.Message.Contains("not writable"), r.Message);
            Assert.False(r.UsedFallback);
            Assert.DoesNotContain("umgewandelt", r.Message);
            Assert.DoesNotContain("converted without", r.Message);
            // Mit Grafikkarten-Weg (NVENC + CUDA) gäbe es einen Ersatzplan; er darf hier trotzdem nicht laufen.
            if (plan.Fallback is not null) Assert.DoesNotContain(FileConverter.FallbackNote("").Split('(')[0].Trim(), r.Message);
        }
        finally
        {
            await ProcessRunner.RunAsync("icacls", [outDir, "/remove:d", user], TimeSpan.FromSeconds(30));
        }
    }

    // ---------------- 7. Nicht erkannte Spur ----------------

    [Fact]
    public void Nicht_erkannte_Spur_wird_im_Plan_gemeldet()
    {
        var info = new MediaInfo
        {
            Path = "x.ts", DurationSeconds = 10, FormatName = "mpegts",
            Streams =
            [
                new StreamInfo { Index = 0, CodecType = "video", CodecName = "h264", PixFmt = "yuv420p", Width = 1280, Height = 720, AvgFrameRate = "25/1" },
                new StreamInfo { Index = 1, CodecType = "unknown", CodecName = "unknown" },
                new StreamInfo { Index = 2, CodecType = "data", CodecName = "bin_data" },
            ],
        };
        var plan = ConvertPlanner.Plan(info, ConvertTarget.RemuxMkv, new ConvertCaps { H264 = "libx264" }, "x.ts");
        Assert.True(plan.Ok);
        var w = Assert.Single(plan.Warnings, w => w.Contains("#1"));
        Assert.DoesNotContain("#2", w);
    }

    // ---------------- 2./3. SSIM: Bildnummern und TS-Suche ----------------

    private static EncodePlan PlanFor(MediaInfo info) => new(info.Video!, null, 8, "yuv420p", "main", new AudioPlan([]), "", "");

    [Fact]
    public async Task Ssim_paart_Bilder_ueber_die_Nummer_auch_bei_23976_aus_Mp4()
    {
        var dir = NewDir();
        var src = Path.Combine(dir, "q23976.mp4");
        var output = Path.Combine(dir, "q23976.mkv");
        // Rauschen je Bild: das Nachbarbild sieht deutlich anders aus, eine Verschiebung um ein Bild fiele also auf.
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24000/1001,noise=alls=30:allf=t", "-t", "8", "-c:v", "libx264", "-preset", "ultrafast", "-qp", "0", src]);
        await m.Ff(["-i", src, "-c:v", "libx264", "-preset", "ultrafast", "-qp", "0", output]);
        var info = (await m.Tools.ProbeAsync(src))!;
        var q = await QualityCheck.MeasureAsync(m.Tools, src, output, PlanFor(info), 320, 180, 0, 8, 3, CancellationToken.None);
        Assert.NotNull(q);
        Assert.True(q!.Worst > 0.999, q.Text);
    }

    [Fact]
    public async Task Ssim_Ts_mit_langem_GOP_misst_ab_dem_richtigen_Bild()
    {
        var dir = NewDir();
        var ts = Path.Combine(dir, "langgop.ts");
        // 25 fps, Schlüsselbilder nur bei 0 und 20 s: -ss vor -i landet sonst auf dem Bild bei 20 s.
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=25,noise=alls=30:allf=t", "-t", "26", "-c:v", "libx264", "-preset", "ultrafast", "-qp", "0",
            "-g", "500", "-keyint_min", "500", "-sc_threshold", "0", "-f", "mpegts", ts]);
        var info = (await m.Tools.ProbeAsync(ts))!;
        Assert.True(info.DurationFromTimestamps);
        Assert.True(await QualityCheck.IsTimestampFormatAsync(m.Tools, ts, CancellationToken.None));
        Assert.Equal(0, await QualityCheck.TimestampSeekPointAsync(m.Tools, ts, info.Video!.Index, 15, CancellationToken.None));
        Assert.Equal(11, await QualityCheck.TimestampSeekPointAsync(m.Tools, ts, info.Video!.Index, 21, CancellationToken.None), 3);

        foreach (var start in new[] { 3.5, 15.0, 21.0 })
        {
            // Ausschnitt wie bei der Zielqualität: genau ab start (Suche nach dem Öffnen ist bildgenau), 3 s lang.
            var clip = Path.Combine(dir, $"clip{start}.mkv");
            await m.Ff(["-i", ts, "-ss", start.ToString(System.Globalization.CultureInfo.InvariantCulture), "-t", "3", "-c:v", "libx264", "-preset", "ultrafast", "-qp", "0", clip]);
            var q = await QualityCheck.MeasureAsync(m.Tools, ts, clip, PlanFor(info), 320, 180, start, 3, 1, CancellationToken.None, 3);
            Assert.NotNull(q);
            Assert.True(q!.Average > 0.999, $"ab {start}: {q.Text}");
        }
    }

    [Fact]
    public void Ssim_Graph_richtet_beide_Seiten_auf_Bildnummern_aus()
    {
        var plan = new EncodePlan(new StreamInfo { Index = 0, CodecType = "video", AvgFrameRate = "24000/1001" }, "bwdif=mode=send_frame", 8, "yuv420p", "main", new AudioPlan([]), "", "");
        var a = QualityCheck.Args("s.mp4", "o.mkv", plan, 640, 360, 10, 10, 5);
        var graph = a[Array.IndexOf(a, "-lavfi") + 1];
        Assert.Contains("[0:0]setpts=PTS+round(10/TB),bwdif=mode=send_frame,setpts=N/TB,scale=640:360", graph);
        Assert.Contains("[1:v:0]setpts=N/TB,format=yuv420p[b]", graph);
        Assert.Equal("10", a[Array.IndexOf(a, "-ss") + 1]);
        var ts = QualityCheck.Args("s.ts", "o.mkv", plan, 640, 360, 25, 0, 5, timestampSeek: 15);
        Assert.Equal("15", ts[Array.IndexOf(ts, "-ss") + 1]);
        Assert.Contains("[0:0]trim=start=10:duration=5,setpts=PTS-round(10/TB),bwdif", ts[Array.IndexOf(ts, "-lavfi") + 1]);
        // TS-Probe: die Kodierung begann am Sprungpunkt 15, nicht beim Ausschnitt 25 -> kein Verschieben.
        var probe = QualityCheck.Args("s.ts", "o.mkv", plan, 640, 360, 25, 0, 5, timestampSeek: 15, encodeOrigin: 15);
        Assert.Contains("[0:0]trim=start=10:duration=5,bwdif", probe[Array.IndexOf(probe, "-lavfi") + 1]);
        var mid = QualityCheck.MidFrame(3.5, 24000 / 1001d);
        Assert.Equal(83.5, mid * 24000 / 1001d, 6);
        Assert.Equal(0, QualityCheck.MidFrame(0, 25));
    }

    private sealed class Obs : IConvertObserver
    {
        public Dictionary<int, ConvertResult> Results { get; } = [];
        public void Started(ConvertJob job, string outputPath) { }
        public void Progress(ConvertJob job, ProgressInfo info) { }
        public void Finished(ConvertJob job, ConvertResult result) { lock (Results) Results[job.Id] = result; }
    }
}
