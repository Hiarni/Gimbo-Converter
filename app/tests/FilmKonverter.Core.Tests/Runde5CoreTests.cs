using System.Collections.Concurrent;
using System.Diagnostics;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Rename;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

// Warteschlange mit zu neuen Einträgen, Arbeitsordner und Pfadfallen bei gezielt gewählten Dateien,
// Prüflauf (erneut prüfen, Stall-Wächter, noch geschriebene Dateien), Nachbessern mit Stall-Wächter.
[Collection("media")]
public sealed class Runde5CoreTests(TestMedia m) : TempDirs
{
    private sealed class Obs : IRunObserver
    {
        public ConcurrentQueue<string> Statuses { get; } = new();
        public ConcurrentQueue<(FileStart Start, FileEnd End)> Files { get; } = new();
        public bool? Cancelled { get; private set; }
        public void ScanStarted(string folder) { }
        public void ScanDone(int total) { }
        public void FileStarted(FileStart start) { }
        public void Line(InfoLine line) { }
        public void Progress(string stage, ProgressInfo info) { }
        public void FileFinished(FileStart start, FileEnd end) => Files.Enqueue((start, end));
        public void RunFinished(RunCounters counters, bool cancelled) => Cancelled = cancelled;
        public void Status(string text) => Statuses.Enqueue(text);
        public bool Said(string part) => Statuses.Any(s => s.Contains(part, StringComparison.Ordinal));
        public FileEnd EndOf(string nameContains) => Files.Single(f => f.Start.RelativePath.Contains(nameContains)).End;
    }

