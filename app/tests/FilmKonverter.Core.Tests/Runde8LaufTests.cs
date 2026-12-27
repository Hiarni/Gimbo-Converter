using System.Collections.Concurrent;
using System.Diagnostics;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// Lauf und Scanner: wachsende Quelle in der Warteschlange, junge kleine Dateien ohne Sperre,
// gleichnamige Quellen mit einer noch entstehenden, Gesamtzahl bei Ordner-Einträgen, verschwundene Dateien, freie Plätze,
// Zeitstempel in der Zukunft, „wird geschrieben“ nur bei echter Sperre.
[Collection("media")]
public sealed class Runde8LaufTests(TestMedia m) : TempDirs
{
    private sealed class Obs : IRunObserver
    {
        public ConcurrentQueue<string> Statuses { get; } = new();
        public ConcurrentQueue<FileStart> Starts { get; } = new();
        public ConcurrentQueue<(FileStart Start, FileEnd End)> Files { get; } = new();
        public RunCounters? Counters { get; private set; }
        public bool? Cancelled { get; private set; }
        public Action<FileStart>? OnStart { get; set; }
        public Action<InfoLine>? OnLine { get; set; }
        public void ScanStarted(string folder) { }
        public void ScanDone(int total) { }
        public void FileStarted(FileStart start)
        {
            Starts.Enqueue(start);
            OnStart?.Invoke(start);
        }
        public void Line(InfoLine line) => OnLine?.Invoke(line);
        public Action<string>? OnProgress { get; set; }
        public void Progress(string stage, ProgressInfo info) => OnProgress?.Invoke(stage);
        public void FileFinished(FileStart start, FileEnd end) => Files.Enqueue((start, end));
        public void RunFinished(RunCounters counters, bool cancelled)
        {
            Counters = counters;
            Cancelled = cancelled;
        }
        public void Status(string text) => Statuses.Enqueue(text);
        public bool Said(string part) => Statuses.Any(s => s.Contains(part, StringComparison.Ordinal));
    }

