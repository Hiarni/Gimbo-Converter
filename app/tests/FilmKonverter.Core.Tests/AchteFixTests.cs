using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

// Update-Rücknahme, Warteschlange, Reparatur-Reste, Statusdateien.
[Collection("DataStoreLocal")]
public sealed class AchteFixTests
{
    [Fact]
    public void Ruecknahme_klappt_auch_wenn_die_neue_EXE_fehlt()
    {
        var dir = TestTemp.Dir("unswap-");
        var exe = Path.Combine(dir, "Gimbo Converter.exe");
        File.WriteAllText(exe + ".old", "alt");
        // Neue EXE vom Virenscanner in Quarantäne verschoben: nur .old liegt noch da.
        AppUpdate.Unswap(exe);
        Assert.Equal("alt", File.ReadAllText(exe));
        Assert.False(File.Exists(exe + ".old"));
    }

    [Fact]
    public void Umbenannter_Eintrag_der_Warteschlange_bekommt_eine_neue_Kennung()
    {
        var root = TestTemp.Dir("follow-id-");
        var input = Path.Combine(root, "Serien");
        var output = Path.Combine(root, "HEVC");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
        Assert.True(WorkQueue.Modify(output, l => l.Add(new QueueEntry { Relative = "a.mkv", IsFile = true })));
        var before = Assert.Single(WorkQueue.Read(output)).Id;
        Assert.Equal(1, WorkQueue.Follow(output, input, [(Path.Combine(input, "a.mkv"), Path.Combine(input, "neu.mkv"))]));
        var after = Assert.Single(WorkQueue.Read(output));
        Assert.Equal("neu.mkv", after.Relative);
        Assert.NotEqual(before, after.Id);
    }

    [Fact]
    public void Sperre_der_Warteschlange_wird_trotz_kurzem_Lesefehler_freigegeben()
    {
        var output = TestTemp.Dir("queue-rel-");
        FileStream? held = null;
        Assert.True(WorkQueue.Modify(output, l =>
        {
            var owner = Path.Combine(WorkQueue.Folder(output), "queue.lock", "owner.txt");
            held = new FileStream(owner, FileMode.Open, FileAccess.Read, FileShare.None);
            var h = held;
            _ = Task.Delay(300).ContinueWith(_ => h.Dispose());
            l.Add(new QueueEntry { Relative = "a.mkv", IsFile = true });
        }));
        Assert.False(Directory.Exists(Path.Combine(WorkQueue.Folder(output), "queue.lock")));
        Assert.True(WorkQueue.Modify(output, l => l.Add(new QueueEntry { Relative = "b.mkv", IsFile = true })));
        Assert.Equal(2, WorkQueue.Read(output).Count);
    }

    // Ein wartender PC liest owner.txt, während sie gelöscht wird: der Ordner blieb danach leer stehen.
    [Fact]
    public void Halb_geloeschte_Sperre_der_Warteschlange_bleibt_nicht_liegen()
    {
        var output = TestTemp.Dir("queue-half-");
        var lockDir = Path.Combine(WorkQueue.Folder(output), "queue.lock");
        Assert.True(WorkQueue.Modify(output, l =>
        {
            File.Delete(Path.Combine(lockDir, "owner.txt"));
            l.Add(new QueueEntry { Relative = "a.mkv", IsFile = true });
        }));
        Assert.False(Directory.Exists(lockDir));
        Assert.True(WorkQueue.Modify(output, l => l.Clear()));
    }

    [Fact]
    public void Aufgebrochene_Sperre_ueberschreibt_die_Liste_des_anderen_nicht()
    {
        var output = TestTemp.Dir("queue-broken-");
        Assert.True(WorkQueue.Modify(output, l => l.Add(new QueueEntry { Relative = "a.mkv", IsFile = true })));
        Assert.False(WorkQueue.Modify(output, l =>
        {
            // Ein anderer PC hat die Sperre inzwischen aufgebrochen und hält sie.
            var lockDir = Path.Combine(WorkQueue.Folder(output), "queue.lock");
            Assert.True(Directory.Exists(lockDir));
            File.WriteAllText(Path.Combine(lockDir, "owner.txt"), "ANDERER-PC 0123");
            l.Clear();
        }));
        Assert.Single(WorkQueue.Read(output));
    }

    [Fact]
    public void Alte_Zwischendatei_einer_Reparatur_gilt_nicht_mehr_als_in_Arbeit()
    {
        var dir = TestTemp.Dir("reparatur-rest-");
        var film = Path.Combine(dir, "Film.mkv");
        File.WriteAllText(film, "x");
        var temp = CleanupRun.TempFor(film);
        File.WriteAllText(temp, "rest");
        Assert.True(CleanupRun.FreshTemp(temp));
        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddHours(-3));
        Assert.False(CleanupRun.FreshTemp(temp));
        Assert.False(CleanupRun.FreshTemp(Path.Combine(dir, "fehlt.gimbo-tmp")));
    }

    [Fact]
    public void Veraltete_eigene_Statusdatei_unter_altem_Namen_wird_entfernt_ein_Klon_bleibt()
    {
        var root = TestTemp.Dir("status-alt-");
        Assert.True(StatusBoard.Write(root, new PeerStatus { Machine = "ALTER-NAME", Id = FileLock.MachineId, UpdatedUtc = DateTime.UtcNow }));
        Assert.True(StatusBoard.Write(root, new PeerStatus { Machine = "KLON", Id = FileLock.MachineId, UpdatedUtc = DateTime.UtcNow }));
        var old = StatusBoard.FileFor(root, "ALTER-NAME", FileLock.MachineId);
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-2));
        Assert.True(StatusBoard.Write(root, new PeerStatus { Machine = FileLock.ComputerName, UpdatedUtc = DateTime.UtcNow }));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(StatusBoard.FileFor(root, "KLON", FileLock.MachineId)));
    }
}
