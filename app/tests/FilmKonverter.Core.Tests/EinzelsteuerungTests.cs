using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

/// <summary>Einzelne Dateien eines laufenden Laufs überspringen und anhalten, freie Quelle der Analyse.</summary>
[Collection("media")]
public sealed class EinzelsteuerungTests(TestMedia m)
{
    private (Profile P, string In, string Out) NewLibrary(params (string Rel, string Src)[] files)
    {
        var root = Path.Combine(m.Dir, "einzel-" + Guid.NewGuid().ToString("N")[..6]);
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        foreach (var (rel, src) in files)
        {
            var dst = Path.Combine(input, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(src, dst);
        }
        var p = Profile.Nvidia();
        p.Name = "Test";
        p.InputDir = input;
        p.OutputDir = output;
        DataStore.Link(output, input);
        p.Encoder = EncoderKind.Cpu;
        p.CpuPreset = "ultrafast";
        p.Quality = 30;
        p.MinSizeMb = 0;
        p.SkipNewerThanMinutes = 0;
        p.MinFreeSpaceGb = 0;
        p.FullDecodeTest = false;
        return (p, input, output);
    }

    /// <summary>Beobachter, der beim ersten Fortschritt des Kodierens einer bestimmten Datei etwas mit dem Lauf macht.</summary>
    private sealed class Steer(string name, Action<LibraryRun, int> onEncoding, Action<LibraryRun, FileStart>? onFinished = null) : IRunObserver
    {
        public LibraryRun? Run;
        public readonly List<(FileStart Start, FileEnd End)> Files = [];
        private readonly Dictionary<int, string> _slotFile = [];
        private readonly Dictionary<int, int> _slotNumber = [];
        private bool _fired;
        public bool Cancelled;
        /// <summary>Fortschrittsmeldungen beim Kodieren der beobachteten Datei.</summary>
        public int Ticks;

        public void ScanStarted(string folder) { }
        public void ScanDone(int total) { }
        public void FileStarted(FileStart start)
        {
            lock (_slotFile)
            {
                _slotFile[start.Slot] = start.RelativePath;
                _slotNumber[start.Slot] = start.Number;
            }
        }

        /// <summary>Nummer der Datei, die gerade auf diesem Platz läuft.</summary>
        public int NumberOn(int slot) { lock (_slotFile) return _slotNumber[slot]; }
        public void Line(InfoLine line) { }
        public void Line(int slot, InfoLine line) { }
        public void Progress(string stage, ProgressInfo info) => Progress(0, stage, info);

        public void Progress(int slot, string stage, ProgressInfo info)
        {
            string? file;
            lock (_slotFile) _slotFile.TryGetValue(slot, out file);
            if (stage != "Encoding" || file is null || !file.Contains(name)) return;
            Interlocked.Increment(ref Ticks);
            lock (_slotFile)
            {
                if (_fired) return;
                _fired = true;
            }
            onEncoding(Run!, slot);
        }

        public void FileFinished(FileStart start, FileEnd end)
        {
            lock (Files) Files.Add((start, end));
            onFinished?.Invoke(Run!, start);
        }

        public void Status(string text) { }
        public void RunFinished(RunCounters counters, bool cancelled) => Cancelled = cancelled;
        public FileEnd EndOf(string part) => Files.Single(f => f.Start.RelativePath.Contains(part)).End;
    }

    [Fact]
    public async Task Uebersprungene_Datei_bleibt_unveraendert_ohne_Fehlvermerk_und_der_Lauf_macht_weiter()
    {
        var (p, _, output) = NewLibrary(("A/Lang.mkv", m.Long720), ("B/Kurz.mkv", m.Sdr8));
        Steer? obs = null;
        var wrongNumber = true;
        obs = new Steer("Lang", (run, slot) =>
        {
            // Eine andere Nummer (die Datei davor oder danach auf demselben Platz) wird nicht übersprungen.
            wrongNumber = !run.SkipFile(slot, obs!.NumberOn(slot) + 1000);
            Assert.True(run.SkipFile(slot, obs.NumberOn(slot)));
        });
        var run = obs.Run = new LibraryRun(p, m.Tools, obs);
        await run.RunAsync(CancellationToken.None);

        Assert.False(obs.Cancelled);
        Assert.True(wrongNumber, "Überspringen traf eine Datei mit anderer Nummer.");
        var skipped = obs.EndOf("Lang");
        Assert.Equal(Outcome.Skipped, skipped.Outcome);
        Assert.Equal(Outcome.Encoded, obs.EndOf("Kurz").Outcome);
        Assert.Equal(1, run.Counters.Skipped);
        var paths = new LibraryPaths(p.InputDir, output, Path.Combine(p.InputDir, "A", "Lang.mkv"));
        Assert.False(File.Exists(paths.Output));
        Assert.False(File.Exists(paths.Temp));
        Assert.False(Directory.Exists(paths.Lock));
        // Kein Fehlversuch und keine Ausnahmeliste: der nächste Lauf nimmt die Datei wieder.
        Assert.Null(ErrorMarks.Get(paths, new FileInfo(Path.Combine(p.InputDir, "A", "Lang.mkv")).Length));
        Assert.False(MarkList.IsMarked(paths, p.MarkTag));

        var again = new Steer("nichts", (_, _) => { });
        again.Run = new LibraryRun(p, m.Tools, again);
        await again.Run.RunAsync(CancellationToken.None);
        Assert.Equal(Outcome.Encoded, again.EndOf("Lang").Outcome);
    }

    [Fact]
    public async Task Angehaltene_Datei_wartet_waehrend_die_andere_fertig_wird_und_laeuft_danach_weiter()
    {
        var (p, _, _) = NewLibrary(("A/Lang.mkv", m.Long720), ("B/Kurz.mkv", m.Sdr8));
        int? pausedSlot = null;
        var order = new List<string>();
        Task? resumer = null;
        bool held = false, wasPaused = false;
        Steer? obs = null;
        obs = new Steer("Lang",
            (run, slot) =>
            {
                pausedSlot = slot;
                Assert.True(run.PauseFile(slot));
                // Eine automatische Pause samt Ende (Vollbild, Arbeit am PC) hebt die Einzelpause nicht auf.
                run.Pause();
                run.Resume(keepFilePauses: true);
                wasPaused = run.IsFilePaused(slot);
                // Angehalten: ffmpeg meldet keinen Fortschritt mehr, die Datei wird nicht fertig. Danach fortsetzen
                // (egal, ob die kurze Datei schon fertig ist: das hängt von der Geschwindigkeit des Rechners ab).
                resumer = Task.Run(async () =>
                {
                    await Task.Delay(400);
                    var before = Volatile.Read(ref obs!.Ticks);
                    await Task.Delay(1500);
                    lock (order) held = Volatile.Read(ref obs.Ticks) == before && !order.Contains("Lang");
                    Assert.True(run.ResumeFile(slot));
                });
            },
            (_, start) => { lock (order) order.Add(Path.GetFileNameWithoutExtension(start.RelativePath)); });
        var run = obs.Run = new LibraryRun(p, m.Tools, obs) { Parallel = 2 };
        await run.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.NotNull(resumer);
        await resumer;

        Assert.True(wasPaused);
        Assert.True(held, "Die angehaltene Datei lief weiter.");
        Assert.Equal(Outcome.Encoded, obs.EndOf("Lang").Outcome);
        Assert.Equal(Outcome.Encoded, obs.EndOf("Kurz").Outcome);
        Assert.Equal(["Kurz", "Lang"], order);
        Assert.False(run.IsFilePaused(pausedSlot ?? 0));
    }

    [Fact]
    public void Ohne_laufende_Datei_gibt_es_nichts_zu_ueberspringen_oder_anzuhalten()
    {
        var (p, _, _) = NewLibrary();
        var run = new LibraryRun(p, m.Tools, new Recorder());
        Assert.False(run.SkipFile(0, 1));
        Assert.False(run.PauseFile(0));
        Assert.False(run.ResumeFile(0));
    }

    [Fact]
    public void FileSkipper_unterscheidet_Ueberspringen_vom_Abbruch_des_Laufs()
    {
        var s = new FileSkipper();
        Assert.False(s.Skip(1));
        using var run = new CancellationTokenSource();
        var t = s.Begin(run.Token, 1);
        Assert.False(s.Skip(2));
        Assert.False(t.IsCancellationRequested);
        Assert.True(s.Skip(1));
        Assert.True(t.IsCancellationRequested);
        // Schon übersprungen: nichts mehr verändern.
        Assert.False(s.Commit());
        Assert.True(s.End(run.Token));

        // Hat die Datei schon etwas verändert (Commit), zählt ihr Ergebnis: Überspringen geht nicht mehr.
        t = s.Begin(run.Token, 2);
        Assert.True(s.Commit());
        Assert.False(s.Skip(2));
        Assert.False(t.IsCancellationRequested);
        Assert.False(s.End(run.Token));

        t = s.Begin(run.Token, 3);
        run.Cancel();
        Assert.True(t.IsCancellationRequested);
        Assert.False(s.End(run.Token));
        Assert.Equal(Outcome.Skipped, FileSkipper.Skipped().Outcome);
    }

    [Fact]
    public async Task Analyse_nur_eines_Ordners_im_Quellordner_liest_nur_ihn_und_kodiert_nur_ihn()
    {
        var (p, input, _) = NewLibrary(("Serie A/Staffel 1/Folge 1.mkv", m.Sdr8), ("Serie A/Staffel 2/Folge 1.mkv", m.Sdr8), ("Serie B/Folge 1.mkv", m.Sdr8));
        var season = Path.Combine(input, "Serie A", "Staffel 2");
        var a = await LibraryAnalyzer.AnalyzeAsync(p, m.Tools, new ProbeCache(), null, CancellationToken.None, scanRoot: season);
        Assert.Single(a.Files);
        Assert.Contains("Staffel 2", a.Files[0].Path);
        var g = Assert.Single(a.Groups);
        Assert.Equal("Serie A", g.Name);
        Assert.True(PathText.Same(season, g.SourcePath));

        await Assert.ThrowsAsync<ArgumentException>(() => LibraryAnalyzer.AnalyzeAsync(p, m.Tools, new ProbeCache(), null, CancellationToken.None, scanRoot: m.Dir));
    }

    [Theory]
    [InlineData(@"C:\Filme\", @"c:\filme", true)]
    [InlineData(@"C:\Filme\A", @"C:\Filme", false)]
    [InlineData("", @"C:\Filme", false)]
    public void PathText_Same(string a, string b, bool same) => Assert.Equal(same, PathText.Same(a, b));
}

/// <summary>Rechtsklickmenü im Explorer und Übergabe der Aufträge an die laufende Instanz (ohne Registrierung).</summary>
public sealed class RechtsklickmenueTests
{
    [Fact]
    public void Nur_eingeschaltete_Funktionen_landen_im_Menue_an_Dateien_und_Ordnern()
    {
        var exe = @"C:\Programme\Gimbo\Gimbo Converter.exe";
        var e = ShellMenu.Entries(exe, ["komprimieren", "analysieren"]);
        var mkv = ShellMenu.FileKey(".mkv");
        // Datei: nur Komprimieren (Analysieren gilt für Ordner), als aufklappendes Untermenü.
        Assert.Contains(e, x => x.Key == mkv && x.Name == "SubCommands" && x.Value == "");
        Assert.Contains(e, x => x.Key == mkv + @"\shell\01komprimieren\command" && x.Name is null && x.Value == $"\"{exe}\" --aktion komprimieren \"%1\"");
        Assert.DoesNotContain(e, x => x.Key.StartsWith(mkv) && x.Key.Contains("analysieren"));
        Assert.Contains(e, x => x.Key == mkv + @"\shell\01komprimieren" && x.Name == "MultiSelectModel" && x.Value == "Player");
        // Ordner: beide.
        Assert.Contains(e, x => x.Key == ShellMenu.FolderKey + @"\shell\02analysieren\command");
        // Analysieren und Testkodierung nehmen genau einen Ordner bzw. eine Datei: nur bei Einzelauswahl zeigen.
        Assert.Contains(e, x => x.Key == ShellMenu.FolderKey + @"\shell\02analysieren" && x.Name == "MultiSelectModel" && x.Value == "Single");
        var test = ShellMenu.Entries(exe, ["testen"]);
        Assert.Contains(test, x => x.Key == mkv + @"\shell\01testen" && x.Name == "MultiSelectModel" && x.Value == "Single");
        Assert.Empty(ShellMenu.Entries(exe, []));
        // Alles, was angelegt werden kann, ist auch in der Liste zum Entfernen.
        Assert.All(ShellMenu.Entries(exe, ShellMenu.Actions.Select(a => a.Id)), x => Assert.Contains(ShellMenu.AllKeys(), k => x.Key.StartsWith(k)));
    }

    [Fact]
    public void Aufruf_aus_dem_Menue_wird_erkannt()
    {
        var r = ShellRequests.Parse(["--aktion", "umbenennen", @"D:\Serien\Serie A"]);
        Assert.NotNull(r);
        Assert.Equal("umbenennen", r.Action);
        Assert.Equal([@"D:\Serien\Serie A"], r.Paths);
        Assert.Null(ShellRequests.Parse(["--aktion", "loeschen", @"D:\x"]));
        Assert.Null(ShellRequests.Parse(["--aktion", "pruefen"]));
        Assert.Null(ShellRequests.Parse(["--autostart"]));
    }

    [Fact]
    public void Schnell_hintereinander_geschriebene_Auftraege_bleiben_in_der_Reihenfolge_des_Eingangs()
    {
        var dir = Path.Combine(TestTemp.Root, "auftraege-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            // Viele Aufträge in derselben Millisekunde: früher entschied dann die GUID im Dateinamen über die Reihenfolge.
            var paths = Enumerable.Range(0, 300).Select(i => $@"D:\f{i:D3}.mkv").ToList();
            foreach (var p in paths) ShellRequests.Write(dir, new ShellRequests.Request("pruefen", [p]));
            Assert.Equal(paths, ShellRequests.Take(dir).Single().Paths);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void Auftraege_mehrerer_Prozesse_werden_je_Funktion_zusammengefasst_und_alte_verworfen()
    {
        var dir = Path.Combine(TestTemp.Root, "auftraege-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            ShellRequests.Write(dir, new ShellRequests.Request("pruefen", [@"D:\a.mkv"]));
            ShellRequests.Write(dir, new ShellRequests.Request("pruefen", [@"D:\b.mkv"]));
            ShellRequests.Write(dir, new ShellRequests.Request("pruefen", [@"D:\A.mkv"]));
            ShellRequests.Write(dir, new ShellRequests.Request("konvertieren", [@"D:\c.mkv"]));
            var old = Directory.GetFiles(dir, "*.txt").First();
            var taken = ShellRequests.Take(dir);
            Assert.Equal(2, taken.Count);
            Assert.Equal([@"D:\a.mkv", @"D:\b.mkv"], taken.Single(t => t.Action == "pruefen").Paths);
            Assert.Empty(Directory.GetFiles(dir, "*.txt"));
            Assert.Empty(ShellRequests.Take(dir));

            ShellRequests.Write(dir, new ShellRequests.Request("pruefen", [@"D:\spaet.mkv"]));
            Assert.Empty(ShellRequests.Take(dir, DateTime.UtcNow + ShellRequests.MaxAge + TimeSpan.FromMinutes(1)));
            Assert.False(File.Exists(old));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}

/// <summary>Sparsamer Umgang mit Speicher: Fehlerausgabe von ffmpeg, Statistik nur ab einem Zeitpunkt.</summary>
public sealed class RessourcenTests
{
    [Fact]
    public void Riesige_Fehlerausgabe_wird_gekuerzt_Lese_und_Platzfehler_bleiben()
    {
        var lines = new List<string>();
        for (var i = 0; i < 50_000; i++) lines.Add($"[hevc @ 0x1] Fehler {i}");
        lines[20_000] = "Error during demuxing: Input/output error";
        lines[30_000] = "No space left on device";
        var got = FfmpegRun.ReadErrorLines(new StringReader(string.Join("\r\n", lines) + "\r\n\r\n"));

        Assert.True(got.Count <= FfmpegRun.ErrorHead + FfmpegRun.ErrorTail + FfmpegRun.ErrorKeep + 1);
        Assert.Equal("[hevc @ 0x1] Fehler 0", got[0]);
        Assert.Equal("[hevc @ 0x1] Fehler 49999", got[^1]);
        Assert.Single(FfmpegErrors.ReadErrors(got));
        Assert.True(FfmpegErrors.IsDiskFull(got));
        Assert.Contains(got, l => (l.Contains("ausgelassen") || l.Contains("omitted")) && new string(l.Where(char.IsDigit).ToArray()) == "49198");
        Assert.DoesNotContain(got, l => l.EndsWith('\r') || l.Trim().Length == 0);
    }

    [Fact]
    public void Kurze_Fehlerausgabe_bleibt_vollstaendig()
    {
        var got = FfmpegRun.ReadErrorLines(new StringReader("a\n\nb\r\nc"));
        Assert.Equal(["a", "b", "c"], got);
    }

    [Fact]
    public void Statistik_ab_einem_Zeitpunkt_liest_nur_juengere_Datensaetze()
    {
        var root = Path.Combine(Path.GetTempPath(), "gimbo-stats-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var t0 = DateTime.UtcNow.AddHours(-2);
            StatsLog.Append(root, new StatsRecord { TimeUtc = t0, Machine = "PC-1", Outcome = "Encoded", OutputBytes = 100 });
            StatsLog.Append(root, new StatsRecord { TimeUtc = t0.AddHours(1), Machine = "PC-1", Outcome = "Encoded", OutputBytes = 200 });
            // Ein altes Protokoll eines anderen PCs, das seit dem Zeitpunkt nicht mehr geschrieben wurde: wird gar nicht gelesen.
            StatsLog.Append(root, new StatsRecord { TimeUtc = t0, Machine = "PC-2", Outcome = "Encoded", OutputBytes = 400 });
            var old = Directory.GetFiles(StatsLog.Folder(root), "PC-2.jsonl").Single();
            File.SetLastWriteTimeUtc(old, t0);

            Assert.Equal(3, StatsLog.ReadAll([root]).Count);
            var after = StatsLog.ReadAll([root], after: t0.AddMinutes(30));
            Assert.Equal(200, Assert.Single(after).OutputBytes);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
