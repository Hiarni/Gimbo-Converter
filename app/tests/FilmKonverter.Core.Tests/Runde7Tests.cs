using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Rename;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

// Ohne Medien: Ton, Zeitfenster, Platz- und Statistikrechnung, Umbenennen, Konvertieren.
public sealed class Runde7Tests
{
    private static string NewDir(string tag)
    {
        var d = Path.Combine(TestTemp.Root, "r7-" + tag + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static string Touch(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static StreamInfo Video(long bitRate = 0) =>
        new() { Index = 0, CodecType = "video", CodecName = "h264", Width = 1920, Height = 1080, PixFmt = "yuv420p", AvgFrameRate = "25/1", BitRate = bitRate };

    private static StreamInfo Audio(int index, string codec, int ch, string lang = "") =>
        new() { Index = index, CodecType = "audio", CodecName = codec, Channels = ch, Tags = new(StringComparer.OrdinalIgnoreCase) { ["language"] = lang } };

    private static MediaInfo Media(params StreamInfo[] streams) => new() { Path = "x.mkv", DurationSeconds = 100, Streams = [.. streams] };

    private static string? After(IList<string> args, string key) => args.IndexOf(key) is var i and >= 0 ? args[i + 1] : null;

    [Fact]
    public void Latm_mit_4_Kanaelen_wird_wie_geplant_als_5_1_kodiert()
    {
        var p = Profile.Cpu();
        p.ConvertDts = false;
        var four = AudioPlanner.Plan(Media(Video(), Audio(1, "aac_latm", 4)), p);
        Assert.Equal(6, four.Tracks[0].OutChannels);
        Assert.Equal("6", After(four.Args().ToList(), "-ac:a:0"));
        // Schon 5.1 oder Stereo: kein -ac nötig.
        Assert.Null(After(AudioPlanner.Plan(Media(Video(), Audio(1, "aac_latm", 6)), p).Args().ToList(), "-ac:a:0"));
        Assert.Null(After(AudioPlanner.Plan(Media(Video(), Audio(1, "aac_latm", 2)), p).Args().ToList(), "-ac:a:0"));
    }

    [Fact]
    public void Zu_niedrige_Datenrate_entfernt_trotzdem_Spuren_wenn_nur_Ton_gewuenscht()
    {
        var p = Profile.Cpu();
        p.MinRateMbit = 8;
        p.AudioOnlyForSkipped = true;
        p.ConvertDts = false;
        p.AudioLanguages = "de";
        var d = Planner.Decide(Media(Video(5_000_000), Audio(1, "ac3", 6, "de"), Audio(2, "ac3", 6, "fr")), p);
        Assert.True(d.Encode, d.Message);
        Assert.True(d.Plan!.VideoCopy);

        // Ohne zu entfernende Spur bleibt es beim Überspringen.
        var none = Planner.Decide(Media(Video(5_000_000), Audio(1, "ac3", 6, "de")), p);
        Assert.Equal(SkipReason.RateTooLow, none.Skip);
    }

    [Theory]
    [InlineData("24:00")]
    [InlineData("24.00")]
    [InlineData("24")]
    public void Vierundzwanzig_Uhr_ist_Mitternacht(string text)
    {
        Assert.True(TimeWindow.TryParseTime(text, out var t));
        Assert.Equal(TimeSpan.Zero, t);
        Assert.False(TimeWindow.TryParseTime("24:30", out _));
    }

    [Fact]
    public void Platzprognose_zieht_nur_neu_kodierte_Dateien_ab()
    {
        var snap = new AnalysisSnapshot { CreatedUtc = DateTime.UtcNow.AddHours(-1), EstimatedOutputBytes = 300L << 30 };
        var later = DateTime.UtcNow;
        var stats = new[]
        {
            new StatsRecord { TimeUtc = later, Outcome = "Replaced", OutputBytes = 200L << 30 },
            new StatsRecord { TimeUtc = later, Outcome = "Encoded", OutputBytes = 10L << 30 },
        };
        var v = SpaceForecast.Evaluate(snap, freeBytes: 100L << 30, reserveBytes: 0, stats);
        Assert.Equal(290L << 30, v.NeededBytes);
        Assert.True(v.Warn);

    }

    [Fact]
    public void Archiv_und_neue_Datei_mit_gleicher_Laenge_und_Zeit_zaehlen_beide()
    {
        var target = Path.Combine(TestTemp.Root, "r7-gl-" + Guid.NewGuid().ToString("N")[..8]);
        var stats = StatsLog.Folder(target);
        var at = DateTime.UtcNow.AddMinutes(-10);
        foreach (var (dir, name) in new[] { (stats, "a.mkv"), (Path.Combine(stats, "Archiv", "x"), "b.mkv") })
        {
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "PC.jsonl");
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new StatsRecord { TimeUtc = at, Outcome = "Encoded", File = name }) + "\n");
            File.SetLastWriteTimeUtc(file, at);
        }
        Assert.Equal(["a.mkv", "b.mkv"], StatsLog.ReadAll([target], after: at.AddHours(-1)).Select(r => r.File).Order().ToArray());
    }

