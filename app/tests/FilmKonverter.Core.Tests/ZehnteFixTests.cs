using System.Diagnostics;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

// Titel und Editionen beim Umbenennen, Ordnersuche mit Junctions und macOS-Begleitdateien.
public sealed class ZehnteFixTests
{
    [Fact]
    public void Dateisuche_laesst_sich_abbrechen_und_laesst_ausgeschlossene_Ordner_aus()
    {
        var root = TestTemp.Dir("suche-abbruch-");
        foreach (var dir in new[] { "Serie", ".gimbo", "#snapshot", "Ziel" })
        {
            Directory.CreateDirectory(Path.Combine(root, dir));
            File.WriteAllText(Path.Combine(root, dir, "Folge.mkv"), "x");
        }
        var files = Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], ExcludeDir = Path.Combine(root, "Ziel") }).Files;
        Assert.Equal([Path.Combine(root, "Serie", "Folge.mkv")], files);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Scanner.Find(root, new ScanFilter { Extensions = [".mkv"], Cancel = cts.Token }));
    }

    [Theory]
    [InlineData("S01E01 - Pilot (German)", "Pilot")]
    [InlineData("S01E01 - Titel German 2019 1080p", "Titel")]
    [InlineData("S01E01 - Deutsch für Anfänger", "Deutsch für Anfänger")]
    [InlineData("S01E05 - Caught in the Web", "Caught in the Web")]
    [InlineData("S01E01 - Johnny English (2003)", "Johnny English (2003)")]
    public void Episodentitel_mit_Sprach_und_Klammerangaben(string name, string title)
    {
        Assert.Equal(title, EpisodeParser.Parse(name, "Staffel 1").Title);
    }

    [Theory]
    [InlineData("Film Extended Cut (2010)", "Film")]
    [InlineData("Der Herr der Ringe Extended Edition (2001)", "Der Herr der Ringe")]
    [InlineData("Film Uncut 2010", "Film")]
    [InlineData("The Extended Family (2015)", "The Extended Family")]
    [InlineData("Hybrid.2007.1080p.BluRay.x264-GRP", "Hybrid")]
    [InlineData("Hybrid (2007)", "Hybrid")]
    [InlineData("Cam.2018.1080p.WEB-GRP", "Cam")]
    [InlineData("TS.2019.1080p.WEB-GRP", "TS")]
    [InlineData("The Hybrid (2014)", "The Hybrid")]
    [InlineData("The.Hybrid.2014.1080p.WEB-GRP", "The Hybrid")]
    public void Editionen_bleiben_ausserhalb_des_Filmtitels(string name, string title)
    {
        Assert.Equal(title, EpisodeParser.ParseMovie(name).Title);
    }

    [Theory]
    [InlineData("Film.2019.Hindi.1080p.WEB-DL.x264-GRP")]
    [InlineData("Film.2019.KORSUB.HDRip")]
    [InlineData("Film.2010.PAL.DVDR-GRP")]
    [InlineData("Film.2012.TURKISH.1080p.WEB")]
    public void Sprach_und_Szenewoerter_sind_keine_Fassung(string name)
    {
        var i = EpisodeParser.ParseMovie(name);
        Assert.Equal(("Film", ""), (i.Title, i.Edition));
    }

    [SkippableFact]
    public void Suche_betritt_keine_Junctions_und_ueberspringt_macOS_Begleitdateien()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Junctions nur unter Windows.");
        var root = TestTemp.Dir("junction-");
        Directory.CreateDirectory(Path.Combine(root, "a"));
        File.WriteAllText(Path.Combine(root, "a", "Film.mkv"), "x");
        File.WriteAllText(Path.Combine(root, "a", "._Film.mkv"), "x");
        // Eine zweite Platte als Unterordner (Link nach außerhalb) wird weiter durchsucht.
        var outside = TestTemp.Dir("junction-aussen-");
        File.WriteAllText(Path.Combine(outside, "Serie.mkv"), "x");
        var link = Path.Combine(root, "a", "Schleife");
        var disk = Path.Combine(root, "Platte2");
        Junction(link, root);
        Junction(disk, outside);
        try
        {
            Assert.True(Directory.Exists(link));
            var files = Scanner.Find(root, new ScanFilter { Extensions = [".mkv"] }).Files.Order(StringComparer.Ordinal).ToList();
            Assert.Equal([Path.Combine(root, "Platte2", "Serie.mkv"), Path.Combine(root, "a", "Film.mkv")], files);
        }
        finally
        {
            Directory.Delete(link);
            Directory.Delete(disk);
        }
    }

    private static void Junction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.WaitForExit();
    }
}
