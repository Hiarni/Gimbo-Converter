using FilmKonverter.Core.Jobs;

namespace FilmKonverter.Core.Tests;

// Siebzehnte Prüfung nach 3.2.8: beim Ersetzen nie eine inzwischen neu geschriebene Datei überschreiben.
public sealed class SiebzehnteFixTests : TempDirs
{
    [SkippableFact]
    public async Task Ersetzen_bricht_ab_wenn_das_Original_zwischen_zwei_Versuchen_neu_geschrieben_wurde()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var dir = NewTempDir("gimbo-replace17-");
        var target = Path.Combine(dir, "Film.mkv");
        var temp = Path.Combine(dir, "Film.part.mkv");
        File.WriteAllText(target, "alt");
        File.WriteAllText(temp, "repariert");
        var before = FileReplace.Stamp(target);
        Exception ex;
        using (var held = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            // Ein anderes Programm schreibt gerade eine neue Fassung (hält die Datei offen und ändert sie).
            held.SetLength(0);
            held.Write("neue Fassung"u8);
            held.Flush();
            ex = await Assert.ThrowsAnyAsync<Exception>(() => FileReplace.MoveAsync(temp, target, TimeSpan.FromMilliseconds(10), CancellationToken.None,
                unchanged: () => FileReplace.Stamp(target) == before));
        }
        Assert.False(FileReplace.IsInUse(ex));
        Assert.Equal("neue Fassung", File.ReadAllText(target));
        Assert.True(File.Exists(temp));
    }
}