    [Fact]
    public void Platzprognose_zaehlt_auch_nach_dem_Zuruecksetzen_der_Statistik()
    {
        var target = Path.Combine(TestTemp.Root, "r7-sf-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(target);
        var snap = new AnalysisSnapshot { CreatedUtc = DateTime.UtcNow.AddHours(-1), EstimatedOutputBytes = 300L << 30 };
        Assert.True(StatsLog.Append(target, new StatsRecord { TimeUtc = DateTime.UtcNow.AddMinutes(-30), Outcome = "Encoded", File = "a.mkv", OutputBytes = 200L << 30 }));
        StatsLog.Archive([target]);
        Assert.True(StatsLog.Append(target, new StatsRecord { TimeUtc = DateTime.UtcNow, Outcome = "Encoded", File = "b.mkv", OutputBytes = 50L << 30 }));
        var v = SpaceForecast.Evaluate(snap, freeBytes: 60L << 30, reserveBytes: 0, StatsLog.ReadAll([target], after: snap.CreatedUtc));
        Assert.Equal(50L << 30, v.NeededBytes);
        Assert.False(v.Warn);
        // Ohne Zeitgrenze gilt das Zurücksetzen weiter.
        Assert.Equal(["b.mkv"], StatsLog.ReadAll([target]).Select(r => r.File).ToArray());
    }

    [Fact]
    public void Platzprognose_zaehlt_eine_ins_Archiv_und_zurueck_kopierte_Zeile_nur_einmal()
    {
        var target = Path.Combine(TestTemp.Root, "r7-sf2-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(target);
        var snap = DateTime.UtcNow.AddHours(-1);
        Assert.True(StatsLog.Append(target, new StatsRecord { TimeUtc = DateTime.UtcNow, Outcome = "Encoded", File = "a.mkv", OutputBytes = 1 }));
        var live = Directory.GetFiles(StatsLog.Folder(target), "*.jsonl").Single();
        var archived = Path.Combine(StatsLog.Folder(target), "Archiv", "x", "anderer.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(archived)!);
        File.WriteAllText(archived, File.ReadAllText(live) + "\n");
        Assert.Single(StatsLog.ReadAll([target], after: snap));
    }

    [Fact]
    public void Nicht_archivierbares_Protokoll_meldet_das_Zuruecksetzen_als_fehlgeschlagen()
    {
        var target = Path.Combine(TestTemp.Root, "r7-arch-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(target);
        Assert.True(StatsLog.Append(target, new StatsRecord { TimeUtc = DateTime.UtcNow, Outcome = "Encoded", File = "a.mkv" }));
        var log = Directory.GetFiles(StatsLog.Folder(target), "*.jsonl").Single();
        using (new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal([target], StatsLog.Archive([target]).Failed);
    }

    [Fact]
    public void Summenkurve_traegt_den_letzten_Tag_ihres_Schritts()
    {
        var today = new DateTime(2026, 6, 30);
        var first = today.AddDays(-120);
        var records = new List<StatsRecord>
        {
            new() { TimeUtc = first.AddHours(12).ToUniversalTime(), Outcome = "Encoded", GainBytes = 100, SourceBytes = 200, OutputBytes = 100, Machine = "A" },
            new() { TimeUtc = first.AddDays(2).AddHours(12).ToUniversalTime(), Outcome = "Encoded", GainBytes = 50, SourceBytes = 100, OutputBytes = 50, Machine = "A" },
        };
        var s = StatsSummary.Build(records, today.AddHours(20), StatsPeriod.All);
        Assert.Equal(first, s.CumulativeStart);
        // 121 Tage auf höchstens 60 Punkte: Schritt 3. Der erste Punkt zählt die Tage 0 bis 2 und heißt deshalb wie Tag 2.
        Assert.Equal(first.AddDays(2), s.Cumulative[0].Date);
        Assert.Equal(150, s.Cumulative[0].GainBytes);
        Assert.Equal(today, s.Cumulative[^1].Date);
        Assert.All(s.Cumulative, c => Assert.True(c.Date <= today));
    }

    [Fact]
    public void Alte_Konvertieren_Reste_werden_entfernt_frische_und_fremde_bleiben()
    {
        var dir = NewDir("tmp");
        var output = Path.Combine(dir, "Film.mkv");
        var old = Touch(output + ".ab12cd.gimbo-tmp");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        var fresh = Touch(output + ".ef34ab.gimbo-tmp");
        var other = Touch(Path.Combine(dir, "Film2.mkv.ab12cd.gimbo-tmp"));
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-2));
        var odd = Touch(output + ".nicht-hex.gimbo-tmp");
        File.SetLastWriteTimeUtc(odd, DateTime.UtcNow.AddDays(-2));

        FileConverter.RemoveStaleTemps(output);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(other));
        Assert.True(File.Exists(odd));
    }

    [Theory]
    [InlineData("S01E01.2019.1080p.WEB", "")]
    [InlineData("1984", "1984")]
    [InlineData("2012 Revisited", "2012 Revisited")]
    [InlineData("Der Anfang.2019.German.DL", "Der Anfang")]
    [InlineData("Ein Tag bei RTL", "Ein Tag bei RTL")]
    [InlineData("Das DVD-Komplott", "Das DVD-Komplott")]
    [InlineData("Die ZDF-Hitparade", "Die ZDF-Hitparade")]
    [InlineData("Die SD-Karte", "Die SD-Karte")]
    [InlineData("Pilot DVD-Rip", "Pilot")]
    [InlineData("Pilot Blu-Ray", "Pilot")]
    [InlineData("Pilot x265-Sparks", "Pilot")]
    [InlineData("Pilot HEVC-Kira", "Pilot")]
    [InlineData("The.Complete.Story.1080p.WEB.x264-GRP", "The Complete Story")]
    [InlineData("A.Proper.Goodbye.1080p", "A Proper Goodbye")]
    [InlineData("Titel.German", "Titel")]
    [InlineData("Titel.Complete.1080p", "Titel")]
    [InlineData("Der.Verrat.German.DD51.DL.720p.WEB.x264-GRP", "Der Verrat")]
    [InlineData("German.AC3D.DL.720p", "")]
    [InlineData("Titel.Dual.Audio.1080p", "Titel")]
    [InlineData("Der MP3-Player", "Der MP3-Player")]
    [InlineData("Der 4K-Fernseher", "Der 4K-Fernseher")]
    [InlineData("Ein Tag bei RTL 1080p WEB-DL", "Ein Tag bei")]
    [InlineData("Titel.RTL.1080p", "Titel")]
    [InlineData("Titel 1080p WEB-DL x264-FLUX", "Titel")]
    public void Jahr_vor_Release_Angaben_ist_kein_Titel(string rest, string title)
    {
        var cut = rest.StartsWith("S01E01.", StringComparison.Ordinal) ? rest["S01E01.".Length..] : rest;
        Assert.Equal(title, EpisodeParser.CleanTitle(cut));
    }

    [Fact]
    public void Begleitdatei_mit_belegtem_Ziel_zaehlt_nicht_als_Aenderung()
    {
        var root = NewDir("ren");
        var dir = Path.Combine(root, "Die Mustermanns", "Staffel 7");
        var video = Touch(Path.Combine(dir, "S07E03 - Bei Mustermanns stimmt was nicht.mkv"));
        Touch(Path.Combine(dir, "S07E03 - Bei Mustermanns stimmt was nicht.nfo"), "<episodedetails><title>Bei Mustermanns stimmt was nicht</title></episodedetails>");
        Touch(Path.Combine(dir, "Die.Mustermanns.S07E03.Bei.Mustermanns.stimmt.was.nicht.GERMAN.xml"));
        Touch(Path.Combine(dir, "S07E03 - Bei Mustermanns stimmt was nicht.xml"), "neu");

        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") };
        var item = RenamePlanner.Analyze([dir], opt).Single(i => i.Source == video);
        Assert.Single(item.Orphans);
        Assert.Equal(0, item.MovableOrphans);
        Assert.False(item.Changes);
        Assert.Contains(item.Notes, n => n.Contains("bleibt liegen") || n.Contains("stays"));
    }

    [Fact]
    public void Umbenennen_meldet_die_Verschiebungen_auch_beim_Rueckgaengigmachen()
    {
        var root = NewDir("mv");
        var dir = Path.Combine(root, "Testserie", "Staffel 1");
        var video = Touch(Path.Combine(dir, "testserie.s01e01.pilot.german.1080p.mkv"));
        var opt = new RenameOptions { Kind = RenameKind.Series, Template = RenameOptions.DefaultFor(RenameKind.Series), LocalJournalDir = Path.Combine(root, "_lokal") };
        var items = RenamePlanner.Analyze([dir], opt);
        var item = items.Single(i => i.Source == video);
        Assert.True(item.Changes);
        item.Selected = true;

        var r = RenamePlanner.Execute([item], opt);
        Assert.Equal(0, r.Failed);
        var moved = Assert.Single(r.Moved, m => PathText.Same(m.From, video));
        Assert.True(File.Exists(moved.To));
        Assert.False(File.Exists(video));

        var undo = RenamePlanner.Undo(Assert.Single(RenamePlanner.Journals([opt.LocalJournalDir])).File);
        Assert.Contains(undo.Moved, m => PathText.Same(m.From, moved.To) && PathText.Same(m.To, video));
        Assert.True(File.Exists(video));
    }
}

// Datenablage: Aussetzer des gemeinsamen Ordners (Löschen, Fehlvermerke, Statistik), festgehaltene Quelle.
[Collection("DataStoreLocal")]
public sealed class Runde7AblageTests
{
    private static (string Source, string Target) NewLib()
    {
        var root = Path.Combine(TestTemp.Root, "r7-ds-" + Guid.NewGuid().ToString("N")[..8]);
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);
        DataStore.Link(target, source);
        return (source, target);
    }

    private static LibraryPaths Paths((string Source, string Target) lib, params string[] rel) =>
        new(lib.Source, lib.Target, Path.Combine([lib.Source, .. rel]));

    private static string Shared((string Source, string Target) lib, params string[] rel) =>
        Path.Combine([lib.Source, DataStore.SharedFolder, DataStore.InnerFolder, .. rel]);

    // Gemeinsamen Ordner wegnehmen (beiseite schieben, eine Datei sperrt den Namen), danach zurückgeben.
    private static string Offline((string Source, string Target) lib)
    {
        var hidden = Path.Combine(lib.Source, DataStore.SharedFolder);
        var away = hidden + "-weg";
        Directory.Move(hidden, away);
        File.WriteAllText(hidden, "gesperrt");
        DataStore.ResetUsable();
        return away;
    }

    private static void Online((string Source, string Target) lib, string away)
    {
        var hidden = Path.Combine(lib.Source, DataStore.SharedFolder);
        File.Delete(hidden);
        Directory.Move(away, hidden);
        DataStore.ResetUsable();
    }

    [Fact]
    public void Im_Aussetzer_geloeschter_Fehlvermerk_kommt_nicht_zurueck()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        DataStore.Sync(lib.Target, force: true);
        Assert.Equal(1, ErrorMarks.Add(p, 1234, "Kodieren fehlgeschlagen"));
        Assert.Equal(2, ErrorMarks.Add(p, 1234, "Kodieren fehlgeschlagen"));
        DataStore.Sync(lib.Target, force: true);
        var shared = Shared(lib, "Merkliste", "Serie", "Folge.fehler_1234.txt");
        Assert.True(File.Exists(shared));

        var away = Offline(lib);
        Assert.Equal(1, ErrorMarks.Clear(Paths(lib, "Serie", "Folge.mkv")));
        Online(lib, away);
        DataStore.Sync(lib.Target);

        Assert.False(File.Exists(shared));
        Assert.Null(ErrorMarks.Get(Paths(lib, "Serie", "Folge.mkv"), 1234));
        Assert.False(File.Exists(Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", "Serie", "Folge.fehler_1234.txt")));
    }

    // 230 Byte in UTF-8, 120 Zeichen: auf vielen NAS (255 Byte je Name) passten die Vermerke nicht mehr.
    [Fact]
    public void Vermerke_sehr_langer_Namen_bleiben_unter_der_Namensgrenze_und_gehoeren_zur_Datei()
    {
        var lib = NewLib();
        var name = "Serie - S01E01 - " + new string('ä', 100) + " Eins";
        var other = name[..^4] + "Zwei";
        var file = Path.Combine(lib.Source, "Serie", name + ".mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
        var p = new LibraryPaths(lib.Source, lib.Target, file);
        Assert.Equal(1, ErrorMarks.Add(p, 1, "a"));
        Assert.Equal(2, ErrorMarks.Add(p, 1, "b"));
        Assert.True(MarkList.Mark(p, "G50", "Fruehabbruch", "CQ 24", 50));
        Assert.True(MarkList.MarkOk(p, "G50", 123456789012, 123456789012));
        Assert.True(MarkList.MarkVerified(lib.Target, p.Output, 123456789012, "x"));

        var marks = Directory.GetFiles(Path.Combine(lib.Source, DataStore.SharedFolder), "*", SearchOption.AllDirectories).Where(f => f.Contains("ää")).ToList();
        Assert.Equal(4, marks.Count);
        Assert.All(marks, f => Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(Path.GetFileName(f)) + 13, 1, 255));
        Assert.True(ErrorMarks.Get(p, 1)!.Blocks);
        Assert.True(MarkList.IsMarked(p, "G50"));
        Assert.True(MarkList.IsOk(p, "G50", 123456789012, 123456789012));
        Assert.Contains(123456789012, MarkList.VerifiedSizes(lib.Target)[MarkList.VerifyKey(Path.GetRelativePath(lib.Target, p.Output))]);
        // Ein anderer Name mit gleichem Anfang hat nichts davon.
        Assert.Null(ErrorMarks.Get(new LibraryPaths(lib.Source, lib.Target, Path.Combine(lib.Source, "Serie", other + ".mkv")), 1));

        var profile = FilmKonverter.Core.Settings.Profile.Cpu();
        (profile.InputDir, profile.OutputDir) = (lib.Source, lib.Target);
        Assert.Equal(file, Assert.Single(ProblemFinder.Find(profile, []), i => i.Kind == ProblemKind.Error).SourcePath);

        Assert.Equal(1, ErrorMarks.Clear(p));
        Assert.Equal("Kurz", MarkList.NameFor("Kurz"));
    }

    // Bis 4.2.3 standen Namen zwischen 190 und gut 230 Byte ungekürzt im Vermerk.
    [Fact]
    public void Ungekuerzte_Vermerke_langer_Namen_aus_aelteren_Versionen_gelten_weiter()
    {
        var lib = NewLib();
        var name = "Film " + new string('x', 195);
        var file = Path.Combine(lib.Source, "Serie", name + ".mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
        DataStore.Sync(lib.Target, force: true);
        var p = new LibraryPaths(lib.Source, lib.Target, file);
        void Old(string dir, string suffix, string text) { var f = Path.Combine(dir, name + suffix); Directory.CreateDirectory(dir); File.WriteAllText(f, text); }
        var verify = Path.Combine(DataStore.VerifyMarks(lib.Target), "Serie");
        Old(p.MarkDir, ".CQ24_G50.txt", "x");
        Old(p.MarkDir, ".ok_G60_5_6.txt", "x");
        Old(p.MarkDir, ".fehler_1.txt", "1 - 2026-01-01 10:00 - PC - x");
        Old(verify, ".mkv.6.ok", "x");
        Old(verify, ".mkv.6.quelle.ok", "3");

        Assert.True(MarkList.IsMarked(p, "G50"));
        Assert.True(MarkList.IsOk(p, "G60", 5, 6));
        Assert.Equal(2, ErrorMarks.Add(p, 1, "y"));
        Assert.True(MarkList.IsVerified(lib.Target, p.Output, 6));
        Assert.Equal(3, MarkList.SourceErrors(lib.Target, p.Output, 6));
        Assert.Contains(6L, MarkList.VerifiedSizes(lib.Target)[MarkList.VerifyKey(Path.GetRelativePath(lib.Target, p.Output))]);
        Assert.Equal(3, MarkList.OwnMarks(p.MarkDir, name).Count());
        // Aufräumen: die Datei ist noch da (ein leeres Ziel zählte als nicht erreichbar).
        File.WriteAllText(Path.Combine(lib.Target, "da.txt"), "x");
        Assert.Equal(0, MarkCleanup.Run(lib.Source, lib.Target, DateTime.UtcNow.AddDays(1), CancellationToken.None));
        // Neue Größe ersetzt den alten Vermerk, Zurücksetzen entfernt den Rest.
        Assert.True(MarkList.MarkVerified(lib.Target, p.Output, 7, "x"));
        Assert.False(MarkList.IsVerified(lib.Target, p.Output, 6));
        // Ein PC mit älterer Version hat zusätzlich den ungekürzten Vermerk geschrieben: beide müssen weg.
        Old(verify, ".mkv.7.ok", "x");
        MarkList.ForgetVerified(lib.Target, p.Output, 7);
        Assert.False(MarkList.IsVerified(lib.Target, p.Output, 7));
        Assert.Equal(3, MarkList.Clear(lib.Target, p.Output));
        Assert.Empty(MarkList.OwnMarks(p.MarkDir, name));
    }

    [Fact]
    public void Teilt_ein_anderer_PC_die_Ablage_fuer_mehrere_Quellen_wird_nicht_aufgeraeumt()
    {
        var lib = NewLib();
        Directory.CreateDirectory(Path.Combine(lib.Source, "Serie"));
        Directory.CreateDirectory(Path.Combine(lib.Target, "Serie"));
        DataStore.Sync(lib.Target, force: true);
        Assert.Equal(1, ErrorMarks.Add(Paths(lib, "Fremd", "Film.mkv"), 1, "x"));
        // Das erste Mal merkt nur vor.
        Assert.Equal(0, MarkCleanup.RunIfDue(lib.Source, lib.Target));
        // Der Vermerk des anderen PCs liegt in der gemeinsamen Ablage.
        File.WriteAllText(Path.Combine(DataStore.Marks(lib.Target), "mehrere-quellen.txt"), "PC-A");
        Assert.Equal(-1, MarkCleanup.Run(lib.Source, lib.Target, DateTime.UtcNow.AddDays(1), CancellationToken.None));
        // Lange nicht erneuert (die Quelle war nur umgestellt): gilt nicht mehr.
        File.SetLastWriteTimeUtc(Path.Combine(DataStore.Marks(lib.Target), "mehrere-quellen.txt"), DateTime.UtcNow.AddDays(-200));
        File.WriteAllText(Path.Combine(lib.Target, "da.txt"), "x");
        Assert.Equal(1, MarkCleanup.Run(lib.Source, lib.Target, DateTime.UtcNow.AddDays(1), CancellationToken.None));

        var shared = NewLib();
        DataStore.Sync(shared.Target, force: true);
        DataStore.Link(shared.Target, Path.Combine(Path.GetDirectoryName(shared.Source)!, "zzz-zweite-quelle"));
        Assert.Equal(0, MarkCleanup.RunIfDue(shared.Source, shared.Target));
        Assert.True(File.Exists(Path.Combine(DataStore.Marks(shared.Target), "mehrere-quellen.txt")));
    }

    [Fact]
    public void Alte_Vermerke_verschwundener_Dateien_werden_entfernt_andere_bleiben()
    {
        var lib = NewLib();
        void Src(string rel) { var f = Path.Combine(lib.Source, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "x"); }
        void Out(string rel) { var f = Path.Combine(lib.Target, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "x"); }
        Src(@"Serie\Da.mkv");
        Out(@"Serie\NurFertig.mkv");
        DataStore.Sync(lib.Target, force: true);
        foreach (var n in new[] { "Da", "NurFertig", "Weg", "Neu" }) Assert.Equal(1, ErrorMarks.Add(Paths(lib, "Serie", n + ".mkv"), 1, "x"));
        Assert.Equal(1, ErrorMarks.Add(Paths(lib, "Alte Serie", "Weg.mkv"), 1, "x"));
        Assert.True(MarkList.MarkVerified(lib.Target, Path.Combine(lib.Target, "Serie", "Weg.mkv"), 5, "x"));
        Assert.True(MarkList.MarkVerified(lib.Target, Path.Combine(lib.Target, "Serie", "NurFertig.mkv"), 5, "x"));
        DataStore.Sync(lib.Target, force: true);
        foreach (var f in Directory.GetFiles(Path.Combine(lib.Source, DataStore.SharedFolder), "*", SearchOption.AllDirectories).Where(f => !f.Contains("Neu.")))
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-200));

        Assert.Equal(3, MarkCleanup.Run(lib.Source, lib.Target, DateTime.UtcNow - MarkCleanup.MinAge, CancellationToken.None));
        DataStore.Sync(lib.Target, force: true);
        string[] Left(string dir) => Directory.GetFiles(Shared(lib, dir), "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f).Split('.')[0]).Order().ToArray();
        Assert.Equal(["Da", "Neu", "NurFertig"], Left("Merkliste"));
        Assert.Equal(["NurFertig"], Left("Pruefung"));

        // Quelle nicht erreichbar oder leer: nichts anfassen.
        Directory.Move(Path.Combine(lib.Source, "Serie"), Path.Combine(lib.Target, "weg"));
        Assert.Equal(-1, MarkCleanup.Run(lib.Source, lib.Target, DateTime.UtcNow.AddDays(1), CancellationToken.None));
    }

    [Fact]
    public void Im_Aussetzer_zurueckgesetzt_und_neu_gescheitert_zaehlt_nur_der_neue_Fehlversuch()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        Assert.Equal(1, ErrorMarks.Add(Paths(lib, "Serie", "Folge.mkv"), 1234, "alt"));
        Assert.Equal(2, ErrorMarks.Add(Paths(lib, "Serie", "Folge.mkv"), 1234, "alt"));
        DataStore.Sync(lib.Target, force: true);

        var away = Offline(lib);
        Assert.Equal(1, ErrorMarks.Clear(Paths(lib, "Serie", "Folge.mkv")));
        Assert.Equal(1, ErrorMarks.Add(Paths(lib, "Serie", "Folge.mkv"), 1234, "neu"));
        Online(lib, away);
        DataStore.Sync(lib.Target);
        DataStore.Sync(lib.Target, force: true);

        var mark = ErrorMarks.Get(Paths(lib, "Serie", "Folge.mkv"), 1234)!;
        Assert.Equal((1, false, "neu"), (mark.Count, mark.Blocks, mark.Reason));
        Assert.False(DataStore.HasPending(lib.Target));
    }

    [Fact]
    public void Im_Aussetzer_geloeschte_Vermerke_werden_an_die_Liste_angehaengt()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        Assert.Equal(1, ErrorMarks.Add(Paths(lib, "Serie", "B.mkv"), 1, "x"));
        Assert.Equal(1, ErrorMarks.Add(Paths(lib, "Serie", "A.mkv"), 1, "x"));
        DataStore.Sync(lib.Target, force: true);

        var away = Offline(lib);
        Assert.Equal(1, ErrorMarks.Clear(Paths(lib, "Serie", "B.mkv")));
        Assert.Equal(1, ErrorMarks.Clear(Paths(lib, "Serie", "A.mkv")));
        var lines = File.ReadAllLines(Path.Combine(DataStore.LocalRoot(lib.Target), "loeschen-offen.txt")).Where(l => l.Length > 0).ToArray();
        Online(lib, away);
        // Angehängt in der Reihenfolge des Löschens, nicht jedes Mal sortiert neu geschrieben.
        Assert.Equal(2, lines.Length);
        Assert.Contains("B.fehler_1.txt", lines[0]);
        DataStore.Sync(lib.Target);
        Assert.False(File.Exists(Shared(lib, "Merkliste", "Serie", "A.fehler_1.txt")));
        Assert.False(File.Exists(Shared(lib, "Merkliste", "Serie", "B.fehler_1.txt")));
    }

