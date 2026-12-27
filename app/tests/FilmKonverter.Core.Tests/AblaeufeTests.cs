using System.Reflection;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

public sealed class AblaeufeTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 20, 0, 0);

    [Fact]
    public void Von_Hand_pausiert_Spiel_startet_Fortsetzen_bleibt_fortgesetzt()
    {
        var s = new AutoPauseState();
        Assert.Equal(AutoPauseAction.None, s.Decide(true, true, paused: false, busy: false, T0));
        s.UserToggled();
        Assert.False(s.ManualOverride);
        Assert.Equal(AutoPauseAction.None, s.Decide(true, true, paused: true, busy: true, T0.AddSeconds(5)));

        s.UserToggled();
        Assert.True(s.ManualOverride);
        for (var i = 2; i <= 50; i++)
            Assert.Equal(AutoPauseAction.None, s.Decide(true, true, paused: false, busy: true, T0.AddSeconds(5 * i)));

        Assert.Equal(AutoPauseAction.None, s.Decide(true, true, false, busy: false, T0.AddMinutes(10)));
        Assert.False(s.ManualOverride);
        Assert.Equal(AutoPauseAction.Pause, s.Decide(true, true, false, busy: true, T0.AddMinutes(11)));
    }

    [Fact]
    public void Von_Hand_pausiert_ohne_Spiel_bleibt_ohne_Uebersteuerung()
    {
        var s = new AutoPauseState();
        Assert.Equal(AutoPauseAction.None, s.Decide(true, true, paused: false, busy: false, T0));
        s.UserToggled();
        Assert.False(s.ManualOverride);
        Assert.Equal(AutoPauseAction.None, s.Decide(true, true, paused: true, busy: false, T0.AddMinutes(5)));
        s.UserToggled();
        Assert.False(s.ManualOverride);
        Assert.Equal(AutoPauseAction.Pause, s.Decide(true, true, paused: false, busy: true, T0.AddMinutes(6)));
    }

    private static string NewDir()
    {
        var dir = Path.Combine(TestTemp.Root, "ablauf-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Belegt_heisst_Zugriff_verweigert_oder_Freigabeverletzung()
    {
        Assert.True(FileReplace.IsInUse(new UnauthorizedAccessException()));
        Assert.True(FileReplace.IsInUse(new IOException("belegt", unchecked((int)0x80070020))));
        Assert.True(FileReplace.IsInUse(new IOException("gesperrt", unchecked((int)0x80070021))));
        Assert.False(FileReplace.IsInUse(new IOException("voll", unchecked((int)0x80070070))));
        Assert.False(FileReplace.IsInUse(new FileNotFoundException("weg")));
        Assert.False(FileReplace.IsInUse(new InvalidOperationException()));
    }

    [SkippableFact]
    public async Task Ersetzen_wartet_bis_ein_Player_die_Datei_freigibt()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var dir = NewDir();
        FileStream? holder = null;
        try
        {
            var target = Path.Combine(dir, "Film.mkv");
            var temp = Path.Combine(dir, "Film.part.mkv");
            File.WriteAllText(target, "alt");
            File.WriteAllText(temp, "neu");
            holder = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
            var held = holder;
            // Eigener Thread statt Task.Run: auf einem ausgelasteten Build-Rechner kam die Freigabe über den Thread-Pool
            // erst nach allen Versuchen (5 × Wartezeit), der Test scheiterte dann ohne Fehler im Code.
            var release = new Thread(() => { Thread.Sleep(150); held.Dispose(); }) { IsBackground = true };
            release.Start();
            await FileReplace.MoveAsync(temp, target, TimeSpan.FromMilliseconds(400), CancellationToken.None);
            release.Join();
            Assert.Equal("neu", File.ReadAllText(target));
            Assert.False(File.Exists(temp));
        }
        finally
        {
            // Erst die Datei schließen: sonst verdeckt der Fehler beim Löschen den eigentlichen.
            holder?.Dispose();
            Directory.Delete(dir, true);
        }
    }

    [SkippableFact]
    public async Task Ersetzen_gibt_nach_einigen_Versuchen_auf_und_laesst_beide_Dateien_stehen()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var dir = NewDir();
        try
        {
            var target = Path.Combine(dir, "Film.mkv");
            var temp = Path.Combine(dir, "Film.part.mkv");
            File.WriteAllText(target, "alt");
            File.WriteAllText(temp, "neu");
            Exception ex;
            using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                ex = await Assert.ThrowsAnyAsync<Exception>(() => FileReplace.MoveAsync(temp, target, TimeSpan.FromMilliseconds(10), CancellationToken.None));
            Assert.True(FileReplace.IsInUse(ex));
            Assert.Equal("alt", File.ReadAllText(target));
            Assert.Equal("neu", File.ReadAllText(temp));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}

[Collection("media")]
public sealed class AblaeufeMediaTests(TestMedia m)
{
    private sealed class Watch : IRunObserver
    {
        private readonly object _lock = new();
        public List<FileStart> Starts { get; } = [];
        public List<FileEnd> Ends { get; } = [];
        public List<string> Statuses { get; } = [];
        public bool? Cancelled { get; private set; }
        public Action<FileStart, FileEnd>? OnFinished { get; init; }
        public Action<FileStart>? OnStarted { get; init; }
        public Action<InfoLine>? OnLine { get; init; }
        public void ScanStarted(string folder) { }
        public void ScanDone(int total) { }
        public void FileStarted(FileStart start)
        {
            lock (_lock) Starts.Add(start);
            OnStarted?.Invoke(start);
        }
        public void Line(InfoLine line) => OnLine?.Invoke(line);
        public void Progress(string stage, ProgressInfo info) { }
        public void FileFinished(FileStart start, FileEnd end)
        {
            lock (_lock) Ends.Add(end);
            OnFinished?.Invoke(start, end);
        }
        public Action? OnRunFinished { get; init; }
        public void RunFinished(RunCounters counters, bool cancelled) { Cancelled = cancelled; OnRunFinished?.Invoke(); }
        public void Status(string text) { lock (_lock) Statuses.Add(text); }
        public bool SawStatus(string part) { lock (_lock) return Statuses.Any(s => s.Contains(part, StringComparison.OrdinalIgnoreCase)); }
    }

    private Profile NewProfile(out string input, out string output)
    {
        var root = Path.Combine(m.Dir, "ablauf-" + Guid.NewGuid().ToString("N")[..6]);
        input = Path.Combine(root, "in");
        output = Path.Combine(root, "out");
        Directory.CreateDirectory(Path.Combine(input, "Serie"));
        Directory.CreateDirectory(output);
        var p = Profile.Cpu();
        p.Name = "Test";
        p.InputDir = input;
        p.OutputDir = output;
        p.CpuPreset = "ultrafast";
        p.Quality = 30;
        p.MinSizeMb = 0;
        p.SkipNewerThanMinutes = 0;
        p.MinFreeSpaceGb = 0;
        p.EarlyAbortPercent = 0;
        return p;
    }

    // Ein ffmpeg, das sofort mit der übergebenen Meldung scheitert; ffprobe bleibt echt.
    private async Task<FfmpegTools> FailingFfmpeg(string message)
    {
        var tools = await FfmpegTools.TryLoadAsync(m.Tools.Folder) ?? throw new InvalidOperationException("ffmpeg fehlt");
        var dir = Path.Combine(m.Dir, "fake-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);
        string path;
        if (OperatingSystem.IsWindows())
        {
            path = Path.Combine(dir, "ffmpeg.cmd");
            File.WriteAllText(path, "@echo " + message + " 1>&2\r\n@exit /b 1\r\n");
        }
        else
        {
            path = Path.Combine(dir, "ffmpeg");
            File.WriteAllText(path, "#!/bin/sh\necho '" + message + "' >&2\nexit 1\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        typeof(FfmpegTools).GetField("<FfmpegPath>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tools, path);
        return tools;
    }

    private static void SetHalt(LibraryRun run) =>
        typeof(LibraryRun).GetField("_halt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(run, true);

    [Fact]
    public async Task Spaeter_eingereihte_Datei_die_schon_dran_war_kommt_noch_einmal_dran()
    {
        var p = NewProfile(out var input, out var output);
        p.SkipHevc = true;
        var file = Path.Combine(input, "Serie", "S01E01.mkv");
        File.Copy(m.Hevc8, file);
        var added = 0;
        var w = new Watch
        {
            // Wie Bibliothek → Probleme → Kodieren im Dauerbetrieb: die Datei war in diesem Lauf schon dran.
            OnFinished = (_, _) => { if (Interlocked.Increment(ref added) == 1) Assert.Equal(1, WorkQueue.Add(output, input, [file], "PC1")); },
        };
        await new LibraryRun(p, m.Tools, w) { UseQueue = true, Cache = null, WriteStatsLog = false }.RunAsync(CancellationToken.None);

        Assert.Equal(2, w.Starts.Count);
        Assert.All(w.Starts, s => Assert.Equal(file, s.FullPath));
        Assert.All(w.Starts, s => Assert.True(s.Total >= s.Number));
        Assert.Empty(WorkQueue.Read(output));
    }

    // Zwischen dem letzten Lesen und dem Ende eingereiht: der Aufrufer muss erkennen, dass dieser Auftrag noch offen ist.
    [Fact]
    public async Task Am_Laufende_eingereihter_Auftrag_gilt_nicht_als_gelesen()
    {
        var p = NewProfile(out var input, out var output);
        p.SkipHevc = true;
        var first = Path.Combine(input, "Serie", "S01E01.mkv");
        var late = Path.Combine(input, "Serie", "S01E02.mkv");
        File.Copy(m.Hevc8, first);
        Assert.Equal(1, WorkQueue.Add(output, input, [first], FileLock.ComputerName));
        var early = Assert.Single(WorkQueue.ReadFor(output, input)).Id;
        var w = new Watch
        {
            OnRunFinished = () => { File.Copy(m.Hevc8, late); Assert.Equal(1, WorkQueue.Add(output, input, [late], FileLock.ComputerName)); },
        };
        var run = new LibraryRun(p, m.Tools, w) { UseQueue = true, Cache = null, WriteStatsLog = false };
        await run.RunAsync(CancellationToken.None);
        Assert.Contains(early, run.SeenQueueIds);
        Assert.DoesNotContain(Assert.Single(WorkQueue.ReadFor(output, input)).Id, run.SeenQueueIds);
    }

    [Fact]
    public async Task Waehrend_des_Kodierens_hier_eingereihte_Datei_kommt_nicht_noch_einmal_dran()
    {
        var p = NewProfile(out var input, out var output);
        p.SkipHevc = true;
        var file = Path.Combine(input, "Serie", "S01E01.mkv");
        File.Copy(m.Hevc8, file);
        // Von diesem PC eingereiht, während die Datei läuft; gelesen wird der Eintrag erst danach.
        var w = new Watch { OnStarted = _ => Assert.Equal(1, WorkQueue.Add(output, input, [file], FileLock.ComputerName)) };
        await new LibraryRun(p, m.Tools, w) { UseQueue = true, Cache = null, WriteStatsLog = false }.RunAsync(CancellationToken.None);

        Assert.Single(w.Starts);
        Assert.Empty(WorkQueue.Read(output));
    }

    [Fact]
    public async Task Voller_Datentraeger_beim_Kodieren_haelt_den_Lauf_an()
    {
        var p = NewProfile(out var input, out _);
        File.Copy(m.Sdr8, Path.Combine(input, "Serie", "A.mkv"));
        File.Copy(m.Sdr8, Path.Combine(input, "Serie", "B.mkv"));
        var tools = await FailingFfmpeg("No space left on device");
        var w = new Watch();
        var run = new LibraryRun(p, tools, w) { Cache = null, WriteStatsLog = false };
        await run.RunAsync(CancellationToken.None);

        Assert.True(run.Counters.DiskFull);
        var start = Assert.Single(w.Starts);
        Assert.Equal(Outcome.Error, Assert.Single(w.Ends).Outcome);
        // Gilt als abgebrochen: nur so fährt der PC nach „Speicher voll“ nicht herunter (RunViewModel, Aktion nach dem Lauf).
        Assert.True(w.Cancelled);
        Assert.True(w.SawStatus("Platz") || w.SawStatus("space"));
        Assert.Null(ErrorMarks.Get(new LibraryPaths(p.InputDir, p.OutputDir, start.FullPath), new FileInfo(start.FullPath).Length));
    }

    [Fact]
    public async Task Angehalten_waehrend_auf_das_Zeitfenster_gewartet_wird_endet_der_Lauf()
    {
        var p = NewProfile(out _, out _);
        var from = TimeSpan.FromTicks((DateTime.Now.TimeOfDay + TimeSpan.FromHours(3)).Ticks % TimeSpan.TicksPerDay);
        var to = TimeSpan.FromTicks((from + TimeSpan.FromHours(1)).Ticks % TimeSpan.TicksPerDay);
        var w = new Watch();
        var run = new LibraryRun(p, m.Tools, w) { Cache = null, WriteStatsLog = false, Window = new TimeWindow(from, to), WindowPollInterval = TimeSpan.FromMilliseconds(20) };
        using var cts = new CancellationTokenSource();
        var task = run.RunAsync(cts.Token);
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!w.SawStatus("Zeitfenster") && !w.SawStatus("time window") && DateTime.UtcNow < until) await Task.Delay(20);
        Assert.True(w.SawStatus("Zeitfenster") || w.SawStatus("time window"));

        SetHalt(run);
        var done = await Task.WhenAny(task, Task.Delay(5000));
        cts.Cancel();
        Assert.Same(task, done);
        await task;
        Assert.True(w.Cancelled);
    }

    // Nach der letzten Datei ist das Fenster zu oder der Platz knapp: trotzdem fertig, sonst wartet das Herunterfahren bis zum nächsten Abend.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task Nach_der_letzten_Datei_endet_der_Lauf_sofort(bool window, bool useQueue)
    {
        var p = NewProfile(out var input, out _);
        p.SkipHevc = true;
        File.Copy(m.Hevc8, Path.Combine(input, "Serie", "S01E01.mkv"));
        var ended = false;
        LibraryRun? run = null;
        var from = TimeSpan.FromTicks((DateTime.Now.TimeOfDay + TimeSpan.FromHours(3)).Ticks % TimeSpan.TicksPerDay);
        var to = TimeSpan.FromTicks((from + TimeSpan.FromHours(1)).Ticks % TimeSpan.TicksPerDay);
        var w = new Watch { OnFinished = (_, _) => { ended = true; if (window) run!.Window = new TimeWindow(from, to); } };
        if (!window) p.MinFreeSpaceGb = 1;
        run = new LibraryRun(p, m.Tools, w) { UseQueue = useQueue, Cache = null, WriteStatsLog = false, WindowPollInterval = TimeSpan.FromMilliseconds(20), FreeSpace = _ => ended ? 1 : long.MaxValue / 2 };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await run.RunAsync(cts.Token);
        Assert.True(ended);
        Assert.False(cts.IsCancellationRequested);
        Assert.False(run.Counters.DiskFull);
        Assert.False(w.Cancelled);
    }

    // Der letzte Auftrag kam aus der Warteschlange: er steht beim Fensterende noch darin und darf das Ende nicht aufhalten.
    [Theory]
    [InlineData(1, false, true)]
    [InlineData(2, false, true)]
    [InlineData(1, true, false)]
    public async Task Nach_dem_letzten_Auftrag_der_Warteschlange_endet_der_Lauf_sofort(int slots, bool queueOnly, bool window)
    {
        var p = NewProfile(out var input, out var output);
        p.SkipHevc = true;
        var (first, second) = (Path.Combine(input, "Serie", "S01E01.mkv"), Path.Combine(input, "Serie", "S01E02.mkv"));
        File.Copy(m.Hevc8, first);
        if (queueOnly) Assert.Equal(1, WorkQueue.Add(output, input, [first], FileLock.ComputerName));
        var last = queueOnly ? first : second;
        var ended = false;
        LibraryRun? run = null;
        var from = TimeSpan.FromTicks((DateTime.Now.TimeOfDay + TimeSpan.FromHours(3)).Ticks % TimeSpan.TicksPerDay);
        var to = TimeSpan.FromTicks((from + TimeSpan.FromHours(1)).Ticks % TimeSpan.TicksPerDay);
        var w = new Watch
        {
            OnStarted = s =>
            {
                if (s.FullPath == first && !queueOnly)
                {
                    File.Copy(m.Hevc8, second);
                    Assert.Equal(1, WorkQueue.Add(output, input, [second], FileLock.ComputerName));
                }
                if (s.FullPath == second && window) run!.Window = new TimeWindow(from, to);
            },
            OnFinished = (s, _) => ended |= s.FullPath == last,
        };
        if (!window) p.MinFreeSpaceGb = 1;
        run = new LibraryRun(p, m.Tools, w)
        {
            Parallel = slots, UseQueue = !queueOnly, QueueOnly = queueOnly, Cache = null, WriteStatsLog = false, WindowPollInterval = TimeSpan.FromMilliseconds(20),
            FreeSpace = _ => ended ? 1 : long.MaxValue / 2,
        };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await run.RunAsync(cts.Token);
        Assert.True(ended);
        Assert.False(cts.IsCancellationRequested);
        Assert.False(run.Counters.DiskFull);
        Assert.False(w.Cancelled);
        Assert.Empty(WorkQueue.Read(output));
    }

    // Während die Datei über die normale Liste läuft, wird sie auch noch eingereiht: der Lauf deckt den Eintrag ab und endet.
    [Fact]
    public async Task Laufende_Datei_zusaetzlich_eingereiht_haelt_das_Ende_nicht_auf()
    {
        var p = NewProfile(out var input, out var output);
        p.SkipHevc = true;
        var file = Path.Combine(input, "Serie", "S01E01.mkv");
        File.Copy(m.Hevc8, file);
        LibraryRun? run = null;
        var from = TimeSpan.FromTicks((DateTime.Now.TimeOfDay + TimeSpan.FromHours(3)).Ticks % TimeSpan.TicksPerDay);
        var to = TimeSpan.FromTicks((from + TimeSpan.FromHours(1)).Ticks % TimeSpan.TicksPerDay);
        var w = new Watch
        {
            OnStarted = _ =>
            {
                Assert.Equal(1, WorkQueue.Add(output, input, [file], FileLock.ComputerName));
                run!.Window = new TimeWindow(from, to);
            },
        };
        run = new LibraryRun(p, m.Tools, w) { UseQueue = true, Cache = null, WriteStatsLog = false, WindowPollInterval = TimeSpan.FromMilliseconds(20) };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await run.RunAsync(cts.Token);
        Assert.False(cts.IsCancellationRequested);
        Assert.Single(w.Ends);
        Assert.Empty(WorkQueue.Read(output));
    }

    // Dasselbe, wenn der ganze Ordner eingereiht wird oder ein anderer PC die Datei einreiht.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ordner_oder_anderer_PC_haelt_das_Ende_nicht_auf(bool folder)
    {
        var p = NewProfile(out var input, out var output);
        p.SkipHevc = true;
        var file = Path.Combine(input, "Serie", "S01E01.mkv");
        File.Copy(m.Hevc8, file);
        LibraryRun? run = null;
        var from = TimeSpan.FromTicks((DateTime.Now.TimeOfDay + TimeSpan.FromHours(3)).Ticks % TimeSpan.TicksPerDay);
        var to = TimeSpan.FromTicks((from + TimeSpan.FromHours(1)).Ticks % TimeSpan.TicksPerDay);
        var w = new Watch
        {
            OnStarted = _ =>
            {
                Assert.Equal(1, WorkQueue.Add(output, input, [folder ? Path.Combine(input, "Serie") : file], folder ? FileLock.ComputerName : "PC-ANDERS"));
                run!.Window = new TimeWindow(from, to);
            },
        };
        run = new LibraryRun(p, m.Tools, w) { UseQueue = true, Cache = null, WriteStatsLog = false, WindowPollInterval = TimeSpan.FromMilliseconds(20) };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await run.RunAsync(cts.Token);
        Assert.False(cts.IsCancellationRequested);
        Assert.Single(w.Ends);
        Assert.Empty(WorkQueue.Read(output));
    }

    // Ein später eingereihter Ordner verlangt für eine schon fertige Datei einen weiteren Versuch: der Lauf darf ihn nicht als erledigt austragen.
    [Fact]
    public async Task Ordner_mit_schon_fertiger_Datei_bleibt_bis_zum_weiteren_Versuch_in_der_Warteschlange()
    {
        var p = NewProfile(out var input, out var output);
        p.SkipHevc = true;
        var (first, second) = (Path.Combine(input, "Serie", "S01E01.mkv"), Path.Combine(input, "Serie", "S01E02.mkv"));
        var gate = Path.Combine(input, "Zuletzt", "Z.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(gate)!);
        File.Copy(m.Hevc8, second);
        File.Copy(m.Hevc8, gate);
        LibraryRun? run = null;
        var from = TimeSpan.FromTicks((DateTime.Now.TimeOfDay + TimeSpan.FromHours(3)).Ticks % TimeSpan.TicksPerDay);
        var to = TimeSpan.FromTicks((from + TimeSpan.FromHours(1)).Ticks % TimeSpan.TicksPerDay);
        var w = new Watch
        {
            OnStarted = s =>
            {
                if (s.FullPath == gate)
                {
                    File.Copy(m.Hevc8, first);
                    Assert.Equal(1, WorkQueue.Add(output, input, [Path.Combine(input, "Serie")], FileLock.ComputerName));
                }
                else if (s.FullPath == first) run!.Window = new TimeWindow(from, to);
            },
        };
        run = new LibraryRun(p, m.Tools, w) { UseQueue = true, Cache = null, WriteStatsLog = false, WindowPollInterval = TimeSpan.FromMilliseconds(20) };
        using var cts = new CancellationTokenSource();
        var task = run.RunAsync(cts.Token);
        await Task.WhenAny(task, Task.Delay(6000));
        Assert.False(task.IsCompleted);
        Assert.Single(WorkQueue.Read(output));
        run.Window = null;
        await task.WaitAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(4, w.Ends.Count); // E02, Z, E01 und E02 noch einmal
        Assert.Empty(WorkQueue.Read(output));
    }

    // Im Aussetzer der gemeinsamen Ablage wirkt die Warteschlange leer: der Lauf darf sich dann nicht für fertig halten.
    [Fact]
    public async Task Bei_ausgefallener_Ablage_gilt_die_Warteschlange_nicht_als_leer()
    {
        var p = NewProfile(out var input, out var output);
        p.SkipHevc = true;
        var (first, second) = (Path.Combine(input, "Serie", "S01E01.mkv"), Path.Combine(input, "Serie", "S01E02.mkv"));
        File.Copy(m.Hevc8, first);
        LibraryRun? run = null;
        var from = TimeSpan.FromTicks((DateTime.Now.TimeOfDay + TimeSpan.FromHours(3)).Ticks % TimeSpan.TicksPerDay);
        var to = TimeSpan.FromTicks((from + TimeSpan.FromHours(1)).Ticks % TimeSpan.TicksPerDay);
        var w = new Watch
        {
            OnStarted = _ =>
            {
                if (File.Exists(second)) return;
                File.Copy(m.Hevc8, second);
                Assert.Equal(1, WorkQueue.Add(output, input, [second], FileLock.ComputerName));
                run!.Window = new TimeWindow(from, to);
                DataStore.OutageForTests(output);
            },
        };
        run = new LibraryRun(p, m.Tools, w) { UseQueue = true, Cache = null, WriteStatsLog = false, WindowPollInterval = TimeSpan.FromMilliseconds(20) };
        try
        {
            var task = run.RunAsync(CancellationToken.None);
            Assert.NotSame(task, await Task.WhenAny(task, Task.Delay(6000)));
            DataStore.ResetUsable();
            run.Window = null;
            await task.WaitAsync(TimeSpan.FromMinutes(1));
        }
        finally { DataStore.ResetUsable(); }
        Assert.Equal(2, w.Ends.Count);
        Assert.Empty(WorkQueue.Read(output));
    }

    [Fact]
    public async Task Angehalten_waehrend_der_Pause_endet_der_Lauf()
    {
        var p = NewProfile(out var input, out _);
        File.Copy(m.Sdr8, Path.Combine(input, "Serie", "A.mkv"));
        var w = new Watch();
        var run = new LibraryRun(p, m.Tools, w) { Cache = null, WriteStatsLog = false };
        run.Pause();
        using var cts = new CancellationTokenSource();
        var task = run.RunAsync(cts.Token);
        await Task.Delay(300);
        Assert.False(task.IsCompleted);

        SetHalt(run);
        var done = await Task.WhenAny(task, Task.Delay(5000));
        cts.Cancel();
        Assert.Same(task, done);
        await task;
        Assert.Empty(w.Starts);
    }

    private (Profile P, string File, LibraryPaths Paths) BrokenTarget()
    {
        var p = NewProfile(out var input, out var output);
        var file = Path.Combine(input, "Serie", "Film.mkv");
        File.Copy(m.Sdr8, file);
        var paths = new LibraryPaths(input, output, file);
        Directory.CreateDirectory(paths.TargetDir);
        File.WriteAllBytes(paths.Output, new byte[100]);
        return (p, file, paths);
    }

    [Fact]
    public async Task Kaputte_kleine_Zieldatei_ersetzt_zaehlt_keinen_negativen_Gewinn()
    {
        var (p, file, paths) = BrokenTarget();
        var run = new LibraryRun(p, m.Tools, new Watch()) { Cache = null, WriteStatsLog = false };
        var (end, _) = await run.ProcessFileAsync(file, CancellationToken.None);
        Assert.Equal(Outcome.Replaced, end.Outcome);
        Assert.True(new FileInfo(paths.Output).Length > 100);
        Assert.Equal(0, end.GainBytes);
    }

    [SkippableFact]
    public async Task Geoeffnete_Zieldatei_wird_kein_Fehlversuch_und_bleibt_erhalten()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var (p, file, paths) = BrokenTarget();
        var run = new LibraryRun(p, m.Tools, new Watch()) { Cache = null, WriteStatsLog = false, MoveRetryDelay = TimeSpan.FromMilliseconds(20), HeldOpenWait = TimeSpan.Zero };
        FileEnd end;
        using (new FileStream(paths.Output, FileMode.Open, FileAccess.Read, FileShare.Read))
            (end, _) = await run.ProcessFileAsync(file, CancellationToken.None);

        Assert.Equal(Outcome.Error, end.Outcome);
        Assert.True(end.Message.Contains("geöffnet") || end.Message.Contains("is open"), end.Message);
        Assert.Null(ErrorMarks.Get(paths, new FileInfo(file).Length));
        Assert.Equal(100, new FileInfo(paths.Output).Length);
        Assert.False(File.Exists(paths.Temp));
    }

    [SkippableFact]
    public async Task Wird_die_geoeffnete_Zieldatei_frei_ersetzt_das_fertige_Ergebnis_sie()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var (p, file, paths) = BrokenTarget();
        var waiting = new TaskCompletionSource();
        var w = new Watch { OnLine = l => { if (l.Label is "Warten" or "Waiting") waiting.TrySetResult(); } };
        var run = new LibraryRun(p, m.Tools, w) { Cache = null, WriteStatsLog = false, MoveRetryDelay = TimeSpan.FromMilliseconds(20),
            HeldOpenWait = TimeSpan.FromMinutes(2), HeldOpenRetry = TimeSpan.FromMilliseconds(200) };
        var open = new FileStream(paths.Output, FileMode.Open, FileAccess.Read, FileShare.Read);
        var task = run.ProcessFileAsync(file, CancellationToken.None);
        // Erst freigeben, wenn das fertige Ergebnis auf die Datei wartet.
        await Task.WhenAny(waiting.Task, task, Task.Delay(TimeSpan.FromMinutes(2)));
        await Task.Delay(500);
        open.Dispose();
        var (end, _) = await task;
        Assert.Equal(Outcome.Replaced, end.Outcome);
        Assert.True(new FileInfo(paths.Output).Length > 100);
    }

    [SkippableFact]
    public async Task Wird_die_Quelle_ersetzt_waehrend_die_Zieldatei_offen_ist_wird_das_Ergebnis_verworfen()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var (p, file, paths) = BrokenTarget();
        var waiting = new TaskCompletionSource();
        var w = new Watch { OnLine = l => { if (l.Label is "Warten" or "Waiting") waiting.TrySetResult(); } };
        var run = new LibraryRun(p, m.Tools, w) { Cache = null, WriteStatsLog = false, MoveRetryDelay = TimeSpan.FromMilliseconds(20),
            HeldOpenWait = TimeSpan.FromMinutes(2), HeldOpenRetry = TimeSpan.FromMilliseconds(200) };
        var before = File.ReadAllBytes(paths.Output);
        using (new FileStream(paths.Output, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var task = run.ProcessFileAsync(file, CancellationToken.None);
            await Task.WhenAny(waiting.Task, task, Task.Delay(TimeSpan.FromMinutes(2)));
            Assert.True(waiting.Task.IsCompleted);
            // Radarr/Sonarr ersetzt die Quelle, während ein Player die Zieldatei offen hält.
            using (var s = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) s.Write(new byte[4096]);
            var (end, _) = await task.WaitAsync(TimeSpan.FromMinutes(1));
            Assert.Equal(Outcome.Skipped, end.Outcome);
        }
        Assert.Equal(before, File.ReadAllBytes(paths.Output));
        Assert.False(File.Exists(paths.Temp));
    }

    [Fact]
    public async Task Testlauf_ohne_gelungenen_Ausschnitt_meldet_einen_Fehler()
    {
        var p = NewProfile(out _, out _);
        p.TestStartSeconds = 0;
        p.TestLengthSeconds = 2;
        p.TestValues = "28 30";
        var w = new Watch();
        await new TestRun(p, await FailingFfmpeg("Encoder kaputt"), w).RunAsync(m.Sdr8, CancellationToken.None);
        var end = Assert.Single(w.Ends);
        Assert.Equal(Outcome.Error, end.Outcome);

        p.TestValues = "keine Zahlen";
        var w2 = new Watch();
        await new TestRun(p, m.Tools, w2).RunAsync(m.Sdr8, CancellationToken.None);
        Assert.Equal(Outcome.Error, Assert.Single(w2.Ends).Outcome);
    }

    [Fact]
    public async Task Testlauf_mit_echten_Ausschnitten_misst_SSIM_ueber_den_angemeldeten_Lauf()
    {
        var p = NewProfile(out _, out _);
        p.TestStartSeconds = 0;
        p.TestLengthSeconds = 3;
        p.TestValues = "30";
        var w = new Watch();
        var rows = await new TestRun(p, m.Tools, w).RunAsync(m.Sdr8, CancellationToken.None);
        Assert.Equal(Outcome.Encoded, Assert.Single(w.Ends).Outcome);
        var clip = Assert.Single(rows, r => !r.IsReference);
        Assert.NotNull(clip.Ssim);
        Assert.InRange(clip.Ssim!.Value, 0.5, 1.0);
    }
}
