using System.Text.Json;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// Bibliothekslauf und Sperren: Aussetzer des Ziels, der Ablage, Warteschlangenpfade, Schreibschutz.
[Collection("DataStoreLocal")]
public sealed class SperrenAblageFixTests
{
    private static string NewRoot(string tag)
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-fix-" + tag + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        return root;
    }

    private static (string Source, string Target) NewLib()
    {
        var root = NewRoot("ds");
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Komprimiert");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);
        DataStore.Link(target, source);
        return (source, target);
    }

    private static LibraryPaths Paths((string Source, string Target) lib, params string[] rel) =>
        new(lib.Source, lib.Target, Path.Combine([lib.Source, .. rel]));

    private static string Shared((string Source, string Target) lib, params string[] rel) =>
        Path.Combine([lib.Source, DataStore.SharedFolder, DataStore.InnerFolder, .. rel]);

    [Fact]
    public void Ziel_weg_heisst_Sperre_unbekannt_und_die_Freigabe_wird_nachgeholt()
    {
        var target = Path.Combine(NewRoot("lock"), "Ziel");
        Directory.CreateDirectory(target);
        var lockDir = Path.Combine(target, "Film.lock");
        var l = FileLock.TryAcquire(lockDir, 24, out _);
        Assert.NotNull(l);
        Assert.Equal(LockState.Owned, l!.Check());

        Directory.Move(target, target + "-weg");
        Assert.Equal(LockState.Unknown, l.Check());
        Assert.False(l.StillOwned());
        l.Dispose();
        Assert.True(FileLock.PendingReleaseCount >= 1);

        Directory.Move(target + "-weg", target);
        Assert.True(Directory.Exists(lockDir));
        FileLock.RetryPendingReleases();
        Assert.False(Directory.Exists(lockDir));
    }

    [SkippableFact]
    public void Leer_gebliebener_Sperrordner_wird_nachtraeglich_entfernt()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var lockDir = Path.Combine(NewRoot("lock"), "Film.lock");
        var l = FileLock.TryAcquire(lockDir, 24, out _)!;
        // info.txt lässt sich löschen, der Ordner nicht (wie beim NAS-Aussetzer dazwischen).
        var rest = Path.Combine(lockDir, "rest");
        using (new FileStream(rest, FileMode.Create, FileAccess.Write, FileShare.None)) l.Dispose();
        Assert.True(Directory.Exists(lockDir));
        Assert.False(File.Exists(Path.Combine(lockDir, "info.txt")));
        FileLock.RetryPendingReleases();
        Assert.False(Directory.Exists(lockDir));
    }

    // Nach dem Standby scheitert der erste Zugriff oft, die Sperre kann inzwischen einem anderen PC gehören.
    [Fact]
    public void Netzfehler_beim_Lesen_heisst_nicht_dass_die_Sperre_noch_gehalten_wird()
    {
        var lockDir = Path.Combine(NewRoot("lock"), "Film.lock");
        using var l = FileLock.TryAcquire(lockDir, 24, out _)!;
        var info = Path.Combine(lockDir, "info.txt");
        var field = typeof(FileLock).GetField("OpenShared", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var real = (Func<string, Stream>)field.GetValue(null)!;
        var fails = 0;
        try
        {
            field.SetValue(null, (Func<string, Stream>)(f => f == info && Interlocked.Decrement(ref fails) >= 0
                ? throw new IOException("Netzwerkname nicht mehr verfügbar", unchecked((int)0x80070040)) : real(f)));
            fails = 1;
            Assert.Equal(LockState.Owned, l.Check());
            fails = 100;
            Assert.Equal(LockState.Unknown, l.Check());
            File.WriteAllText(info, "ANDERER-PC 2026-01-01 12:00 #abcdefabcd");
            fails = 1;
            Assert.Equal(LockState.Lost, l.Check());
        }
        finally { field.SetValue(null, real); }
    }

    [Fact]
    public void Eigene_liegen_gebliebene_Sperre_wird_uebernommen_und_die_spaete_Freigabe_loescht_die_neue_nicht()
    {
        var target = Path.Combine(NewRoot("lock"), "Ziel");
        Directory.CreateDirectory(target);
        var lockDir = Path.Combine(target, "Film.lock");
        var first = FileLock.TryAcquire(lockDir, 24, out _)!;
        Directory.Move(target, target + "-weg");
        first.Dispose();
        Directory.Move(target + "-weg", target);

        using var second = FileLock.TryAcquire(lockDir, 24, out var owner);
        Assert.NotNull(second);
        FileLock.RetryPendingReleases();
        Assert.True(Directory.Exists(lockDir));
        Assert.Equal(LockState.Owned, second!.Check());
    }

    [Fact]
    public void Geloeschte_oder_fremde_Sperre_gilt_als_verloren()
    {
        var target = Path.Combine(NewRoot("lock"), "Ziel");
        Directory.CreateDirectory(target);
        var lockDir = Path.Combine(target, "Film.lock");
        using (var l = FileLock.TryAcquire(lockDir, 24, out _)!)
        {
            Directory.Delete(lockDir, true);
            Assert.Equal(LockState.Lost, l.Check());
        }
        using (var l = FileLock.TryAcquire(lockDir, 24, out _)!)
        {
            File.WriteAllText(Path.Combine(lockDir, "info.txt"), "ANDERERPC 2026-01-01 12:00 #0123456789 pid=1:1 mid=0123456789abcdef");
            Assert.Equal(LockState.Lost, l.Check());
        }
        // Die fremde Sperre bleibt liegen.
        Assert.True(Directory.Exists(lockDir));
    }

    [Fact]
    public void Schreibfehler_im_gemeinsamen_Ordner_schreibt_lokal_und_der_Abgleich_holt_es_nach()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        DataStore.Sync(lib.Target);
        Assert.Equal(SharingState.Shared, DataStore.State(lib.Target));
        // Aussetzer nach der Pruefung: der gemeinsame Ordner ist weg (an seiner Stelle eine Datei, damit er nicht neu entsteht).
        var shared = Path.Combine(lib.Source, DataStore.SharedFolder);
        Directory.Move(shared, shared + ".weg");
        File.WriteAllText(shared, "weg");

        Assert.True(MarkList.Mark(p, "G95", "ueber der Grenze", "CQ 27", 95));
        var local = Path.Combine(DataStore.LocalRoot(lib.Target), "Merkliste", "Serie");
        Assert.True(File.Exists(Path.Combine(local, "Folge.G95.txt")));
        Assert.Equal(SharingState.NotWritable, DataStore.State(lib.Target));
        Assert.Equal(1, ErrorMarks.Add(p, 1234, "Kodieren fehlgeschlagen"));
        Assert.True(File.Exists(Path.Combine(local, "Folge.fehler_1234.txt")));

        File.Delete(shared);
        Directory.Move(shared + ".weg", shared);
        DataStore.ResetUsable();
        DataStore.Sync(lib.Target);
        Assert.True(File.Exists(Shared(lib, "Merkliste", "Serie", "Folge.G95.txt")));
        Assert.True(File.Exists(Shared(lib, "Merkliste", "Serie", "Folge.fehler_1234.txt")));
        Assert.True(MarkList.IsMarked(p, "G95"));
    }

    [Fact]
    public void Ein_sehr_langer_Name_bekommt_einen_gekuerzten_Vermerk_in_der_gemeinsamen_Ablage()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target);
        Assert.Equal(SharingState.Shared, DataStore.State(lib.Target));
        // "<Name>.G95.txt" sprengte die 255 Zeichen je Name: der Vermerk trägt den gekürzten Namen.
        var longName = Paths(lib, "Serie", new string('F', 248) + ".mkv");
        Assert.True(MarkList.Mark(longName, "G95", "ueber der Grenze", "CQ 27", 95));
        Assert.True(MarkList.IsMarked(longName, "G95"));
        Assert.Equal(SharingState.Shared, DataStore.State(lib.Target));
        // Andere Vermerke dieses PCs landen weiter gemeinsam, nicht für zwei Minuten nur lokal.
        Assert.True(MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "ueber der Grenze", "CQ 27", 95));
        Assert.True(File.Exists(Shared(lib, "Merkliste", "Serie", "Folge.G95.txt")));
    }

    [Fact]
    public void Ein_Vermerk_der_nur_auf_dem_NAS_scheitert_legt_die_gemeinsame_Ablage_nicht_still()
    {
        var lib = NewLib();
        DataStore.Sync(lib.Target);
        // Lokal geht der Vermerk, im gemeinsamen Ordner nicht (dort steht eine Datei, wo sein Ordner hin müsste).
        Directory.CreateDirectory(Shared(lib, "Merkliste"));
        File.WriteAllText(Shared(lib, "Merkliste", "Serie"), "blockiert");
        Assert.False(MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "ueber der Grenze", "CQ 27", 95));
        Assert.Equal(SharingState.Shared, DataStore.State(lib.Target));
        Assert.False(DataStore.HasPending(lib.Target));
        Assert.True(MarkList.Mark(Paths(lib, "Andere", "Folge.mkv"), "G95", "ueber der Grenze", "CQ 27", 95));
        Assert.True(File.Exists(Shared(lib, "Merkliste", "Andere", "Folge.G95.txt")));
    }

    [Fact]
    public void Ist_der_gemeinsame_Ordner_nicht_beschreibbar_bleiben_Vermerke_lokal_vorgemerkt()
    {
        if (!OperatingSystem.IsWindows()) return;
        var lib = NewLib();
        DataStore.Sync(lib.Target);
        var dir = new DirectoryInfo(Shared(lib));
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var deny = new System.Security.AccessControl.FileSystemAccessRule(me,
            System.Security.AccessControl.FileSystemRights.CreateFiles | System.Security.AccessControl.FileSystemRights.CreateDirectories | System.Security.AccessControl.FileSystemRights.WriteData,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Deny);
        var acl = dir.GetAccessControl();
        acl.AddAccessRule(deny);
        dir.SetAccessControl(acl);
        try
        {
            // Wie eine volle oder nur lesbare Freigabe: der Ordner ist da, schreiben geht nicht.
            Assert.True(MarkList.Mark(Paths(lib, "Serie", "Folge.mkv"), "G95", "ueber der Grenze", "CQ 27", 95));
            Assert.True(DataStore.HasPending(lib.Target));
        }
        finally
        {
            acl = dir.GetAccessControl();
            acl.RemoveAccessRule(deny);
            dir.SetAccessControl(acl);
        }
        DataStore.ResetUsable();
        DataStore.Sync(lib.Target);
        Assert.True(File.Exists(Shared(lib, "Merkliste", "Serie", "Folge.G95.txt")));
    }

    [Fact]
    public void Scheitert_das_Zurueckspielen_bleiben_die_lokalen_Vermerke_offen_und_kommen_spaeter_an()
    {
        var lib = NewLib();
        var p = Paths(lib, "Serie", "Folge.mkv");
        MarkList.Mark(p, "G95", "ueber der Grenze", "CQ 27", 95);
        DataStore.Sync(lib.Target, force: true);
        var localRoot = DataStore.LocalRoot(lib.Target);
        var localMark = Path.Combine(localRoot, "Merkliste", "Serie", "Folge.G95.txt");
        Assert.True(File.Exists(localMark));

        Directory.Delete(Path.Combine(lib.Source, DataStore.SharedFolder), true);
        DataStore.ResetUsable();
        Directory.CreateDirectory(Shared(lib, "Merkliste"));
        var block = Shared(lib, "Merkliste", "Serie");
        File.WriteAllText(block, "blockiert");

        DataStore.Sync(lib.Target);
        Assert.True(File.Exists(localMark));
        var sharedId = File.ReadAllText(Shared(lib, "kennung.txt")).Trim();
        var localId = File.Exists(Path.Combine(localRoot, "kennung.txt")) ? File.ReadAllText(Path.Combine(localRoot, "kennung.txt")).Trim() : "";
        // Die Kennung gilt trotzdem (sonst holte jeder Abgleich zurück, was andere PCs löschten); der Vermerk wartet als offen.
        Assert.Equal(sharedId, localId);

        File.Delete(block);
        DataStore.Sync(lib.Target);
        Assert.True(File.Exists(Shared(lib, "Merkliste", "Serie", "Folge.G95.txt")));
        Assert.Equal(sharedId, File.ReadAllText(Path.Combine(localRoot, "kennung.txt")).Trim());
    }

    [Fact]
    public void Laufender_Lauf_behaelt_seine_Zuordnung_bis_er_endet()
    {
        var root = NewRoot("link");
        var output = Path.Combine(root, "Ziel");
        var a = Path.Combine(root, "QuelleA");
        var b = Path.Combine(root, "QuelleB");
        DataStore.Link(output, a);
        var hold = DataStore.KeepLinked(output, a);
        DataStore.Relink([(output, b)]);
        Assert.Equal(a, DataStore.SourceOf(output));
        hold.Dispose();
        Assert.Equal(b, DataStore.SourceOf(output));
    }

    [Fact]
    public void Warteschlange_verwirft_Pfade_ausserhalb_der_Quelle_und_behaelt_unbekannte_Felder()
    {
        var lib = NewLib();
        var file = WorkQueue.FileOf(lib.Target);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """
            [
              { "Id": "a", "Relative": "Serie", "AddedBy": "PC", "AddedUtc": "2026-01-01T00:00:00Z", "Neu": { "x": 1 } },
              { "Id": "b", "Relative": "D:\\Filme\\x.mkv" },
              { "Id": "c", "Relative": "..\\Filme" },
              { "Id": "d", "Relative": "Serie\\..\\..\\x.mkv" },
              { "Id": "e", "Relative": "\\\\nas\\media\\x.mkv" },
              { "Id": "f", "Relative": null }
            ]
            """);
        var list = WorkQueue.Read(lib.Target);
        Assert.Equal("a", Assert.Single(list).Id);

        Assert.True(WorkQueue.Modify(lib.Target, _ => { }));
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var entry = Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal(1, entry.GetProperty("Neu").GetProperty("x").GetInt32());
        Assert.False(entry.TryGetProperty("Extra", out _));
    }

    [Fact]
    public void LibraryPaths_meldet_Ziel_im_Quellordner_statt_das_Original_zu_ueberschreiben()
    {
        var lib = NewLib();
        Assert.Null(Paths(lib, "Serie", "Folge.mkv").Problem);
        var elsewhere = Path.Combine(NewRoot("fremd"), "Filme", "x.mkv");
        Assert.NotNull(new LibraryPaths(lib.Source, lib.Target, elsewhere).Problem);
        // Quelle gleich Ziel (Ausgabe wäre die Quelldatei selbst).
        var same = Path.Combine(lib.Source, "Serie", "Folge.mkv");
        Assert.NotNull(new LibraryPaths(lib.Source, lib.Source, same).Problem);
    }

    [SkippableFact]
    public void Ziel_im_Quellbaum_wird_auch_unter_anderer_Schreibweise_ausgelassen()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var input = Path.Combine(NewRoot("alias"), "Quelle");
        var output = Path.Combine(input, "Komprimiert");
        Directory.CreateDirectory(Path.Combine(output, "Serie"));
        Directory.CreateDirectory(Path.Combine(input, "Serie"));
        File.WriteAllBytes(Path.Combine(output, "Serie", "Folge.mkv"), new byte[10]);
        File.WriteAllBytes(Path.Combine(input, "Serie", "Folge.mkv"), new byte[10]);
        var alias = @"\\?\" + output;
        Assert.False(Scanner.IsInside(alias, input));

        var p = Profile.Cpu();
        p.InputDir = input;
        p.OutputDir = alias;
        p.MinSizeMb = 0;
        p.SkipNewerThanMinutes = 0;
        var filter = ScanFilter.FromProfile(p);
        Assert.NotNull(filter.ExcludeDir);
        Assert.True(Scanner.IsInside(Path.Combine(output, "Serie", "Folge.mkv"), filter.ExcludeDir!));
        var found = Scanner.Find(input, filter).Files;
        Assert.Equal(Path.Combine(input, "Serie", "Folge.mkv"), Assert.Single(found));
        Assert.Empty(Directory.GetFiles(input, ".gimbo-ort-*"));
    }

    [Fact]
    public void Begleitdateien_mit_Kodi_Bildern_mka_mks_und_edl_werden_mitkopiert()
    {
        var src = NewRoot("side");
        var dst = NewRoot("side-ziel");
        var source = Path.Combine(src, "Film (2001).mkv");
        File.WriteAllBytes(source, new byte[10]);
        string[] wanted = ["Film (2001).de.srt", "Film (2001).nfo", "Film (2001)-poster.jpg", "Film (2001)-fanart.jpg", "Film (2001)-clearlogo.png",
            "Film (2001).mka", "Film (2001).mks", "Film (2001).edl"];
        string[] other = ["Film (2001)-sample.mkv", "Film (2001)-irgendwas.jpg", "Film (2001) 2.srt", "Film (2001)-poster.txt"];
        foreach (var f in wanted.Concat(other)) File.WriteAllText(Path.Combine(src, f), "x");

        Assert.Equal(wanted.Length, Sidecars.Copy(source, dst));
        Assert.Equal(wanted.OrderBy(x => x, StringComparer.Ordinal), Directory.GetFiles(dst).Select(f => Path.GetFileName(f)!).OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Schreibgeschuetzte_Zieldatei_wird_ersetzt_und_bleibt_schreibgeschuetzt()
    {
        var dir = NewRoot("ro");
        var target = Path.Combine(dir, "Film.mkv");
        var temp = Path.Combine(dir, "Film.part.mkv");
        File.WriteAllText(target, "alt");
        File.SetAttributes(target, FileAttributes.ReadOnly);
        File.WriteAllText(temp, "neu");

        await Assert.ThrowsAsync<ReadOnlyFileException>(() => FileReplace.MoveAsync(temp, target, TimeSpan.FromMilliseconds(10), CancellationToken.None));
        Assert.Equal("alt", File.ReadAllText(target));
        Assert.False(FileReplace.IsInUse(new ReadOnlyFileException(target)));

        await FileReplace.MoveAsync(temp, target, TimeSpan.FromMilliseconds(10), CancellationToken.None, keepReadOnly: true);
        Assert.Equal("neu", File.ReadAllText(target));
        Assert.True(FileReplace.IsReadOnly(target));
        // Das Datum lässt sich an der schreibgeschützten Datei weiter setzen (Datum übernehmen).
        var t = new DateTime(2020, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(target, t);
        Assert.Equal(t, File.GetLastWriteTimeUtc(target));
        File.SetAttributes(target, FileAttributes.Normal);
    }

    [Fact]
    public void Vollbereich_8_Bit_Ausgabe_gilt_als_richtiges_Pixelformat()
    {
        Assert.True(LibraryRun.OutputPixFmtOk("yuvj420p", 8));
        Assert.True(LibraryRun.OutputPixFmtOk("yuv420p", 8));
        Assert.True(LibraryRun.OutputPixFmtOk("p010le", 10));
        Assert.False(LibraryRun.OutputPixFmtOk("yuv420p", 10));
        Assert.False(LibraryRun.OutputPixFmtOk("yuv444p", 8));
    }

    [Fact]
    public void Probe_Ausschnitt_bei_TS_grob_springen_und_genau_schneiden()
    {
        var clip = new ProbeClip(600, 10);
        var (pre, cut) = LibraryRun.ProbeCut(clip, timestampSeek: null);
        Assert.Equal(new[] { "-ss", "600", "-t", "10" }, pre);
        Assert.Empty(cut);
        (pre, cut) = LibraryRun.ProbeCut(clip, timestampSeek: 570);
        Assert.Equal(new[] { "-ss", "570" }, pre);
        Assert.Equal(new[] { "-ss", "30", "-t", "10" }, cut);
        (pre, cut) = LibraryRun.ProbeCut(new ProbeClip(12.5, 10), timestampSeek: 0);
        Assert.Empty(pre);
        Assert.Equal(new[] { "-ss", "12.5", "-t", "10" }, cut);
    }

    [Fact]
    public async Task Zielqualitaet_nennt_den_Grund_wenn_eine_Probe_abbricht()
    {
        var r = await TargetQuality.SearchAsync(8, 0.985, (_, _) => throw new InvalidOperationException("Probe kaputt"));
        Assert.Equal(TargetQualityOutcome.Failed, r.Outcome);
        Assert.Equal("Probe kaputt", r.Reason);
        Assert.Contains("Probe kaputt", TargetQuality.Text(Profile.Cpu(), r, 0.985, 1));
    }
}

// Bibliothekslauf mit echten Dateien: gerade kopierte Quelle, Titelbild, Vollbereich.
[Collection("media")]
public sealed class SperrenAblageMediaTests(TestMedia m)
{
    private (Profile P, string In, string Out) NewLibrary()
    {
        var root = Path.Combine(m.Dir, "fix-" + Guid.NewGuid().ToString("N")[..6]);
        var input = Path.Combine(root, "Serien");
        Directory.CreateDirectory(Path.Combine(input, "Serie"));
        var p = Profile.Cpu();
        p.Name = "Test";
        p.InputDir = input;
        p.OutputDir = Path.Combine(root, "Komprimiert");
        p.CpuPreset = "ultrafast";
        p.Quality = 30;
        p.MinSizeMb = 0;
        p.SkipNewerThanMinutes = 0;
        p.MinFreeSpaceGb = 0;
        p.EarlyAbortPercent = 0;
        return (p, input, p.OutputDir);
    }

    private async Task<Recorder> Run(Profile p)
    {
        var rec = new Recorder();
        await new LibraryRun(p, m.Tools, rec) { Cache = null }.RunAsync(CancellationToken.None);
        return rec;
    }

    [Fact]
    public async Task Gerade_kopierte_MP4_ist_zu_neu_und_kein_Fehlversuch()
    {
        var (p, input, output) = NewLibrary();
        var mp4 = Path.Combine(m.Dir, "kopie-" + Guid.NewGuid().ToString("N")[..6] + ".mp4");
        await m.Ff(["-i", m.Sdr8, "-map", "0:v", "-c", "copy", mp4]);
        var bytes = File.ReadAllBytes(mp4);
        var file = Path.Combine(input, "Serie", "Kopie.mp4");
        var half = bytes.Length / 2;
        using (var fs = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            fs.Write(bytes, 0, half);
            fs.Flush(true);
            var end = (await Run(p)).EndOf("Kopie");
            Assert.Equal(Outcome.Skipped, end.Outcome);
            Assert.Contains("Zu neu", end.Message);
        }
        Assert.Null(ErrorMarks.Get(new LibraryPaths(input, output, file), half));
    }

    [Fact]
    public async Task Titelbild_und_Vollbereich_kommen_in_die_neue_Datei()
    {
        var (p, input, output) = NewLibrary();
        var jpg = Path.Combine(m.Dir, "cover-" + Guid.NewGuid().ToString("N")[..6] + ".jpg");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=64x48", "-frames:v", "1", "-update", "1", jpg]);
        var file = Path.Combine(input, "Serie", "Bild.mkv");
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x240:rate=24", "-t", "2", "-pix_fmt", "yuvj420p", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "8",
            "-attach", jpg, "-metadata:s:t:0", "mimetype=image/jpeg", "-metadata:s:t:0", "filename=cover.jpg", file]);
        var before = (await m.Tools.ProbeAsync(file))!;
        Assert.Equal(1, before.Streams.Count(s => s.CodecType == "video" && s.AttachedPic));

        var rec = await Run(p);
        var end = rec.EndOf("Bild");
        Assert.Equal(Outcome.Encoded, end.Outcome);
        var o = (await m.Tools.ProbeAsync(Path.Combine(output, "Serie", "Bild.mkv")))!;
        Assert.Equal(1, o.Streams.Count(s => s.CodecType == "video" && s.AttachedPic));
        Assert.Equal("hevc", o.Video!.CodecName);
    }
}
