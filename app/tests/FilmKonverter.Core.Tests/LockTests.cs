using System.Reflection;
using FilmKonverter.Core.Library;

namespace FilmKonverter.Core.Tests;

[Collection("DataStoreLocal")]
public sealed class LockTests
{
    private static string NewLockDir()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-lock-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        return Path.Combine(root, "Film.lock");
    }

    private static string Info(string dir) => Path.Combine(dir, "info.txt");

    private static void Foreign(string dir, string text, TimeSpan age)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Info(dir), text);
        var t = DateTime.UtcNow - age;
        File.SetLastWriteTimeUtc(Info(dir), t);
        Directory.SetCreationTimeUtc(dir, t);
    }

    private static void Beat(FileLock l) =>
        typeof(FileLock).GetMethod("Beat", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(l, null);

    [Fact]
    public void Gleicher_Rechnername_mit_anderer_Maschinen_ID_gilt_als_anderer_PC()
    {
        var dir = NewLockDir();
        var other = FileLock.MachineId == "0123456789abcdef" ? "fedcba9876543210" : "0123456789abcdef";
        Foreign(dir, $"{FileLock.ComputerName} 2026-01-01 12:00 #abcdefabcd pid=999999:1 mid={other}", TimeSpan.FromMinutes(5));
        Assert.Null(FileLock.TryAcquire(dir, 24, out var owner));
        Assert.Equal(FileLock.ComputerName, owner);

        File.WriteAllText(Info(dir), $"{FileLock.ComputerName} 2026-01-01 12:00 #abcdefabcd pid=999999:1 mid={FileLock.MachineId}");
        using var mine = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(mine);
        Assert.Contains("mid=" + FileLock.MachineId, File.ReadAllText(Info(dir)));
    }

    [SkippableFact]
    public void Eigene_laufende_Sperre_ueber_anderen_Pfad_gilt_nicht_als_verwaist()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var dir = NewLockDir();
        var alias = @"\\?\" + Path.GetFullPath(dir);
        var first = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(first);
        var text = File.ReadAllText(Info(dir));

        Assert.Null(FileLock.TryAcquire(alias, 24, out var owner));
        Assert.Equal(FileLock.ComputerName, owner);
        Assert.Equal(text, File.ReadAllText(Info(dir)));
        Assert.True(first!.StillOwned());

        first.Dispose();
        using var again = FileLock.TryAcquire(alias, 24, out _);
        Assert.NotNull(again);
    }

    [Fact]
    public void Verwaist_wird_nach_UTC_und_der_Uhr_des_Servers_bestimmt()
    {
        var dir = NewLockDir();
        Foreign(dir, "ANDERERPC 2026-01-01 12:00 #abcdefabcd pid=1:1", TimeSpan.FromMinutes(30));
        Assert.Null(FileLock.TryAcquire(dir, 24, out _));
        try
        {
            // PC-Uhr geht fuenf Stunden vor: die lebende Sperre darf trotzdem nicht uebernommen werden.
            FileLock.LocalUtcNow = () => DateTime.UtcNow.AddHours(5);
            Assert.Null(FileLock.TryAcquire(dir, 24, out var owner));
            Assert.Equal("ANDERERPC", owner);

            // PC-Uhr geht drei Stunden nach: eine seit zwei Stunden stille Sperre ist trotzdem verwaist.
            FileLock.LocalUtcNow = () => DateTime.UtcNow.AddHours(-3);
            Foreign(dir, "ANDERERPC 2026-01-01 12:00 #abcdefabcd pid=1:1", TimeSpan.FromHours(2));
            using var mine = FileLock.TryAcquire(dir, 24, out _);
            Assert.NotNull(mine);
        }
        finally
        {
            FileLock.LocalUtcNow = () => DateTime.UtcNow;
        }
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(dir)!, ".gimbo-uhr-*"));
    }

    [Fact]
    public void Ohne_info_txt_gehoert_die_Sperre_nicht_mehr_und_der_Herzschlag_schreibt_nichts()
    {
        var dir = NewLockDir();
        var l = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(l);
        var own = File.ReadAllText(Info(dir));

        File.Delete(Info(dir));
        Assert.False(l!.StillOwned());
        Beat(l);
        Assert.False(File.Exists(Info(dir)));

        File.WriteAllText(Info(dir), "ANDERERPC 2026-01-01 12:00 #fremdfremd pid=1:1");
        Beat(l);
        Assert.Equal("ANDERERPC 2026-01-01 12:00 #fremdfremd pid=1:1", File.ReadAllText(Info(dir)));
        Assert.False(l.StillOwned());

        var token = System.Text.RegularExpressions.Regex.Match(own, "#[0-9a-f]{10}").Value;
        Assert.NotEmpty(token);
        File.WriteAllText(Info(dir), own + "  altinhalt");
        Beat(l);
        var beaten = File.ReadAllText(Info(dir));
        Assert.Contains(token, beaten);
        Assert.DoesNotContain("altinhalt", beaten);
        Assert.True(l.StillOwned());
        l.Dispose();
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void Geklonter_PC_mit_gleicher_Maschinen_ID_aber_anderem_Namen_gilt_als_anderer_PC()
    {
        var dir = NewLockDir();
        // Gleiche mid (Klon ohne sysprep), aber anderer Rechnername: die PID dort ist hier nicht zu finden, die Sperre lebt trotzdem.
        Foreign(dir, $"KLON-PC 2026-01-01 12:00 #abcdefabcd pid=999999:1 mid={FileLock.MachineId}", TimeSpan.FromMinutes(5));
        Assert.Null(FileLock.TryAcquire(dir, 24, out var owner));
        Assert.Equal("KLON-PC", owner);
        Assert.Contains("KLON-PC", File.ReadAllText(Info(dir)));
    }

    [Fact]
    public void Herzschlag_laesst_den_Token_jederzeit_lesbar_und_kuerzt_danach()
    {
        var dir = NewLockDir();
        using var l = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(l);
        var own = File.ReadAllText(Info(dir));
        File.WriteAllText(Info(dir), own + new string(' ', 200) + "rest");
        Beat(l!);
        var beaten = File.ReadAllText(Info(dir));
        Assert.DoesNotContain("rest", beaten);
        Assert.Equal(own.Length, beaten.Length);
        Assert.True(l!.StillOwned());
    }

    [Fact]
    public async Task Kurz_leere_info_txt_wird_nach_kurzem_Warten_nochmal_gelesen()
    {
        var dir = NewLockDir();
        using var l = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(l);
        var own = File.ReadAllText(Info(dir));
        File.WriteAllText(Info(dir), "");
        var writer = Task.Run(async () =>
        {
            await Task.Delay(60);
            File.WriteAllText(Info(dir), own);
        });
        Assert.True(l!.StillOwned());
        await writer;
    }

    private static FileLock? Take(string folder)
    {
        var args = new object?[] { folder, "Test", "#" + Guid.NewGuid().ToString("N")[..10], null };
        return (FileLock?)typeof(FileLock).GetMethod("Take", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, args);
    }

    [Fact]
    public void Eigene_leere_info_txt_nach_verlorener_Antwort_wird_uebernommen()
    {
        var dir = NewLockDir();
        Directory.CreateDirectory(dir);
        // Das NAS hat das CreateNew ausgefuehrt, nur die Antwort ging verloren: leere info.txt im selbst angelegten Ordner.
        File.WriteAllText(Info(dir), "");
        using (var l = Take(dir))
        {
            Assert.NotNull(l);
            Assert.Contains("mid=" + FileLock.MachineId, File.ReadAllText(Info(dir)));
            Assert.True(l!.StillOwned());
        }
        Assert.False(Directory.Exists(dir));

        // Hat dagegen eine aeltere Version ihren Text hineingeschrieben, gehoert die Sperre ihr.
        Directory.CreateDirectory(dir);
        File.WriteAllText(Info(dir), "ALTPC 2026-01-01 12:00");
        Assert.Null(Take(dir));
        Assert.Equal("ALTPC 2026-01-01 12:00", File.ReadAllText(Info(dir)));
    }

    [Fact]
    public void Fremde_Sperre_ohne_info_txt_wird_beim_Freigeben_nicht_geloescht()
    {
        var dir = NewLockDir();
        var l = FileLock.TryAcquire(dir, 24, out _);
        Assert.NotNull(l);
        File.Delete(Info(dir));
        l!.Dispose();
        Assert.True(Directory.Exists(dir));
    }

    [SkippableFact]
    public void Ohne_Server_Zeit_gilt_eine_alte_Sperre_nicht_als_verwaist()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "icacls nur unter Windows.");
        var dir = NewLockDir();
        Foreign(dir, "ALT 2026-01-01 12:00", TimeSpan.FromDays(3));
        // Die Uhr-Probe legt eine Datei neben der Sperre an; Dateien anlegen verweigern, Ordner verschieben bleibt erlaubt.
        var parent = Path.GetDirectoryName(dir)!;
        Icacls($"\"{parent}\" /deny \"{Environment.UserName}\":(WD)");
        try
        {
            Skip.If(CanCreateFile(parent), "Anlegen ließ sich nicht verweigern.");
            using var l = FileLock.TryAcquire(dir, 24, out var owner);
            Assert.Null(l);
            Assert.Equal("ALT", owner);
        }
        finally
        {
            Icacls($"\"{parent}\" /remove:d \"{Environment.UserName}\"");
        }
    }

    private static bool CanCreateFile(string dir)
    {
        try { File.Create(Path.Combine(dir, "probe.tmp"), 1, FileOptions.DeleteOnClose).Dispose(); return true; }
        catch { return false; }
    }

    private static void Icacls(string args)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("icacls", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.WaitForExit();
    }
}
