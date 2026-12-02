using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// Gezielt gewählte Einzeldateien: Warteschlange (Vorziehen), Nachbessern und Prüflauf.
[Collection("media")]
public sealed class EinzeldateienTests(TestMedia m)
{
    private string NewDir(string prefix)
    {
        var d = Path.Combine(m.Dir, prefix + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    private async Task<string> Level62(string dir, string name)
    {
        var file = Path.Combine(dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=640x360:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-t", "2",
            "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error:level-idc=62", "-c:a", "ac3", file]);
        File.SetLastWriteTime(file, DateTime.Now.AddHours(-1));
        return file;
    }

    private static string Broken(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target);
        using var fs = new FileStream(target, FileMode.Open);
        var rnd = new Random(11);
        for (var i = 1; i < 40; i++) { fs.Position = fs.Length * i / 41; var junk = new byte[600]; rnd.NextBytes(junk); fs.Write(junk); }
        return target;
    }

    // ---------------- Auswahl ----------------

    [Fact]
    public void Auswahl_ohne_Doppelte_mit_ungeeigneten_und_fehlenden_und_gemeinsamem_Ordner()
    {
        var root = NewDir("wahl");
        var a = Path.Combine(root, "Serie A", "Staffel 1", "A.S01E01.mkv");
        var b = Path.Combine(root, "Serie B", "B.S01E01.mkv");
        var mp4 = Path.Combine(root, "Serie B", "B.S01E02.mp4");
        var part = Path.Combine(root, "Serie B", "B.S01E03.part.mkv");
        foreach (var f in new[] { a, b, mp4, part })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllText(f, "x");
        }
        var missing = Path.Combine(root, "Serie B", "fehlt.mkv");

        var pick = PickedFiles.Of([b, "\"" + a + "\"", b.ToUpperInvariant(), mp4, part, missing, "", "  "], [".mkv"]);
        Assert.Equal([a, b], pick.Files);
        Assert.Equal(2, pick.Unsuitable);
        Assert.Equal(1, pick.Missing);
        Assert.Equal(root, pick.CommonFolder);
        Assert.Equal(Path.Combine("Serie A", "Staffel 1", "A.S01E01.mkv"), pick.Display(a));

        var one = PickedFiles.Of([a], [".mkv"]);
        Assert.Equal(Path.GetDirectoryName(a), one.CommonFolder);
        Assert.Equal("A.S01E01.mkv", one.Display(a));

