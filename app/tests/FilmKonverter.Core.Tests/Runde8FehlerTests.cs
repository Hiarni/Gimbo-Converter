using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// Kodieren im Bibliothekslauf: Hänger, Schreibfehler im Ziel und liegen gebliebene .part.mkv.
[Collection("media")]
public sealed class Runde8FehlerTests(TestMedia m)
{
    private (Profile P, string In, string Out) NewLibrary()
    {
        var root = Path.Combine(m.Dir, "r8f-" + Guid.NewGuid().ToString("N")[..6]);
        var input = Path.Combine(root, "Serien");
        Directory.CreateDirectory(Path.Combine(input, "Serie"));
        var p = Profile.Cpu();
        p.Name = "Test";
        p.InputDir = input;
        p.OutputDir = Path.Combine(root, "Komprimiert");
        p.CpuPreset = "ultrafast";
        p.Quality = 30;
        p.MinSizeMb = 0;
        p.SkipNewerThanMinutes = 0;
        p.MinFreeSpaceGb = 0;
        p.EarlyAbortPercent = 0;
        return (p, input, p.OutputDir);
    }

    private Task<FfmpegTools> WrappedFfmpeg(string body) =>
        ScriptFfmpeg.CreateAsync(Path.Combine(m.Dir, "wrap8-" + Guid.NewGuid().ToString("N")[..6]), m.Tools, body);

    [Fact]
    public void Schreibfehler_im_Ziel_nur_mit_Ursache_Datentraeger_oder_Netz()
    {
        Assert.True(FfmpegErrors.IsWriteError(["[out#0/matroska @ 0x1] Error writing trailer: Input/output error"]));
        Assert.True(FfmpegErrors.IsWriteError(["av_interleaved_write_frame(): I/O error"]));
        Assert.True(FfmpegErrors.IsWriteError(["Error submitting a packet to the muxer: Broken pipe"]));
        // Kaputte Zeitstempel der Quelle meldet der Muxer ebenfalls mit "Invalid argument": das bleibt ein Fehler der Datei.
        Assert.False(FfmpegErrors.IsWriteError(["Error submitting a packet to the muxer: Invalid argument"]));
        Assert.False(FfmpegErrors.IsWriteError(["[matroska @ 0x1] Read error at pos. 12"]));
        Assert.False(FfmpegErrors.IsWriteError(["Input/output error"]));
    }

    [Fact]
    public void Invalid_argument_beim_Lesen_gilt_als_Netzaussetzer()
    {
        Assert.True(LibraryRun.IsIoReadError(["Error during demuxing: Invalid argument"]));
        Assert.False(LibraryRun.IsIoReadError(["Error during demuxing: Invalid data found when processing input"]));
    }

    [SkippableFact]
    public async Task Schreibfehler_im_Ziel_ist_kein_Fehlversuch()
    {
        var (p, input, output) = NewLibrary();
        var file = Path.Combine(input, "Serie", "Folge.mkv");
        File.Copy(m.Sdr8, file);
        var tools = await WrappedFfmpeg("""
            for a in "$@"; do if [ "$a" = "libx265" ]; then
              echo "[out#0/matroska @ 0x2] Error writing trailer: Input/output error" >&2
              exit 1
            fi; done
            exec "$REAL" "$@"
            """);
        var rec = new Recorder();
        await new LibraryRun(p, tools, rec) { Cache = null }.RunAsync(CancellationToken.None);
        var end = rec.EndOf("Folge");
        Assert.Equal(Outcome.Error, end.Outcome);
        Assert.Contains("Schreibfehler im Ziel", end.Message);
        var paths = new LibraryPaths(input, output, file);
        Assert.Null(ErrorMarks.Get(paths, new FileInfo(file).Length));
        Assert.False(File.Exists(paths.Temp));
    }

    [SkippableFact]
    public async Task Haengt_ffmpeg_bei_erreichbarem_Ziel_jedes_Mal_wird_die_Datei_gesperrt()
    {
        var (p, input, output) = NewLibrary();
        var file = Path.Combine(input, "Serie", "Folge.mkv");
        File.Copy(m.Sdr8, file);
        var count = Path.Combine(m.Dir, "haenger-" + Guid.NewGuid().ToString("N")[..6] + ".txt").Replace('\\', '/');
        var tools = await WrappedFfmpeg($$"""
            for a in "$@"; do if [ "$a" = "libx265" ]; then echo x >> '{{count}}'; sleep 60; exit 0; fi; done
            exec "$REAL" "$@"
            """);
        var paths = new LibraryPaths(input, output, file);
        for (var i = 1; i <= ErrorMarks.MaxFailures; i++)
        {
            var rec = new Recorder();
            // Lang genug, dass das Hilfsskript auch auf einem ausgelasteten PC vorher anläuft.
            await new LibraryRun(p, tools, rec) { Cache = null, StallTimeout = TimeSpan.FromSeconds(15) }.RunAsync(CancellationToken.None);
            var end = rec.EndOf("Folge");
            Assert.Equal(Outcome.Error, end.Outcome);
            Assert.Contains("hing beim Kodieren", end.Message);
            Assert.Equal(i, ErrorMarks.Get(paths, new FileInfo(file).Length)?.OwnCount);
            // Je Lauf ein Versuch und genau ein Neuversuch: jede Kodierung kann Stunden dauern.
            Assert.Equal(2 * i, File.ReadAllLines(count).Length);
        }
        Assert.True(ErrorMarks.Get(paths, new FileInfo(file).Length)!.Blocks);
        Assert.False(File.Exists(paths.Output));
    }

