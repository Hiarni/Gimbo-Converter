using System.Collections.Concurrent;
using System.Text.Json;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

/// <summary>Prüfung der fertigen Datei überspringen: je Profil oder von Hand während der Prüfung.</summary>
[Collection("media")]
public sealed class PruefungUeberspringenTests(TestMedia m) : TempDirs
{
    private sealed class Obs : IRunObserver
    {
        public LibraryRun? Run;
        public Action<LibraryRun, int, int, string>? OnProgress;
        public readonly ConcurrentQueue<string> Stages = new();
        public readonly ConcurrentQueue<InfoLine> Lines = new();
        public readonly ConcurrentQueue<FileEnd> Ends = new();
        private readonly ConcurrentDictionary<int, int> _number = new();

        public void ScanStarted(string folder) { }
        public void ScanDone(int total) { }
        public void FileStarted(FileStart start) => _number[start.Slot] = start.Number;
        public void Line(InfoLine line) => Lines.Enqueue(line);
        public void Line(int slot, InfoLine line) => Lines.Enqueue(line);
        public void Progress(string stage, ProgressInfo info) => Progress(0, stage, info);
        public void Progress(int slot, string stage, ProgressInfo info)
        {
            Stages.Enqueue(stage);
            OnProgress?.Invoke(Run!, slot, _number[slot], stage);
        }
        public void CheckEnded(int slot) => Stages.Enqueue("Ende");
        public void FileFinished(FileStart start, FileEnd end) => Ends.Enqueue(end);
        public void Status(string text) { }
        public void RunFinished(RunCounters counters, bool cancelled) { }
        public string Text => string.Join(" | ", Lines.Select(l => l.Label + ": " + l.Text));
    }

    private (Profile P, LibraryPaths Paths) Library(string? source = null)
    {
        var root = NewTempDir("ohnepruef-");
        var file = Path.Combine(root, "Serien", "S", "Folge.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if (source is not null) File.Copy(source, file);
        var p = Profile.Nvidia();
        p.InputDir = Path.Combine(root, "Serien");
        p.OutputDir = Path.Combine(root, "Komprimiert");
        p.Encoder = EncoderKind.Cpu;
        p.CpuPreset = "ultrafast";
        p.Quality = 30;
        p.MinSizeMb = 0; p.SkipNewerThanMinutes = 0; p.MinFreeSpaceGb = 0;
        return (p, new LibraryPaths(p.InputDir, p.OutputDir, file));
    }

    private async Task<Obs> Run(Profile p, Action<LibraryRun, int, int, string>? onProgress = null)
    {
        var obs = new Obs { OnProgress = onProgress };
        obs.Run = new LibraryRun(p, m.Tools, obs) { Cache = null, WriteStatsLog = false };
        await obs.Run.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        return obs;
    }

    private Task Verify(Profile p) =>
        new VerifyRun(p, m.Tools, new Obs()).RunAsync(new VerifyOptions { DeleteBroken = true, SkipNewerThanMinutes = 0 }, CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));

    private static bool Verified(Profile p, LibraryPaths x) => MarkList.IsVerified(p.OutputDir, x.Output, new FileInfo(x.Output).Length);

    // Klick mitten in der Prüfung; die Pause lässt das Abbruchsignal ankommen, bevor ffmpeg fertig gelesen ist.
    private static Action<LibraryRun, int, int, string> ClickWhenChecking(Action<bool> result)
    {
        var fired = 0;
        return (run, slot, number, stage) =>
        {
            if (stage != "Decode" || Interlocked.Exchange(ref fired, 1) == 1) return;
            result(run.SkipCheck(slot, number));
            Thread.Sleep(500);
        };
    }

    [Fact]
    public void Dreierwahl_passt_zu_alten_Profilen()
    {
        Assert.Equal(OutputCheck.Full, JsonSerializer.Deserialize<Profile>("{\"FullDecodeTest\":true}", JsonOptions.Default)!.OutputCheck);
        Assert.Equal(OutputCheck.Start, JsonSerializer.Deserialize<Profile>("{\"FullDecodeTest\":false}", JsonOptions.Default)!.OutputCheck);
        foreach (var c in Enum.GetValues<OutputCheck>())
        {
            var p = Profile.Nvidia();
            p.OutputCheck = c;
            Assert.Equal(c, p.Clone().OutputCheck);
        }
        foreach (var p in new[] { Profile.Nvidia(), Profile.Amd(), Profile.Intel(), Profile.Cpu() }) Assert.False(p.SkipDecodeTest);
    }

    [Fact]
    public async Task Laut_Profil_uebersprungen_wird_uebernommen_aber_nie_als_geprueft_vermerkt()
    {
        var (p, paths) = Library(m.Long720);
        p.OutputCheck = OutputCheck.Skip;
        var obs = await Run(p);
        var end = Assert.Single(obs.Ends);
        Assert.Equal(Outcome.Encoded, end.Outcome);
        Assert.Matches("nicht geprüft|not checked", end.Message);
        Assert.DoesNotContain("Decode", obs.Stages);
        Assert.True(File.Exists(paths.Output));
        Assert.True(File.Exists(paths.Source));
        Assert.False(Verified(p, paths));
    }