    private (Profile P, string Input, string Output) Library(params string[] rels)
    {
        var root = NewTempDir("r5-lib-");
        var input = Path.Combine(root, "Serien");
        foreach (var r in rels)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(input, r))!);
            File.Copy(m.Sdr8, Path.Combine(input, r));
        }
        Directory.CreateDirectory(input);
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.OutputDir = Path.Combine(root, "Komprimiert");
        p.Encoder = EncoderKind.Cpu; p.CpuPreset = "ultrafast";
        p.MinSizeMb = 0; p.MinFreeSpaceGb = 0;
        // Das Zeitfenster "zu neu" bleibt an: gezielt gewählte Dateien dürfen davon nicht aufgehalten werden.
        p.SkipNewerThanMinutes = 30;
        return (p, input, p.OutputDir);
    }

    private static async Task Until(Func<bool> condition, int seconds = 30)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException("Bedingung nicht erreicht");
            await Task.Delay(100);
        }
    }

    [Fact]
    public async Task Warteschlange_wartet_auf_eine_noch_geschriebene_Datei_und_kodiert_sie_danach()
    {
        var (p, input, output) = Library(Path.Combine("A", "A.S01E01.mkv"));
        var src = Path.Combine(input, "A", "A.S01E01.mkv");
        File.SetLastWriteTime(src, DateTime.Now);
        Assert.Equal(1, WorkQueue.Add(output, input, [src], "PC1"));
        var obs = new Obs();
        Task run;
        using (new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            run = new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false, QueueRetryInterval = TimeSpan.FromMilliseconds(300) }
                .RunAsync(CancellationToken.None);
            await Until(() => obs.Said("ist noch zu neu (wird vielleicht noch geschrieben), kommt gegen"));
            await Task.Delay(1000);
            // Der Lauf darf hier nicht sofort mit 0 Dateien und ohne Meldung enden.
            Assert.False(run.IsCompleted);
            Assert.True(obs.Said("Warte auf 1"));
            Assert.Empty(obs.Files);
        }
        await run.WaitAsync(TimeSpan.FromMinutes(3));
        Assert.Equal(Outcome.Encoded, obs.EndOf("A.S01E01").Outcome);
        Assert.True(File.Exists(Path.Combine(output, "A", "A.S01E01.mkv")));
        Assert.Empty(WorkQueue.Read(output));
        Assert.False(obs.Cancelled);
    }

    [Fact]
    public async Task Warteschlange_loest_einen_Ordner_mit_zu_neuen_Dateien_nach_der_Wartezeit_neu_auf()
    {
        var (p, input, output) = Library(Path.Combine("Neu", "Neu.S01E01.mkv"));
        p.SkipNewerThanMinutes = 1;
        var src = Path.Combine(input, "Neu", "Neu.S01E01.mkv");
        // Noch etwa 12 Sekunden "zu neu" (Zeitfenster eine Minute).
        File.SetLastWriteTimeUtc(src, DateTime.UtcNow.AddSeconds(-48));
        Assert.Equal(1, WorkQueue.Add(output, input, [Path.Combine(input, "Neu")], "PC1"));
        var obs = new Obs();
        await new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false, QueueRetryInterval = TimeSpan.FromMilliseconds(300) }
            .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(3));
        Assert.True(obs.Said("Neu ist noch zu neu"), string.Join(" | ", obs.Statuses));
        Assert.Equal(Outcome.Encoded, obs.EndOf("Neu.S01E01").Outcome);
        Assert.Empty(WorkQueue.Read(output));
    }

    [Fact]
    public async Task Warteschlange_wartet_hoechstens_bis_zur_Grenze_und_der_Eintrag_bleibt_stehen()
    {
        var (p, input, output) = Library("Film.mkv");
        var src = Path.Combine(input, "Film.mkv");
        Assert.Equal(1, WorkQueue.Add(output, input, [src], "PC1"));
        var obs = new Obs();
        using (new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var sw = Stopwatch.StartNew();
            await new LibraryRun(p, m.Tools, obs)
                {
                    Cache = null, QueueOnly = true, WriteStatsLog = false,
                    QueueRetryInterval = TimeSpan.FromMilliseconds(200), QueueWaitLimit = TimeSpan.FromSeconds(1.5),
                }
                .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(1));
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), sw.Elapsed.ToString());
        }
        Assert.True(obs.Said("Nicht länger gewartet: Film.mkv noch zu neu"), string.Join(" | ", obs.Statuses));
        Assert.Empty(obs.Files);
        Assert.Single(WorkQueue.Read(output));
        Assert.False(obs.Cancelled);
    }

    [Fact]
    public async Task Warteschlange_wartet_nicht_weiter_wenn_ein_anderer_PC_den_Eintrag_erledigt_hat()
    {
        var (p, input, output) = Library("Film.mkv");
        var src = Path.Combine(input, "Film.mkv");
        Assert.Equal(1, WorkQueue.Add(output, input, [src], "PC2"));
        var id = Assert.Single(WorkQueue.Read(output)).Id;
        var obs = new Obs();
        using (new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var run = new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false, QueueRetryInterval = TimeSpan.FromMilliseconds(300) }
                .RunAsync(CancellationToken.None);
            await Until(() => obs.Said("ist noch zu neu"));
            // Der andere PC hat die Datei kodiert und den Eintrag ausgetragen.
            Assert.True(WorkQueue.Remove(output, id));
            await run.WaitAsync(TimeSpan.FromSeconds(30));
        }
        Assert.Empty(obs.Files);
        Assert.False(obs.Cancelled);
    }

    [Fact]
    public async Task Abbrechen_beendet_das_Warten_auf_zu_neue_Eintraege()
    {
        var (p, input, output) = Library("Film.mkv");
        var src = Path.Combine(input, "Film.mkv");
        Assert.Equal(1, WorkQueue.Add(output, input, [src], "PC1"));
        var obs = new Obs();
        using var cts = new CancellationTokenSource();
        using (new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var run = new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false, QueueRetryInterval = TimeSpan.FromSeconds(30) }
                .RunAsync(cts.Token);
            await Until(() => obs.Said("Warte auf 1"));
            cts.Cancel();
            await run.WaitAsync(TimeSpan.FromSeconds(30));
        }
        Assert.True(obs.Cancelled);
        Assert.Single(WorkQueue.Read(output));
    }

    [Fact]
    public async Task Verschwundener_Eintrag_verfaellt_mit_Meldung_ein_junger_haelt_den_Lauf_nicht_auf()
    {
        var (p, input, output) = Library("Film.mkv");
        // Wie WorkQueue.Add: die Warteschlange liegt in der Ablage der Quelle.
        DataStore.Link(output, input);
        Assert.True(WorkQueue.Modify(output, l =>
        {
            l.Add(new QueueEntry { Relative = Path.Combine("Weg", "Alt.mkv"), AddedBy = FileLock.ComputerName, AddedUtc = DateTime.UtcNow.AddMinutes(-20), IsFile = true });
            l.Add(new QueueEntry { Relative = Path.Combine("Weg", "Jung.mkv"), AddedBy = "PC1", AddedUtc = DateTime.UtcNow, IsFile = true });
            // Die Uhr von PC1 geht nach: der Eintrag ist hier eben erst aufgetaucht und bekommt die volle Wartezeit.
            l.Add(new QueueEntry { Relative = Path.Combine("Weg", "Fremd.mkv"), AddedBy = "PC1", AddedUtc = DateTime.UtcNow.AddMinutes(-20), IsFile = true });
        }));
        var obs = new Obs();
        var sw = Stopwatch.StartNew();
        await new LibraryRun(p, m.Tools, obs) { Cache = null, QueueOnly = true, WriteStatsLog = false }.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(1));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30));
        Assert.True(obs.Said($"{Path.Combine("Weg", "Alt.mkv")} ist nicht mehr da"), string.Join(" | ", obs.Statuses));
        Assert.Equal([Path.Combine("Weg", "Fremd.mkv"), Path.Combine("Weg", "Jung.mkv")], WorkQueue.Read(output).Select(e => e.Relative).Order().ToArray());
    }

    [Fact]
    public void Umbenennen_und_Rueckgaengig_ziehen_vorgezogene_Eintraege_mit()
    {
        var root = NewTempDir("r5-ren-");
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var src = Path.Combine(input, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(src)!);
        File.WriteAllText(src, "x");
        Directory.CreateDirectory(output);
        Assert.Equal(2, WorkQueue.Add(output, input, [src, Path.Combine(input, "Insel")], "PC1"));
        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "Protokolle") };
        var items = RenameTestHelp.Analyze(input, opt, output);
        var item = Assert.Single(items);
        Assert.Equal("S01E04", item.NewName);
        item.Selected = true;
        Assert.Equal(1, RenamePlanner.Execute(items, opt).Renamed);
        var rels = WorkQueue.Read(output).Select(e => e.Relative).ToList();
        Assert.Contains(Path.Combine("Insel", "Staffel 1", "S01E04.mkv"), rels);
        Assert.Contains("Insel", rels);
        Assert.DoesNotContain(rels, r => r.Contains("German"));

        var journal = Assert.Single(RenamePlanner.Journals([opt.LocalJournalDir])).File;
        Assert.Equal(1, RenamePlanner.Undo(journal).Renamed);
        Assert.Contains(Path.Combine("Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv"), WorkQueue.Read(output).Select(e => e.Relative));
    }

    [Fact]
    public void Follow_aendert_nur_passende_Eintraege_unter_der_Quelle()
    {
        var root = NewTempDir("r5-follow-");
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
        Assert.True(WorkQueue.Modify(output, l =>
        {
            l.Add(new QueueEntry { Relative = "a.mkv", IsFile = true });
            l.Add(new QueueEntry { Relative = "b.mkv", IsFile = true });
            l.Add(new QueueEntry { Relative = "c.mkv", IsFile = true });
        }));
        var stamp = WorkQueue.Stamp(output);
        // Grobe NAS-Zeitstempel: gleiche Zeit, andere Größe ist trotzdem eine Änderung.
        var file = WorkQueue.FileOf(output);
        var text = File.ReadAllText(file);
        File.WriteAllText(file, text + " ");
        File.SetLastWriteTimeUtc(file, stamp.Written);
        Assert.NotEqual(stamp, WorkQueue.Stamp(output));
        File.WriteAllText(file, text);
        File.SetLastWriteTimeUtc(file, stamp.Written);
        Assert.Equal(stamp, WorkQueue.Stamp(output));
        // Nichts passt: die Warteschlange wird nicht neu geschrieben.
        Assert.Equal(0, WorkQueue.Follow(output, input, [(Path.Combine(input, "x.mkv"), Path.Combine(input, "y.mkv")), (Path.Combine(root, "a.mkv"), Path.Combine(input, "z.mkv"))]));
        Assert.Equal(stamp, WorkQueue.Stamp(output));
        // a → neu; b → c, das schon dasteht: der doppelte Eintrag fällt weg.
        Assert.Equal(2, WorkQueue.Follow(output, input, [(Path.Combine(input, "a.mkv"), Path.Combine(input, "neu.mkv")), (Path.Combine(input, "b.mkv"), Path.Combine(input, "c.mkv"))]));
        Assert.Equal(["neu.mkv", "c.mkv"], WorkQueue.Read(output).Select(e => e.Relative));
    }

    [Fact]
    public void Follow_verliert_bei_verketteten_Umbenennungen_keinen_Eintrag()
    {
        var root = NewTempDir("r5-chain-");
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
        Assert.True(WorkQueue.Modify(output, l =>
        {
            l.Add(new QueueEntry { Relative = "E02.mkv", IsFile = true });
            l.Add(new QueueEntry { Relative = "E03.mkv", IsFile = true });
        }));
        // Nummern verschoben: erst E03 → E04, dann E02 → E03.
        Assert.Equal(2, WorkQueue.Follow(output, input, [(Path.Combine(input, "E03.mkv"), Path.Combine(input, "E04.mkv")), (Path.Combine(input, "E02.mkv"), Path.Combine(input, "E03.mkv"))]));
        Assert.Equal(["E03.mkv", "E04.mkv"], WorkQueue.Read(output).Select(e => e.Relative));
    }

    [Fact]
    public void Warteschlange_merkt_sich_ob_Datei_oder_Ordner_aeltere_Eintraege_nach_Endung()
    {
        var root = NewTempDir("r5-typ-");
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var doku = Path.Combine(input, "Doku.TS");
        Directory.CreateDirectory(doku);
        var film = Path.Combine(input, "Film.mkv");
        File.WriteAllText(film, "x");
        Assert.Equal(2, WorkQueue.Add(output, input, [doku, film], "PC1"));
        var q = WorkQueue.Read(output);
        var exts = Profile.DefaultExtensions;
        Assert.False(q.Single(e => e.Relative == "Doku.TS").LooksLikeFile(exts));
        Assert.Equal(false, q.Single(e => e.Relative == "Doku.TS").IsFile);
        Assert.True(q.Single(e => e.Relative == "Film.mkv").LooksLikeFile(exts));
        // Ältere Einträge ohne Feld: Typ nach der Endung.
        File.WriteAllText(WorkQueue.FileOf(output), """[{"Id":"alt1","Relative":"Doku.TS","AddedBy":"PC9","AddedUtc":"2026-01-01T00:00:00Z"}]""");
        var old = Assert.Single(WorkQueue.Read(output));
        Assert.Null(old.IsFile);
        Assert.True(old.LooksLikeFile(exts));
        // Beim Zurückschreiben bekommt der alte Eintrag kein erfundenes Feld.
        Assert.True(WorkQueue.Modify(output, _ => { }));
        Assert.DoesNotContain("IsFile", File.ReadAllText(WorkQueue.FileOf(output)));
        Assert.Null(Assert.Single(WorkQueue.Read(output)).IsFile);
    }

    [Fact]
    public void Trenner_am_Ende_weg_aber_nie_von_der_Wurzel()
    {
        Assert.Equal(@"M:\", PathText.TrimEnd(@"M:\"));
        Assert.Equal(@"M:\Filme", PathText.TrimEnd(@"M:\Filme\"));
        Assert.Equal(@"M:\Filme", PathText.TrimEnd(@"M:\Filme\\"));
        Assert.Equal(@"\\nas\media\Filme", PathText.TrimEnd(@"\\nas\media\Filme\"));
        Assert.Equal("", PathText.TrimEnd(""));
        if (!OperatingSystem.IsWindows()) return;
        var lp = new LibraryPaths(@"P:\Quelle5", @"Q:\", @"P:\Quelle5\Serie\Folge.mkv");
        Assert.Equal(@"Q:\Serie", lp.TargetDir);
        Assert.Equal(@"Q:\Serie\Folge.mkv", lp.Output);
        Assert.Null(lp.Problem);
        DataStore.Link(@"Q:\Ziel-Runde5", @"P:\");
        Assert.Equal(@"P:\", DataStore.SourceOf(@"Q:\Ziel-Runde5\"));
    }

    [SkippableFact]
    public void Punkt_am_Ende_eines_Ordners_zaehlt_als_ungeeignet_statt_eine_andere_Datei_zu_treffen()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "nur Windows entfernt Punkte am Ende");
        var root = NewTempDir("r5-punkt-");
        var plain = Path.Combine(root, "Serie", "Folge.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(plain)!);
        File.WriteAllText(plain, "x");
        var dotted = Path.Combine(root, "Serie.", "Folge.mkv");
        Assert.True(Scanner.HasTrailingDotOrSpace(dotted));
        // Leerzeichen am Ende eines Zwischenordners stört Windows nicht (nachgemessen), nur im letzten Pfadteil.
        Assert.False(Scanner.HasTrailingDotOrSpace(Path.Combine(root, "Serie ", "Folge.mkv")));
        Assert.True(Scanner.HasTrailingDotOrSpace(Path.Combine(root, "Serie ")));
        Assert.True(Scanner.HasTrailingDotOrSpace(Path.Combine(root, "Serie ") + @"\"));
        Assert.False(Scanner.HasTrailingDotOrSpace(plain));
        Assert.False(Scanner.HasTrailingDotOrSpace(@"..\a\.\b.mkv"));

        var pick = PickedFiles.Of([dotted, plain], [".mkv"]);
        Assert.Equal([plain], pick.Files);
        Assert.Equal((1, 1, 0), (pick.Unsuitable, pick.OddNames, pick.WrongType));
        Assert.Contains(pick.OtherReasons(), t => t.Contains("Punkt oder Leerzeichen"));

        // Echter Ordner "Serie." (nur über \\?\ anlegbar): die Suche lässt ihn aus, statt "Serie\Folge.mkv" zu bearbeiten.
        var real = @"\\?\" + Path.Combine(root, "Serie.");
        Directory.CreateDirectory(real);
        File.WriteAllText(real + @"\Folge.mkv", "y");
        try
        {
            var scan = Scanner.Find(root, new ScanFilter { Extensions = [".mkv"] });
            Assert.Equal([plain], scan.Files);
            Assert.Equal(1, scan.OddNames);
            Assert.Contains("Punkt oder Leerzeichen", scan.FilterText);
            Assert.NotNull(new LibraryPaths(root, Path.Combine(root, "Ziel"), dotted).Problem);
            Assert.Equal(0, WorkQueue.Add(Path.Combine(root, "Ziel"), root, [dotted], "PC1"));
        }
        finally
        {
            try { File.Delete(real + @"\Folge.mkv"); Directory.Delete(real); } catch { }
        }
    }

    [Fact]
    public async Task Gewaehlte_Dateien_in_Arbeitsordnern_des_Ziels_zaehlen_als_ungeeignet()
    {
        var root = NewTempDir("r5-arbeit-");
        var output = Path.Combine(root, "Komprimiert");
        var good = Path.Combine(output, "S", "gut.mkv");
        var test = Path.Combine(output, LibraryPaths.TestFolder, "probe.mkv");
        var orig = Path.Combine(output, "S", "_Originale", "alt.mkv");
        var elsewhere = Path.Combine(root, "Download", "_Test", "fremd.mkv");
        foreach (var f in new[] { good, test, orig, elsewhere })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.Copy(m.Sdr8, f);
        }
        Assert.Equal("_Originale", Scanner.ExcludedFolderOf(Path.Combine("S", "_Originale", "alt.mkv")));
        Assert.Null(Scanner.ExcludedFolderOf(Path.Combine("S", "_Originale.mkv")));

        var pick = PickedFiles.Of([good, test, orig, elsewhere], [".mkv"], output);
        // Außerhalb des Zielordners zählt ein gleichnamiger Ordner nicht.
        Assert.Equal([elsewhere, good], pick.Files);
        Assert.Equal((2, 2), (pick.Unsuitable, pick.InWorkFolder));

        var p = Profile.Nvidia();
        p.OutputDir = output;
        var obs = new Obs();
        await new VerifyRun(p, m.Tools, obs).RunAsync(new VerifyOptions { Files = [good, test, orig] }, CancellationToken.None);
        Assert.Single(obs.Files);
        Assert.True(obs.Said("2 in Arbeitsordnern des Programms"), string.Join(" | ", obs.Statuses));
    }

    [SkippableFact]
    public async Task Pruefen_verschiebt_nichts_aus_Arbeitsordnern_auch_bei_anderer_Schreibweise()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "\\\\?\\-Schreibweise nur unter Windows");
        var root = NewTempDir("r5-defekt-");
        var output = Path.Combine(root, "Komprimiert");
        var bad = Broken(m.Long720, Path.Combine(output, LibraryPaths.TestFolder, "kaputt.mkv"));
        var p = Profile.Nvidia();
        p.OutputDir = output;
        var obs = new Obs();
        // Als \\?\-Pfad liegt die Datei für den Textvergleich nicht im Zielordner, die Markierungsdatei findet sie aber.
        await new VerifyRun(p, m.Tools, obs).RunAsync(new VerifyOptions { Files = [@"\\?\" + bad], DeleteBroken = true }, CancellationToken.None);
        var end = obs.Files.Single().End;
        Assert.Equal(Outcome.Error, end.Outcome);
        Assert.Contains($"liegt im Arbeitsordner {LibraryPaths.TestFolder}", end.Message);
        Assert.True(File.Exists(bad));
        Assert.False(Directory.Exists(Path.Combine(output, LibraryPaths.BrokenFolder)));
    }

    private static string Broken(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target);
        using var fs = new FileStream(target, FileMode.Open);
        var rnd = new Random(5);
        for (var i = 1; i < 40; i++) { fs.Position = fs.Length * i / 41; var junk = new byte[600]; rnd.NextBytes(junk); fs.Write(junk); }
        return target;
    }

    [Fact]
    public async Task Gewaehlte_Datei_mit_Pruefvermerk_wird_erneut_geprueft_ein_Defekt_loescht_den_Vermerk()
    {
        var root = NewTempDir("r5-erneut-");
        var output = Path.Combine(root, "Komprimiert");
        var good = Path.Combine(output, "S", "gut.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(good)!);
        File.Copy(m.Sdr8, good);
        var bad = Broken(m.Long720, Path.Combine(output, "S", "kaputt.mkv"));
        var p = Profile.Nvidia();
        p.OutputDir = output;
        Assert.True(MarkList.MarkVerified(output, good, new FileInfo(good).Length, "frueher"));
        Assert.True(MarkList.MarkVerified(output, bad, new FileInfo(bad).Length, "frueher"));

        var obs = new Obs();
        await new VerifyRun(p, m.Tools, obs).RunAsync(new VerifyOptions { Files = [good, bad] }, CancellationToken.None);
        Assert.Equal(Outcome.Encoded, obs.EndOf("gut.mkv").Outcome);
        Assert.Contains("im Prueflauf", File.ReadAllText(MarkList.VerifyFile(output, good, new FileInfo(good).Length)));
        Assert.Equal(Outcome.Error, obs.EndOf("kaputt.mkv").Outcome);
        Assert.False(MarkList.IsVerified(output, bad, new FileInfo(bad).Length));

        // Ohne Auswahl (ganzer Zielordner) gilt der Vermerk weiter.
        var scan = new Obs();
        await new VerifyRun(p, m.Tools, scan).RunAsync(new VerifyOptions { SkipNewerThanMinutes = 0 }, CancellationToken.None);
        Assert.Equal(Outcome.AlreadyOk, scan.EndOf("gut.mkv").Outcome);
    }

    [Fact]
    public async Task Pruefen_laesst_zu_neue_und_noch_geschriebene_Dateien_aus_ohne_DEFEKT()
    {
        var root = NewTempDir("r5-neu-");
        var output = Path.Combine(root, "Komprimiert");
        var bad = Broken(m.Long720, Path.Combine(output, "S", "kaputt.mkv"));
        File.SetLastWriteTimeUtc(bad, DateTime.UtcNow);
        var p = Profile.Nvidia();
        p.OutputDir = output;

        // Suche im Zielordner: in den letzten Minuten geändert, also ausgelassen.
        var scan = new Obs();
        var run = new VerifyRun(p, m.Tools, scan);
        await run.RunAsync(new VerifyOptions { DeleteBroken = true }, CancellationToken.None);
        Assert.Empty(scan.Files);
        Assert.Equal(1, run.Counters.TooNew);
        Assert.True(scan.Said("1 in den letzten 10 Minuten geändert"), string.Join(" | ", scan.Statuses));

        // Gezielt gewählt, aber noch offen zum Schreiben: zu neu, nichts gemeldet, nichts verschoben.
        var picked = new Obs();
        using (new FileStream(bad, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var r2 = new VerifyRun(p, m.Tools, picked);
            await r2.RunAsync(new VerifyOptions { Files = [bad], DeleteBroken = true }, CancellationToken.None);
        }
        var end = picked.Files.Single().End;
        Assert.Equal(Outcome.Skipped, end.Outcome);
        Assert.Contains("Zu neu", end.Message);
        Assert.True(File.Exists(bad));
        Assert.False(File.Exists(run.ReportFile) && File.ReadAllText(run.ReportFile).Contains("DEFEKT"));
    }

    [SkippableFact]
    public async Task Pruefen_verschiebt_nicht_wenn_sich_die_Datei_waehrend_der_Pruefung_aendert()
    {
        var root = NewTempDir("r5-waechst-");
        var output = Path.Combine(root, "Komprimiert");
        var bad = Broken(m.Long720, Path.Combine(output, "S", "kaputt.mkv"));
        // Die Dekodierprüfung (Attrappe) hängt etwas an die Datei an, bevor das echte ffmpeg prüft: wie eine noch laufende Kopie.
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(root, "wrap"), m.Tools, """
            prev=""; f=""
            for a in "$@"; do if [ "$prev" = "-i" ]; then f="$a"; fi; prev="$a"; done
            case " $* " in *" 0:v:0 "*) printf 'nachgeschrieben' >> "$f";; esac
            exec "$REAL" "$@"
            """);
        var p = Profile.Nvidia();
        p.OutputDir = output;
        var obs = new Obs();
        var run = new VerifyRun(p, tools, obs);
        await run.RunAsync(new VerifyOptions { Files = [bad], DeleteBroken = true }, CancellationToken.None);
        var end = obs.Files.Single().End;
        Assert.Equal(Outcome.Skipped, end.Outcome);
        Assert.Contains("während der Prüfung geändert", end.Message);
        Assert.True(File.Exists(bad));
        Assert.False(Directory.Exists(Path.Combine(output, LibraryPaths.BrokenFolder)));
        Assert.False(File.Exists(run.ReportFile) && File.ReadAllText(run.ReportFile).Contains("DEFEKT"));
    }

    [SkippableFact]
    public async Task Pruefen_mit_haengendem_ffmpeg_veraendert_und_vermerkt_nichts()
    {
        var root = NewTempDir("r5-haengt-");
        var output = Path.Combine(root, "Komprimiert");
        var bad = Broken(m.Long720, Path.Combine(output, "S", "kaputt.mkv"));
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(root, "wrap"), m.Tools, """
            case " $* " in *" 0:v:0 "*" null "*) sleep 120; exit 1;; esac
            exec "$REAL" "$@"
            """);
        var p = Profile.Nvidia();
        p.OutputDir = output;
        var obs = new Obs();
        var run = new VerifyRun(p, tools, obs) { StallTimeout = TimeSpan.FromSeconds(2) };
        var sw = Stopwatch.StartNew();
        await run.RunAsync(new VerifyOptions { Files = [bad], DeleteBroken = true }, CancellationToken.None);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(60), sw.Elapsed.ToString());
        var end = obs.Files.Single().End;
        Assert.Equal(Outcome.Error, end.Outcome);
        Assert.Contains("hängt", end.Message);
        Assert.True(File.Exists(bad));
        Assert.False(File.Exists(run.ReportFile));
        Assert.False(MarkList.IsVerified(output, bad, new FileInfo(bad).Length));
        Assert.Empty(Directory.GetDirectories(output, "*.lock", SearchOption.AllDirectories));
    }

    [SkippableFact]
    public async Task Nachbessern_mit_haengendem_ffmpeg_laesst_das_Original_stehen()
    {
        var root = NewTempDir("r5-nb-haengt-");
        var file = Path.Combine(root, "Bibliothek", "A1.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=640x360:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-t", "2",
            "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error:level-idc=62", "-c:a", "ac3", file]);
        File.SetLastWriteTime(file, DateTime.Now.AddHours(-1));
        var before = (new FileInfo(file).Length, File.GetLastWriteTimeUtc(file));
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(root, "wrap"), m.Tools, """
            for a in "$@"; do if [ "$a" = "matroska" ]; then sleep 120; exit 1; fi; done
            exec "$REAL" "$@"
            """);
        var p = Profile.Nvidia();
        p.InputDir = Path.Combine(root, "keine-quelle");
        p.OutputDir = Path.Combine(root, "kein-ziel");
        var obs = new Obs();
        var sw = Stopwatch.StartNew();
        await new CleanupRun(p, tools, obs) { Cache = null, WriteStatsLog = false, StallTimeout = TimeSpan.FromSeconds(2) }
            .RunAsync(new CleanupOptions { Files = [file], ApplyProfileRules = false }, CancellationToken.None);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(60), sw.Elapsed.ToString());
        var end = obs.Files.Single().End;
        Assert.Equal(Outcome.Error, end.Outcome);
        Assert.Contains("hängt", end.Message);
        Assert.Equal(before, (new FileInfo(file).Length, File.GetLastWriteTimeUtc(file)));
        Assert.Empty(Directory.GetFiles(root, "*.gimbo-tmp", SearchOption.AllDirectories));
    }

    [SkippableFact]
    public async Task Haengt_die_Pruefung_nach_einer_Sperruebernahme_bleibt_die_Zwischendatei_des_anderen_PCs()
    {
        var root = NewTempDir("r5-nb-fremd-");
        var file = Path.Combine(root, "Bibliothek", "A1.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=640x360:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-t", "2",
            "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error:level-idc=62", "-c:a", "ac3", file]);
        File.SetLastWriteTime(file, DateTime.Now.AddHours(-1));
        var temp = CleanupRun.TempFor(file);
        var info = Path.Combine(Path.GetDirectoryName(file)!, "A1.lock", "info.txt");
        // Nach dem Umschreiben übernimmt ein anderer PC die Sperre, dann hängt die Dekodierprüfung.
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(root, "wrap"), m.Tools, $$"""
            for a in "$@"; do
              if [ "$a" = "matroska" ]; then "$REAL" "$@"; r=$?; printf 'ANDERER-PC\n' > '{{info.Replace('\\', '/')}}'; exit $r; fi
              if [ "$a" = "null" ]; then sleep 120; exit 1; fi
            done
            exec "$REAL" "$@"
            """);
        var p = Profile.Nvidia();
        p.InputDir = Path.Combine(root, "keine-quelle");
        p.OutputDir = Path.Combine(root, "kein-ziel");
        var obs = new Obs();
        // Das echte Umschreiben muss durchlaufen: unter Last (volle Testreihe) brauchte es schon über 2 s ohne Fortschritt.
        await new CleanupRun(p, tools, obs) { Cache = null, WriteStatsLog = false, StallTimeout = TimeSpan.FromSeconds(10) }
            .RunAsync(new CleanupOptions { Files = [file], ApplyProfileRules = false }, CancellationToken.None);
        Assert.Contains("hängt", obs.Files.Single().End.Message);
        Assert.True(File.Exists(temp));
    }
}
