using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

// Kennzeichen immer ausdrücklich, HDR-Angaben nach HDR → SDR entfernt, AAC-LATM nicht in MKV kopiert,
// Laufzeitprüfung über die Spuren, Fortschritt aus out_time, NVDEC-Bildgrößen beim Konvertieren.
public sealed class KennzeichenHdrLatmTests
{
    private static MediaInfo Media(params StreamInfo[] streams) => new() { Path = "x.mkv", DurationSeconds = 100, Streams = [.. streams] };

    private static StreamInfo Video(int w = 1920, int h = 1080, string codec = "h264", string pix = "yuv420p", string trc = "", double dur = 0, bool dv = false) =>
        new() { Index = 0, CodecType = "video", CodecName = codec, Width = w, Height = h, PixFmt = pix, ColorTransfer = trc, AvgFrameRate = "25/1", DurationSeconds = dur, SideDataTypes = dv ? ["DOVI configuration record"] : [] };

    private static StreamInfo Audio(int index, string codec = "ac3", int ch = 2, bool isDefault = false, string lang = "", double dur = 0) =>
        new() { Index = index, CodecType = "audio", CodecName = codec, Channels = ch, IsDefault = isDefault, DurationSeconds = dur, Tags = new(StringComparer.OrdinalIgnoreCase) { ["language"] = lang } };

    private static StreamInfo Sub(int index, string codec = "subrip", bool isDefault = false, bool forced = false, string lang = "") =>
        new() { Index = index, CodecType = "subtitle", CodecName = codec, IsDefault = isDefault, IsForced = forced, Tags = new(StringComparer.OrdinalIgnoreCase) { ["language"] = lang } };

    private static readonly ConvertCaps Cpu = new() { H264 = "libx264", Hevc = "libx265", Hevc10 = true, Mp3 = true, Tonemap = true, DoviStrip = true, DoviSafeH264 = true };

    private static string? After(IList<string> args, string key) => args.IndexOf(key) is var i and >= 0 ? args[i + 1] : null;

    [Fact]
    public void Bibliothek_schreibt_fuer_jede_Spur_die_Kennzeichen_auch_ohne_Aenderung()
    {
        var p = Profile.Cpu();
        p.ForcedSubtitles = ForcedSubtitleMode.Keep;
        var m = Media(Video(), Audio(1), Audio(2, isDefault: true), Sub(3), Sub(4, codec: "hdmv_pgs_subtitle"), Sub(5, forced: true));
        var subs = AudioPlanner.PlanSubtitles(m, p);
        var args = subs.Args().ToList();
        Assert.Equal("0", After(args, "-disposition:s:0"));
        Assert.Equal("0", After(args, "-disposition:s:1"));
        Assert.Equal("forced", After(args, "-disposition:s:2"));
        // Ohne gewollte Änderung bleibt der Plan unverändert (keine Umschreib-Arbeit nur wegen der Kennzeichen).
        Assert.False(subs.Changed);
        Assert.All(subs.Tracks, t => Assert.Null(t.Disposition));

        var audio = AudioPlanner.Plan(m, p);
        var a = audio.Args().ToList();
        Assert.Equal("0", After(a, "-disposition:a:0"));
        Assert.Equal("default", After(a, "-disposition:a:1"));
        Assert.All(audio.Tracks, t => Assert.Null(t.Disposition));
    }

    [Fact]
    public void Ohne_Standard_Tonspur_wird_die_erste_Standard_Untertitel_nie()
    {
        var p = Profile.Cpu();
        p.ForcedSubtitles = ForcedSubtitleMode.Auto;
        p.AudioLanguages = "de";
        p.SubtitleLanguages = "de";
        // Die Standardspur (englisch) fällt dem Sprachfilter zum Opfer, ebenso der englische Standard-Untertitel.
        var m = Media(Video(), Audio(1, lang: "eng", isDefault: true), Audio(2, lang: "ger"), Audio(3, lang: "ger"),
            Sub(4, lang: "eng", isDefault: true), Sub(5, lang: "ger"), Sub(6, lang: "ger"));
        var a = AudioPlanner.Plan(m, p).Args().ToList();
        Assert.Equal("default", After(a, "-disposition:a:0"));
        Assert.Equal("0", After(a, "-disposition:a:1"));
        var s = AudioPlanner.PlanSubtitles(m, p).Args().ToList();
        Assert.Equal("0", After(s, "-disposition:s:0"));
        Assert.Equal("0", After(s, "-disposition:s:1"));
    }

