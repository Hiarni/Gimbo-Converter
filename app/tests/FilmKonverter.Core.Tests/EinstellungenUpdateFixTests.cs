using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

/// <summary>Einstellungen speichern und lesen, Profil-Import, Programm- und ffmpeg-Update.</summary>
public class EinstellungenUpdateFixTests
{
    private static string Dir()
    {
        var d = Path.Combine(DataFolderSetup.Base, "fix4-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static bool IsReadOnly(string f) => (File.GetAttributes(f) & FileAttributes.ReadOnly) != 0;

    // Auch beim Laden (und Wiederherstellen) begrenzen, nicht nur beim Import.
    [Fact]
    public void Laden_begrenzt_ungueltige_Profilwerte()
    {
        var store = new SettingsStore(Dir());
        var s = AppSettings.CreateDefault();
        var p = s.Profiles[0];
        p.Encoder = EncoderKind.Nvenc;
        p.TargetCodec = VideoCodec.Hevc;
        p.Quality = 99;
        p.Lookahead = 500;
        store.SaveSettings(s);
        var loaded = new SettingsStore(store.Folder).LoadSettings().Profiles[0];
        Assert.Equal(Profile.MaxQuality(EncoderKind.Nvenc, VideoCodec.Hevc), loaded.Quality);
        Assert.Equal(32, loaded.Lookahead);
    }

    [Fact]
    public void Riesige_Aufbewahrungszeit_verhindert_den_Start_nicht()
    {
        var store = new SettingsStore(Dir());
        Directory.CreateDirectory(store.LogFolder);
        var log = Path.Combine(store.LogFolder, "alt.log");
        File.WriteAllText(log, "x");
        File.SetLastWriteTime(log, DateTime.Now.AddYears(-5));
        Assert.Equal(0, store.CleanLogs(999_999));
        Assert.Equal(0, store.CleanLogs(int.MaxValue));
        Assert.Equal(1, store.CleanLogs(60));
    }

    [Fact]
    public void Sicherung_mit_doppeltem_Schluessel_blockiert_den_Start_nicht()
    {
        var store = new SettingsStore(Dir());
        var s = store.LoadSettings();
        store.SaveSettings(s);
        var backup = Path.Combine(store.Folder, "sicherung.json");
        SettingsStore.ExportSettings(backup, s);
        var text = File.ReadAllText(backup);
        var at = text.IndexOf("\"RescanMinutes\"", StringComparison.Ordinal);
        File.WriteAllText(backup, text[..at] + "\"RescanMinutes\": 5, " + text[at..]);
        store.StageRestore(SettingsStore.ReadBackup(backup));
        var again = new SettingsStore(store.Folder);
        Assert.NotEmpty(again.LoadSettings().Profiles);
        Assert.False(File.Exists(again.PendingRestoreFile));
    }

    [SkippableFact]
    public async Task Kurz_gesperrte_Wiederherstellung_wird_abgewartet()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var store = new SettingsStore(Dir());
        var s = store.LoadSettings();
        s.RescanMinutes = 77;
        var backup = Path.Combine(store.Folder, "sicherung.json");
        SettingsStore.ExportSettings(backup, s);
        s.RescanMinutes = 5;
        store.SaveSettings(s);
        store.StageRestore(SettingsStore.ReadBackup(backup));
        var hold = new FileStream(store.PendingRestoreFile, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Run(async () => { await Task.Delay(500); hold.Dispose(); });
        var again = new SettingsStore(store.Folder);
        Assert.Equal(77, again.LoadSettings().RescanMinutes);
        await release;
        Assert.Null(again.RestoreFailed);
        Assert.False(File.Exists(again.PendingRestoreFile));
    }

    [SkippableFact]
    public void Gesperrte_Sicherungskopie_wird_nicht_mit_Standardwerten_ueberschrieben()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var store = new SettingsStore(Dir());
        var s = store.LoadSettings();
        s.Profiles[0].Name = "Mein Profil";
        store.SaveSettings(s);
        store.SaveSettings(s);
        File.WriteAllText(store.SettingsFile, "{ kaputt");
        SettingsStore broken;
        using (new FileStream(store.SettingsFile + ".bak", FileMode.Open, FileAccess.Read, FileShare.None))
        {
            broken = new SettingsStore(store.Folder);
            var loaded = broken.LoadSettings();
            Assert.True(broken.ReadOnlyFallback);
            broken.SaveSettings(loaded);
            Assert.NotNull(broken.LastSaveError);
        }
        // Wieder frei: die Sicherung gilt, und die kaputte Hauptdatei überschreibt sie auch beim Speichern nicht.
        var free = new SettingsStore(store.Folder);
        var back = free.LoadSettings();
        Assert.Equal("Mein Profil", back.Profiles[0].Name);
        free.SaveSettings(back);
        Assert.Contains("Mein Profil", File.ReadAllText(store.SettingsFile + ".bak"));
        Assert.Contains("Mein Profil", File.ReadAllText(store.SettingsFile));
    }

    [Fact]
    public void Schreibgeschuetzte_settings_json_wird_trotzdem_gespeichert()
    {
        var store = new SettingsStore(Dir());
        var s = AppSettings.CreateDefault();
        store.SaveSettings(s);
        File.SetAttributes(store.SettingsFile, FileAttributes.ReadOnly);
        s.RescanMinutes = 42;
        store.SaveSettings(s);
        Assert.Null(store.LastSaveError);
        Assert.False(IsReadOnly(store.SettingsFile));
        Assert.Equal(42, new SettingsStore(store.Folder).LoadSettings().RescanMinutes);
        Assert.Empty(Directory.GetFiles(store.Folder, "*.tmp"));
    }

    [Fact]
    public async Task Kurz_gelesene_Datei_wird_nach_Wiederholung_ersetzt()
    {
        var store = new SettingsStore(Dir());
        var s = AppSettings.CreateDefault();
        store.SaveSettings(s);
        var reader = new FileStream(store.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.Read);
        // Eigener Thread statt Task.Run: Unter Last (viele parallele Tests, langsamer CI-Rechner) kam der Pool-Task
        // erst nach dem letzten Speicherversuch dran, und der Test schlug fehl, obwohl das Programm richtig arbeitet.
        var released = new TaskCompletionSource();
        var releaser = new Thread(() => { Thread.Sleep(150); reader.Dispose(); released.SetResult(); }) { IsBackground = true };
        releaser.Start();
        s.RescanMinutes = 17;
        store.SaveSettings(s);
        await released.Task;
        Assert.Equal(17, new SettingsStore(store.Folder).LoadSettings().RescanMinutes);
    }

    [SkippableFact]
    public void Dauerhaft_gesperrt_meldet_den_Fehler_und_raeumt_auf()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var store = new SettingsStore(Dir());
        var s = AppSettings.CreateDefault();
        store.SaveSettings(s);
        using (new FileStream(store.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var ex = Assert.ThrowsAny<Exception>(() => store.SaveSettings(s));
            Assert.True(ex is IOException or UnauthorizedAccessException, ex.GetType().Name);
            Assert.NotNull(store.LastSaveError);
            Assert.False(store.TrySaveSettings(s));
        }
        Assert.Empty(Directory.GetFiles(store.Folder, "*.tmp"));
        Assert.True(store.TrySaveSettings(s));
        Assert.Null(store.LastSaveError);
    }

    [SkippableFact]
    public void Altes_Schema_gesperrt_wird_gelesen_nicht_Nur_Lesen()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var store = new SettingsStore(Dir());
        var old = AppSettings.CreateDefault();
        old.SchemaVersion = 6;
        old.RescanMinutes = 33;
        File.WriteAllText(store.SettingsFile, JsonSerializer.Serialize(old, JsonOptions.Default));
        AppSettings loaded;
        var fresh = new SettingsStore(store.Folder);
        using (new FileStream(store.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            loaded = fresh.LoadSettings();
        Assert.False(fresh.ReadOnlyFallback);
        Assert.Equal(33, loaded.RescanMinutes);
        Assert.Equal(AppSettings.CurrentSchema, loaded.SchemaVersion);
        Assert.NotNull(fresh.LastSaveError);
        Assert.Empty(Directory.GetFiles(store.Folder, "*.tmp"));
    }

    [Fact]
    public void Kommentar_Komma_und_falsche_Typen_kosten_nur_das_Feld()
    {
        var store = new SettingsStore(Dir());
        var json = JsonSerializer.Serialize(AppSettings.CreateDefault(), JsonOptions.Default);
        json = json.Replace("\"RescanMinutes\": 60,", "// von Hand geändert\n  \"RescanMinutes\": \"90\",")
                   .Replace("\"ParallelFiles\": 1,", "\"ParallelFiles\": \"viele\",")
                   .Replace("\"Theme\": \"Dark\",", "\"Theme\": \"Kunterbunt\",")
                   .Replace("\"Priority\": \"BelowNormal\",", "\"Priority\": { \"x\": [1, 2] },")
                   .Replace("\"PreventSleep\": true,", "\"PreventSleep\": [true],")
                   .Replace("\"FullscreenIgnore\": \"\",", "\"FullscreenIgnore\": 5,")
                   .Replace("\"Window\": null,", "\"Window\": \"links oben\",");
        json = json.TrimEnd().TrimEnd('}').TrimEnd() + ",\n}";
        foreach (var part in new[] { "\"90\"", "\"viele\"", "Kunterbunt", "{ \"x\"", "[true]", "\"FullscreenIgnore\": 5", "links oben", "// von Hand" })
            Assert.Contains(part, json);
        File.WriteAllText(store.SettingsFile, json);
        var s = new SettingsStore(store.Folder).LoadSettings();
        Assert.False(File.Exists(store.SettingsFile + ".defekt"));
        Assert.Equal(90, s.RescanMinutes);
        Assert.Equal(1, s.ParallelFiles);
        Assert.Equal(ThemeMode.Dark, s.Theme);
        Assert.Equal(WorkPriority.BelowNormal, s.Priority);
        Assert.True(s.PreventSleep);
        Assert.Equal("", s.FullscreenIgnore);
        Assert.Null(s.Window);
        Assert.Equal(4, s.Profiles.Count);
    }

    [Fact]
    public void Unbekannter_Wert_im_Profil_behaelt_den_Vorgabewert()
    {
        var p = JsonSerializer.Deserialize<Profile>("""{"Name":"X","Deinterlace":"Irgendwie","Order":{"a":1},"Quality":"31","Extensions":7,"MaxWidth":"breit"}""", JsonOptions.Default)!;
        Assert.Equal("X", p.Name);
        Assert.Equal(DeinterlaceMode.Auto, p.Deinterlace);
        Assert.Equal(FileOrder.Name, p.Order);
        Assert.Equal(31, p.Quality);
        Assert.Equal(Profile.DefaultExtensions, p.Extensions);
        Assert.Equal(1920, p.MaxWidth);
        // Die Vorgabeliste wird nicht geteilt.
        p.Extensions.Add(".x");
        Assert.DoesNotContain(".x", new Profile().Extensions);
        Assert.Equal(p.Quality, p.Clone().Quality);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[null]")]
    [InlineData("[1, 2]")]
    [InlineData("{\"Foo\": 1}")]
    [InlineData("kein json")]
    public void Import_lehnt_Dateien_ohne_Profile_ab(string text)
    {
        var f = Path.Combine(Dir(), "x.json");
        File.WriteAllText(f, text);
        Assert.Throws<InvalidDataException>(() => SettingsStore.ImportProfiles(f));
    }

    [Fact]
    public void Wiederherstellen_behaelt_Update_Ordner_ffmpeg_und_Push_Adresse_dieses_PCs()
    {
        var dir = Dir();
        var store = new SettingsStore(Path.Combine(dir, "daten"));
        var current = AppSettings.CreateDefault();
        current.PushUrl = "https://eigen.example/x";
        store.SaveSettings(current);

        var backup = AppSettings.CreateDefault();
        backup.Profiles[0].Quality = 33;
        backup.AppUpdateFolder = @"\\fremd\updates";
        backup.AutoInstallUpdates = true;
        backup.FfmpegDir = @"C:\fremd\ffmpeg";
        backup.PushUrl = "https://fremd.example/x";
        var file = Path.Combine(dir, "sicherung.json");
        SettingsStore.ExportSettings(file, backup);
        store.StageRestore(SettingsStore.ReadBackup(file));
        var loaded = new SettingsStore(store.Folder).LoadSettings();

        Assert.Equal(33, loaded.Profiles[0].Quality);
        Assert.Equal("", loaded.AppUpdateFolder);
        Assert.False(loaded.AutoInstallUpdates);
        Assert.Equal("", loaded.FfmpegDir);
        Assert.Equal("https://eigen.example/x", loaded.PushUrl);

        // Ist settings.json beim nächsten Wiederherstellen kaputt, kommen die Werte dieses PCs aus der Sicherungskopie.
        store.SaveSettings(loaded);
        File.WriteAllText(store.SettingsFile, "{ kaputt");
        store.StageRestore(SettingsStore.ReadBackup(file));
        Assert.Equal("https://eigen.example/x", new SettingsStore(store.Folder).LoadSettings().PushUrl);
    }

    [Fact]
    public async Task Kurz_gesperrte_Einstellungen_verwerfen_die_bereitgelegte_Sicherung_nicht()
    {
        var dir = Dir();
        var store = new SettingsStore(Path.Combine(dir, "daten"));
        store.SaveSettings(AppSettings.CreateDefault());
        var backup = AppSettings.CreateDefault();
        backup.Profiles[0].Quality = 33;
        var file = Path.Combine(dir, "sicherung.json");
        SettingsStore.ExportSettings(file, backup);
        store.StageRestore(SettingsStore.ReadBackup(file));

        // Beim Autostart hält ein Virenscanner settings.json eine Sekunde fest.
        var held = new FileStream(store.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Run(async () => { await Task.Delay(1000); held.Dispose(); });
        var started = new SettingsStore(store.Folder);
        var loaded = started.LoadSettings();
        await release;
        Assert.Null(started.RestoreFailed);
        Assert.Equal(33, loaded.Profiles[0].Quality);
    }

    [Fact]
    public void Sicherung_wird_erst_beim_naechsten_Start_uebernommen_und_der_alte_Stand_bleibt()
    {
        var dir = Dir();
        var store = new SettingsStore(Path.Combine(dir, "daten"));
        var current = AppSettings.CreateDefault();
        store.SaveSettings(current);

        var backup = AppSettings.CreateDefault();
        backup.Profiles.RemoveAt(0);
        backup.Profiles[0].Quality = 33;
        var file = Path.Combine(dir, "sicherung.json");
        SettingsStore.ExportSettings(file, backup);

        var text = SettingsStore.ReadBackup(file);
        Assert.False(File.Exists(store.PendingRestoreFile)); // vor der Zustimmung liegt nichts bereit
        store.StageRestore(text);
        // Das noch laufende Programm speichert beim Beenden: darf die Sicherung nicht überschreiben.
        store.SaveSettings(current);
        var loaded = new SettingsStore(store.Folder).LoadSettings();

        Assert.Equal(backup.Profiles.Count, loaded.Profiles.Count);
        Assert.Equal(33, loaded.Profiles[0].Quality);
        Assert.False(File.Exists(store.PendingRestoreFile));
        Assert.Equal(current.Profiles.Count, SettingsStore.ImportProfiles(store.BeforeRestoreFile).Count);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"Profiles\": []}")]
    [InlineData("kein json")]
    public void Wiederherstellen_lehnt_fremde_Dateien_ab_und_laesst_nichts_liegen(string text)
    {
        var dir = Dir();
        var store = new SettingsStore(Path.Combine(dir, "daten"));
        var f = Path.Combine(dir, "x.json");
        File.WriteAllText(f, text);
        Assert.Throws<InvalidDataException>(() => SettingsStore.ReadBackup(f));
        Assert.False(File.Exists(store.PendingRestoreFile));
    }

    [Fact]
    public void Import_ergaenzt_fehlende_Felder_und_liest_settings_json()
    {
        var dir = Dir();
        var f = Path.Combine(dir, "p.json");
        File.WriteAllText(f, """[{"Name":null,"Extensions":null,"Quality":30}]""");
        var p = Assert.Single(SettingsStore.ImportProfiles(f));
        Assert.Equal(new Profile().Name, p.Name);
        Assert.Equal(Profile.DefaultExtensions, p.Extensions);
        Assert.Equal(30, p.Quality);
        Assert.Equal("", p.InputDir);

        var store = new SettingsStore(dir);
        store.SaveSettings(AppSettings.CreateDefault());
        Assert.Equal(["NVIDIA", "AMD", "Intel", "Prozessor"], SettingsStore.ImportProfiles(store.SettingsFile).Select(x => x.Name).ToArray());
    }

    [Fact]
    public void Export_in_schreibgeschuetzte_Datei_wirft_verstaendlich()
    {
        var f = Path.Combine(Dir(), "e.json");
        File.WriteAllText(f, "alt");
        File.SetAttributes(f, FileAttributes.ReadOnly);
        try
        {
            Assert.ThrowsAny<Exception>(() => SettingsStore.ExportProfiles(f, [Profile.Nvidia()]));
        }
        finally
        {
            File.SetAttributes(f, FileAttributes.Normal);
        }
    }

    private static string AppDir(out string exe)
    {
        var app = Dir();
        exe = Path.Combine(app, AppUpdate.ExeName);
        File.WriteAllBytes(exe, AppUpdateTests.FakeExe(1));
        return app;
    }

    [Fact]
    public async Task Schreibgeschuetzte_EXE_blockiert_spaetere_Updates_nicht()
    {
        var app = AppDir(out var exe);
        File.SetAttributes(exe, FileAttributes.ReadOnly);
        var share = Dir();
        var local = Path.Combine(share, AppUpdate.ExeName);
        File.WriteAllBytes(local, AppUpdateTests.FakeExe(2));
        File.SetAttributes(local, FileAttributes.ReadOnly);

        var release = AppUpdate.CheckFolder(share)!;
        var newExe = await AppUpdate.PrepareAsync(null, release, exe);
        Assert.False(IsReadOnly(newExe));
        AppUpdate.Swap(exe, newExe);
        Assert.True(IsReadOnly(exe + ".old"));
        AppUpdate.CleanupOld(exe);
        Assert.Equal([AppUpdate.ExeName], Directory.GetFiles(app).Select(Path.GetFileName).ToArray());

        // Ein liegen gebliebenes schreibgeschütztes .old verhindert auch den nächsten Tausch nicht.
        File.WriteAllBytes(exe + ".old", [1]);
        File.SetAttributes(exe + ".old", FileAttributes.ReadOnly);
        File.WriteAllBytes(exe + ".new", AppUpdateTests.FakeExe(3));
        AppUpdate.Swap(exe, exe + ".new");
        Assert.Equal(3, File.ReadAllBytes(exe)[5]);
        File.SetAttributes(local, FileAttributes.Normal);
    }

    [Fact]
    public void Aufraeumen_entfernt_alte_Update_Downloads()
    {
        var app = AppDir(out var exe);
        File.WriteAllText(Path.Combine(app, ".gimbo-update-abc123.zip"), "x");
        File.WriteAllText(Path.Combine(app, ".gimbo-update-def456.exe"), "x");
        File.WriteAllText(Path.Combine(app, "andere.zip"), "x");
        AppUpdate.CleanupOld(exe);
        Assert.Equal([AppUpdate.ExeName, "andere.zip"],Directory.GetFiles(app).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Version_der_geladenen_EXE_muss_passen()
    {
        var app = AppDir(out var exe);
        var share = Dir();
        // Angeboten 99.0.0 (Dateiname), die EXE darin ist aber älter.
        var zip = Path.Combine(share, "Gimbo-Converter-v99.0.0.zip");
        File.WriteAllBytes(zip, AppUpdateTests.Zip(AppUpdateTests.FakeExe(2)));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdate.PrepareAsync(null, AppUpdate.CheckFolder(share)!, exe));
        Assert.Contains("99.0.0", ex.Message);
        Assert.Equal([AppUpdate.ExeName], Directory.GetFiles(app).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public async Task Nur_das_Programm_selbst_wird_aus_der_ZIP_genommen()
    {
        AppDir(out var exe);
        var zip = Path.Combine(Dir(), "Gimbo-Converter-v2.2.0.zip");
        File.WriteAllBytes(zip, AppUpdateTests.Zip(AppUpdateTests.FakeExe(2), "vc_redist.exe"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdate.PrepareAsync(null, new AppRelease(new Version(2, 2, 0), "x", LocalFile: zip), exe));
    }

    [Fact]
    public async Task Pruefsumme_neben_der_ZIP_wird_geprueft()
    {
        AppDir(out var exe);
        var share = Dir();
        var zip = Path.Combine(share, "Gimbo-Converter-v2.2.0.zip");
        var bytes = AppUpdateTests.Zip(AppUpdateTests.FakeExe(2));
        File.WriteAllBytes(zip, bytes);
        File.WriteAllText(zip + ".sha256", new string('0', 64) + "  Gimbo-Converter-v2.2.0.zip");
        await Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdate.PrepareAsync(null, AppUpdate.CheckFolder(share)!, exe));
        File.WriteAllText(zip + ".sha256", "kaputt");
        await Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdate.PrepareAsync(null, AppUpdate.CheckFolder(share)!, exe));
        File.WriteAllText(zip + ".sha256", Convert.ToHexString(SHA256.HashData(bytes)) + " *Gimbo-Converter-v2.2.0.zip\n");
        var newExe = await AppUpdate.PrepareAsync(null, AppUpdate.CheckFolder(share)!, exe);
        Assert.Equal(2, File.ReadAllBytes(newExe)[5]);
    }

    [Fact]
    public void Aufraeumen_entfernt_liegen_gebliebene_ffmpeg_Downloads()
    {
        var root = Dir();
        Directory.CreateDirectory(Path.Combine(root, "9.1-full_build-shared"));
        File.WriteAllText(Path.Combine(root, "download-abc123.zip"), "x");
        File.WriteAllText(Path.Combine(root, "nicht-meins.txt"), "x");
        FfmpegUpdate.CleanupDownloads(root, TimeSpan.FromHours(1));
        Assert.True(File.Exists(Path.Combine(root, "download-abc123.zip")));
        File.SetLastWriteTimeUtc(Path.Combine(root, "download-abc123.zip"), DateTime.UtcNow.AddHours(-2));
        Directory.CreateDirectory(Path.Combine(root, "9.2-full_build-shared.tmp-abc123"));
        Directory.SetLastWriteTimeUtc(Path.Combine(root, "9.2-full_build-shared.tmp-abc123"), DateTime.UtcNow.AddHours(-2));
        FfmpegUpdate.CleanupDownloads(root, TimeSpan.FromHours(1));
        Assert.Equal(["nicht-meins.txt"], Directory.GetFiles(root).Select(Path.GetFileName).ToArray());
        Assert.Equal(["9.1-full_build-shared"], Directory.GetDirectories(root).Select(Path.GetFileName).ToArray());

        // Beim Start: junge Reste gleich weg, der beiseitegelegte bisherige Ordner bleibt noch.
        File.WriteAllText(Path.Combine(root, "download-ghi789.zip"), "x");
        Directory.CreateDirectory(Path.Combine(root, "9.3-full_build-shared.tmp-ghi789"));
        Directory.CreateDirectory(Path.Combine(root, "9.1-full_build-shared.alt-ghi789"));
        FfmpegUpdate.CleanupDownloads(root, TimeSpan.Zero, TimeSpan.FromHours(1));
        Assert.Equal(["nicht-meins.txt"], Directory.GetFiles(root).Select(f => Path.GetFileName(f)!).ToArray());
        Assert.Equal(["9.1-full_build-shared", "9.1-full_build-shared.alt-ghi789"], Directory.GetDirectories(root).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal).ToArray());
        Directory.Delete(Path.Combine(root, "9.1-full_build-shared.alt-ghi789"));

        File.WriteAllText(Path.Combine(root, "download-def456.zip"), "x");
        FfmpegUpdate.Prune(root, Path.Combine(root, "9.1-full_build-shared"));
        Assert.Equal(["nicht-meins.txt"], Directory.GetFiles(root).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void Gleichnamiger_Ordner_wird_ersetzt_ohne_Reste()
    {
        var root = Dir();
        var target = Path.Combine(root, "9.1-full_build-shared");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "ffmpeg.exe"), "alt");
        var temp = Path.Combine(root, "neu.tmp-abc123");
        Directory.CreateDirectory(temp);
        File.WriteAllText(Path.Combine(temp, "ffmpeg.exe"), "neu");
        Assert.Equal(target, FfmpegUpdate.Place(temp, target, "abc123"));
        Assert.Equal("neu", File.ReadAllText(Path.Combine(target, "ffmpeg.exe")));
        Assert.Equal([target], Directory.GetDirectories(root));
    }

    [SkippableFact]
    public void Belegter_gleichnamiger_Ordner_bleibt_heil()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Nur unter Windows.");
        var root = Dir();
        var target = Path.Combine(root, "9.1-full_build-shared");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "ffmpeg.exe"), "alt");
        File.WriteAllText(Path.Combine(target, "avcodec.dll"), "alt");
        var temp = Path.Combine(root, "neu.tmp-abc123");
        Directory.CreateDirectory(temp);
        File.WriteAllText(Path.Combine(temp, "ffmpeg.exe"), "neu");
        string placed;
        using (new FileStream(Path.Combine(target, "avcodec.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            placed = FfmpegUpdate.Place(temp, target, "abc123");
        Assert.NotEqual(target, placed);
        Assert.Equal("neu", File.ReadAllText(Path.Combine(placed, "ffmpeg.exe")));
        Assert.Equal("alt", File.ReadAllText(Path.Combine(target, "ffmpeg.exe")));
        Assert.True(File.Exists(Path.Combine(target, "avcodec.dll")));
        Assert.True(FfmpegUpdate.IsFullBuild(Path.GetFileName(placed)));
        Assert.Equal(new Version(9, 1, 0), FfmpegLocator.ParseVersion(Path.GetFileName(placed)));
    }

    private sealed class ShortHandler(byte[] body, long announced) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new ByteArrayContent(body);
            content.Headers.ContentLength = announced;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content, RequestMessage = request });
        }
    }

    [Fact]
    public async Task Vorzeitig_endende_Verbindung_gilt_nicht_als_fertig()
    {
        var body = new byte[100_000];
        using var http = new HttpClient(new ShortHandler(body, body.Length + 5000));
        var file = Path.Combine(Dir(), "a.zip");
        await Assert.ThrowsAsync<IOException>(() => Download.DownloadAsync(http, new Uri("https://example.invalid/a.zip"), file));

        using var ok = new HttpClient(new ShortHandler(body, body.Length));
        await Download.DownloadAsync(ok, new Uri("https://example.invalid/a.zip"), file);
        Assert.Equal(body.Length, new FileInfo(file).Length);
    }
}
