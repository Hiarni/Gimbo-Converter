namespace FilmKonverter.Core.Tests;

// Das Aufräumen der Tests selbst: schreibgeschützte Dateien in Unterordnern dürfen es nicht aufhalten.
public class TestTempTests
{
    [Fact]
    public void Loeschen_schafft_auch_schreibgeschuetzte_Dateien_in_Unterordnern()
    {
        var root = TestTemp.Dir("loeschen-");
        var sub = Path.Combine(root, "a", "b");
        Directory.CreateDirectory(sub);
        foreach (var f in new[] { Path.Combine(root, "x.txt"), Path.Combine(sub, "settings.json.bak") })
        {
            File.WriteAllText(f, "x");
            File.SetAttributes(f, FileAttributes.ReadOnly);
        }
        new DirectoryInfo(Path.Combine(root, "a")).Attributes |= FileAttributes.ReadOnly;
        TestTemp.Delete(root);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void Lauf_Ordner_liegt_im_Temp_und_hat_eine_Sperrdatei()
    {
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), TestTemp.Prefix), TestTemp.Root);
        Assert.True(File.Exists(TestTemp.Root + ".lock"));
    }
}