    [Fact]
    public void Gewollte_Kennzeichen_bleiben_vorrangig()
    {
        var p = Profile.Cpu();
        p.DefaultAudioLanguage = "ger";
        p.ForcedSubtitles = ForcedSubtitleMode.Auto;
        p.ForcedSubtitlesDefault = true;
        var m = Media(Video(), Audio(1, lang: "eng", isDefault: true), Audio(2, lang: "ger"), Sub(3, lang: "ger", forced: true), Sub(4, lang: "ger"),
            Sub(5, codec: "hdmv_pgs_subtitle", isDefault: true));
        var a = AudioPlanner.Plan(m, p).Args().ToList();
        Assert.Equal("default", After(a, "-disposition:a:0"));
        Assert.Equal("0", After(a, "-disposition:a:1"));
        var s = AudioPlanner.PlanSubtitles(m, p).Args().ToList();
        Assert.Equal("default+forced", After(s, "-disposition:s:0"));
        Assert.Equal("0", After(s, "-disposition:s:1"));
        Assert.Equal("0", After(s, "-disposition:s:2"));
    }

    [Theory]
    [InlineData(ConvertTarget.RemuxMkv)]
    [InlineData(ConvertTarget.RemuxMp4)]
    [InlineData(ConvertTarget.Compatible)]
    [InlineData(ConvertTarget.Av1)]
    public void Konvertieren_schreibt_Kennzeichen_fuer_Ton_und_Untertitel(ConvertTarget target)
    {
        var caps = new ConvertCaps { H264 = "libx264", Hevc = "libx265", Av1 = "libsvtav1", Hevc10 = true };
        var m = Media(Video(), Audio(1, "aac"), Audio(2, "aac"), Sub(3), Sub(4, forced: true), Sub(5));
        var plan = ConvertPlanner.Plan(m, target, caps, "x.mkv");
        Assert.True(plan.Ok, plan.Error);
        Assert.Equal("default", After(plan.Output, "-disposition:a:0"));
        Assert.Equal("0", After(plan.Output, "-disposition:a:1"));
        Assert.Equal("0", After(plan.Output, "-disposition:s:0"));
        Assert.Equal("forced", After(plan.Output, "-disposition:s:1"));
        Assert.Equal("0", After(plan.Output, "-disposition:s:2"));

        var withDefault = ConvertPlanner.Plan(Media(Video(), Audio(1, "aac"), Audio(2, "aac", isDefault: true)), target, caps, "x.mkv");
        Assert.Equal("0", After(withDefault.Output, "-disposition:a:0"));
        Assert.Equal("default", After(withDefault.Output, "-disposition:a:1"));
    }

    [Fact]
    public void Hdr_nach_Sdr_loescht_die_HDR_Seitendaten_hinter_der_Umrechnung()
    {
        var hdr = Media(Video(3840, 2160, "hevc", "yuv420p10le", "smpte2084"), Audio(1, "aac"));
        var zscale = ConvertPlanner.Plan(hdr, ConvertTarget.Compatible, Cpu, "x.mkv");
        var vf = After(zscale.Output, "-vf")!;
        Assert.Contains(ConvertPlanner.ZscaleTonemap + ",sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL", vf);
        Assert.DoesNotContain("DOVI", vf);
        Assert.EndsWith(",format=yuv420p", vf);

        var gpu = new ConvertCaps { H264 = "h264_nvenc", Hevc = "hevc_nvenc", Tonemap = true, GpuTonemap = true, CudaDecode = true, DoviSafeH264 = true, DoviStrip = true };
        var placebo = After(ConvertPlanner.Plan(hdr, ConvertTarget.Mobile, gpu, "x.mkv").Output, "-vf")!;
        // Hinter hwdownload: der Filter sieht CPU-Bilder.
        Assert.Contains("hwdownload,sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA", placebo);

        var dv = Media(Video(3840, 2160, "hevc", "yuv420p10le", "smpte2084", dv: true), Audio(1, "aac"));
        var dvVf = After(ConvertPlanner.Plan(dv, ConvertTarget.Compatible, Cpu, "x.mkv").Output, "-vf")!;
        Assert.Contains("sidedata=mode=delete:type=DOVI_METADATA", dvVf);
        Assert.Contains("sidedata=mode=delete:type=DOVI_RPU_BUFFER", dvVf);

        // Ohne Tonemapping (10-Bit-HEVC für Apple) bleiben die HDR-Angaben erhalten.
        var keep = ConvertPlanner.Plan(Media(Video(3840, 2160, "vp9", "yuv420p10le", "smpte2084"), Audio(1, "aac")), ConvertTarget.Apple, Cpu, "x.mkv");
        Assert.DoesNotContain("sidedata", After(keep.Output, "-vf") ?? "");
    }

