namespace FilmKonverter.Core.Tests;

/// <summary>
/// Alle Temp-Ordner der Tests liegen unter einem Ordner je Testlauf (%TEMP%\gimbo-tests-xxxxxxxx).
/// Nach dem letzten Test löscht ihn <see cref="TestRunCleanup"/> (vor der Endmeldung an vstest), zur Sicherheit auch ProcessExit. Wird der Prozess hart beendet,
/// räumt der nächste Lauf auf: Solange ein Lauf lebt, hält er die Sperrdatei gimbo-tests-xxxxxxxx.lock offen
/// (Windows löscht sie beim Schließen, auch bei einem Absturz); Ordner ohne Sperrdatei sind Reste.
/// Wer große Dateien anlegt, räumt zusätzlich je Test über <see cref="TempDirs"/> auf.
/// </summary>
internal static class TestTemp
{
    public const string Prefix = "gimbo-tests-";

    // Reste ohne Sperrdatei erst nach dieser Zeit löschen: ältere Teststände (ohne Sperrdatei) könnten gerade laufen.
    private static readonly TimeSpan StaleAge = TimeSpan.FromHours(1);

    private static FileStream? _lock;

    public static readonly string Root = Create();

    private static string Create()
    {
        CleanStale();
        var name = Prefix + Guid.NewGuid().ToString("N")[..8];
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), name);
        // Erst die Sperre, dann der Ordner: ein anderer Lauf sieht den Ordner nie ohne Sperre.
        try
        {
            _lock = new FileStream(root + ".lock", FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch
        {
        }
        Directory.CreateDirectory(root);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => DeleteRun();
        return root;
    }

    /// <summary>Löscht den Ordner dieses Laufs (am Ende aller Tests).</summary>
    public static void DeleteRun() => Delete(Root);

    /// <summary>Neuer, noch nicht angelegter Pfad unter dem Lauf-Ordner.</summary>
    public static string Path(string prefix, string suffix = "") => System.IO.Path.Combine(Root, prefix + Guid.NewGuid().ToString("N")[..8] + suffix);

    /// <summary>Neuer, angelegter Ordner unter dem Lauf-Ordner.</summary>
    public static string Dir(string prefix)
    {
        var d = Path(prefix);
        Directory.CreateDirectory(d);
        return d;
    }

    /// <summary>Löscht Ordner oder Datei auch mit schreibgeschützten Einträgen; Fehler (gesperrte Dateien) bleiben still.</summary>
    public static void Delete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
                return;
            }
            if (!Directory.Exists(path)) return;
            try
            {
                Directory.Delete(path, recursive: true);
                return;
            }
            catch
            {
            }
            foreach (var e in Directory.EnumerateFileSystemEntries(path, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true }))
                try { File.SetAttributes(e, FileAttributes.Normal); } catch { }
            Directory.Delete(path, recursive: true);
        }
        catch
        {
        }
    }

    // Nur eigene Lauf-Ordner ohne lebende Sperre: parallel laufende Testprozesse (andere Arbeitsordner) bleiben unberührt.
    private static void CleanStale()
    {
        try
        {
            foreach (var d in new DirectoryInfo(System.IO.Path.GetTempPath()).EnumerateDirectories(Prefix + "*"))
                if (!File.Exists(d.FullName + ".lock") && DateTime.UtcNow - d.LastWriteTimeUtc > StaleAge)
                    Delete(d.FullName);
        }
        catch
        {
        }
    }
}

/// <summary>Basisklasse für Testklassen mit großen Temp-Ordnern: xUnit legt je Test eine Instanz an und ruft danach Dispose.</summary>
public abstract class TempDirs : IDisposable
{
    private readonly List<string> _dirs = [];

    protected string NewTempDir(string prefix)
    {
        var d = TestTemp.Dir(prefix);
        lock (_dirs) _dirs.Add(d);
        return d;
    }

    public void Dispose()
    {
        string[] dirs;
        lock (_dirs) dirs = [.. _dirs];
        foreach (var d in dirs) TestTemp.Delete(d);
        GC.SuppressFinalize(this);
    }
}