    private (Profile P, string Input, string Output) Library(params string[] rels)
    {
        var root = NewTempDir("r8-lib-");
        var input = Path.Combine(root, "Downloads");
        foreach (var r in rels)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(input, r))!);
            File.Copy(m.Sdr8, Path.Combine(input, r));
            File.SetLastWriteTimeUtc(Path.Combine(input, r), DateTime.UtcNow.AddDays(-2));
            File.SetCreationTimeUtc(Path.Combine(input, r), DateTime.UtcNow.AddDays(-2));
        }
        Directory.CreateDirectory(input);
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.OutputDir = Path.Combine(root, "Komprimiert");
        p.Encoder = EncoderKind.Cpu; p.CpuPreset = "ultrafast";
        p.MinSizeMb = 0; p.MinFreeSpaceGb = 0;
        p.SkipNewerThanMinutes = 30;
        return (p, input, p.OutputDir);
    }

    private static string NewDir()
    {
        var d = Path.Combine(TestTemp.Root, "r8-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static string Make(string root, string rel, int bytes, DateTime? writtenUtc = null, DateTime? createdUtc = null)
    {
        var f = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllBytes(f, new byte[bytes]);
        File.SetLastWriteTimeUtc(f, writtenUtc ?? DateTime.UtcNow.AddDays(-2));
        File.SetCreationTimeUtc(f, createdUtc ?? writtenUtc ?? DateTime.UtcNow.AddDays(-2));
        return f;
    }

    private static async Task Until(Func<bool> condition, int seconds = 60)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException("Bedingung nicht erreicht");
            await Task.Delay(50);
        }
    }

    [Fact]
    public async Task Waechst_die_Quelle_beim_Kodieren_bleibt_der_Eintrag_und_kommt_erneut_dran()
    {
        var (p, input, output) = Library("Film.mkv");
        var src = Path.Combine(input, "Film.mkv");
        Assert.Equal(1, WorkQueue.Add(output, input, [src], "PC1"));
        var obs = new Obs();
        var grown = 0;
        // Nach dem Einlesen (Größe gemerkt), vor dem Kodieren: die Quelle wächst noch (wird weiter kopiert).
        obs.OnLine = line =>
        {
            if (line.Label is "Quelle" or "Source" && Interlocked.Exchange(ref grown, 1) == 0)
                using (var fs = new FileStream(src, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    fs.Write(new byte[4096]);
        };
        await new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false, QueueRetryInterval = TimeSpan.FromMilliseconds(300) }
            .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        var ends = obs.Files.Select(f => f.End).ToList();
        Assert.True(ends.Count == 2, string.Join(" | ", ends.Select(e => e.Message)));
        Assert.Equal(Outcome.Skipped, ends[0].Outcome);
        Assert.Contains("Quelle hat sich", ends[0].Message);
        // Der Eintrag wird nicht als erledigt ausgetragen, die Datei kommt im selben Lauf noch dran.
        Assert.Equal(Outcome.Encoded, ends[1].Outcome);
        Assert.Empty(WorkQueue.Read(output));
        // Zwei Versuche, zwei verarbeitet: die Gesamtzahl zählt den zweiten mit, sonst stünde „Verarbeitet“ über „Gesamt“.
        Assert.Equal(2, obs.Counters!.Total);
        Assert.Equal(obs.Counters.Total, obs.Counters.Processed);
    }

    [Fact]
    public async Task Waechst_die_Quelle_beim_Kodieren_kommt_sie_erst_nach_der_Wartezeit_erneut_dran()
    {
        var (p, input, output) = Library("Film.mkv");
        var src = Path.Combine(input, "Film.mkv");
        Assert.Equal(1, WorkQueue.Add(output, input, [src], "PC1"));
        var obs = new Obs();
        var grown = 0;
        var starts = new ConcurrentQueue<DateTime>();
        obs.OnStart = _ => starts.Enqueue(DateTime.UtcNow);
        obs.OnLine = line =>
        {
            if (line.Label is "Quelle" or "Source" && Interlocked.Exchange(ref grown, 1) == 0)
                using (var fs = new FileStream(src, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    fs.Write(new byte[4096]);
        };
        await new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false, QueueRetryInterval = TimeSpan.FromSeconds(4) }
            .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        var at = starts.ToList();
        Assert.True(at.Count == 2, $"{at.Count} Starts");
        Assert.True(at[1] - at[0] >= TimeSpan.FromSeconds(3), $"zweiter Start nach {(at[1] - at[0]).TotalSeconds:0.0} s");
        Assert.Equal(Outcome.Encoded, obs.Files.Last().End.Outcome);
    }

    [Fact]
    public async Task Vermerke_aus_einem_Aussetzer_teilt_der_Lauf_schon_vor_seinem_Ende()
    {
        var (p, input, output) = Library("A.mkv", "B.mkv", "C.mkv");
        var shared = Path.Combine(input, DataStore.SharedFolder);
        var obs = new Obs();
        bool? pendingAtThird = null;
        // Erste Datei im Aussetzer der Ablage, ab der zweiten ist sie wieder da; vor der dritten muss abgeglichen sein.
        obs.OnStart = _ =>
        {
            switch (obs.Starts.Count)
            {
                case 1:
                    Directory.Move(shared, shared + ".weg");
                    File.WriteAllText(shared, "weg");
                    DataStore.ResetUsable();
                    break;
                case 2:
                    File.Delete(shared);
                    Directory.Move(shared + ".weg", shared);
                    DataStore.ResetUsable();
                    break;
                case 3:
                    pendingAtThird = DataStore.HasPending(output);
                    break;
            }
        };
        var every = LibraryRun.PendingSyncEvery;
        LibraryRun.PendingSyncEvery = TimeSpan.Zero;
        try
        {
            await new LibraryRun(p, m.Tools, obs) { Cache = null, WriteStatsLog = false }
                .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        }
        finally
        {
            LibraryRun.PendingSyncEvery = every;
        }
        Assert.Equal(3, obs.Starts.Count);
        Assert.False(pendingAtThird);
    }

    [Fact]
    public async Task Bei_knappem_Platz_wartet_eine_zweite_Datei_bis_die_erste_fertig_ist()
    {
        var (p, _, _) = Library("A.mkv", "B.mkv");
        p.MinFreeSpaceGb = 1;
        var obs = new Obs();
        var waited = 0;
        var encoding = 0;
        obs.OnLine = l => { if (l.Label is "Platz" or "Space") Interlocked.Increment(ref waited); };
        // Die erste Kodierung hält kurz an, damit die zweite sicher gleichzeitig ankommt.
        obs.OnProgress = s => { if (s == "Encoding" && Interlocked.Increment(ref encoding) == 1) Thread.Sleep(3000); };
        await new LibraryRun(p, m.Tools, obs)
        {
            Cache = null, WriteStatsLog = false, Parallel = 2, SpaceWaitInterval = TimeSpan.FromMilliseconds(200),
            // Frei ist genau die Reserve plus 1 KB: zwei Kodierungen zugleich passen nicht.
            FreeSpace = _ => 1024L * 1024 * 1024 + 1024,
        }.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.True(waited > 0);
        Assert.Equal(2, obs.Files.Count(f => f.End.Outcome == Outcome.Encoded));
    }

    [Fact]
    public async Task Nach_dem_Warten_auf_Platz_gilt_das_Zeitfenster_erneut()
    {
        var (p, _, _) = Library("A.mkv", "B.mkv");
        p.MinFreeSpaceGb = 1;
        var obs = new Obs();
        var encoding = 0;
        LibraryRun run = null!;
        // Sobald die zweite auf Platz wartet, schließt das Fenster (es beginnt erst in zwei Stunden wieder).
        obs.OnLine = l =>
        {
            if (l.Label is not ("Platz" or "Space")) return;
            var from = DateTime.Now.TimeOfDay.Add(TimeSpan.FromHours(2)).Ticks % TimeSpan.TicksPerDay;
            run.Window = new Core.Util.TimeWindow(TimeSpan.FromTicks(from), TimeSpan.FromTicks((from + TimeSpan.TicksPerHour) % TimeSpan.TicksPerDay));
        };
        obs.OnProgress = s => { if (s == "Encoding" && Interlocked.Increment(ref encoding) == 1) Thread.Sleep(3000); };
        run = new LibraryRun(p, m.Tools, obs)
        {
            Cache = null, WriteStatsLog = false, Parallel = 2, SpaceWaitInterval = TimeSpan.FromMilliseconds(200), WindowPollInterval = TimeSpan.FromMilliseconds(100),
            FreeSpace = _ => 1024L * 1024 * 1024 + 1024,
        };
        var task = run.RunAsync(CancellationToken.None);
        for (var i = 0; i < 600 && obs.Files.IsEmpty; i++) await Task.Delay(100);
        await Task.Delay(1500);
        Assert.Single(obs.Files);
        Assert.False(task.IsCompleted);
        run.Window = null;
        await task.WaitAsync(TimeSpan.FromMinutes(2));
        Assert.Equal(2, obs.Files.Count(f => f.End.Outcome == Outcome.Encoded));
    }

    // Führt „then“ einmal aus, sobald das fertige Ergebnis geprüft wird (Kodieren vorbei, Ersetzen steht noch aus).
    private async Task<(FileEnd End, LibraryPaths Paths)> ChangeWhileChecking(Action<string, LibraryPaths> then, TimeSpan? heldOpenWait = null)
    {
        var (p, input, output) = Library("A.mkv");
        p.FullDecodeTest = true;
        var file = Path.Combine(input, "A.mkv");
        var paths = new LibraryPaths(input, output, file);
        var obs = new Obs();
        var done = 0;
        obs.OnProgress = s => { if (s == "Decode" && Interlocked.Exchange(ref done, 1) == 0) then(file, paths); };
        var run = new LibraryRun(p, m.Tools, obs)
        {
            Cache = null, WriteStatsLog = false, MoveRetryDelay = TimeSpan.FromMilliseconds(20),
            HeldOpenWait = heldOpenWait ?? TimeSpan.Zero, HeldOpenRetry = TimeSpan.FromMilliseconds(100),
        };
        var (end, _) = await run.ProcessFileAsync(file, CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(2));
        Assert.Equal(1, done);
        return (end, paths);
    }

    [Fact]
    public async Task Waehrend_des_Kodierens_abgelegte_Zieldatei_wird_nicht_ueberschrieben()
    {
        var (end, paths) = await ChangeWhileChecking((_, x) => File.WriteAllText(x.Output, "von Hand abgelegt"));
        Assert.Equal(Outcome.Skipped, end.Outcome);
        Assert.Equal("von Hand abgelegt", File.ReadAllText(paths.Output));
        Assert.False(File.Exists(paths.Temp));
    }

    [Fact]
    public async Task Gleich_grosse_neu_geschriebene_Quelle_verwirft_das_Ergebnis()
    {
        var (end, paths) = await ChangeWhileChecking((file, _) => File.SetLastWriteTimeUtc(file, DateTime.UtcNow));
        Assert.Equal(Outcome.Skipped, end.Outcome);
        Assert.False(File.Exists(paths.Output));
    }

    [Fact]
    public async Task Zurueckgesetztes_Datum_der_Quelle_verwirft_nichts()
    {
        var (end, _) = await ChangeWhileChecking((file, _) => File.SetLastWriteTimeUtc(file, new DateTime(2010, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(Outcome.Encoded, end.Outcome);
    }

    [SkippableFact]
    public async Task Offene_Zwischendatei_verwirft_das_fertige_Ergebnis_nicht()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        Task? release = null;
        var (end, paths) = await ChangeWhileChecking((_, x) =>
        {
            var open = new FileStream(x.Temp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            release = Task.Run(async () => { await Task.Delay(4000); open.Dispose(); });
        }, TimeSpan.FromMinutes(1));
        await release!;
        Assert.Equal(Outcome.Encoded, end.Outcome);
        Assert.True(File.Exists(paths.Output));
    }

    [Fact]
    public async Task Nach_dem_Warten_auf_Platz_gilt_die_Reserve_erneut()
    {
        var (p, _, _) = Library("A.mkv", "B.mkv");
        p.MinFreeSpaceGb = 1;
        var obs = new Obs();
        var encoding = 0;
        var waited = 0;
        obs.OnLine = l => { if (l.Label is "Platz" or "Space") Interlocked.Increment(ref waited); };
        obs.OnProgress = s => { if (s == "Encoding" && Interlocked.Increment(ref encoding) == 1) Thread.Sleep(3000); };
        const long reserve = 1024L * 1024 * 1024;
        var run = new LibraryRun(p, m.Tools, obs)
        {
            Cache = null, WriteStatsLog = false, Parallel = 2, SpaceWaitInterval = TimeSpan.FromMilliseconds(200),
            // Erst knapp über der Reserve, sobald die zweite wartet darunter: sie darf danach nicht mehr beginnen.
            FreeSpace = _ => Volatile.Read(ref waited) == 0 ? reserve + 1024 : reserve - 1,
        };
        await run.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.Equal(1, obs.Files.Count(f => f.End.Outcome == Outcome.Encoded));
        Assert.True(obs.Counters!.DiskFull);
    }

    [Fact]
    public async Task Knapper_Platz_waehrend_ein_anderer_Platz_schreibt_haelt_den_Lauf_nicht_an()
    {
        var (p, _, _) = Library("A.mkv", "B.mkv", "C.mkv");
        p.MinFreeSpaceGb = 1;
        var obs = new Obs();
        var encoding = 0;
        var sleeping = 0;
        obs.OnProgress = s =>
        {
            if (s != "Encoding" || Interlocked.Increment(ref encoding) != 1) return;
            Volatile.Write(ref sleeping, 1);
            // Bis der andere Platz wartet, nicht nach der Uhr: auf einem ausgelasteten PC braucht seine Datei länger.
            SpinWait.SpinUntil(() => obs.Statuses.Any(x => x.Contains("Platz im Ziel") || x.Contains("space in the target")), 60_000);
            Volatile.Write(ref sleeping, 0);
        };
        const long reserve = 1024L * 1024 * 1024;
        await new LibraryRun(p, m.Tools, obs)
        {
            Cache = null, WriteStatsLog = false, Parallel = 2, SpaceWaitInterval = TimeSpan.FromMilliseconds(200),
            // Unter der Reserve nur, solange die lange Kodierung noch schreibt: danach ist wieder Platz.
            FreeSpace = _ => Volatile.Read(ref sleeping) == 1 && !obs.Files.IsEmpty ? reserve - 1 : reserve * 10,
        }.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.Equal(3, obs.Files.Count(f => f.End.Outcome == Outcome.Encoded));
        Assert.False(obs.Counters!.DiskFull);
        Assert.Contains(obs.Statuses, s => s.Contains("Platz im Ziel") || s.Contains("space in the target"));
    }

    [Fact]
    public async Task Knapper_Platz_waehrend_ein_anderer_Platz_noch_prueft_haelt_den_Lauf_nicht_an()
    {
        var (p, _, _) = Library("A.mkv", "B.mkv", "C.mkv");
        p.MinFreeSpaceGb = 1;
        p.FullDecodeTest = true;
        var obs = new Obs();
        var decoding = 0;
        var sleeping = 0;
        // Die erste Prüfung nach dem Kodieren dauert: in der Zeit ist der Platz knapp, danach (ersetzt) wieder frei.
        obs.OnProgress = s =>
        {
            if (s != "Decode" || Interlocked.Increment(ref decoding) != 1) return;
            Volatile.Write(ref sleeping, 1);
            Thread.Sleep(4000);
            Volatile.Write(ref sleeping, 0);
        };
        const long reserve = 1024L * 1024 * 1024;
        await new LibraryRun(p, m.Tools, obs)
        {
            Cache = null, WriteStatsLog = false, Parallel = 2, SpaceWaitInterval = TimeSpan.FromMilliseconds(200),
            FreeSpace = _ => Volatile.Read(ref sleeping) == 1 ? reserve - 1 : reserve * 10,
        }.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.Equal(3, obs.Files.Count(f => f.End.Outcome == Outcome.Encoded));
        Assert.False(obs.Counters!.DiskFull);
    }

    [SkippableFact]
    public async Task Ffmpeg_vor_4_4_wird_nicht_genommen()
    {
        var dir = NewTempDir("r8-alt-");
        await ScriptFfmpeg.CreateAsync(dir, m.Tools);
        var sh = Path.Combine(dir, OperatingSystem.IsWindows() ? "ffmpeg.sh" : "ffmpeg");
        File.WriteAllText(sh, File.ReadAllText(sh).Replace("exec \"$REAL\" \"$@\"",
            "if [ \"$2\" = \"-version\" ]; then echo 'ffmpeg version 4.3.2 Copyright (c) 2000-2021'; exit 0; fi\nexec \"$REAL\" \"$@\""));
        Assert.Null(await FfmpegTools.TryLoadAsync(dir));
        File.WriteAllText(sh, File.ReadAllText(sh).Replace("4.3.2", "n4.4.1"));
        Assert.NotNull(await FfmpegTools.TryLoadAsync(dir));
        Assert.True(FfmpegTools.TooOld("4.3.2"));
        Assert.False(FfmpegTools.TooOld("N-112345-g1234abcd"));
        Assert.False(FfmpegTools.TooOld("7.1-full_build-www.gyan.dev"));
        Assert.False(FfmpegTools.TooOld("2024-03-01-git-abc"));
    }

    [Fact]
    public async Task Pruefung_behaelt_ihre_Ablage_wenn_sich_das_Profil_aendert()
    {
        var root = NewTempDir("r8-vlink-");
        var output = Path.Combine(root, "Ziel");
        var serien = Path.Combine(root, "Serien");
        var alle = Path.Combine(root, "Alle Serien");
        Directory.CreateDirectory(output);
        Directory.CreateDirectory(serien);
        File.Copy(m.Long720, Path.Combine(output, "A.mkv"));
        DataStore.Link(output, serien);
        var p = Profile.Nvidia();
        p.InputDir = serien;
        p.OutputDir = output;
        string? during = null;
        var obs = new Obs();
        // Mitten in der Prüfung verknüpft eine Analyse das Ziel mit einer anderen Quelle („Alle Serien“ käme zuerst).
        obs.OnProgress = s =>
        {
            if (s != "Decode" || during is not null) return;
            DataStore.Link(output, alle);
            during = DataStore.SourceOf(output);
        };
        await new VerifyRun(p, m.Tools, obs).RunAsync(new VerifyOptions { SkipNewerThanMinutes = 0 }, CancellationToken.None);
        Assert.Equal(serien, during);
    }

    [Fact]
    public void Eine_junge_kleine_Datei_ist_auch_ohne_Sperre_zu_neu()
    {
        var root = NewDir();
        // Eben fertig kopiert (Erstellzeit jetzt, Änderungszeit übernommen), aber keine Sperre sichtbar (Linux-Samba).
        Make(root, "Film/film.mkv", 1000, DateTime.UtcNow.AddDays(-3), DateTime.UtcNow.AddMinutes(-2));
        var r = Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], MinBytes = 10_000 });
        Assert.Equal((1, 0), (r.TooNew, r.TooSmall));
        // Kommt nach dem Fenster für junge Dateien wieder dran (dann als "zu klein", wenn sie klein bleibt).
        Assert.NotNull(r.FreshFirstReadyUtc);
        Assert.InRange(r.FreshFirstReadyUtc!.Value, DateTime.UtcNow.AddMinutes(12), DateTime.UtcNow.AddMinutes(14));
    }

    [Fact]
    public void Zeiten_zaehlen_nach_der_Uhr_des_Servers()
    {
        var root = NewDir();
        // Der Server geht eine Stunde nach: eine eben geschriebene Datei trägt eine Zeit von vor einer Stunde (PC-Uhr).
        var f = Make(root, "Film.mkv", 50_000, DateTime.UtcNow.AddMinutes(-61));
        var filter = new ScanFilter { Extensions = [".mkv"], SkipNewerThan = TimeSpan.FromMinutes(30) };
        Assert.Single(Scanner.Find(root, filter).Files);
        Scanner.SkewForTests = d => d.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? TimeSpan.FromMinutes(-60) : null;
        try
        {
            var r = Scanner.Find(root, filter);
            Assert.Empty(r.Files);
            Assert.Equal(1, r.TooNew);
            Assert.True(Scanner.IsFresh(f, filter.SkipNewerThan));
            // Bereit in etwa 29 Minuten, in PC-Zeit zurückgerechnet.
            Assert.InRange(r.FreshFirstReadyUtc!.Value, DateTime.UtcNow.AddMinutes(28), DateTime.UtcNow.AddMinutes(30));
        }
        finally
        {
            Scanner.SkewForTests = null;
        }
    }

    [Fact]
    public void Gleichnamige_Gruppe_wartet_wenn_eine_Quelle_noch_zu_neu_ist()
    {
        var root = NewDir();
        Make(root, "Film/Film.mp4", 50_000);
        var mkv = Make(root, "Film/Film.mkv", 10_000, DateTime.UtcNow);
        var filter = new ScanFilter { Extensions = [".mkv", ".mp4"], SkipNewerThan = TimeSpan.FromMinutes(30) };
        var r = Scanner.Find(root, filter);
        // Sonst würde Film.mp4 kodiert und belegte das Ziel, bevor die (größere) Film.mkv fertig ist.
        Assert.Empty(r.Files);
        Assert.Equal((2, 0), (r.TooNew, r.Duplicates));

        // Ohne Wartezeit im Profil: entsteht die Film.mkv gerade (jung und offen), wartet die Gruppe ebenso.
        File.SetLastWriteTimeUtc(mkv, DateTime.UtcNow.AddDays(-3));
        File.SetCreationTimeUtc(mkv, DateTime.UtcNow);
        var none = new ScanFilter { Extensions = [".mkv", ".mp4"] };
        using (new FileStream(mkv, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var open = Scanner.Find(root, none);
            Assert.Empty(open.Files);
            Assert.Equal(2, open.TooNew);
        }

        // Beide fertig und alt: nur die größte zählt.
        File.SetCreationTimeUtc(mkv, DateTime.UtcNow.AddDays(-3));
        var done = Scanner.Find(root, filter);
        Assert.Equal(new[] { "Film.mp4" }, done.Files.Select(Path.GetFileName).ToArray());
        Assert.Equal((0, 1), (done.TooNew, done.Duplicates));
    }

    [Fact]
    public async Task Gezielt_gewaehlte_Datei_wartet_auf_einen_noch_zu_neuen_Zwilling()
    {
        var (p, input, output) = Library("Film.mp4");
        var mp4 = Path.Combine(input, "Film.mp4");
        Make(input, "Film.mkv", 10_000, DateTime.UtcNow);
        Assert.Equal(1, WorkQueue.Add(output, input, [mp4], "PC1"));
        var obs = new Obs();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        await new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false }
            .RunAsync(cts.Token).WaitAsync(TimeSpan.FromMinutes(1));
        Assert.Empty(obs.Starts);
        Assert.True(obs.Said("Film.mp4 ist noch zu neu"), string.Join(" | ", obs.Statuses));
        Assert.Single(WorkQueue.Read(output));
    }

    [Fact]
    public async Task Neu_eingereiht_waehrend_die_Datei_laeuft_bleibt_der_Eintrag_stehen()
    {
        var (p, input, output) = Library("A.mkv");
        var file = Path.Combine(input, "A.mkv");
        Assert.Equal(1, WorkQueue.Add(output, input, [file], "PC1"));
        using var cts = new CancellationTokenSource();
        var obs = new Obs();
        var encoding = 0;
        // Erneut eingereiht (neue Kennung), während die Datei läuft; der zweite Platz liest den Eintrag, dann Abbruch: kein Ende „erledigt“.
        obs.OnStart = _ => WorkQueue.Add(output, input, [file], "PC1");
        obs.OnProgress = s =>
        {
            if (s != "Encoding" || Interlocked.Increment(ref encoding) != 1) return;
            Thread.Sleep(7000);
            cts.Cancel();
        };
        await new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false, Parallel = 2, QueueIdlePoll = TimeSpan.FromMilliseconds(200) }
            .RunAsync(cts.Token).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.Contains(WorkQueue.Read(output), e => e.Relative == "A.mkv");
    }

    [Fact]
    public async Task Ordner_Eintrag_zaehlt_alle_Folgen_gleich_in_die_Gesamtzahl()
    {
        var (p, input, output) = Library(Path.Combine("Serie", "S01E01.mkv"), Path.Combine("Serie", "S01E02.mkv"), Path.Combine("Serie", "S01E03.mkv"));
        Assert.Equal(1, WorkQueue.Add(output, input, [Path.Combine(input, "Serie")], "PC1"));
        var obs = new Obs();
        await new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false }
            .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.Equal(3, obs.Files.Count(f => f.End.Outcome == Outcome.Encoded));
        // Nicht 1 von 1, 2 von 2, 3 von 3 (100 %, 50 %, 67 % …).
        Assert.Equal(new[] { 3, 3, 3 }, obs.Starts.Select(s => s.Total).ToArray());
        Assert.Equal(3, obs.Counters!.Total);
    }

    [Fact]
    public async Task Uebernimmt_ein_anderer_PC_die_Sperre_beim_Kodieren_wird_das_Ergebnis_verworfen()
    {
        var (p, input, output) = Library("Film.mkv");
        var paths = new LibraryPaths(input, output, Path.Combine(input, "Film.mkv"));
        var obs = new Obs();
        var taken = 0;
        // Mitten im Kodieren schreibt ein anderer PC seine Kennung in die Sperre (z. B. nach einem NAS-Aussetzer für verwaist gehalten).
        obs.OnProgress = _ =>
        {
            if (Directory.Exists(paths.Lock) && Interlocked.Exchange(ref taken, 1) == 0)
                File.WriteAllText(Path.Combine(paths.Lock, "info.txt"), "PC-2\nfremde-kennung\n");
        };
        await new LibraryRun(p, m.Tools, obs) { Cache = null, WriteStatsLog = false }
            .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.Equal(1, taken);
        var end = Assert.Single(obs.Files).End;
        // Das eigene Ergebnis darf die Datei des anderen PCs nicht überschreiben.
        Assert.Equal(Outcome.OtherPc, end.Outcome);
        Assert.False(File.Exists(paths.Output), end.Message);
        // Die Sperre gehört weiter dem anderen PC: dieser Lauf räumt sie nicht weg.
        Assert.Contains("fremde-kennung", File.ReadAllText(Path.Combine(paths.Lock, "info.txt")));
    }

    [Fact]
    public async Task Verschwundene_Datei_ist_uebersprungen_und_kein_Fehler()
    {
        var (p, input, output) = Library("Da.mkv");
        var gone = Path.Combine(input, "Weg.mkv");
        var run = new LibraryRun(p, m.Tools, new Obs()) { Cache = null, WriteStatsLog = true };
        var (end, reason) = await run.ProcessFileAsync(gone, CancellationToken.None);
        Assert.Equal(Outcome.Skipped, end.Outcome);
        Assert.Equal("nicht mehr vorhanden", reason);
        Assert.Contains("Nicht mehr vorhanden", end.Message);
        Assert.Null(ErrorMarks.Get(new LibraryPaths(input, output, gone), 0));
    }

    [SkippableFact]
    public async Task Freier_Platz_nimmt_einen_neuen_Auftrag_waehrend_der_andere_noch_arbeitet()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Anhalten einzelner Dateien nur unter Windows.");
        var (p, input, output) = Library("Lang.mkv", "Neu.mkv");
        Assert.Equal(1, WorkQueue.Add(output, input, [Path.Combine(input, "Lang.mkv")], "PC1"));
        var obs = new Obs();
        LibraryRun? run = null;
        var longSlot = -1;
        obs.OnStart = s =>
        {
            if (!s.RelativePath.Contains("Lang")) return;
            longSlot = s.Slot;
            // Die lange Datei hält ihren Platz: einzeln angehalten, sobald der Platz sie führt.
            _ = Task.Run(async () =>
            {
                while (!run!.PauseFile(s.Slot)) await Task.Delay(2);
            });
        };
        run = new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, Parallel = 2, WriteStatsLog = false, QueueIdlePoll = TimeSpan.FromMilliseconds(200) };
        var task = run.RunAsync(CancellationToken.None);
        try
        {
            await Until(() => longSlot >= 0 && run.IsFilePaused(longSlot));
            await Task.Delay(500);
            // Der Rechtsklick-Auftrag kommt erst, nachdem der zweite Platz nichts mehr zu tun hatte.
            Assert.Equal(1, WorkQueue.Add(output, input, [Path.Combine(input, "Neu.mkv")], "PC1"));
            await Until(() => obs.Files.Any(f => f.Start.RelativePath.Contains("Neu")));
            Assert.Equal(Outcome.Encoded, obs.Files.Single(f => f.Start.RelativePath.Contains("Neu")).End.Outcome);
            Assert.DoesNotContain(obs.Files, f => f.Start.RelativePath.Contains("Lang"));
            Assert.False(task.IsCompleted);
        }
        finally
        {
            run.ResumeFile(longSlot);
        }
        await task.WaitAsync(TimeSpan.FromMinutes(3));
        Assert.Equal(2, obs.Files.Count(f => f.End.Outcome == Outcome.Encoded));
        Assert.Empty(WorkQueue.Read(output));
        Assert.False(obs.Cancelled);
    }

    [Fact]
    public async Task Ohne_Arbeit_endet_ein_Lauf_mit_mehreren_Plaetzen_trotzdem()
    {
        var (p, input, output) = Library("Film.mkv");
        Assert.Equal(1, WorkQueue.Add(output, input, [Path.Combine(input, "Film.mkv")], "PC1"));
        var obs = new Obs();
        await new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, Parallel = 3, WriteStatsLog = false, QueueIdlePoll = TimeSpan.FromMilliseconds(100) }
            .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(2));
        Assert.Equal(Outcome.Encoded, Assert.Single(obs.Files).End.Outcome);
        Assert.False(obs.Cancelled);
    }

    [Fact]
    public void Zeitstempel_weit_in_der_Zukunft_halten_eine_Datei_nicht_tagelang_zurueck()
    {
        var root = NewDir();
        Make(root, "Zukunft.mkv", 50_000, DateTime.UtcNow.AddDays(3));
        var r = Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], SkipNewerThan = TimeSpan.FromMinutes(30) });
        Assert.Equal(new[] { "Zukunft.mkv" }, r.Files.Select(Path.GetFileName).ToArray());
        Assert.Equal(0, r.TooNew);

        // Wenige Minuten voraus (Uhren nicht ganz gleich): zählt weiter als frisch.
        var root2 = NewDir();
        Make(root2, "Bald.mkv", 50_000, DateTime.UtcNow.AddMinutes(3));
        Assert.Equal(1, Scanner.Find(root2, new ScanFilter { Extensions = [".mkv"], SkipNewerThan = TimeSpan.FromMinutes(30) }).TooNew);
    }

    [Fact]
    public void Bereitzeit_an_einem_anderen_Tag_nennt_das_Datum()
    {
        var now = new DateTime(2026, 12, 8, 22, 0, 0);
        Assert.Equal("gegen 23:30", LibraryRun.Around(new DateTime(2026, 12, 8, 23, 30, 0), now).De);
        var (de, en) = LibraryRun.Around(new DateTime(2026, 12, 9, 0, 30, 0), now);
        Assert.Equal("am 09.12. gegen 00:30", de);
        Assert.Equal("on 09.12. around 00:30", en);
    }

    [SkippableFact]
    public void Nur_eine_Sperre_gilt_als_wird_geschrieben()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Freigabe-Sperren nur unter Windows.");
        var root = NewDir();
        var f = Make(root, "Film.mkv", 1000);
        Assert.False(Scanner.StillBeingWritten(f));
        using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.True(Scanner.StillBeingWritten(f));
        // Fehlende Datei oder ein Ordner (Zugriff verweigert): kein "wird geschrieben", sonst bliebe der Auftrag Stunden "zu neu".
        Assert.False(Scanner.StillBeingWritten(Path.Combine(root, "fehlt.mkv")));
        Assert.False(Scanner.StillBeingWritten(root));
    }
}
