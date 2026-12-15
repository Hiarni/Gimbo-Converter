using System.Text.Json;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

public sealed class DoppelteUmbenennenFixTests
{
    private static string Tmp() { var d = Path.Combine(TestTemp.Root, "fk-dup-ren-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(d); return d; }

    private static string Touch(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    // ---------------- Folgennummern ----------------

    [Theory]
    [InlineData("Show 1x01-02 Titel", 1, 1, 2, "Titel")]
    [InlineData("Show 1x01x02 Titel", 1, 1, 2, "Titel")]
    [InlineData("Show 1x01-1x02 - Titel", 1, 1, 2, "Titel")]
    [InlineData("Show.S01E05-06.Titel", 1, 5, 6, "Titel")]
    [InlineData("Show.S01E01-E03.Titel", 1, 1, 3, "Titel")]
    [InlineData("Show - S01E01.S01E02 - Titel", 1, 1, 2, "Titel")]
    [InlineData("Show - S01E01-S01E02 - Titel", 1, 1, 2, "Titel")]
    public void Mehrfachfolgen_werden_erkannt(string name, int season, int ep, int end, string title)
    {
        var i = EpisodeParser.Parse(name, null);
        Assert.Equal((season, ep, end, title), (i.Season!.Value, i.Episode!.Value, i.EpisodeEnd!.Value, i.Title));
    }

    [Theory]
    [InlineData("Show - S01E05-24 Stunden", 5, "24 Stunden")]
    [InlineData("Show - 1x05-24 Stunden", 5, "24 Stunden")]
    [InlineData("Show.S01E05-04.Titel", 5, "04.Titel")]
    public void Zahl_hinter_Bindestrich_ist_nicht_immer_eine_Folge(string name, int ep, string titleStart)
    {
        var i = EpisodeParser.Parse(name, null);
        Assert.Equal(ep, i.Episode);
        Assert.Null(i.EpisodeEnd);
        Assert.StartsWith(titleStart.Replace('.', ' '), i.Title);
    }

    [Fact]
    public void Staffellauf_ist_keine_Folge()
    {
        var i = EpisodeParser.Parse("Doku 4x100m Staffellauf", null);
        Assert.Null(i.Season);
        Assert.Null(i.Episode);
        Assert.False(DuplicateNames.Episode("Doku 4x100m Staffellauf").Found);
        var part = EpisodeParser.Parse("Zeit Reise - 1x02a - Das Ende", null);
        Assert.Equal((1, 2, "a", "Das Ende"), (part.Season!.Value, part.Episode!.Value, part.PartLetter, part.Title));
    }

    [Theory]
    [InlineData("Show 1x01Pilot", "Pilot")]
    [InlineData("Show 1x01–Titel", "Titel")]
    [InlineData("Show 1x01—Titel", "Titel")]
    [InlineData("Show 1x01+Bonus", "Bonus")]
    [InlineData("Show 1x01'Titel", "Titel")]
    [InlineData("Show 1x01&Mehr", "Mehr")]
    [InlineData("Show 1x01!Titel", "Titel")]
    public void NxN_mit_beliebigem_Zeichen_danach_wird_erkannt(string name, string titleWord)
    {
        var i = EpisodeParser.Parse(name, null);
        Assert.Equal((1, 1), (i.Season, i.Episode));
        Assert.Null(i.EpisodeEnd);
        Assert.Contains(titleWord, i.Title);
        var e = DuplicateNames.Episode(name);
        Assert.True(e.Found);
        Assert.Equal("show", e.SeriesKey);
    }

    [Theory]
    [InlineData("Doku 4x100m Staffellauf")]
    [InlineData("Doku 4x100M-Lauf")]
    [InlineData("Doku 2x45min Spezial")]
    public void Einheit_hinter_NxN_ist_keine_Folge(string name)
    {
        Assert.Null(EpisodeParser.Parse(name, null).Episode);
        Assert.False(DuplicateNames.Episode(name).Found);
    }

    [Theory]
    [InlineData("Show.S01E01-05", 1, 5)]
    [InlineData("Show.S02E10-14.Titel", 10, 14)]
    [InlineData("Show - S01E01-11 - Alle", 1, 11)]
    public void Sammeldateien_mit_groesserer_Luecke_sind_Mehrfachfolgen(string name, int ep, int end)
    {
        var i = EpisodeParser.Parse(name, null);
        Assert.Equal((ep, end), (i.Episode, i.EpisodeEnd));
    }

    [Fact]
    public void Mehrfachfolgen_im_NxN_Muster_fuer_Doppelte()
    {
        var e = DuplicateNames.Episode("Show 1x01-02 Titel");
        Assert.True(e.Found);
        Assert.Equal(("show", "titel"), (e.SeriesKey, e.TitleKey));
        Assert.Equal("titel", DuplicateNames.Episode("Show 1x01x02 Titel").TitleKey);
        Assert.Equal("a", DuplicateNames.Episode("Zeit Reise (2005) - 1x02a - Das Ende").Part);
    }

    [Fact]
    public void Sample_gehoert_nur_zum_Original_mit_gleichem_Namen()
    {
        Assert.Equal(DuplicateNames.SampleIdentity("Show.S01E07.German.720p.mkv"), DuplicateNames.SampleIdentity("Show.S01E07.German.720p.sample.mkv"));
        Assert.Equal(DuplicateNames.SampleIdentity("Show.S01E08.German.720p.mkv"), DuplicateNames.SampleIdentity("sample-show.s01e08.german.720p.mkv"));
        Assert.NotEqual(DuplicateNames.SampleIdentity("Show.S01E07.German.720p.mkv"), DuplicateNames.SampleIdentity("Show.S01E07.English.1080p.sample.mkv"));
    }

    // ---------------- Doppelte: komprimierte Fassung ----------------

    [Fact]
    public void Komprimierte_Fassung_bleibt_wenn_ein_anderes_Video_mit_gleichem_Stamm_bleibt()
    {
        var root = Tmp();
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var gone = Touch(Path.Combine(input, "Show", "Film.mkv"), "gross gross");
        var keep = Touch(Path.Combine(input, "Show", "Film-neu.mkv"), "klein");
        var other = Touch(Path.Combine(input, "Show", "Film.avi"), "andere Quelle");
        var target = Touch(Path.Combine(output, "Show", "Film.mkv"), "komprimiert");
        DuplicateDecision Del() => new(gone, keep, new FileInfo(gone).Length, null) { KeepBytes = new FileInfo(keep).Length };

        var result = DuplicateCleaner.Execute([Del()], input, output);
        Assert.Equal(gone, Assert.Single(result.Deleted).File);
        Assert.Empty(result.Outputs);
        Assert.True(File.Exists(target));
        Assert.True(File.Exists(other));

        File.Delete(other);
        Touch(gone, "gross gross");
        var again = DuplicateCleaner.Execute([Del()], input, output);
        Assert.Single(again.Deleted);
        Assert.Equal(target, Assert.Single(again.Outputs));
        Assert.False(File.Exists(target));
    }

    [Theory]
    [InlineData(".vob")]
    [InlineData(".flv")]
    [InlineData(".mts")]
    [InlineData(".divx")]
    [InlineData(".ogm")]
    public void Geschwister_mit_selteneren_Endungen_behalten_die_komprimierte_Fassung(string ext)
    {
        var root = Tmp();
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var gone = Touch(Path.Combine(input, "Show", "Film.mkv"), "gross gross");
        var keep = Touch(Path.Combine(input, "Show", "Film-neu.mkv"), "klein");
        Touch(Path.Combine(input, "Show", "Film" + ext), "andere Quelle");
        var target = Touch(Path.Combine(output, "Show", "Film.mkv"), "komprimiert");
        var d = new DuplicateDecision(gone, keep, new FileInfo(gone).Length, null) { KeepBytes = new FileInfo(keep).Length };

        var result = DuplicateCleaner.Execute([d], input, output);
        Assert.Single(result.Deleted);
        Assert.Empty(result.Outputs);
        Assert.True(File.Exists(target));
    }

    [Fact]
    public void Endungen_des_Profils_zaehlen_ebenfalls_als_Geschwister()
    {
        var root = Tmp();
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var gone = Touch(Path.Combine(input, "Show", "Film.mkv"), "gross gross");
        var keep = Touch(Path.Combine(input, "Show", "Film-neu.mkv"), "klein");
        Touch(Path.Combine(input, "Show", "Film.eigen"), "andere Quelle");
        var target = Touch(Path.Combine(output, "Show", "Film.mkv"), "komprimiert");
        var d = new DuplicateDecision(gone, keep, new FileInfo(gone).Length, null) { KeepBytes = new FileInfo(keep).Length };

        var result = DuplicateCleaner.Execute([d], input, output, ["mkv", "*.eigen"]);
        Assert.Single(result.Deleted);
        Assert.Empty(result.Outputs);
        Assert.True(File.Exists(target));
    }

    // ---------------- Umbenennen: Zielordner und Namen ----------------

    [Fact]
    public void Fehlender_Zielordner_zaehlt_nur_mit_lesbarem_Elternordner_als_leer()
    {
        var root = Tmp();
        Assert.True(RenamePlanner.TargetReachable(new RenameLibrary(Path.Combine(root, "Serien"), Path.Combine(root, "Komprimiert"))));
        Assert.False(RenamePlanner.TargetReachable(new RenameLibrary(Path.Combine(root, "Serien"), Path.Combine(root, "fehlt", "Komprimiert"))));
    }

    [Fact]
    public void Ohne_Zielordner_ziehen_Merkliste_und_Pruefvermerke_trotzdem_mit()
    {
        var root = Tmp();
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var src = Touch(Path.Combine(input, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv"));
        var oldPaths = new LibraryPaths(input, output, src);
        MarkList.Mark(oldPaths, "G95", "ueber der Grenze", "CQ 27", 95);
        Assert.True(MarkList.IsMarked(oldPaths, "G95"));
        Assert.False(Directory.Exists(output));

        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") };
        var it = Assert.Single(RenamePlanner.Analyze(input, opt, output));
        Assert.True(it.CanRename, string.Join(" | ", it.Notes));
        it.Selected = true;
        var r = RenamePlanner.Execute([it], opt);
        Assert.Equal((1, 0), (r.Renamed, r.Failed));

        var newSrc = Path.Combine(Path.GetDirectoryName(src)!, it.NewName + ".mkv");
        Assert.True(File.Exists(newSrc));
        Assert.True(MarkList.IsMarked(new LibraryPaths(input, output, newSrc), "G95"));
        Assert.False(MarkList.IsMarked(new LibraryPaths(input, output, src), "G95"));
    }

    [Fact]
    public void Sperre_unter_dem_neuen_Namen_wird_waehrend_des_Verschiebens_gehalten_und_danach_freigegeben()
    {
        var root = Tmp();
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var src = Touch(Path.Combine(input, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv"));
        var outDir = Path.Combine(output, "Insel", "Staffel 1");
        Touch(Path.Combine(outDir, "Insel.S01E04.German.DL.720p.mkv"), "komprimiert");
        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") };
        var it = Assert.Single(RenamePlanner.Analyze(input, opt, output));
        it.Selected = true;

        // Haelt ein anderer (lebender) Prozess die Sperre des neuen Namens, wird nichts verschoben.
        using (var other = FileLock.TryAcquire(Path.Combine(outDir, it.NewName + ".lock"), 24, out _, "Test"))
        {
            Assert.NotNull(other);
            Assert.Equal(1, RenamePlanner.Execute([it], opt).Failed);
            Assert.True(File.Exists(src));
        }

        it.Selected = true;
        var r = RenamePlanner.Execute([it], opt);
        Assert.Equal((1, 0), (r.Renamed, r.Failed));
        Assert.True(File.Exists(Path.Combine(outDir, it.NewName + ".mkv")));
        Assert.Empty(Directory.GetDirectories(outDir, "*.lock"));
    }

    private static string? MissingDrive()
    {
        if (!OperatingSystem.IsWindows()) return null;
        for (var c = 'Z'; c >= 'K'; c--)
            if (!Directory.Exists($"{c}:\\")) return $"{c}:\\Komprimiert";
        return null;
    }

    [SkippableFact]
    public void Nicht_erreichbarer_Zielordner_ist_ein_Konflikt_und_die_Quelle_bleibt()
    {
        var output = MissingDrive();
        Skip.If(output is null, "Nur unter Windows mit freiem Laufwerksbuchstaben.");
        var input = Path.Combine(Tmp(), "Serien");
        var src = Touch(Path.Combine(input, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv"));
        var opt = new RenameOptions { LocalJournalDir = Path.Combine(Path.GetDirectoryName(input)!, "_lokal") };
        var it = Assert.Single(RenamePlanner.Analyze(input, opt, output));
        Assert.Equal(RenameStatus.Conflict, it.Status);
        Assert.Contains(it.Notes, n => n.Contains(output));

        it.Status = RenameStatus.Ready;
        it.Selected = true;
        var r = RenamePlanner.Execute([it], opt);
        Assert.Equal(1, r.Failed);
        Assert.Equal(0, r.Renamed);
        Assert.True(File.Exists(src));
    }

    [Fact]
    public void Noch_nicht_angelegter_Zielordner_blockiert_nicht()
    {
        var root = Tmp();
        var input = Path.Combine(root, "Serien");
        Touch(Path.Combine(input, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv"));
        var it = Assert.Single(RenamePlanner.Analyze(input, new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") }, Path.Combine(root, "Komprimiert")));
        Assert.True(it.CanRename, string.Join(" | ", it.Notes));
        Assert.NotNull(it.Library);
    }

    [Fact]
    public void Bibliothek_mit_dem_laengsten_Quellordner_gewinnt()
    {
        var root = Tmp();
        var file = Path.Combine(root, "Serien", "Insel", "a.mkv");
        RenameLibrary outer = new(root, Path.Combine(root, "Aussen")), inner = new(Path.Combine(root, "Serien"), Path.Combine(root, "Innen"));
        Assert.Same(inner, RenamePlanner.LibraryFor(file, [outer, inner]));
        Assert.Same(inner, RenamePlanner.LibraryFor(file, [inner, outer]));
        Assert.Null(RenamePlanner.LibraryFor(Path.Combine(TestTemp.Root, "x.mkv"), [inner]));
    }

    [Fact]
    public void Gleicher_Stamm_mit_anderer_Endung_ist_ein_Konflikt()
    {
        var root = Tmp();
        var src = Touch(Path.Combine(root, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv"));
        var taken = Touch(Path.Combine(root, "Insel", "Staffel 1", "S01E04.ts"));
        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") };
        var it = Assert.Single(RenamePlanner.Analyze([root], opt));
        Assert.Equal("S01E04", it.NewName);
        Assert.Equal(RenameStatus.Conflict, it.Status);

        it.Status = RenameStatus.Ready;
        it.Selected = true;
        var r = RenamePlanner.Execute([it], opt);
        Assert.Equal(1, r.Failed);
        Assert.True(File.Exists(src));
        Assert.True(File.Exists(taken));
    }

    [Fact]
    public void Sperre_unter_dem_neuen_Namen_im_Zielordner_blockiert()
    {
        var root = Tmp();
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var src = Touch(Path.Combine(input, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv"));
        var opt = new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") };
        Directory.CreateDirectory(Path.Combine(output, "Insel", "Staffel 1", "S01E04.lock"));
        var it = Assert.Single(RenamePlanner.Analyze(input, opt, output));
        it.Selected = true;
        var r = RenamePlanner.Execute([it], opt);
        Assert.Equal(1, r.Failed);
        Assert.True(File.Exists(src));

        Directory.Delete(Path.Combine(output, "Insel", "Staffel 1", "S01E04.lock"));
        Touch(Path.Combine(output, "Insel", "Staffel 1", "S01E04.part.mkv"));
        it.Selected = true;
        Assert.Equal(1, RenamePlanner.Execute([it], opt).Failed);
        Assert.True(File.Exists(src));
    }

    // ---------------- Rueckgaengig ----------------

    private static string Journal(string dir, params FileMove[] moves)
    {
        var file = Path.Combine(dir, "lauf.jsonl");
        File.WriteAllLines(file, ["{}", .. moves.Select(m => JsonSerializer.Serialize(m))]);
        return file;
    }

    [SkippableFact]
    public void Teilweises_Rueckgaengig_laesst_die_offenen_Schritte_im_Protokoll()
    {
        // Offen bleibt nur, was in einem nicht erreichbaren Ordner liegt (Laufwerk weg).
        var away = MissingDrive();
        Skip.If(away is null, "Nur unter Windows mit freiem Laufwerksbuchstaben.");
        var d = Tmp();
        string P(string n) => Path.Combine(d, n);
        var far = Path.Combine(away, "Serie");
        Touch(P("neu1.mkv"));
        var journal = Journal(d, new FileMove(P("alt1.mkv"), P("neu1.mkv")), new FileMove(Path.Combine(far, "alt2.mkv"), Path.Combine(far, "neu2.mkv")));

        var first = RenamePlanner.Undo(journal);
        Assert.Equal((1, 1), (first.Renamed, first.Failed));
        Assert.NotEmpty(first.Errors);
        Assert.True(File.Exists(P("alt1.mkv")));
        Assert.True(File.Exists(journal));
        var left = File.ReadAllLines(journal);
        Assert.Equal(2, left.Length);
        Assert.Equal(Path.Combine(far, "neu2.mkv"), JsonSerializer.Deserialize<FileMove>(left[1])!.To);
        Assert.False(Assert.Single(RenamePlanner.Journals([d])).Undone);
    }

    [Fact]
    public void Rueckgaengig_verwirft_legitim_verschwundene_Dateien_in_erreichbaren_Ordnern()
    {
        var d = Tmp();
        string P(string n) => Path.Combine(d, n);
        Touch(P("neu1.mkv"));
        // Vermerk und nfo sind inzwischen weg (z. B. auf einem anderen PC geloescht), ihr Ordner ist aber da; auch ein leer
        // gewordener und entfernter Unterordner (Merkliste) zaehlt als erreichbar.
        var journal = Journal(d, new FileMove(P("alt1.mkv"), P("neu1.mkv")), new FileMove(P("alt1.nfo"), P("neu1.nfo")),
            new FileMove(P(Path.Combine("Merkliste", "alt1.G95.txt")), P(Path.Combine("Merkliste", "neu1.G95.txt"))));

        var r = RenamePlanner.Undo(journal);
        Assert.Equal((1, 0), (r.Renamed, r.Failed));
        Assert.Empty(r.Errors);
        Assert.True(File.Exists(P("alt1.mkv")));
        Assert.True(Assert.Single(RenamePlanner.Journals([d])).Undone);
    }

    [Fact]
    public void Zurueckgerollte_Schritte_werden_beim_Rueckgaengig_uebersprungen()
    {
        var d = Tmp();
        string P(string n) => Path.Combine(d, n);
        Touch(P("b.mkv"));
        Touch(P("c.nfo"));
        var journal = Journal(d, new FileMove(P("a.mkv"), P("b.mkv")), new FileMove(P("c.nfo"), P("d.nfo")), new FileMove(P("d.nfo"), P("c.nfo")));
        var r = RenamePlanner.Undo(journal);
        Assert.Equal((1, 0), (r.Renamed, r.Failed));
        Assert.True(File.Exists(P("a.mkv")));
        Assert.True(File.Exists(P("c.nfo")));
        Assert.False(File.Exists(P("d.nfo")));
    }
}