    [Fact]
    public void Latm_wird_fuer_MKV_nach_AAC_kodiert_nicht_kopiert()
    {
        var m = Media(Video(), Audio(1, "aac_latm", 2), Audio(2, "ac3", 6));
        foreach (var t in new[] { ConvertTarget.RemuxMkv, ConvertTarget.Av1 })
        {
            var plan = ConvertPlanner.Plan(m, t, new ConvertCaps { H264 = "libx264", Av1 = "libsvtav1" }, "x.ts");
            Assert.Equal("aac", After(plan.Output, "-c:a:0"));
            Assert.Equal("192k", After(plan.Output, "-b:a:0"));
            Assert.Null(After(plan.Output, "-ac:a:0"));
            Assert.Equal("copy", After(plan.Output, "-c:a:1"));
            Assert.True(plan.Encodes);
            Assert.Contains(plan.Changes, c => c.Contains("AAC-LATM → AAC") && c.Contains("MKV"));
        }
        Assert.Equal("aac", After(ConvertPlanner.Plan(m, ConvertTarget.RemuxMp4, Cpu, "x.ts").Output, "-c:a:0"));
    }

    [Fact]
    public void Bibliothek_kodiert_Latm_nach_AAC_auch_ohne_Tonumwandlung()
    {
        var p = Profile.Cpu();
        p.ConvertDts = false;
        var plan = AudioPlanner.Plan(Media(Video(), Audio(1, "aac_latm", 6), Audio(2, "aac", 2)), p);
        var t = plan.Tracks[0];
        Assert.True(t.Convert);
        Assert.Equal("aac", t.Codec);
        Assert.Equal(6, t.OutChannels);
        Assert.Equal(384, t.BitrateKbit);
        Assert.False(plan.Tracks[1].Convert);
        // Behälter-Zwang, keine Umwandlung für Fernseher: zählt nicht als „Ton umwandeln“ (Datenraten-Schwelle gilt weiter).
        Assert.Equal(0, plan.Converted);
        Assert.Contains("AAC 5.1 384k", t.Text);
        var args = plan.Args().ToList();
        Assert.Equal("aac", After(args, "-c:a:0"));
        Assert.Equal("384k", After(args, "-b:a:0"));
        Assert.Null(After(args, "-ar:a:0"));

        // Mit eingeschalteter Umwandlung zum Fernseh-Format des Profils.
        p.ConvertDts = true;
        p.AudioTarget = AudioTarget.Eac3;
        Assert.Equal("eac3", AudioPlanner.Plan(Media(Video(), Audio(1, "aac_latm", 2)), p).Tracks[0].Codec);
    }

    [Fact]
    public void Ueberstehender_Untertitel_verwirft_den_Remux_nicht()
    {
        MediaInfo M(double container, double video, double audio, string format = "mov,mp4,m4a,3gp,3g2,mj2") =>
            new() { DurationSeconds = container, FormatName = format, Streams = [Video(dur: video), Audio(1, dur: audio), Sub(2)] };
        var copy = new ConvertPlan { Encodes = false };
        // MP4 zählt den Untertitel nicht mit (5 s), MKV schon (6 s): Video und Ton stimmen.
        Assert.Null(FileConverter.DurationMismatch(M(5, 5, 5), M(6, 5, 5.01, "matroska,webm"), copy));
        Assert.Null(FileConverter.DurationMismatch(M(6, 5, 5, "matroska,webm"), M(5, 5, 5), copy));
        // Abgeschnittenes Video oder abgeschnittener Ton fällt weiter auf.
        Assert.NotNull(FileConverter.DurationMismatch(M(5, 5, 5), M(6, 4, 5, "matroska,webm"), copy));
        Assert.NotNull(FileConverter.DurationMismatch(M(5, 5, 5), M(6, 5, 3, "matroska,webm"), copy));
        // Video bricht ab, der Ton läuft bis zum Ende: gleiche Behälter-Laufzeit, trotzdem unvollständig.
        Assert.NotNull(FileConverter.DurationMismatch(M(5, 5, 5), M(5, 3, 5), copy));
        // Ohne Spurlaufzeiten bleibt es bei der Behälter-Laufzeit.
        Assert.NotNull(FileConverter.DurationMismatch(M(5, 0, 0), M(6, 0, 0, "matroska,webm"), copy));
        Assert.False(DurationCheck.TracksMatch(M(5, 0, 5), M(6, 0, 0), 0.5));
        Assert.True(DurationCheck.TracksMatch(M(5, 0, 5), M(6, 0, 5.2), 0.5));
    }