        Assert.Equal(2, PickedFiles.Of([b, mp4], ["mkv", "MP4"]).Files.Count);
        Assert.Empty(PickedFiles.Of(null, [".mkv"]).Files);
    }

    [Fact]
    public void Warteschlangen_Eintrag_erkennt_Dateien_an_der_Endung()
    {
        var exts = Profile.DefaultExtensions;
        Assert.True(new QueueEntry { Relative = @"Serie\Staffel 1\Folge.mkv" }.LooksLikeFile(exts));
        Assert.True(new QueueEntry { Relative = "Film.M2TS" }.LooksLikeFile(exts));
        Assert.False(new QueueEntry { Relative = @"Serie\Staffel 1" }.LooksLikeFile(exts));
        Assert.False(new QueueEntry { Relative = "Serie.2019" }.LooksLikeFile(exts));
        Assert.False(new QueueEntry { Relative = "" }.LooksLikeFile(exts));
        Assert.True(new QueueEntry { Relative = "Film.webm" }.LooksLikeFile(["webm"]));
    }

    // ---------------- Vorziehen: nur Dateien in der Warteschlange ----------------

    [Fact]
    public async Task Warteschlange_nur_mit_Dateien_kodiert_genau_diese_und_wird_leer()
    {
        var root = Path.Combine(m.Dir, "q1-" + Guid.NewGuid().ToString("N")[..6]);
        var input = Path.Combine(root, "Serien");
        string[] rels = [Path.Combine("A", "A.S01E01.mkv"), Path.Combine("A", "A.S01E02.mkv"), Path.Combine("B", "Staffel 1", "B.S01E01.mkv")];
        foreach (var r in rels)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(input, r))!);
            File.Copy(m.Sdr8, Path.Combine(input, r));
        }
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.OutputDir = Path.Combine(root, "Komprimiert");
        p.Encoder = EncoderKind.Cpu; p.CpuPreset = "ultrafast";
        p.MinSizeMb = 0; p.SkipNewerThanMinutes = 0; p.MinFreeSpaceGb = 0;
        var output = p.OutputDir;

        var outside = Path.Combine(root, "Woanders.mkv");
        File.Copy(m.Sdr8, outside);
        var picked = new[] { Path.Combine(input, rels[2]), Path.Combine(input, rels[0]), outside };
        Assert.Equal(2, WorkQueue.Add(output, input, picked, "PC1"));
        var q = WorkQueue.Read(output);
        Assert.Equal([rels[2], rels[0]], q.Select(e => e.Relative));
        Assert.All(q, e => Assert.True(e.LooksLikeFile(p.Extensions)));

        var rec = new Recorder();
        await new LibraryRun(p, m.Tools, rec) { Cache = null, QueueOnly = true, WriteStatsLog = false }.RunAsync(CancellationToken.None);
        Assert.Equal([rels[2], rels[0]], rec.Starts.Select(s => s.RelativePath));
        Assert.All(rec.Files, f => Assert.Equal(Outcome.Encoded, f.End.Outcome));
        Assert.True(File.Exists(Path.Combine(output, rels[0])));
        Assert.True(File.Exists(Path.Combine(output, rels[2])));
        Assert.False(File.Exists(Path.Combine(output, rels[1])));
        Assert.Empty(WorkQueue.Read(output));
    }

    // ---------------- Nachbessern ----------------

    [Fact]
    public async Task Nachbessern_bearbeitet_nur_die_ausgewaehlten_Dateien()
    {
        var lib = NewDir("nb-wahl");
        var a1 = await Level62(lib, Path.Combine("A", "A1.mkv"));
        var a2 = await Level62(lib, Path.Combine("A", "A2.mkv"));
        var b1 = await Level62(lib, Path.Combine("B", "B1.mkv"));
        var mp4 = Path.Combine(lib, "B", "B2.mp4");
        File.WriteAllText(mp4, "x");
        var a2Time = File.GetLastWriteTimeUtc(a2);
        var p = Profile.Nvidia();
        p.InputDir = Path.Combine(lib, "keine-quelle");
        p.OutputDir = Path.Combine(lib, "kein-ziel");

        var rec = new Recorder();
        var run = new CleanupRun(p, m.Tools, rec) { Cache = null, WriteStatsLog = false };
        await run.RunAsync(new CleanupOptions { Files = [b1, a1, b1, mp4, Path.Combine(lib, "fehlt.mkv")], ApplyProfileRules = false }, CancellationToken.None);

        Assert.Equal([Path.Combine("A", "A1.mkv"), Path.Combine("B", "B1.mkv")], rec.Starts.Select(s => s.RelativePath));
        Assert.All(rec.Files, f => Assert.Equal(Outcome.Replaced, f.End.Outcome));
        Assert.Equal(2, run.Counters.Filtered);
        Assert.Contains(rec.Statuses, s => s.Contains("2 MKV-Dateien ausgewählt") && s.Contains("1 keine MKV-Dateien") && s.Contains("1 nicht gefunden"));
        Assert.Equal(a2Time, File.GetLastWriteTimeUtc(a2));
        Assert.Empty(Directory.GetFiles(lib, "*.lock", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetFiles(lib, "*.gimbo-tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Nachbessern_einzelner_Dateien_im_Ziel_pflegt_Vermerke_und_Statistik_je_Ordner()
    {
        var root = NewDir("nb-ziel");
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "Komprimiert");
        var relA = Path.Combine("Serie A", "Staffel 1", "Folge.mkv");
        var relB = Path.Combine("Serie B", "Folge2.mkv");
        foreach (var r in new[] { relA, relB })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(input, r))!);
            File.WriteAllBytes(Path.Combine(input, r), new byte[5000]);
        }
        var fileA = await Level62(output, relA);
        var fileB = await Level62(output, relB);
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.OutputDir = output;
        var pathsA = new LibraryPaths(input, output, Path.Combine(input, relA));
        var oldA = new FileInfo(fileA).Length;
        MarkList.MarkOk(pathsA, p.MarkTag, 5000, oldA);

        var rec = new Recorder();
        await new CleanupRun(p, m.Tools, rec) { Cache = null }.RunAsync(new CleanupOptions { Files = [fileA, fileB] }, CancellationToken.None);

        Assert.Equal(2, rec.Files.Count);
        Assert.All(rec.Files, f => Assert.Equal(Outcome.Replaced, f.End.Outcome));
        Assert.True(MarkList.IsOk(pathsA, p.MarkTag, 5000, new FileInfo(fileA).Length));
        var stats = StatsLog.ReadAll([output]).Where(r => r.Outcome == "Cleaned").Select(r => r.File).OrderBy(f => f).ToList();
        Assert.Equal([relA, relB], stats);
        Assert.Empty(Directory.GetFiles(output, ".gimbo-ort-*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Bestaetigung_nennt_die_Zahl_der_ausgewaehlten_Dateien_und_ob_sie_im_Ziel_liegen()
    {
        var p = Profile.Nvidia();
        p.OutputDir = @"C:\Ziel";
        p.AudioLanguages = "de";
        Assert.True(TouchUpInfo.AreProfileTarget([@"C:\Ziel\A\x.mkv", @"C:\Ziel\y.mkv"], p));
        Assert.False(TouchUpInfo.AreProfileTarget([@"C:\Ziel\A\x.mkv", @"D:\Anders\y.mkv"], p));
        Assert.False(TouchUpInfo.AreProfileTarget([], p));
        var own = TouchUpInfo.ConfirmText(p, [@"C:\Ziel\A\x.mkv", @"C:\Ziel\y.mkv"], true);
        Assert.Contains("Die MKV-Dateien der Auswahl (2 Dateien) werden", own);
        Assert.Contains("indem die Quelle noch einmal komprimiert wird", own);
        var foreign = TouchUpInfo.ConfirmText(p, [@"D:\Anders\y.mkv"], true);
        Assert.Contains("der Auswahl (1 Datei)", foreign);
        Assert.Contains("keine Kopie aufbewahrt", foreign);
    }

    // ---------------- Prüflauf ----------------

    [Fact]
    public async Task Pruefen_einzelner_Dateien_verschiebt_nur_im_Ziel_und_vermerkt_nur_dort()
    {
        var root = NewDir("vfy-wahl");
        var output = Path.Combine(root, "Komprimiert");
        var good = Path.Combine(output, "S", "gut.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(good)!);
        File.Copy(m.Long720, good);
        var other = Path.Combine(output, "S", "nicht-gewaehlt.mkv");
        File.Copy(m.Long720, other);
        var badInside = Broken(m.Long720, Path.Combine(output, "S", "kaputt.mkv"));
        var badOutside = Broken(m.Long720, Path.Combine(root, "Download", "kaputt-draussen.mkv"));
        var goodOutside = Path.Combine(root, "Download", "gut-draussen.mkv");
        File.Copy(m.Long720, goodOutside);
        // Days zählt bei einer Auswahl nicht: auch eine alte Datei wird geprüft.
        File.SetCreationTime(good, DateTime.Now.AddDays(-10));
        File.SetLastWriteTime(good, DateTime.Now.AddDays(-10));
        var p = Profile.Nvidia();
        p.OutputDir = output;

        var rec = new Recorder();
        var run = new VerifyRun(p, m.Tools, rec);
        await run.RunAsync(new VerifyOptions { Files = [good, badInside, badOutside, goodOutside, Path.Combine(root, "notiz.txt")], DeleteBroken = true, Days = 1 }, CancellationToken.None);

        Assert.Equal(4, rec.Scanned);
        Assert.DoesNotContain(rec.Starts, s => s.RelativePath.Contains("nicht-gewaehlt"));
        Assert.Equal(Outcome.Encoded, rec.EndOf("gut.mkv").Outcome);
        Assert.Equal(Outcome.Encoded, rec.EndOf("gut-draussen").Outcome);
        Assert.Equal(Outcome.Error, rec.EndOf(Path.Combine("Komprimiert", "S", "kaputt.mkv")).Outcome);
        var outsideEnd = rec.EndOf("kaputt-draussen");
        Assert.Equal(Outcome.Error, outsideEnd.Outcome);
        Assert.Contains("nicht verschoben", outsideEnd.Message);
        Assert.Contains(rec.Statuses, s => s.Contains("1 keine Videodateien"));
        Assert.Contains(rec.Statuses, s => s.Contains("2 der ausgewählten Dateien liegen nicht im Zielordner"));

        Assert.False(File.Exists(badInside));
        Assert.True(File.Exists(Path.Combine(output, LibraryPaths.BrokenFolder, "S", "kaputt.mkv")));
        Assert.True(File.Exists(badOutside));
        Assert.False(Directory.Exists(Path.Combine(root, "Download", LibraryPaths.BrokenFolder)));
        Assert.True(MarkList.IsVerified(output, good, new FileInfo(good).Length));
        Assert.Empty(Directory.GetFiles(root, "*.lock", SearchOption.AllDirectories));
        var report = File.ReadAllText(run.ReportFile);
        Assert.Contains("kaputt.mkv", report);
        Assert.Contains("kaputt-draussen.mkv", report);

        // Ausdrücklich gewählt: trotz Prüfvermerk erneut geprüft, der Vermerk wird neu geschrieben.
        var markFile = MarkList.VerifyFile(output, good, new FileInfo(good).Length);
        File.SetLastWriteTimeUtc(markFile, DateTime.UtcNow.AddDays(-3));
        var rec2 = new Recorder();
        await new VerifyRun(p, m.Tools, rec2).RunAsync(new VerifyOptions { Files = [good, goodOutside] }, CancellationToken.None);
        Assert.Equal(Outcome.Encoded, rec2.EndOf("gut.mkv").Outcome);
        Assert.Equal(Outcome.Encoded, rec2.EndOf("gut-draussen").Outcome);
        Assert.True(File.GetLastWriteTimeUtc(markFile) > DateTime.UtcNow.AddHours(-1));
    }
}
