using System.Diagnostics;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// Kurze NAS-Aussetzer dürfen kein falsches Ergebnis hinterlassen.
[Collection("media")]
public sealed class NasAussetzerFixTests(TestMedia m) : TempDirs
{
    [Fact]
    public void Faellt_der_Ordner_waehrend_der_Suche_weg_gilt_er_nicht_als_leer()
    {
        var root = Path.Combine(NewTempDir("suche"), "Serien");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "a.mkv"), "x");
        File.WriteAllText(Path.Combine(root, "b.mkv"), "xy");
        var gone = false;
        double? Rate(string f, long size, DateTime time)
        {
            if (!gone) Directory.Move(root, root + "-weg");
            gone = true;
            return 1;
        }
        Assert.Throws<DirectoryNotFoundException>(() => Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], Order = FileOrder.HighestRateFirst, RateOf = Rate }));
        Directory.Move(root + "-weg", root);
        Assert.Equal(2, Scanner.Find(root, [".mkv"]).Count);
    }

    [SkippableFact]
    public async Task Zaehlen_mit_Lesefehler_liefert_keine_Zahl()
    {
        var tools = await ScriptFfmpeg.CreateAsync(NewTempDir("wrap"), m.Tools, null, "echo 250; echo '[matroska,webm @ 0] Read error at pos. 4096 (0x1000)' >&2; exit 0");
        Assert.Equal(-1, await tools.CountVideoPacketsAsync(m.Sdr8));
        var cut = await ScriptFfmpeg.CreateAsync(NewTempDir("wrap"), m.Tools, null, "echo 250; echo '[matroska,webm @ 0] File ended prematurely at pos. 4096 (0x1000)' >&2; exit 0");
        Assert.Equal(250, await cut.CountVideoPacketsAsync(m.Sdr8));
    }

    [SkippableFact]
    public async Task Nachbessern_nennt_einen_Lesefehler_beim_Zaehlen_nicht_beschaedigt()
    {
        var lib = NewTempDir("zaehl");
        var file = Path.Combine(lib, "Folge.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=1280x720:rate=24", "-f", "lavfi", "-i", "sine=440:sample_rate=48000", "-t", "10",
            "-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error:level-idc=62", "-c:a", "aac", file]);
        using (var fs = new FileStream(file, FileMode.Open, FileAccess.ReadWrite))
        {
            fs.Seek(20_000, SeekOrigin.Begin);
            fs.Write(Enumerable.Repeat((byte)0xFF, 300).ToArray());
        }
        File.SetLastWriteTime(file, DateTime.Now.AddHours(-1));
        var tools = await ScriptFfmpeg.CreateAsync(NewTempDir("wrap"), m.Tools, null, """
            case " $* " in *" -count_packets "*) case "$*" in *gimbo-tmp*) echo 100;; *) echo 240;; esac; echo 'Read error at pos. 4096' >&2; exit 0;; esac
            exec "$REAL" "$@"
            """);
        var p = Profile.Nvidia();
        p.OutputDir = Path.Combine(lib, "nirgends");
        var rec = new Recorder();
        await new CleanupRun(p, tools, rec) { Cache = null }.RunAsync(new CleanupOptions { Folder = lib, ApplyProfileRules = false }, CancellationToken.None);
        var end = rec.Files.Single().End;
        Assert.Equal(Outcome.Error, end.Outcome);
        Assert.True(end.Message.Contains("Lesefehler") || end.Message.Contains("read error"), end.Message);
        Assert.DoesNotContain("beschädigt", end.Message);
    }

    [SkippableFact]
    public void Ziel_im_Quellordner_wird_nach_einem_Aussetzer_sofort_wieder_erkannt()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "mklink nur unter Windows.");
        var root = NewTempDir("innen");
        var source = Path.Combine(root, "Serien");
        var alias = Path.Combine(root, "Netz");
        Directory.CreateDirectory(Path.Combine(source, "Komprimiert"));
        using (var p = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{alias}\" \"{source}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!)
            p.WaitForExit();
        Skip.IfNot(Directory.Exists(alias), "Verknüpfung ließ sich nicht anlegen.");
        try
        {
            Directory.Move(source, source + "-weg");
            Assert.Null(ScanFilter.OutputInside(source, Path.Combine(alias, "Komprimiert")));
            Directory.Move(source + "-weg", source);
            Assert.Equal(Path.Combine(source, "Komprimiert"), ScanFilter.OutputInside(source, Path.Combine(alias, "Komprimiert")));
        }
        finally
        {
            Directory.Delete(alias);
        }
    }

    [Fact]
    public void Abgebrochene_Kopie_einer_Begleitdatei_laesst_die_alte_unversehrt()
    {
        // Nur unter Windows verweigert eine Bereichssperre auch das Kopieren.
        if (!OperatingSystem.IsWindows()) return;
        var src = NewTempDir("src");
        var dst = NewTempDir("dst");
        var video = Path.Combine(src, "Film.mkv");
        File.WriteAllText(video, "v");
        var mka = Path.Combine(src, "Film.de.mka");
        File.WriteAllBytes(mka, new byte[8 << 20]);
        var old = Path.Combine(dst, "Film.de.mka");
        File.WriteAllText(old, "alt");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1));
        // Das Lesen bricht mittendrin ab, wie bei einem weggefallenen NAS.
        using (var fs = new FileStream(mka, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            fs.Lock(6 << 20, 1 << 20);
            Assert.Equal(0, Sidecars.Copy(video, dst));
        }
        Assert.Equal("alt", File.ReadAllText(old));
        Assert.Equal([old], Directory.GetFiles(dst));
        Assert.Equal(1, Sidecars.Copy(video, dst));
        Assert.Equal(8 << 20, new FileInfo(old).Length);
    }

    [Fact]
    public async Task Analyse_ohne_erreichbares_Ziel_bricht_ab_statt_alles_offen_zu_melden()
    {
        var root = NewTempDir("ana");
        var input = Path.Combine(root, "Serien");
        Directory.CreateDirectory(input);
        File.Copy(m.Sdr8, Path.Combine(input, "A.S01E01.mkv"));
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.MinSizeMb = 0;
        var free = "ZYXWVUTSRQPONM".First(c => !Directory.Exists(c + @":\"));
        p.OutputDir = free + @":\Ziel";
        await Assert.ThrowsAnyAsync<IOException>(() => LibraryAnalyzer.AnalyzeAsync(p, m.Tools, new ProbeCache(), null, CancellationToken.None));
        // Ein noch nie angelegter Zielordner auf einem erreichbaren Laufwerk ist in Ordnung.
        p.OutputDir = Path.Combine(root, "neu", "tief", "Ziel");
        Assert.Equal(1, (await LibraryAnalyzer.AnalyzeAsync(p, m.Tools, new ProbeCache(), null, CancellationToken.None)).Count(AnalysisState.Open));
    }

    [SkippableFact]
    public async Task Faellt_die_Quelle_waehrend_der_Analyse_weg_gilt_nichts_als_unlesbar()
    {
        var root = NewTempDir("ana");
        var input = Path.Combine(root, "Serien");
        Directory.CreateDirectory(input);
        File.Copy(m.Sdr8, Path.Combine(input, "A.S01E01.mkv"));
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.MinSizeMb = 0;
        p.OutputDir = Path.Combine(root, "Ziel");
        var unix = input.Replace('\\', '/');
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(root, "wrap"), m.Tools, null, $"mv '{unix}' '{unix}-weg'; exit 1");
        await Assert.ThrowsAnyAsync<IOException>(() => LibraryAnalyzer.AnalyzeAsync(p, tools, new ProbeCache(), null, CancellationToken.None));
    }

    [SkippableFact]
    public async Task Faellt_nur_die_Quelle_weg_gilt_eine_fertige_Datei_nicht_als_null_Byte_gross()
    {
        var root = NewTempDir("ana");
        var input = Path.Combine(root, "Serien");
        Directory.CreateDirectory(input);
        File.Copy(m.Sdr8, Path.Combine(input, "A.S01E01.mkv"));
        var p = Profile.Nvidia();
        p.InputDir = input;
        p.MinSizeMb = 0;
        p.OutputDir = Path.Combine(root, "Ziel");
        Directory.CreateDirectory(p.OutputDir);
        File.Copy(m.Hevc8, Path.Combine(p.OutputDir, "A.S01E01.mkv"));
        var unix = input.Replace('\\', '/');
        var tools = await ScriptFfmpeg.CreateAsync(Path.Combine(root, "wrap"), m.Tools, null, $"mv '{unix}' '{unix}-weg'; exit 1");
        await Assert.ThrowsAnyAsync<IOException>(() => LibraryAnalyzer.AnalyzeAsync(p, tools, new ProbeCache(), null, CancellationToken.None));
    }

    [Fact]
    public void Hilfsdateien_einer_Begleitdatei_bleiben_nicht_im_Ziel_liegen()
    {
        var src = NewTempDir("src");
        var dst = NewTempDir("dst");
        var video = Path.Combine(src, "Film.mkv");
        File.WriteAllText(video, "v");
        var srt = Path.Combine(src, "Film.de.srt");
        File.WriteAllText(srt, "neu");
        File.SetAttributes(srt, FileAttributes.ReadOnly);
        var target = Path.Combine(dst, "Film.de.srt");
        File.WriteAllText(target, "alt");
        File.SetLastWriteTimeUtc(target, DateTime.UtcNow.AddDays(-1));
        File.SetAttributes(target, FileAttributes.ReadOnly);
        // Rest einer Kopie, bei der das NAS wegfiel.
        var rest = target + ".1a2b3c4d.tmp";
        File.WriteAllText(rest, "ha");
        File.SetLastWriteTimeUtc(rest, DateTime.UtcNow.AddHours(-3));
        try
        {
            Sidecars.Copy(video, dst);
            Assert.Equal([target], Directory.GetFiles(dst));
        }
        finally
        {
            foreach (var f in Directory.GetFiles(dst).Append(srt)) File.SetAttributes(f, FileAttributes.Normal);
        }
    }
}
