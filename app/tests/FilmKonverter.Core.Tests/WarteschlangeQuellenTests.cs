using System.Collections.Concurrent;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

// Mehrere Quellen (Profile) in ein Ziel teilen sich eine Warteschlange: jeder Lauf nimmt und entfernt nur Einträge seiner Quelle.
[Collection("media")]
public sealed class WarteschlangeQuellenTests(TestMedia m) : TempDirs
{
    private sealed class Obs : IRunObserver
    {
        public ConcurrentQueue<string> Done { get; } = new();
        public ConcurrentQueue<string> Statuses { get; } = new();
        public void ScanStarted(string folder) { }
        public void ScanDone(int total) { }
        public void FileStarted(FileStart start) { }
        public void Line(InfoLine line) { }
        public void Progress(string stage, ProgressInfo info) { }
        public void FileFinished(FileStart start, FileEnd end) => Done.Enqueue(start.RelativePath);
        public void RunFinished(RunCounters counters, bool cancelled) { }
        public void Status(string text) => Statuses.Enqueue(text);
    }

    private (string Output, string Filme, string Serien) Libs()
    {
        var root = NewTempDir("wq-quellen-");
        var (output, filme, serien) = (Path.Combine(root, "Komprimiert"), Path.Combine(root, "Filme"), Path.Combine(root, "Serien"));
        foreach (var d in new[] { output, filme, serien }) Directory.CreateDirectory(d);
        DataStore.Link(output, filme);
        DataStore.Link(output, serien);
        return (output, filme, serien);
    }

    private static Profile For(string input, string output)
    {
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.OutputDir = output;
        p.Encoder = EncoderKind.Cpu; p.CpuPreset = "ultrafast";
        p.MinSizeMb = 0; p.MinFreeSpaceGb = 0; p.SkipNewerThanMinutes = 0;
        return p;
    }

    private async Task<Obs> Run(string input, string output)
    {
        var obs = new Obs();
        await new LibraryRun(For(input, output), m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false }
            .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(2));
        return obs;
    }

    [Fact]
    public async Task Der_Lauf_des_anderen_Profils_laesst_fremde_Eintraege_stehen()
    {
        var (output, filme, serien) = Libs();
        Directory.CreateDirectory(Path.Combine(serien, "Insel"));
        File.Copy(m.Sdr8, Path.Combine(serien, "Insel", "S01E01.mkv"));
        File.Copy(m.Sdr8, Path.Combine(filme, "Film.mkv"));
        // Ein Ordner, und die ganze Quelle: Filme hätte dafür auch selbst Dateien.
        Assert.Equal(2, WorkQueue.Add(output, serien, [Path.Combine(serien, "Insel"), serien], FileLock.ComputerName));
        // Älter als die Wartezeit für fehlende Dateien.
        Assert.True(WorkQueue.Modify(output, l => l.ForEach(e => e.AddedUtc = DateTime.UtcNow.AddMinutes(-20))));

        var other = await Run(filme, output);
        Assert.Empty(other.Done);
        Assert.DoesNotContain(other.Statuses, s => s.Contains("nicht mehr da"));
        Assert.Equal(2, WorkQueue.Read(output).Count);

        var own = await Run(serien, output);
        Assert.Equal([Path.Combine("Insel", "S01E01.mkv")], own.Done);
        Assert.Empty(WorkQueue.Read(output));
    }

    [Fact]
    public void Gleichnamige_Ordner_zweier_Quellen_sind_zwei_Eintraege_und_Umbenennen_trifft_nur_die_eigene()
    {
        var (output, filme, serien) = Libs();
        foreach (var d in new[] { filme, serien }) Directory.CreateDirectory(Path.Combine(d, "Alt"));
        Assert.Equal(1, WorkQueue.Add(output, filme, [Path.Combine(filme, "Alt")], "PC1"));
        Assert.Equal(1, WorkQueue.Add(output, serien, [Path.Combine(serien, "Alt")], "PC1"));
        Assert.Equal(0, WorkQueue.Add(output, serien, [Path.Combine(serien, "Alt")], "PC1"));

        Assert.Equal(1, WorkQueue.Follow(output, serien, [(Path.Combine(serien, "Alt"), Path.Combine(serien, "Neu"))]));
        Assert.Equal(["Alt"], WorkQueue.ReadFor(output, filme).Select(e => e.Relative));
        Assert.Equal(["Neu"], WorkQueue.ReadFor(output, serien).Select(e => e.Relative));

        // Steht der neue Name nur bei der anderen Quelle, fällt der umbenannte Eintrag nicht weg.
        Assert.Equal(1, WorkQueue.Follow(output, serien, [(Path.Combine(serien, "Neu"), Path.Combine(serien, "Alt"))]));
        Assert.Equal(2, WorkQueue.Read(output).Count);
    }

    [Theory]
    [InlineData(null, true)]                        // ältere Version: wie bisher
    [InlineData(@"M:\Serien", true)]
    [InlineData(@"m:\serien\", true)]
    [InlineData(@"M:\Filme", false)]
    [InlineData(@"\\nas\Medien\Serien", true)]      // derselbe Ordner, von einem anderen PC anders eingebunden
    [InlineData(@"\\nas\Medien\Filme", false)]
    [InlineData(@"D:\Kinder\Serien", false)]        // hier die Quelle eines anderen Profils
    [InlineData(@"S:\", true)]                      // Laufwerkswurzel eines anderen PCs: nicht entscheidbar, wie bisher
    [InlineData(@"N:\", false)]
    public void Quelle_eines_Eintrags_wird_auch_unter_anderem_Pfad_erkannt(string? source, bool mine)
    {
        if (!OperatingSystem.IsWindows()) return;
        var output = @"Q:\Ziel-" + Guid.NewGuid().ToString("N")[..8];
        foreach (var s in new[] { @"M:\Serien", @"M:\Filme", @"D:\Kinder\Serien", @"N:\" }) DataStore.Link(output, s);
        Assert.Equal(mine, DataStore.IsSource(output, @"M:\Serien", source));
    }
}