    [Fact]
    public async Task Frueher_als_defekt_verschobene_Datei_wird_trotz_Ueberspringen_ganz_geprueft()
    {
        var (p, paths) = Library(m.Long720);
        p.OutputCheck = OutputCheck.Skip;
        var broken = Path.Combine(p.OutputDir, LibraryPaths.BrokenFolder, paths.RelativeOutput);
        Directory.CreateDirectory(Path.GetDirectoryName(broken)!);
        File.WriteAllText(broken, "x");
        var obs = await Run(p);
        Assert.Equal(Outcome.Encoded, Assert.Single(obs.Ends).Outcome);
        Assert.Matches("vollständig dekodiert|fully decoded", obs.Text);
        Assert.True(Verified(p, paths));
    }

    [Fact]
    public async Task Ohne_Ueberspringen_bleibt_alles_wie_bisher()
    {
        var (p, paths) = Library(m.Long720);
        var early = false;
        var wrong = false;
        var obs = await Run(p, (run, slot, number, stage) =>
        {
            // Beim Kodieren gibt es nichts zu überspringen, bei der Prüfung nur mit der richtigen Nummer.
            if (stage == "Encoding") early |= run.SkipCheck(slot, number);
            if (stage == "Decode") wrong |= run.SkipCheck(slot, number + 1);
        });
        Assert.False(early);
        Assert.False(wrong);
        var end = Assert.Single(obs.Ends);
        Assert.Equal(Outcome.Encoded, end.Outcome);
        Assert.DoesNotMatch("nicht geprüft|not checked", end.Message);
        Assert.True(Verified(p, paths));
        // Die Karte erfährt genau einmal, dass es nichts mehr zu überspringen gibt.
        Assert.Contains("Decode", obs.Stages);
        Assert.Equal("Ende", obs.Stages.Last());
        Assert.Single(obs.Stages, s => s == "Ende");
    }

    [SkippableFact]
    public async Task Alter_Pruefvermerk_gilt_nicht_fuer_die_neue_ungepruefte_Datei_und_der_naechste_Lauf_nennt_sie_nicht_geprueft()
    {
        var (p, paths) = Library(m.Long720);
        await Run(p);
        Assert.True(Verified(p, paths));
        var size = new FileInfo(paths.Output).Length;
        File.Delete(paths.Output);
        p.OutputCheck = OutputCheck.Skip;
        await Run(p);
        Skip.If(new FileInfo(paths.Output).Length != size, "Encoder lieferte eine andere Größe");
        Assert.False(Verified(p, paths));

        p.CheckExisting = true;
        var end = Assert.Single((await Run(p)).Ends);
        Assert.Equal(Outcome.AlreadyOk, end.Outcome);
        Assert.DoesNotMatch("geprüft|checked", end.Message);
    }

    [Fact]
    public async Task Von_Hand_uebersprungen_uebernimmt_die_Datei_ohne_Pruefvermerk_und_ohne_SSIM()
    {
        var (p, paths) = Library(m.Long720);
        p.SsimCheck = true;
        var clicked = false;
        var obs = await Run(p, ClickWhenChecking(ok => clicked = ok));
        Assert.True(clicked);
        var end = Assert.Single(obs.Ends);
        Assert.True(end.Outcome == Outcome.Encoded, end.Message);
        Assert.Matches("nicht geprüft|not checked", end.Message);
        Assert.True(File.Exists(paths.Output));
        Assert.False(File.Exists(paths.Temp));
        Assert.False(Directory.Exists(paths.Lock));
        Assert.False(Verified(p, paths));
        Assert.DoesNotContain(obs.Lines, l => l.Text.StartsWith("SSIM"));
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Nur_Ton_Umbau_mit_beschaedigter_Quelle_wird_ohne_Pruefung_uebernommen(bool byHand)
    {
        var (p, paths) = Library();
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=1280x720:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-t", "10",
            "-map", "0:v", "-map", "1:a", "-map", "1:a", "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error:keyint=24",
            "-c:a", "ac3", "-metadata:s:a:0", "language=deu", "-metadata:s:a:1", "language=fra", paths.Source]);
        using (var fs = new FileStream(paths.Source, FileMode.Open, FileAccess.ReadWrite))
            for (var i = 0; i < 6; i++) { fs.Position = fs.Length * (12 + i) / 20; fs.Write(Enumerable.Repeat((byte)0xFF, 200).ToArray()); }
        File.SetLastWriteTime(paths.Source, DateTime.Now.AddHours(-1));
        p.MinRateMbit = 50;
        p.AudioOnlyForSkipped = true;
        p.AudioLanguages = "de";
        p.ConvertDts = false;
        if (!byHand) p.OutputCheck = OutputCheck.Skip;
        var clicked = false;
        var obs = await Run(p, byHand ? ClickWhenChecking(ok => clicked = ok) : null);
        Assert.Equal(byHand, clicked);
        Assert.True(File.Exists(paths.Output), obs.Text);
        Assert.Matches("nicht geprüft|not checked", Assert.Single(obs.Ends).Message);
        Assert.False(Verified(p, paths));
        // Der Vergleich mit dem Original fehlt: der Schaden darf nicht als „schon im Original“ vermerkt sein.
        Assert.Null(MarkList.SourceErrors(p.OutputDir, paths.Output, new FileInfo(paths.Output).Length));

        // Der Prüflauf verschiebt sie. Danach wird trotz „Überspringen“ geprüft und verglichen, sonst ginge das endlos weiter.
        await Verify(p);
        Assert.False(File.Exists(paths.Output));
        await Run(p);
        Assert.NotNull(MarkList.SourceErrors(p.OutputDir, paths.Output, new FileInfo(paths.Output).Length));
        await Verify(p);
        Assert.True(File.Exists(paths.Output));
    }
}
