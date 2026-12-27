using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

public sealed class RepairPlannerTests
{
    private static StreamInfo Audio(int index, string codec, int channels, string profile = "") =>
        new() { Index = index, CodecType = "audio", CodecName = codec, Channels = channels, Profile = profile };

    private static MediaInfo Media(int level, params StreamInfo[] audio) => new()
    {
        DurationSeconds = 60,
        Streams = [new StreamInfo { Index = 0, CodecType = "video", CodecName = "hevc", Width = 1920, Height = 1080, Level = level, AvgFrameRate = "24/1" }, .. audio],
    };

    [Fact]
    public void Erlaubter_Ton_und_passender_Level_brauchen_nichts()
    {
        var plan = RepairPlanner.Plan(Media(123, Audio(1, "eac3", 6), Audio(2, "aac", 2)), new RepairOptions());
        Assert.False(plan.NeedsWork);
        Assert.Empty(plan.Changes);
    }

    [Fact]
    public void Zu_hoher_Level_wird_auf_den_passenden_gesetzt()
    {
        var plan = RepairPlanner.Plan(Media(186), new RepairOptions());
        Assert.Equal("4.1", plan.FixLevel!.Name);
        Assert.Single(plan.Changes);
    }

    [Fact]
    public void Level_bis_5_1_bleibt()
    {
        Assert.Null(RepairPlanner.Plan(Media(153), new RepairOptions()).FixLevel);
    }

    [Fact]
    public void Nicht_erlaubter_Ton_wird_mit_passender_Datenrate_umgewandelt()
    {
        var plan = RepairPlanner.Plan(Media(123, Audio(1, "truehd", 8), Audio(2, "dts", 2), Audio(3, "flac", 1), Audio(4, "aac", 2)), new RepairOptions());
        Assert.Equal(3, plan.Audio.Count);
        Assert.Equal((0, 6, 640), (plan.Audio[0].OutputIndex, plan.Audio[0].OutChannels, plan.Audio[0].BitrateKbit));
        Assert.Equal((1, 2, 256), (plan.Audio[1].OutputIndex, plan.Audio[1].OutChannels, plan.Audio[1].BitrateKbit));
        Assert.Equal((2, 1, 192), (plan.Audio[2].OutputIndex, plan.Audio[2].OutChannels, plan.Audio[2].BitrateKbit));
        Assert.All(plan.Audio, t => Assert.Equal("ac3", t.Codec));
    }

    [Fact]
    public void Ohne_EAC3_in_der_Liste_wird_EAC3_nach_AC3_umgewandelt()
    {
        var opt = new RepairOptions { AllowedAudio = ["aac", "ac3", "mp3", "mp2"] };
        var plan = RepairPlanner.Plan(Media(123, Audio(1, "eac3", 6)), opt);
        Assert.Equal("ac3", Assert.Single(plan.Audio).Codec);
    }

    [Fact]
    public void AC3_bleibt_hoechstens_640k_EAC3_darf_mehr()
    {
        var ac3 = RepairPlanner.Plan(Media(123, Audio(1, "dts", 6)), new RepairOptions { Bitrate51 = 1024 });
        Assert.Equal(640, ac3.Audio[0].BitrateKbit);
        var eac3 = RepairPlanner.Plan(Media(123, Audio(1, "dts", 6)), new RepairOptions { Bitrate51 = 1024, Target = AudioTarget.Eac3 });
        Assert.Equal(("eac3", 1024), (eac3.Audio[0].Codec, eac3.Audio[0].BitrateKbit));
    }

    [Fact]
    public void Nicht_dekodierbarer_Ton_bleibt_mit_Hinweis()
    {
        var plan = RepairPlanner.Plan(Media(123, Audio(1, "ac4", 6)), new RepairOptions());
        Assert.False(plan.NeedsWork);
        Assert.Single(plan.Notes);
    }
}

[Collection("media")]
public sealed class RepairRunTests(TestMedia m)
{
    private sealed class Sink : IRepairObserver
    {
        public void Started(string file) { }
        public void Progress(string file, ProgressInfo progress) { }
        public void Finished(string file, RepairResult result) { }
    }