    [Fact]
    public void Fortschritt_rechnet_mit_der_Videolaufzeit()
    {
        // 100 min Bild, der letzte Untertitel bei 112 min: sonst läge die Größenprognose 12 % zu hoch (Frühabbruch).
        var mkv = new MediaInfo { DurationSeconds = 6720, FormatName = "matroska,webm", Streams = [Video(dur: 6000), Audio(1, dur: 6000), Sub(2)] };
        Assert.Equal(6000, mkv.PlaySeconds);
        Assert.Equal(6720, new MediaInfo { DurationSeconds = 6720, FormatName = "matroska,webm", Streams = [Video(dur: 0)] }.PlaySeconds);
        Assert.Equal(6720, new MediaInfo { DurationSeconds = 6720, FormatName = "mpegts", Streams = [Video(dur: 6000)] }.PlaySeconds);
        // Auch Datenrate und Platzprognose: 750 MB in 100 min sind 1000 kbit/s, nicht 893.
        var sized = new MediaInfo { DurationSeconds = 6720, SizeBytes = 750_000_000, FormatName = "matroska,webm", Streams = [Video(dur: 6000), Audio(1, dur: 6000), Sub(2)] };
        Assert.Equal(1000, sized.TotalRateKbit!.Value, 3);
        var p = Profile.Nvidia();
        var plan = Planner.Decide(sized, p).Plan!;
        var plain = new MediaInfo { DurationSeconds = 6000, SizeBytes = 750_000_000, FormatName = "matroska,webm", Streams = [Video(dur: 6000), Audio(1, dur: 6000), Sub(2)] };
        Assert.Equal(FilmKonverter.Core.Library.LibraryAnalyzer.Estimate(plain, Planner.Decide(plain, p).Plan!, p), FilmKonverter.Core.Library.LibraryAnalyzer.Estimate(sized, plan, p));
    }

    [Fact]
    public void Entfernte_laengere_Tonspur_ist_kein_Abschneiden()
    {
        // Die englische Spur endet 2 s später und wird weggelassen: Behälter 102 s gegen 100 s, Video und behaltener Ton stimmen.
        var source = new MediaInfo { DurationSeconds = 102, FormatName = "matroska,webm", Streams = [Video(dur: 100), Audio(1, dur: 100), Audio(2, dur: 102)] };
        var output = new MediaInfo { DurationSeconds = 100, FormatName = "matroska,webm", Streams = [Video(dur: 100), Audio(1, dur: 100)] };
        Assert.Null(LibraryRun.DurationMismatch(source, output, LibraryRun.AudioOnlyTolerance));
        Assert.True(DurationCheck.Matches(source, output, DurationCheck.CopyTolerance));
        // Abgeschnittener Ton fällt weiter auf.
        var cut = new MediaInfo { DurationSeconds = 100, FormatName = "matroska,webm", Streams = [Video(dur: 100), Audio(1, dur: 95)] };
        Assert.NotNull(LibraryRun.DurationMismatch(source, cut, LibraryRun.AudioOnlyTolerance));
    }

