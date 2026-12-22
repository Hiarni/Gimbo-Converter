using System.ComponentModel;
using System.Text.Json;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

[Collection("media")]
public sealed class NetworkWaitTests(TestMedia m)
{
    // Simuliert ein weggefallenes NAS: der Quellordner wird kurz umbenannt und nach einer Weile zurückgeholt.
    private sealed class Flaky(string dir, bool onStart) : IRunObserver
    {
        public readonly Recorder Rec = new();
        private int _done;
        public Task? Restore;

        private void Drop()
        {
            if (Interlocked.Exchange(ref _done, 1) == 1) return;
            var away = dir + "_weg";
            Directory.Move(dir, away);
            Restore = Task.Run(async () =>
            {
                await Task.Delay(1500);
                Directory.Move(away, dir);
            });
        }

        public void ScanStarted(string folder) => Rec.ScanStarted(folder);
        public void ScanDone(int total) => Rec.ScanDone(total);
        public void FileStarted(FileStart start)
        {
            Rec.FileStarted(start);
            if (onStart) Drop();
        }
        public void Line(InfoLine line) => Rec.Line(line);
        public void Line(int slot, InfoLine line) => Rec.Line(line);
        public void Progress(string stage, ProgressInfo info) { }
        public void FileFinished(FileStart start, FileEnd end)
        {
            Rec.FileFinished(start, end);
            if (!onStart) Drop();
        }
        public void RunFinished(RunCounters counters, bool cancelled) => Rec.RunFinished(counters, cancelled);
        public void Status(string text) => Rec.Status(text);
    }

    private (Profile P, string In, string Out) NewLibrary(params string[] names)
    {
        var root = Path.Combine(m.Dir, "net-" + Guid.NewGuid().ToString("N")[..6]);
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        foreach (var n in names)
        {
            Directory.CreateDirectory(Path.Combine(input, "A"));
            File.Copy(m.Sdr8, Path.Combine(input, "A", n));
        }
        var p = Profile.Cpu();
        p.Name = "Netz";
        p.InputDir = input;
        p.OutputDir = output;
        p.CpuPreset = "ultrafast";
        p.MinSizeMb = 0; p.SkipNewerThanMinutes = 0; p.MinFreeSpaceGb = 0; p.EarlyAbortPercent = 0;
        p.Order = FileOrder.Name;
        return (p, input, output);
    }

