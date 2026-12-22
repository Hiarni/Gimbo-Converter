using FilmKonverter.Core.Library;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// Samba meldet Ordner mit Punkt am Anfang (".hack") als versteckt.
[Collection("DataStoreLocal")]
public sealed class VersteckteOrdnerFixTests : TempDirs
{
    [SkippableFact]
    public void Vermerke_in_versteckten_Ordnern_werden_gefunden_und_gesichert()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Versteckt-Attribut nur unter Windows.");
        var root = NewTempDir("versteckt");
        var p = Profile.Nvidia();
        p.InputDir = Path.Combine(root, "Serien");
        p.OutputDir = Path.Combine(root, "Ziel");
        var file = Path.Combine(p.InputDir, ".hack", "Folge.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Directory.CreateDirectory(p.OutputDir);
        File.WriteAllBytes(file, new byte[1234]);
        DataStore.Link(p.OutputDir, p.InputDir);
        DataStore.Sync(p.OutputDir, force: true);

        var paths = new LibraryPaths(p.InputDir, p.OutputDir, file);
        ErrorMarks.Add(paths, 1234, "Kodieren fehlgeschlagen (Exit-Code 1).");
        var mark = ErrorMarks.FileFor(paths, 1234);
        var dir = Path.GetDirectoryName(mark)!;
        File.SetAttributes(dir, File.GetAttributes(dir) | FileAttributes.Hidden);

        Assert.Single(ProblemFinder.Find(p, []));
        DataStore.Sync(p.OutputDir, force: true);
        Assert.True(File.Exists(Path.Combine(DataStore.LocalRoot(p.OutputDir), Path.GetRelativePath(DataStore.Root(p.OutputDir), mark))));
    }
}