    private string NewDir()
    {
        var d = Path.Combine(m.Dir, "rep-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static RepairOptions Options(bool dry = false) => new() { DryRun = dry, SkipNewerThanMinutes = 0 };

    private async Task<string> BrokenMkvAsync(string dir)
    {
        var srt = Path.Combine(dir, "sub.srt");
        File.WriteAllText(srt, "1\n00:00:00,500 --> 00:00:02,000\nHallo\n\n");
        var cover = Path.Combine(dir, "cover.jpg");
        await m.Ff(["-f", "lavfi", "-i", "color=c=red:size=64x64", "-frames:v", "1", cover]);
        var raw = Path.Combine(dir, "raw.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "anullsrc=channel_layout=5.1:sample_rate=48000",
            "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-i", srt, "-t", "3",
            "-map", "0:v", "-map", "1:a", "-map", "2:a", "-map", "3",
            "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error",
            "-c:a:0", "flac", "-c:a:1", "aac", "-ac:a:1", "2", "-c:s", "srt", "-metadata:s:a:0", "title=FLAC 5.1", raw]);
        var file = Path.Combine(dir, "Film (2001).mkv");
        await m.Ff(["-i", raw, "-map", "0", "-c", "copy", "-bsf:v", "hevc_metadata=level=186",
            "-attach", cover, "-metadata:s:t", "mimetype=image/jpeg", "-metadata:s:t", "filename=cover.jpg", file]);
        File.Delete(raw);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));
        return file;
    }

    [Fact]
    public async Task Level_und_Ton_werden_korrigiert_alles_andere_bleibt()
    {
        var file = await BrokenMkvAsync(NewDir());
        var before = (await m.Tools.ProbeAsync(file))!;
        Assert.Equal(186, before.Video!.Level);
        Assert.Equal(1, before.Streams.Count(s => s.AttachedPic));
        var written = File.GetLastWriteTimeUtc(file);

        var res = await new RepairRun(m.Tools, new Sink()).RepairFileAsync(file, Options(), CancellationToken.None);
        Assert.True(res.Outcome == RepairOutcome.Repaired, res.Message);

        var after = (await m.Tools.ProbeAsync(file))!;
        Assert.Equal(123, after.Video!.Level);
        var audio = after.Audio.ToList();
        Assert.Equal(("ac3", 6), (audio[0].CodecName, audio[0].Channels));
        Assert.Equal("aac", audio[1].CodecName);
        Assert.Single(after.Subtitles);
        Assert.Equal(1, after.Streams.Count(s => s.AttachedPic));
        Assert.Equal(written.AddSeconds(2), File.GetLastWriteTimeUtc(file));
        Assert.False(File.Exists(CleanupRun.TempFor(file)));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(file)!, "Film (2001).lock")));
    }

    // ffmpeg endet mit 0, auch wenn die halbe Tonspur nicht dekodierbar war: das Original darf dann nicht ersetzt werden.
    [Fact]
    public async Task Stark_beschaedigter_Ton_ersetzt_das_Original_nicht()
    {
        var dir = NewDir();
        var good = Path.Combine(dir, "gut.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-t", "20",
            "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "flac", good]);
        var file = Path.Combine(dir, "Film (2002).mkv");
        await m.Ff(["-i", good, "-map", "0", "-c", "copy", "-bsf:a", "noise=amount='if(between(n,120,150),40,0)'", file]);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(good, DateTime.UtcNow.AddDays(-2));
        var before = File.ReadAllBytes(file);

        var res = await new RepairRun(m.Tools, new Sink()).RepairFileAsync(file, Options(), CancellationToken.None);
        Assert.True(res.Outcome == RepairOutcome.Failed, res.Message);
        Assert.True(res.Message.Contains("Ton"), res.Message);
        Assert.Equal(before, File.ReadAllBytes(file));
        Assert.False(File.Exists(CleanupRun.TempFor(file)));
        Assert.Equal(RepairOutcome.Repaired, (await new RepairRun(m.Tools, new Sink()).RepairFileAsync(good, Options(), CancellationToken.None)).Outcome);
    }

    [Theory]
    [InlineData(".ts")]
    [InlineData(".m2ts")]
    public async Task Bilder_einer_TS_Datei_werden_gezaehlt(string ext)
    {
        var file = Path.Combine(NewDir(), "a" + ext);
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-t", "2", "-c:v", "libx264", "-preset", "ultrafast", file]);
        Assert.Equal(48, await m.Tools.CountVideoPacketsAsync(file, default, CancellationToken.None));
    }

    [Fact]
    public void Kleine_Tonstoerung_unter_der_Grenze_wird_genannt()
    {
        static RunResult R(int n) => new(0, false, "", false, []) { DecodeErrorCount = n };
        var source = new MediaInfo { DurationSeconds = 3600 };
        Assert.False(DurationCheck.AudioDamaged(source, R(3)));
        Assert.NotEqual("", DurationCheck.AudioFlawText(R(3)));
        Assert.Equal("", DurationCheck.AudioFlawText(R(0)));
    }

    [Fact]
    public void Verkuerzte_Tonspur_faellt_auf_auch_wenn_das_Video_laenger_ist()
    {
        static StreamInfo A(double s) => new() { CodecType = "audio", DurationSeconds = s };
        var source = new MediaInfo { DurationSeconds = 100 };
        Assert.True(DurationCheck.AudioCut(source, A(100), A(50)));
        Assert.False(DurationCheck.AudioCut(source, A(100), A(99.5)));
        Assert.False(DurationCheck.AudioCut(source, A(0), A(50)));
    }

    [SkippableFact]
    public async Task Abbruch_beim_Ersetzen_behaelt_das_Ergebnis_wenn_das_Original_fehlt()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var file = await BrokenMkvAsync(NewDir());
        var temp = CleanupRun.TempFor(file);
        using var cts = new CancellationTokenSource();
        var open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        var task = new RepairRun(m.Tools, new Sink()) { MoveRetryDelay = TimeSpan.FromSeconds(20) }.RepairFileAsync(file, Options(), cts.Token);
        // Der erste Versuch scheitert an der offenen Datei; in der Wartezeit verschwindet das Original.
        for (var i = 0; i < 300 && !Ready(); i++) await Task.Delay(100);
        await Task.Delay(5000);
        open.Dispose();
        File.Delete(file);
        cts.Cancel();
        var res = await task.WaitAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(RepairOutcome.Cancelled, res.Outcome);
        Assert.True(File.Exists(temp), res.Message);
        Assert.Contains(temp, res.Message);

        bool Ready()
        {
            try { using var _ = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.None); return true; }
            catch (IOException) { return false; }
        }
    }

    [Fact]
    public async Task Alte_part_Datei_haelt_die_Reparatur_nicht_auf()
    {
        var file = await BrokenMkvAsync(NewDir());
        var part = Path.Combine(Path.GetDirectoryName(file)!, "Film (2001).part.mkv");
        File.WriteAllText(part, "x");
        var run = new RepairRun(m.Tools, new Sink());
        Assert.Equal(RepairOutcome.Skipped, (await run.RepairFileAsync(file, Options(dry: true), CancellationToken.None)).Outcome);
        File.SetLastWriteTimeUtc(part, DateTime.UtcNow.AddHours(-3));
        Assert.Equal(RepairOutcome.WouldChange, (await run.RepairFileAsync(file, Options(dry: true), CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task Probelauf_fasst_nichts_an()
    {
        var file = await BrokenMkvAsync(NewDir());
        var bytes = File.ReadAllBytes(file);
        var res = await new RepairRun(m.Tools, new Sink()).RepairFileAsync(file, Options(dry: true), CancellationToken.None);
        Assert.Equal(RepairOutcome.WouldChange, res.Outcome);
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task MP4_bleibt_MP4_und_bekommt_den_richtigen_Level()
    {
        var dir = NewDir();
        var raw = Path.Combine(dir, "raw.mp4");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-t", "3",
            "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error", "-tag:v", "hvc1", "-c:a", "aac", raw]);
        var file = Path.Combine(dir, "Clip.mp4");
        await m.Ff(["-i", raw, "-map", "0", "-c", "copy", "-bsf:v", "hevc_metadata=level=186", file]);
        File.Delete(raw);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));

        var res = await new RepairRun(m.Tools, new Sink()).RepairFileAsync(file, Options(), CancellationToken.None);
        Assert.True(res.Outcome == RepairOutcome.Repaired, res.Message);
        var after = (await m.Tools.ProbeAsync(file))!;
        Assert.Equal(123, after.Video!.Level);
        Assert.Contains("mp4", after.FormatName);
        Assert.Equal("aac", Assert.Single(after.Audio).CodecName);
    }

    [Fact]
    public async Task Passende_Datei_bleibt_unberuehrt()
    {
        var dir = NewDir();
        var file = Path.Combine(dir, "Gut.mkv");
        File.Copy(m.Sdr8, file);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));
        var bytes = File.ReadAllBytes(file);
        var res = await new RepairRun(m.Tools, new Sink()).RepairFileAsync(file, Options(), CancellationToken.None);
        Assert.Equal(RepairOutcome.Fine, res.Outcome);
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task Alte_Zwischendatei_einer_passenden_Datei_wird_entfernt()
    {
        var dir = NewDir();
        var file = Path.Combine(dir, "Gut.mkv");
        File.Copy(m.Sdr8, file);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));
        var temp = CleanupRun.TempFor(file);
        File.WriteAllText(temp, "rest");
        var run = new RepairRun(m.Tools, new Sink());
        Assert.Equal(RepairOutcome.Fine, (await run.RepairFileAsync(file, Options(), CancellationToken.None)).Outcome);
        Assert.True(File.Exists(temp));
        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddHours(-3));
        // Prüft ein anderer PC gerade (Sperre), bleibt sie.
        var lockDir = Directory.CreateDirectory(Path.Combine(dir, "Gut.lock"));
        Assert.Equal(RepairOutcome.Fine, (await run.RepairFileAsync(file, Options(), CancellationToken.None)).Outcome);
        Assert.True(File.Exists(temp));
        lockDir.Delete();
        Assert.Equal(RepairOutcome.Fine, (await run.RepairFileAsync(file, Options(), CancellationToken.None)).Outcome);
        Assert.False(File.Exists(temp));
    }

    private sealed class Recorder : IRepairObserver
    {
        public volatile int StartedCount;
        public readonly List<RepairResult> Results = [];
        public void Started(string file) => Interlocked.Increment(ref StartedCount);
        public void Progress(string file, ProgressInfo progress) { }
        public void Finished(string file, RepairResult result) { lock (Results) Results.Add(result); }
    }

    [Fact]
    public async Task Pause_zwischen_Dateien_haelt_den_Lauf_an_bis_Resume()
    {
        var file = await BrokenMkvAsync(NewDir());
        var rec = new Recorder();
        var run = new RepairRun(m.Tools, rec);
        Assert.True(run.Pause());
        var task = run.RunAsync([file], Options(dry: true), CancellationToken.None);
        await Task.Delay(1500);
        Assert.False(task.IsCompleted);
        Assert.Equal(0, rec.StartedCount);

        Assert.True(run.Resume());
        await task.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(1, rec.StartedCount);
        Assert.Equal(RepairOutcome.WouldChange, Assert.Single(rec.Results).Outcome);
    }

    [Fact]
    public async Task Abbruch_beendet_das_Warten_in_der_Pause()
    {
        var file = await BrokenMkvAsync(NewDir());
        var rec = new Recorder();
        var run = new RepairRun(m.Tools, rec);
        run.Pause();
        using var cts = new CancellationTokenSource();
        var task = run.RunAsync([file], Options(), cts.Token);
        await Task.Delay(500);
        cts.Cancel();
        await task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(0, rec.StartedCount);
        Assert.Empty(rec.Results);
        Assert.Equal(186, (await m.Tools.ProbeAsync(file))!.Video!.Level);
    }

    [Fact]
    public async Task Dolby_Vision_bleibt_beim_Reparieren_einer_MP4_erhalten()
    {
        var file = Path.Combine(NewDir(), "Clip.mp4");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-t", "2",
            "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error", "-pix_fmt", "yuv420p10le", "-tag:v", "hvc1", "-c:a", "flac", file]);
        DolbyVisionClip.Mark(file);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));
        Assert.True((await m.Tools.ProbeAsync(file))!.Video!.HasDolbyVision);

        var res = await new RepairRun(m.Tools, new Sink()).RepairFileAsync(file, Options(), CancellationToken.None);
        Assert.True(res.Outcome == RepairOutcome.Repaired, res.Message);
        var after = (await m.Tools.ProbeAsync(file))!;
        Assert.Equal("ac3", Assert.Single(after.Audio).CodecName);
        Assert.Equal(8, after.Video!.DvProfile);
    }

    [SkippableFact]
    public async Task Geht_die_Dolby_Vision_Kennung_verloren_bleibt_das_Original()
    {
        var dir = NewDir();
        var file = Path.Combine(dir, "Clip.mp4");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-t", "2",
            "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error", "-tag:v", "hvc1", "-c:a", "flac", file]);
        DolbyVisionClip.Mark(file);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));
        var bytes = File.ReadAllBytes(file);
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(dir, "wrap"), m.Tools, """
            args=()
            for a in "$@"; do case "$a" in -strict) ;; unofficial) ;; *) args+=("$a");; esac; done
            exec "$REAL" "${args[@]}"
            """);
        var res = await new RepairRun(tools, new Sink()).RepairFileAsync(file, Options(), CancellationToken.None);
        Assert.Equal(RepairOutcome.Failed, res.Outcome);
        Assert.Contains("Dolby Vision", res.Message);
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    // Die neue Datei ist kaputt, und beim Nachsehen am Original fällt das NAS kurz aus: das Original gilt deshalb nicht als beschädigt.
    [SkippableFact]
    public async Task Lesefehler_am_Original_ersetzt_es_nicht_durch_ein_kaputtes_Ergebnis()
    {
        var file = await BrokenMkvAsync(NewDir());
        var bytes = File.ReadAllBytes(file);
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(m.Dir, "wrapr-" + Guid.NewGuid().ToString("N")[..6]), m.Tools, KaputtUndNetzWeg);
        var res = await new RepairRun(tools, new Sink()).RepairFileAsync(file, Options(), CancellationToken.None);
        Assert.Equal(RepairOutcome.Failed, res.Outcome);
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    internal const string KaputtUndNetzWeg = """
        test=0; temp=0
        for a in "$@"; do case "$a" in null) test=1;; *.gimbo-tmp) temp=1;; esac; done
        if [ $test = 1 ] && [ $temp = 1 ]; then echo '[hevc @ 0x1] Error submitting packet to decoder: Invalid data found when processing input' >&2; exit 1; fi
        if [ $test = 1 ]; then echo 'Error opening input: Permission denied' >&2; exit 1; fi
        exec "$REAL" "$@"
        """;

    [SkippableFact]
    public async Task Scheitert_ffmpeg_nach_einer_Sperruebernahme_bleibt_die_Zwischendatei_des_anderen_PCs()
    {
        var file = await BrokenMkvAsync(NewDir());
        var temp = CleanupRun.TempFor(file);
        var info = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + ".lock", "info.txt");
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(m.Dir, "wrapr-" + Guid.NewGuid().ToString("N")[..6]), m.Tools, $$"""
            for a in "$@"; do last="$a"; done
            case "$last" in *.gimbo-tmp)
              printf 'ANDERER-PC\n' > '{{info.Replace('\\', '/')}}'
              printf fremd > '{{temp.Replace('\\', '/')}}'
              exit 1;;
            esac
            exec "$REAL" "$@"
            """);
        var res = await new RepairRun(tools, new Sink()).RepairFileAsync(file, Options(), CancellationToken.None);
        Assert.Equal(RepairOutcome.Failed, res.Outcome);
        Assert.Equal("fremd", File.ReadAllText(temp));
    }
}