    [Fact]
    public async Task Quelle_weg_waehrend_der_Datei_wartet_und_versucht_dieselbe_Datei_erneut()
    {
        var (p, input, output) = NewLibrary("A.S01E01.mkv");
        var obs = new Flaky(input, onStart: true);
        var run = new LibraryRun(p, m.Tools, obs) { Cache = null, RootRetryInterval = TimeSpan.FromMilliseconds(300), RootTimeout = TimeSpan.FromSeconds(5) };
        await run.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        await obs.Restore!;

        var (_, end) = Assert.Single(obs.Rec.Files);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message);
        Assert.Equal(0, run.Counters.Errors);
        Assert.Contains(obs.Rec.Statuses, s => s.StartsWith("Warte auf " + input + " (seit "));
        Assert.Contains(obs.Rec.Lines, l => l.Label == "Netzwerk" && l.Text.Contains("versuche die Datei danach erneut"));
        var paths = new LibraryPaths(input, output, Path.Combine(input, "A", "A.S01E01.mkv"));
        Assert.Null(ErrorMarks.Get(paths, new FileInfo(m.Sdr8).Length));
    }

    // Liegt nach dem Aussetzer die eigene Zwischendatei noch da, belegt sie Platz: der neue Versuch räumt sie weg, statt anzuhalten.
    private sealed class LeftOver(string dir, string temp) : IRunObserver
    {
        public readonly Recorder Rec = new();
        public Task? Restore;
        private int _done;

        public void FileStarted(FileStart start)
        {
            Rec.FileStarted(start);
            if (Interlocked.Exchange(ref _done, 1) == 1) return;
            var away = dir + "_weg";
            Directory.Move(dir, away);
            Restore = Task.Run(async () =>
            {
                await Task.Delay(1500);
                Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
                File.WriteAllText(temp, "rest");
                Directory.Move(away, dir);
            });
        }
        public void ScanStarted(string folder) => Rec.ScanStarted(folder);
        public void ScanDone(int total) => Rec.ScanDone(total);
        public void Line(InfoLine line) => Rec.Line(line);
        public void Line(int slot, InfoLine line) => Rec.Line(line);
        public void Progress(string stage, ProgressInfo info) { }
        public void FileFinished(FileStart start, FileEnd end) => Rec.FileFinished(start, end);
        public void RunFinished(RunCounters counters, bool cancelled) => Rec.RunFinished(counters, cancelled);
        public void Status(string text) => Rec.Status(text);
    }

    [Fact]
    public async Task Liegengebliebene_Zwischendatei_haelt_den_neuen_Versuch_nicht_an()
    {
        var (p, input, output) = NewLibrary("A.S01E01.mkv");
        p.MinFreeSpaceGb = 1;
        var temp = new LibraryPaths(input, output, Path.Combine(input, "A", "A.S01E01.mkv")).Temp;
        var obs = new LeftOver(input, temp);
        var run = new LibraryRun(p, m.Tools, obs)
        {
            Cache = null, RootRetryInterval = TimeSpan.FromMilliseconds(300), RootTimeout = TimeSpan.FromSeconds(5),
            FreeSpace = _ => File.Exists(temp) && new FileInfo(temp).Length == 4 ? 1L << 20 : 100L << 30,
        };
        await run.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        await obs.Restore!;

        var (_, end) = Assert.Single(obs.Rec.Files);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message);
        Assert.False(run.Counters.DiskFull);
    }

    [Fact]
    public async Task Quelle_weg_zwischen_zwei_Dateien_wartet_vor_der_naechsten()
    {
        var (p, input, _) = NewLibrary("A.S01E01.mkv", "A.S01E02.mkv");
        var obs = new Flaky(input, onStart: false);
        var run = new LibraryRun(p, m.Tools, obs) { Cache = null, RootRetryInterval = TimeSpan.FromMilliseconds(300), RootTimeout = TimeSpan.FromSeconds(5) };
        await run.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        await obs.Restore!;

        Assert.Equal(2, obs.Rec.Files.Count);
        Assert.All(obs.Rec.Files, f => Assert.Equal(Outcome.Encoded, f.End.Outcome));
        Assert.Equal(0, run.Counters.Errors);
        Assert.Contains(obs.Rec.Statuses, s => s.StartsWith("Warte auf " + input));
        Assert.Contains(obs.Rec.Statuses, s => s.StartsWith("Quelle und Ziel wieder erreichbar"));
    }

    [Fact]
    public async Task Warten_auf_das_Netz_ist_abbrechbar()
    {
        var (p, input, _) = NewLibrary("A.S01E01.mkv", "A.S01E02.mkv");
        var away = input + "_aus";
        using var cts = new CancellationTokenSource();
        var obs = new CancelWhenWaiting(cts, () => Directory.Move(input, away));
        var run = new LibraryRun(p, m.Tools, obs) { Cache = null, RootRetryInterval = TimeSpan.FromMinutes(1), RootTimeout = TimeSpan.FromSeconds(5) };
        await run.RunAsync(cts.Token).WaitAsync(TimeSpan.FromMinutes(2));
        Directory.Move(away, input);
        Assert.Single(obs.Rec.Files);
        Assert.Equal(0, run.Counters.Errors);
    }

    private sealed class CancelWhenWaiting(CancellationTokenSource cts, Action drop) : IRunObserver
    {
        public readonly Recorder Rec = new();
        public void ScanStarted(string folder) { }
        public void ScanDone(int total) { }
        public void FileStarted(FileStart start) => Rec.FileStarted(start);
        public void Line(InfoLine line) { }
        public void Progress(string stage, ProgressInfo info) { }
        public void FileFinished(FileStart start, FileEnd end)
        {
            Rec.FileFinished(start, end);
            drop();
        }
        public void RunFinished(RunCounters counters, bool cancelled) { }
        public void Status(string text)
        {
            if (text.StartsWith("Warte auf")) cts.Cancel();
        }
    }

    [Fact]
    public void Netzwerkfehler_werden_erkannt()
    {
        Assert.True(NetPath.IsNetworkError(new IOException("weg", unchecked((int)0x80070040))));
        Assert.True(NetPath.IsNetworkError(new IOException("x", new IOException("pfad", unchecked((int)0x80070035)))));
        Assert.True(NetPath.IsNetworkError(new Win32Exception(1231)));
        Assert.False(NetPath.IsNetworkError(new IOException("voll", unchecked((int)0x80070070))));
        Assert.False(NetPath.IsNetworkError(new InvalidOperationException()));
        Assert.False(NetPath.IsNetworkError(null));
        Assert.False(NetPath.DirReachable(Path.Combine(m.Dir, "gibt-es-nicht"), TimeSpan.FromSeconds(2)));
        Assert.True(NetPath.DirReachable(m.Dir, TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task Abbruch_der_Erreichbarkeitspruefung_wirft_statt_nicht_erreichbar()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NetPath.DirReachableAsync(m.Dir, TimeSpan.FromSeconds(5), cts.Token));
        Assert.True(await NetPath.DirReachableAsync(m.Dir, TimeSpan.FromSeconds(5)));
    }
}
