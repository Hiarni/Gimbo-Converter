using System.Diagnostics;
using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Tests;

// Stall-Wächter von FfmpegRun: ein ffmpeg ohne Lebenszeichen wird beendet, eins mit Fortschritt oder wachsender Datei nicht.
[Collection("media")]
public sealed class FfmpegRunStallTests(TestMedia m) : TempDirs
{
    // Attrappe: Windows .cmd (cmd.exe startet sie direkt), sonst sh-Skript. Die Argumente von FfmpegRun werden ignoriert.
    private string Fake(string windowsBody, string unixBody)
    {
        var dir = NewTempDir("stall-");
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

    private string Hanging() => Fake("ping -n 120 127.0.0.1 >nul", "sleep 120");

    [Fact]
    public async Task Ohne_Lebenszeichen_wird_ffmpeg_beendet()
    {
        var sw = Stopwatch.StartNew();
        var res = await new FfmpegRun(Hanging(), ["-i", "x.mkv"], new RunOptions { StallTimeout = TimeSpan.FromSeconds(1.5) })
            .RunAsync(null, CancellationToken.None);
        Assert.True(res.Stalled);
        Assert.False(res.Success);
        Assert.False(res.Aborted);
        Assert.False(res.Cancelled);
        Assert.NotEqual(0, res.ExitCode);
        Assert.Contains("keinen Fortschritt", res.ErrorLines.Last());
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(60), sw.Elapsed.ToString());
    }

    [Fact]
    public async Task Ohne_Grenze_wartet_FfmpegRun_bis_zum_Abbruch()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var res = await new FfmpegRun(Hanging(), [], new RunOptions()).RunAsync(null, cts.Token);
        Assert.True(res.Cancelled);
        Assert.False(res.Stalled);
    }

    [Fact]
    public async Task Pause_zaehlt_nicht_als_Haenger()
    {
        var run = new FfmpegRun(Hanging(), [], new RunOptions { StallTimeout = TimeSpan.FromSeconds(1) });
        Assert.True(run.Pause());
        var task = run.RunAsync(null, CancellationToken.None);
        await Task.Delay(TimeSpan.FromSeconds(3.5));
        Assert.False(task.IsCompleted);
        Assert.True(run.Resume());
        var res = await task.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(res.Stalled);
    }

    [Fact]
    public async Task Wachsende_Datei_ist_ein_Lebenszeichen()
    {
        var file = Path.Combine(NewTempDir("stall-out-"), "temp.mkv");
        var path = Fake(
            $"for /L %%i in (1,1,6) do (\r\n  echo x>>\"{file}\"\r\n  ping -n 2 127.0.0.1 >nul\r\n)\r\nexit /b 0",
            $"for i in 1 2 3 4 5 6; do echo x >> '{file}'; sleep 1; done\nexit 0");
        var res = await new FfmpegRun(path, [], new RunOptions { StallTimeout = TimeSpan.FromSeconds(4.5), StallWatchFile = file })
            .RunAsync(null, CancellationToken.None);
        Assert.False(res.Stalled, string.Join(" | ", res.ErrorLines));
        Assert.Equal(0, res.ExitCode);
        Assert.Equal(6, File.ReadAllLines(file).Length);
    }

    [Fact]
    public async Task Echtes_ffmpeg_mit_Fortschritt_laeuft_durch()
    {
        var output = Path.Combine(NewTempDir("stall-real-"), "out.mkv");
        // -re: Echtzeit mit Fortschrittszeilen alle halbe Sekunde, länger als die Grenze; die lässt auch einem ausgelasteten PC Zeit für den Start.
        var res = await new FfmpegRun(m.Tools.FfmpegPath,
                ["-re", "-f", "lavfi", "-i", "testsrc2=size=160x90:rate=12", "-t", "8", "-c:v", "libx264", "-preset", "ultrafast", "-y", output],
                new RunOptions { StallTimeout = TimeSpan.FromSeconds(6), DurationSeconds = 8 })
            .RunAsync(null, CancellationToken.None);
        Assert.True(res.Success, string.Join(" | ", res.ErrorLines));
        Assert.False(res.Stalled);
        Assert.True(File.Exists(output));
    }
}
