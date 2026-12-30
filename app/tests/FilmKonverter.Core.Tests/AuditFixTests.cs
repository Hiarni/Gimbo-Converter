using FilmKonverter.App.Services;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

// Umbenennen, Rückgängig, Prüflauf, Pfade der installierten/portablen Kopie.
public sealed class AuditFixTests
{
    private static string NewDir()
    {
        var d = Path.Combine(TestTemp.Root, "audit-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static string Touch(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    private static RenameItem Item(string source, string newName) =>
        new() { Source = source, RelativeSource = Path.GetFileName(source), Info = new EpisodeInfo(), NewName = newName, Status = RenameStatus.Ready, Selected = true };

    private static RenameOptions Opt(string dir) => new() { LocalJournalDir = Path.Combine(dir, "_lokal") };

    [Fact]
    public void Untertitel_eines_DivX_Videos_wandern_nicht_mit_dem_kuerzeren_Namen()
    {
        var dir = NewDir();
        var v = Touch(Path.Combine(dir, "Ep.mkv"));
        Touch(Path.Combine(dir, "Ep.Teil2.divx"));
        Touch(Path.Combine(dir, "Ep.Teil2.srt"));
        Touch(Path.Combine(dir, "Ep.de.srt"));
        Assert.Equal(["Ep.de.srt"], RenamePlanner.Companions(v).Select(Path.GetFileName));
    }

    [Fact]
    public void Scheitert_eine_Begleitdatei_wird_das_Video_zurueckbenannt()
    {
        var dir = NewDir();
        var v = Touch(Path.Combine(dir, "Alt.mkv"));
        var nfo = Touch(Path.Combine(dir, "Alt.nfo"));
        RenamePlanner.RenameResult r;
        using (new FileStream(nfo, FileMode.Open, FileAccess.Read, FileShare.None))
            r = RenamePlanner.Execute([Item(v, "Neu")], Opt(dir));
        Assert.Equal(1, r.Failed);
        Assert.True(File.Exists(v));
        Assert.True(File.Exists(nfo));
        Assert.False(File.Exists(Path.Combine(dir, "Neu.mkv")));
        // Ganz zurückbenannt: es gibt nichts rückgängig zu machen, also auch kein Protokoll.
        Assert.Null(r.Journal);
    }

    [Fact]
    public void Rueckgaengig_meldet_ein_inzwischen_anders_benanntes_Video()
    {
        var dir = NewDir();
        var v = Touch(Path.Combine(dir, "Alt.mkv"));
        Touch(Path.Combine(dir, "Alt.de.srt"));
        var r = RenamePlanner.Execute([Item(v, "Neu")], Opt(dir));
        Assert.Equal(1, r.Renamed);
        File.Move(Path.Combine(dir, "Neu.mkv"), Path.Combine(dir, "Neu (2019).mkv"));

        var u = RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(Path.Combine(dir, "Alt.de.srt")));
        Assert.Contains(u.Errors, e => e.Contains("Neu.mkv", StringComparison.Ordinal));
        // Der Lauf bleibt offen (zählt als übersprungen), damit er sich später noch rückgängig machen lässt.
        Assert.Equal(1, u.Failed);
        Assert.True(File.Exists(r.Journal!));

        File.Move(Path.Combine(dir, "Neu (2019).mkv"), Path.Combine(dir, "Neu.mkv"));
        Assert.Equal(1, RenamePlanner.Undo(r.Journal!).Renamed);
        Assert.True(File.Exists(v));
    }

    [Fact]
    public void Bleibt_das_Video_offen_bleiben_auch_seine_Begleitdateien_offen()
    {
        var dir = NewDir();
        var v = Touch(Path.Combine(dir, "Alt.mkv"));
        var srt = Touch(Path.Combine(dir, "Alt.de.srt"));
        var r = RenamePlanner.Execute([Item(v, "Neu")], Opt(dir));
        Assert.Equal(1, r.Renamed);
        // Sonarr benennt Video und Untertitel anders.
        File.Move(Path.Combine(dir, "Neu.mkv"), Path.Combine(dir, "X.mkv"));
        File.Move(Path.Combine(dir, "Neu.de.srt"), Path.Combine(dir, "X.de.srt"));
        Assert.Equal(0, RenamePlanner.Undo(r.Journal!).Renamed);

        File.Move(Path.Combine(dir, "X.mkv"), Path.Combine(dir, "Neu.mkv"));
        File.Move(Path.Combine(dir, "X.de.srt"), Path.Combine(dir, "Neu.de.srt"));
        RenamePlanner.Undo(r.Journal!);
        Assert.True(File.Exists(v));
        Assert.True(File.Exists(srt));
    }

    [Fact]
    public void Zweites_Video_mit_demselben_neuen_Namen_wird_im_selben_Lauf_abgelehnt()
    {
        var dir = NewDir();
        var a = Touch(Path.Combine(dir, "A.mkv"));
        var b = Touch(Path.Combine(dir, "B.mp4"));
        var r = RenamePlanner.Execute([Item(a, "Neu"), Item(b, "Neu")], Opt(dir));
        Assert.Equal(1, r.Renamed);
        Assert.Equal(1, r.Failed);
        Assert.True(File.Exists(Path.Combine(dir, "Neu.mkv")));
        Assert.True(File.Exists(b));
    }

    [Fact]
    public void Ergebnis_uebernimmt_auch_die_verschiebbaren_Begleitdateien()
    {
        var target = new RenameItem { Source = "x.mkv", RelativeSource = "x.mkv", Info = new EpisodeInfo(), MovableOrphans = null };
        target.TakeResult(new RenameItem { Source = "x.mkv", RelativeSource = "x.mkv", Info = new EpisodeInfo(), MovableOrphans = 2 });
        Assert.Equal(2, target.MovableOrphans);
    }

    [Theory]
    [InlineData("[in#0 @ 000001] Error opening input: No such file or directory", true)]
    [InlineData("Error opening input files: Permission denied", true)]
    [InlineData("Error opening input file \\\\nas\\The Social Network (2010).mkv.", false)]
    [InlineData("Error opening input file \\\\NetworkStorage\\Filme\\kaputt.mkv.", false)]
    [InlineData("Error opening input files: Input/output error", true)]
    [InlineData("Error opening input: Invalid data found when processing input", false)]
    [InlineData("[h264 @ 0001] error while decoding MB 3 4", false)]
    public void Pruefung_unterscheidet_Oeffnungsfehler_von_Schaden(string line, bool cannotOpen) =>
        Assert.Equal(cannotOpen, VerifyRun.CannotOpen(line));

    [Theory]
    [InlineData("\"C:\\Program Files\\Gimbo\\Gimbo Converter.exe\" --tray", "C:\\Program Files\\Gimbo\\Gimbo Converter.exe")]
    [InlineData("C:\\Tools\\Gimbo Converter.exe --tray", "C:\\Tools\\Gimbo Converter.exe")]
    [InlineData("C:\\Tools\\Gimbo.exe", "C:\\Tools\\Gimbo.exe")]
    [InlineData("\"\"", null)]
    [InlineData("   ", null)]
    public void Autostart_Befehl_wird_richtig_zerlegt(string command, string? exe) => Assert.Equal(exe, CopyPaths.ExeOf(command));

    [Theory]
    [InlineData("C:\\Tools\\", "c:\\tools\\Gimbo.exe", true)]
    [InlineData("C:\\Tools", "C:\\Tools\\Neu\\Gimbo.exe", false)]
    [InlineData("C:\\Tools", "D:\\Tools\\Gimbo.exe", false)]
    [InlineData("", "C:\\Tools\\Gimbo.exe", false)]
    [InlineData("C:\\Tools", null, false)]
    public void Ordnervergleich_der_Kopien(string dir, string? exe, bool same) => Assert.Equal(same, CopyPaths.SameFolder(dir, exe));
}