    [Fact]
    public void Spurlaufzeiten_werden_gelesen()
    {
        var m = MediaInfo.Parse("x.mkv", """{"format":{"duration":"6.0"},"streams":[{"index":0,"codec_type":"video","codec_name":"h264","tags":{"DURATION":"00:00:03.000000000"}},{"index":1,"codec_type":"audio","codec_name":"aac","duration":"3.02"},{"index":2,"codec_type":"subtitle","codec_name":"subrip","duration":"6.0"}]}""", 1000);
        Assert.Equal(6, m.DurationSeconds);
        Assert.Equal(3, m.VideoSeconds, 3);
        Assert.Equal(3.02, m.AudioSeconds, 3);
        Assert.Equal(0, Media(Video()).AudioSeconds);
    }

    [Fact]
    public void Fortschritt_kommt_aus_out_time_nicht_aus_Bildern_durch_mittlere_Bildrate()
    {
        static Dictionary<string, string> V(string outUs, string frame) => new() { ["out_time_us"] = outUs, ["frame"] = frame, ["total_size"] = "1000000" };
        // VFR: viele Bilder am Anfang, mittlere Bildrate 25 – Bilder ÷ 25 wären schon 8 s (80 %), ausgegeben sind 4 s.
        var vfr = FfmpegRun.Compute(V("4000000", "200"), 10, false, 10, 25);
        Assert.Equal(0.4, vfr.Fraction, 3);
        Assert.Equal(4, vfr.PositionSeconds, 3);
        // Ohne Zeitangabe (N/A, 0) helfen die Bilder.
        Assert.Equal(0.2, FfmpegRun.Compute(V("N/A", "50"), 10, false, 10, 25).Fraction, 3);
        Assert.Equal(0.2, FfmpegRun.Compute(V("0", "50"), 10, false, 10, 25).Fraction, 3);
        // progress=end ist immer fertig, auch wenn die letzte Zeit unter der Laufzeit liegt.
        var end = FfmpegRun.Compute(V("9500000", "230"), 10, true, 10, 25);
        Assert.Equal(1, end.Fraction);
        Assert.Equal(0, end.EtaSeconds);
        Assert.Equal(0, end.EstimatedFinalBytes);
        // Größenprognose für den Frühabbruch: Größe ÷ Fortschritt.
        Assert.Equal(2_000_000, FfmpegRun.Compute(V("5000000", "100"), 10, false, 10, 25).EstimatedFinalBytes, 0);
    }

    [Fact]
    public void Konvertieren_dekodiert_nur_in_den_NVDEC_Groessen_auf_der_Karte()
    {
        Assert.True(ConvertPlanner.NvdecFeedsEncoder(Video(1920, 1080), false));
        Assert.False(ConvertPlanner.NvdecFeedsEncoder(Video(5120, 2880), false));
        Assert.True(ConvertPlanner.NvdecFeedsEncoder(Video(5120, 2880, "hevc"), false));
        Assert.False(ConvertPlanner.NvdecFeedsEncoder(Video(100, 100, "hevc", "yuv420p10le"), true));
        var caps = new ConvertCaps { H264 = "h264_nvenc", Hevc = "hevc_nvenc", CudaDecode = true };
        var big = ConvertPlanner.Plan(Media(Video(5120, 2880), Audio(1, "aac")), ConvertTarget.Apple, caps, "x.mkv");
        Assert.DoesNotContain("cuda", big.PreInput);
        Assert.Contains("cuda", ConvertPlanner.Plan(Media(Video(1920, 1080), Audio(1, "aac")), ConvertTarget.Apple, caps, "x.mkv").PreInput);
    }
}