    [Fact]
    public void Fehlversuch_im_Aussetzer_zaehlt_auch_wenn_die_NAS_Uhr_vorgeht()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        DataStore.Sync(lib.Target, force: true);
        Assert.Equal(1, ErrorMarks.Add(p, 1234, "erster Versuch"));
        DataStore.Sync(lib.Target, force: true);

        var away = Offline(lib);
        Assert.Equal(2, ErrorMarks.Add(Paths(lib, "Serie", "Folge.mkv"), 1234, "zweiter Versuch"));
        // Die NAS-Uhr geht vor: die gemeinsame Datei wirkt jünger als der lokale Vermerk.
        File.SetLastWriteTimeUtc(Path.Combine(away, DataStore.InnerFolder, "Merkliste", "Serie", "Folge.fehler_1234.txt"), DateTime.UtcNow.AddMinutes(10));
        Online(lib, away);
        DataStore.Sync(lib.Target);

        var mark = ErrorMarks.Get(Paths(lib, "Serie", "Folge.mkv"), 1234);
        Assert.NotNull(mark);
        Assert.Equal(2, mark.Count);
        Assert.True(mark.Blocks);
    }

    [Fact]
    public void Setzt_ein_anderer_PC_zurueck_bleiben_die_nur_lokal_geschriebenen_Datensaetze()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        Assert.True(StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = DateTime.UtcNow.AddDays(-2), Machine = FileLock.ComputerName, File = "alt.mkv", Outcome = "Encoded" }));
        var (shared, _) = DataStore.StatsDirs(lib.Target);

        var away = Offline(lib);
        Assert.True(StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = DateTime.UtcNow, Machine = FileLock.ComputerName, File = "neu.mkv", Outcome = "Encoded" }));
        Online(lib, away);
        // Inzwischen hat ein anderer PC zurückgesetzt.
        DataStore.ArchiveLogs(shared, "anderer-PC");
        DataStore.WriteReset(shared, DateTime.UtcNow.AddHours(-1));
        DataStore.Sync(lib.Target, force: true);

        var only = Assert.Single(StatsLog.ReadAll([lib.Target]));
        Assert.Equal("neu.mkv", only.File);
    }

    [Fact]
    public void Nach_fremdem_Zuruecksetzen_kommen_weder_alte_noch_fremde_Zeilen_zurueck()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        var reset = DateTime.UtcNow.AddMinutes(-1);
        // Kurz vor dem Zurücksetzen: eigene Zeile und die Kopie der Zeilen eines anderen PCs.
        Assert.True(StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = reset.AddMinutes(-5), Machine = FileLock.ComputerName, File = "vorher.mkv", Outcome = "Encoded" }));
        Assert.True(StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = reset.AddMinutes(-4), Machine = "PC-X", File = "fremd-vorher.mkv", Outcome = "Encoded" }));
        var (shared, _) = DataStore.StatsDirs(lib.Target);
        DataStore.ArchiveLogs(shared, "anderer-PC");
        DataStore.WriteReset(shared, reset);
        // PC-X schreibt nach dem Zurücksetzen eine frische Zeile.
        File.WriteAllText(Path.Combine(shared, "PC-X.jsonl"), System.Text.Json.JsonSerializer.Serialize(
            new StatsRecord { TimeUtc = DateTime.UtcNow, Machine = "PC-X", File = "fremd-neu.mkv", Outcome = "Encoded" }) + "\n");
        DataStore.Sync(lib.Target, force: true);

        Assert.Equal("fremd-neu.mkv", Assert.Single(StatsLog.ReadAll([lib.Target])).File);
    }

    [Fact]
    public void Geht_die_Uhr_dieses_PCs_nach_bleiben_seine_Datensaetze_nach_dem_Zuruecksetzen()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        var (shared, _) = DataStore.StatsDirs(lib.Target);
        // Die NAS-Uhr geht 3 Minuten vor: zurückgesetzt um „jetzt“ (NAS), geschrieben eine Minute danach (PC-Uhr 2 Minuten früher).
        Scanner.SkewForTests = d => d.StartsWith(lib.Source, StringComparison.OrdinalIgnoreCase) ? TimeSpan.FromMinutes(3) : null;
        try
        {
            var away = Offline(lib);
            Assert.True(StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = DateTime.UtcNow.AddMinutes(-2), Machine = FileLock.ComputerName, File = "danach.mkv", Outcome = "Encoded" }));
            Online(lib, away);
            DataStore.ArchiveLogs(shared, "anderer-PC");
            DataStore.WriteReset(shared, DateTime.UtcNow);
            DataStore.Sync(lib.Target, force: true);
        }
        finally
        {
            Scanner.SkewForTests = null;
        }
        Assert.Equal("danach.mkv", Assert.Single(StatsLog.ReadAll([lib.Target])).File);
    }

    [Fact]
    public void Kurz_gesperrtes_Protokoll_wird_beim_Zuruecksetzen_doch_archiviert()
    {
        var target = Path.Combine(TestTemp.Root, "r7-arch2-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(target);
        Assert.True(StatsLog.Append(target, new StatsRecord { TimeUtc = DateTime.UtcNow, Outcome = "Encoded", File = "a.mkv" }));
        var log = Directory.GetFiles(StatsLog.Folder(target), "*.jsonl").Single();
        var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.None);
        _ = Task.Delay(600).ContinueWith(_ => fs.Dispose());
        Assert.Empty(StatsLog.Archive([target]).Failed);
        Assert.Empty(StatsLog.ReadAll([target]));
    }

    [Fact]
    public void Nicht_archivierter_Spiegel_ueberschreibt_beim_Abgleich_nicht_die_neue_Datei_eines_anderen_PCs()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        var (shared, local) = DataStore.StatsDirs(lib.Target);
        string Line(string file, DateTime t) => System.Text.Json.JsonSerializer.Serialize(new StatsRecord { TimeUtc = t, Machine = "PC-X", File = file, Outcome = "Encoded" }) + "\n";
        Assert.NotNull(local);
        Directory.CreateDirectory(local);
        var old = Line("alt1.mkv", DateTime.UtcNow.AddDays(-2)) + Line("alt2.mkv", DateTime.UtcNow.AddDays(-1));
        Directory.CreateDirectory(shared);
        File.WriteAllText(Path.Combine(shared, "PC-X.jsonl"), old);
        File.WriteAllText(Path.Combine(local, "PC-X.jsonl"), old);
        // Der Spiegel ist beim Zurücksetzen gerade offen und bleibt liegen.
        using (new FileStream(Path.Combine(local, "PC-X.jsonl"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Empty(StatsLog.Archive([lib.Target]).Failed);
        // Danach schreibt PC-X seine neue, kürzere Datei in die Ablage.
        File.WriteAllText(Path.Combine(shared, "PC-X.jsonl"), Line("neu.mkv", DateTime.UtcNow));
        DataStore.Sync(lib.Target, force: true);
        Assert.Contains("neu.mkv", File.ReadAllText(Path.Combine(shared, "PC-X.jsonl")));
        Assert.DoesNotContain("alt1.mkv", File.ReadAllText(Path.Combine(shared, "PC-X.jsonl")));
    }

    [Fact]
    public void Laesst_sich_die_Kopie_eines_anderen_PCs_nicht_archivieren_bleibt_dessen_neue_Datei()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        var (shared, local) = DataStore.StatsDirs(lib.Target);
        string Line(string file, DateTime t) => System.Text.Json.JsonSerializer.Serialize(new StatsRecord { TimeUtc = t, Machine = "PC-X", File = file, Outcome = "Encoded" }) + "\n";
        Assert.NotNull(local);
        Directory.CreateDirectory(local);
        File.WriteAllText(Path.Combine(local, "PC-X.jsonl"), Line("alt1.mkv", DateTime.UtcNow.AddDays(-2)) + Line("alt2.mkv", DateTime.UtcNow.AddDays(-1)));
        DataStore.ArchiveLogs(shared, "anderer-PC");
        DataStore.WriteReset(shared, DateTime.UtcNow.AddMinutes(-5));
        File.WriteAllText(Path.Combine(shared, "PC-X.jsonl"), Line("neu.mkv", DateTime.UtcNow));
        using (new FileStream(Path.Combine(local, "PC-X.jsonl"), FileMode.Open, FileAccess.Read, FileShare.Read))
            DataStore.Sync(lib.Target, force: true);
        Assert.Contains("neu.mkv", File.ReadAllText(Path.Combine(shared, "PC-X.jsonl")));

        DataStore.Sync(lib.Target, force: true);
        Assert.Equal("neu.mkv", Assert.Single(StatsLog.ReadAll([lib.Target])).File);
    }

    [Fact]
    public void Statistik_zurueckgesetzt_im_Aussetzer_behaelt_die_neuen_Datensaetze()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target, force: true);
        for (var i = 0; i < 3; i++)
            Assert.True(StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = DateTime.UtcNow.AddDays(-1), Machine = FileLock.ComputerName, File = $"alt{i}.mkv", Outcome = "Encoded" }));
        DataStore.Sync(lib.Target, force: true);

        var away = Offline(lib);
        StatsLog.Archive([lib.Target]);
        Assert.True(StatsLog.Append(lib.Target, new StatsRecord { TimeUtc = DateTime.UtcNow, Machine = FileLock.ComputerName, File = "neu.mkv", Outcome = "Encoded" }));
        Online(lib, away);
        DataStore.Sync(lib.Target, force: true);

        var all = StatsLog.ReadAll([lib.Target]);
        var only = Assert.Single(all);
        Assert.Equal("neu.mkv", only.File);
    }

    [Fact]
    public void Laufender_Lauf_behaelt_seine_Quelle_auch_wenn_eine_Analyse_eine_neue_verknuepft()
    {
        var root = Path.Combine(TestTemp.Root, "r7-link-" + Guid.NewGuid().ToString("N")[..8]);
        var output = Path.Combine(root, "Ziel");
        var serien = Path.Combine(root, "Serien");
        var alle = Path.Combine(root, "Alle Serien");
        using (DataStore.KeepLinked(output, serien))
        {
            // Eine Analyse mit geänderter Quelle verknüpft sie; „Alle Serien“ käme alphabetisch zuerst.
            DataStore.Link(output, alle);
            Assert.Equal(serien, DataStore.SourceOf(output));
        }
    }
}