    [Fact]
    public async Task Dauerhafter_Lesefehler_bei_erreichbarer_Quelle_zaehlt_als_Fehlversuch()
    {
        var (p, input, output) = NewLibrary();
        var file = Path.Combine(input, "Serie", "Folge.mkv");
        File.Copy(m.Sdr8, file);
        var count = Path.Combine(m.Dir, "lesefehler-" + Guid.NewGuid().ToString("N")[..6] + ".txt").Replace('\\', '/');
        var tools = await WrappedFfmpeg($$"""
            for a in "$@"; do if [ "$a" = "libx265" ]; then echo x >> '{{count}}'; echo "Error during demuxing: Input/output error" >&2; exit 1; fi; done
            exec "$REAL" "$@"
            """);
        var paths = new LibraryPaths(input, output, file);
        for (var i = 1; i <= ErrorMarks.MaxFailures; i++)
        {
            var rec = new Recorder();
            await new LibraryRun(p, tools, rec) { Cache = null }.RunAsync(CancellationToken.None);
            Assert.Equal(Outcome.Error, rec.EndOf("Folge").Outcome);
            Assert.Equal(i, ErrorMarks.Get(paths, new FileInfo(file).Length)?.OwnCount);
            // Je Lauf ein Versuch und ein Neuversuch.
            Assert.Equal(2 * i, File.ReadAllLines(count).Length);
        }
        Assert.True(ErrorMarks.Get(paths, new FileInfo(file).Length)!.Blocks);
    }

    [Fact]
    public async Task Konvertieren_kommt_mit_ungeraden_Bildmassen_zurecht()
    {
        var dir = Path.Combine(m.Dir, "r8odd-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);
        var src = Path.Combine(dir, "odd.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc=size=161x91:rate=24", "-t", "1", "-pix_fmt", "yuv420p", "-c:v", "ffv1", src]);
        var caps = new FilmKonverter.Core.Converting.ConvertCaps { H264 = "libx264", Hevc = "libx265", Hevc10 = true, Av1 = "libsvtav1" };
        var info = (await m.Tools.ProbeAsync(src))!;
        var plan = FilmKonverter.Core.Converting.ConvertPlanner.Plan(info, FilmKonverter.Core.Converting.ConvertTarget.Compatible, caps, src);
        Assert.True(plan.Ok);
        var r = await new FilmKonverter.Core.Converting.FileConverter(m.Tools, caps).ConvertAsync(new FilmKonverter.Core.Converting.ConvertJob(1, src),
            new FilmKonverter.Core.Converting.ConvertOptions { Target = FilmKonverter.Core.Converting.ConvertTarget.Compatible, OutputDir = Path.Combine(dir, "out") }, null, CancellationToken.None);
        Assert.True(r.OutputPath is not null && File.Exists(r.OutputPath), r.Message);
        var o = (await m.Tools.ProbeAsync(r.OutputPath!))!;
        Assert.Equal((160, 90), (o.Video!.Width, o.Video.Height));
    }

    [Fact]
    public async Task Fertige_Datei_mit_Vermerk_raeumt_eine_liegen_gebliebene_Temp_Datei_weg()
    {
        var (p, input, output) = NewLibrary();
        var file = Path.Combine(input, "Serie", "Folge.mkv");
        File.Copy(m.Sdr8, file);
        var paths = new LibraryPaths(input, output, file);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Output)!);
        File.Copy(m.Sdr8, paths.Output);
        MarkList.MarkOk(paths, p.MarkTag, new FileInfo(file).Length, new FileInfo(paths.Output).Length);
        File.WriteAllBytes(paths.Temp, new byte[1000]);

        var rec = new Recorder();
        await new LibraryRun(p, m.Tools, rec) { Cache = null }.RunAsync(CancellationToken.None);
        Assert.Equal(Outcome.AlreadyOk, rec.EndOf("Folge").Outcome);
        Assert.False(File.Exists(paths.Temp));
    }

    [Fact]
    public async Task Gesperrte_Datei_raeumt_eine_liegen_gebliebene_Temp_Datei_weg()
    {
        var (p, input, output) = NewLibrary();
        var file = Path.Combine(input, "Serie", "Folge.mkv");
        File.Copy(m.Sdr8, file);
        var size = new FileInfo(file).Length;
        var paths = new LibraryPaths(input, output, file);
        ErrorMarks.Add(paths, size, "Kodieren fehlgeschlagen (Exit-Code 1).");
        ErrorMarks.Add(paths, size, "Kodieren fehlgeschlagen (Exit-Code 1).");
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Temp)!);
        File.WriteAllBytes(paths.Temp, new byte[1000]);

        var rec = new Recorder();
        await new LibraryRun(p, m.Tools, rec) { Cache = null }.RunAsync(CancellationToken.None);
        Assert.Equal(Outcome.Skipped, rec.EndOf("Folge").Outcome);
        Assert.False(File.Exists(paths.Temp));
        Assert.False(File.Exists(paths.Output));
    }
}