[Collection("media")]
public sealed class KennzeichenHdrLatmMediaTests(TestMedia m)
{
    private string NewDir()
    {
        var d = Path.Combine(m.Dir, "khl-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static readonly ConvertCaps Cpu = new() { H264 = "libx264", Hevc = "libx265", Hevc10 = true, Tonemap = true, DoviStrip = true, DoviSafeH264 = true };

    private async Task<ConvertResult> Convert(string src, ConvertTarget target, string dir, ConvertCaps? caps = null) =>
        await new FileConverter(m.Tools, caps ?? Cpu).ConvertAsync(new ConvertJob(1, src), new ConvertOptions { Target = target, OutputDir = Path.Combine(dir, "o") }, null, CancellationToken.None);

    private async Task<string> SubsWithoutDefaultAsync(string dir)
    {
        // Zwei Tonspuren und drei Untertitel, keine Spur als Standard markiert: genau hier hat ffmpeg die erste selbst zur Standardspur gemacht.
        var srt = Path.Combine(dir, "s.srt");
        File.WriteAllText(srt, "1\n00:00:00,500 --> 00:00:01,500\nHallo\n\n");
        var src = Path.Combine(dir, "ohne-standard.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-f", "lavfi", "-i", "sine=550:sample_rate=48000",
            "-i", srt, "-i", srt, "-i", srt, "-t", "2", "-map", "0:v", "-map", "1:a", "-map", "2:a", "-map", "3", "-map", "4", "-map", "5",
            "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-c:s", "srt",
            "-disposition:a:0", "0", "-disposition:a:1", "0", "-disposition:s:0", "0", "-disposition:s:1", "0", "-disposition:s:2", "0", src]);
        var info = (await m.Tools.ProbeAsync(src))!;
        Assert.DoesNotContain(info.Streams, s => s.IsDefault && s.CodecType is "audio" or "subtitle");
        return src;
    }

    [Fact]
    public async Task Konvertieren_macht_keinen_Untertitel_zur_Standardspur()
    {
        var dir = NewDir();
        var src = await SubsWithoutDefaultAsync(dir);
        var r = await Convert(src, ConvertTarget.RemuxMkv, dir);
        Assert.Equal(Outcome.Encoded, r.Outcome);
        var o = (await m.Tools.ProbeAsync(r.OutputPath!))!;
        Assert.Equal(3, o.Subtitles.Count());
        Assert.All(o.Subtitles, s => Assert.False(s.IsDefault));
        Assert.Equal([true, false], o.Audio.Select(a => a.IsDefault));
    }

    [Fact]
    public async Task Bibliothek_macht_keinen_Untertitel_zur_Standardspur()
    {
        var dir = NewDir();
        var src = await SubsWithoutDefaultAsync(dir);
        var input = Path.Combine(dir, "in");
        Directory.CreateDirectory(input);
        File.Move(src, Path.Combine(input, "Datei.mkv"));
        var p = Profile.Cpu();
        p.InputDir = input;
        p.OutputDir = Path.Combine(dir, "out");
        p.CpuPreset = "ultrafast"; p.Quality = 30; p.MinSizeMb = 0; p.SkipNewerThanMinutes = 0; p.MinFreeSpaceGb = 0; p.EarlyAbortPercent = 0;
        p.ForcedSubtitles = ForcedSubtitleMode.Keep;
        p.MinRateMbit = 0;
        var rec = new Recorder();
        await new LibraryRun(p, m.Tools, rec).RunAsync(CancellationToken.None);
        var end = rec.EndOf("Datei");
        Assert.True(end.Outcome is Outcome.Encoded, end.Message + " | " + string.Join(" / ", rec.Lines.Select(l => l.Text)));
        var o = (await m.Tools.ProbeAsync(Path.Combine(p.OutputDir, "Datei.mkv")))!;
        Assert.Equal(3, o.Subtitles.Count());
        Assert.All(o.Subtitles, s => Assert.False(s.IsDefault));
        Assert.Equal([true, false], o.Audio.Select(a => a.IsDefault));
    }

    [Fact]
    public async Task Hdr_nach_Sdr_traegt_keine_Mastering_Angaben_mehr()
    {
        var dir = NewDir();
        var src = Path.Combine(dir, "hdr.mkv");
        File.Copy(m.Hdr10, src);
        Assert.Contains("Mastering display metadata", await FrameSideDataAsync(src));
        var r = await Convert(src, ConvertTarget.Compatible, dir);
        Assert.Equal(Outcome.Encoded, r.Outcome);
        Assert.Contains(r.Changes!, c => c.Contains("HDR"));
        var o = (await m.Tools.ProbeAsync(r.OutputPath!))!;
        Assert.Equal("bt709", o.Video!.ColorTransfer);
        Assert.DoesNotContain(o.Video.SideDataTypes, t => t.Contains("Mastering", StringComparison.OrdinalIgnoreCase) || t.Contains("light level", StringComparison.OrdinalIgnoreCase));
        var frames = await FrameSideDataAsync(r.OutputPath!);
        Assert.DoesNotContain("Mastering", frames);
        Assert.DoesNotContain("light level", frames, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> FrameSideDataAsync(string file)
    {
        var r = await ProcessRunner.RunAsync(m.Tools.FfprobePath, ["-v", "error", "-select_streams", "v:0", "-read_intervals", "%+#2", "-show_entries", "frame_side_data=side_data_type", "-of", "compact", file], TimeSpan.FromMinutes(1));
        return r.StdOut;
    }

    private async Task<string> LatmTsAsync(string dir)
    {
        // DVB-T2-artig: AAC als LATM im MPEG-TS.
        var src = Path.Combine(dir, "latm.ts");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=25", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-t", "3",
            "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-ac", "2", "-f", "mpegts", "-mpegts_flags", "latm", src]);
        Assert.Equal("aac_latm", (await m.Tools.ProbeAsync(src))!.Audio.Single().CodecName);
        return src;
    }

    [Fact]
    public async Task Latm_landet_als_AAC_in_der_MKV()
    {
        var dir = NewDir();
        var src = await LatmTsAsync(dir);
        var r = await Convert(src, ConvertTarget.RemuxMkv, dir);
        Assert.Equal(Outcome.Encoded, r.Outcome);
        var a = (await m.Tools.ProbeAsync(r.OutputPath!))!.Audio.Single();
        Assert.Equal("aac", a.CodecName);
        Assert.Equal(2, a.Channels);
        // Standardgemäße Codec-Kennung in der MKV (kopiert stünde dort A_MS/ACM).
        var bytes = System.Text.Encoding.ASCII.GetString(await File.ReadAllBytesAsync(r.OutputPath!));
        Assert.Contains("A_AAC", bytes);
        Assert.DoesNotContain("A_MS/ACM", bytes);
    }

    [Fact]
    public async Task Bibliothek_legt_Latm_als_AAC_ab()
    {
        var dir = NewDir();
        var src = await LatmTsAsync(dir);
        var input = Path.Combine(dir, "in");
        Directory.CreateDirectory(input);
        File.Move(src, Path.Combine(input, "Datei.ts"));
        var p = Profile.Cpu();
        p.InputDir = input;
        p.OutputDir = Path.Combine(dir, "out");
        p.CpuPreset = "ultrafast"; p.Quality = 30; p.MinSizeMb = 0; p.SkipNewerThanMinutes = 0; p.MinFreeSpaceGb = 0; p.EarlyAbortPercent = 0;
        p.MinRateMbit = 0;
        p.ConvertDts = false;
        var rec = new Recorder();
        await new LibraryRun(p, m.Tools, rec).RunAsync(CancellationToken.None);
        var end = rec.EndOf("Datei");
        Assert.True(end.Outcome is Outcome.Encoded, end.Message + " | " + string.Join(" / ", rec.Lines.Select(l => l.Text)));
        var a = (await m.Tools.ProbeAsync(Path.Combine(p.OutputDir, "Datei.mkv")))!.Audio.Single();
        Assert.Equal("aac", a.CodecName);
    }

    [Fact]
    public async Task MP4_mit_ueberstehendem_Untertitel_wird_nach_MKV_umgepackt()
    {
        var dir = NewDir();
        var srt = Path.Combine(dir, "lang.srt");
        File.WriteAllText(srt, "1\n00:00:01,000 --> 00:00:02,000\nEins\n\n2\n00:00:04,000 --> 00:00:06,000\nZwei\n\n");
        var src = Path.Combine(dir, "lang.mp4");
        // Video und Ton 3 s (Eingabe-Grenze), der Untertitel läuft bis 6 s.
        await m.Ff(["-f", "lavfi", "-t", "3", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-t", "3", "-i", "sine=440:sample_rate=48000", "-i", srt,
            "-map", "0:v", "-map", "1:a", "-map", "2", "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-c:s", "mov_text", src]);
        var source = (await m.Tools.ProbeAsync(src))!;
        var r = await Convert(src, ConvertTarget.RemuxMkv, dir);
        Assert.True(r.Outcome == Outcome.Encoded, r.Message);
        var o = (await m.Tools.ProbeAsync(r.OutputPath!))!;
        // Der Fall tritt wirklich auf: die Behälter-Laufzeiten liegen weiter auseinander als die Remux-Toleranz.
        Assert.True(Math.Abs(o.DurationSeconds - source.DurationSeconds) > DurationCheck.CopyTolerance, $"{source.DurationSeconds} / {o.DurationSeconds}");
        Assert.Equal(3, o.VideoSeconds, 0);
        Assert.Single(o.Subtitles);
    }
}
