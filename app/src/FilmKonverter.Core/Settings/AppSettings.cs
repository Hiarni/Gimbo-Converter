using System.Text.Json;

namespace FilmKonverter.Core.Settings;

public enum ThemeMode
{
    System,
    Light,
    Dark,
    Warm,
}

public enum WorkPriority
{
    Normal,
    BelowNormal,
    Idle,
}

public enum AfterRunAction
{
    Nothing,
    Sleep,
    Hibernate,
    Shutdown,
    CloseApp,
}

/// <summary>Umgang mit neuen Gimbo-Versionen.</summary>
public enum UpdateMode
{
    Automatic,
    Notify,
    Manual,
}

public sealed class AppSettings
{
    public int SchemaVersion { get; set; }

    public Media.FfmpegMode FfmpegMode { get; set; } = Media.FfmpegMode.Auto;

    public string FfmpegDir { get; set; } = "";

    public string FfmpegUpdateDir { get; set; } = "";

    public string FfmpegPreviousDir { get; set; } = "";

    public bool CheckForAppUpdates { get; set; } = true;

    /// <summary>Beide Schalter als eine Wahl; gespeichert bleiben die Schalter, so gelten alte Einstellungen weiter.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public UpdateMode UpdateMode
    {
        get => !CheckForAppUpdates ? UpdateMode.Manual : AutoInstallUpdates ? UpdateMode.Automatic : UpdateMode.Notify;
        set => (CheckForAppUpdates, AutoInstallUpdates) = (value != UpdateMode.Manual, value == UpdateMode.Automatic);
    }

    public string AppUpdateFolder { get; set; } = "";

    public DateTime LastAppUpdateCheckUtc { get; set; }

    /// <summary>Gefundene Gimbo-Updates ohne Knopfdruck einspielen, sobald nichts bearbeitet wird; ffmpeg fragt immer.</summary>
    public bool AutoInstallUpdates { get; set; }

    /// <summary>Automatisch versuchte Updates („ffmpeg“, „gimbo-X.Y.Z“) und wann: jedes höchstens alle 6 Stunden. Je Art gemerkt,
    /// sonst überschrieben sich zwei scheiternde Updates und würden alle 5 Minuten neu geladen.</summary>
    public Dictionary<string, DateTime> AutoUpdateAttempts { get; set; } = [];

    /// <summary>Version, die nach dem Update nicht startete: wird nicht mehr automatisch eingespielt, nur noch auf Knopfdruck.</summary>
    public string FailedAppVersion { get; set; } = "";

    public DateTime FailedAppVersionUtc { get; set; }

    /// <summary>ffmpeg-Version, von der zurückgestellt wurde: wird nicht mehr angeboten, nur eine neuere.</summary>
    public string FfmpegRolledBack { get; set; } = "";

    /// <summary>Übersprungene ffmpeg-Version: wird nicht mehr angeboten, erst eine neuere.</summary>
    public string FfmpegSkipped { get; set; } = "";

    /// <summary>„Später“ beim ffmpeg-Update: bis dahin nicht erinnern.</summary>
    public DateTime FfmpegLaterUntilUtc { get; set; }

    public List<Profile> Profiles { get; set; } = [];

    public string SelectedProfile { get; set; } = "";

    public ThemeMode Theme { get; set; } = ThemeMode.Dark;

    /// <summary>Seitenleiste mit Namen unter den Symbolen.</summary>
    public bool SidebarLabels { get; set; } = true;

    public WindowPlace? Window { get; set; }

    public Util.UiLanguage Language { get; set; } = Util.UiLanguage.Auto;

    public bool ShowTrayIcon { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool AutostartMinimized { get; set; } = true;
    public bool StartMinimized { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool CloseToTray { get; set; }
    public bool AutoStartRun { get; set; }

    public WorkPriority Priority { get; set; } = WorkPriority.BelowNormal;
    public bool PreventSleep { get; set; } = true;

    public bool ContinuousMode { get; set; }
    public int RescanMinutes { get; set; } = 60;

    public bool ScheduleEnabled { get; set; }
    public string ScheduleFrom { get; set; } = "22:00";
    public string ScheduleTo { get; set; } = "07:00";

    public AfterRunAction AfterRun { get; set; } = AfterRunAction.Nothing;

    public int ParallelFiles { get; set; } = 1;

    public bool PauseWhenFullscreen { get; set; } = true;

    public string FullscreenIgnore { get; set; } = "";

    public bool PauseWhenUserActive { get; set; }

    public int UserIdleMinutes { get; set; } = 5;

    public bool ShareData { get; set; } = true;

    public bool ShareStatus { get; set; } = true;

    public bool Notifications { get; set; } = true;

    /// <summary>ntfy-Adresse oder Discord-Webhook für Benachrichtigungen aufs Handy. Leer = aus.</summary>
    public string PushUrl { get; set; } = "";
    public bool NotifyEachFile { get; set; }
    public bool TaskbarProgress { get; set; } = true;
    public bool ConfirmExit { get; set; } = true;
    public int LogRetentionDays { get; set; } = 60;

    public string RenameTemplate { get; set; } = Rename.RenameOptions.DefaultTemplate;
    public bool RenameUseNfo { get; set; } = true;
    public bool RenameIncludeTarget { get; set; } = true;
    public List<Rename.RenamePreset> RenamePresets { get; set; } = [];

    public Rename.RenameKind RenameKind { get; set; } = Rename.RenameKind.Series;
    public string RenameMovieTemplate { get; set; } = Rename.RenameOptions.DefaultMovieTemplate;
    public List<Rename.RenamePreset> RenameMoviePresets { get; set; } = [];

    public List<string> RenameRecent { get; set; } = [];

    /// <summary>Funktionen im Rechtsklickmenü des Explorers (Kennungen aus ShellMenu.Actions). Leer: kein Menü.</summary>
    public List<string> ShellMenu { get; set; } = [];

    public bool TrayHintShown { get; set; }

    public string CleanupFolder { get; set; } = "";
    public bool CleanupApplyRules { get; set; } = true;

    public Converting.ConvertTarget ConvertTarget { get; set; } = Converting.ConvertTarget.Compatible;
    public bool ConvertToFolder { get; set; }
    public string ConvertOutputDir { get; set; } = "";
    public bool ConvertKeepStructure { get; set; } = true;
    public string ConvertSuffix { get; set; } = "";
    public int ConvertParallel { get; set; } = 1;
    public string RepairAllowedAudio { get; set; } = "aac ac3 eac3 mp3 mp2";
    public AudioTarget RepairTarget { get; set; } = AudioTarget.Ac3;
    public int RepairBitrate { get; set; } = 640;

    public Profile? FindProfile(string name) =>
        Profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    public const int CurrentSchema = 7;

    public void Normalize()
    {
        Profiles = (Profiles ?? []).Where(p => p is not null).ToList();
        FillNulls(this, CreateDefault());
        // Auch beim Laden begrenzen, nicht nur beim Import: eine von Hand bearbeitete oder alte Datei brächte sonst Werte zu ffmpeg, an denen jede Datei scheitert.
        foreach (var p in Profiles) NormalizeProfile(p);
        AutoUpdateAttempts ??= [];
        RenamePresets = (RenamePresets ?? []).Where(p => p is not null).ToList();
        RenameMoviePresets = (RenameMoviePresets ?? []).Where(p => p is not null).ToList();
        RenameRecent = (RenameRecent ?? []).Where(p => p is not null).ToList();
    }

    /// <summary>Ergänzt ein einzeln eingelesenes Profil (Import): fehlende Texte und Listen bekommen ihre Vorgabewerte, ein leerer Name den Standardnamen.</summary>
    public static void NormalizeProfile(Profile p)
    {
        var template = new Profile();
        FillNulls(p, template);
        if (string.IsNullOrWhiteSpace(p.Name)) p.Name = template.Name;
        // Dieselben Grenzen wie in der Oberfläche: ein Wert außerhalb ließe ffmpeg an jeder Datei scheitern.
        p.Quality = Math.Clamp(p.Quality, 1, Profile.MaxQuality(p.Encoder, p.TargetCodec));
        p.QpI = Math.Clamp(p.QpI, 0, Profile.MaxQp);
        p.QpP = Math.Clamp(p.QpP, 0, Profile.MaxQp);
        p.AqStrength = Math.Clamp(p.AqStrength, 1, 15);
        p.Lookahead = Math.Clamp(p.Lookahead, 0, 32);
        p.EarlyAbortPercent = Math.Clamp(p.EarlyAbortPercent, 0, 100);
        p.MaxFps = Math.Max(0, p.MaxFps);
        if (p.Extensions.Count == 0) p.Extensions = [.. Profile.DefaultExtensions];
        if (!Profile.NvencPresets.Contains(p.NvencPreset)) p.NvencPreset = template.NvencPreset;
        if (!Profile.QsvPresets.Contains(p.QsvPreset)) p.QsvPreset = template.QsvPreset;
        if (!Profile.CpuPresets.Contains(p.CpuPreset)) p.CpuPreset = template.CpuPreset;
        p.SsimMin = Math.Clamp(p.SsimMin, 0.5, 0.999);
        p.TargetSsim = Math.Clamp(p.TargetSsim, 0.9, 0.999);
    }

    private static void FillNulls(object target, object defaults)
    {
        foreach (var prop in target.GetType().GetProperties())
        {
            if (!prop.CanRead || !prop.CanWrite || prop.GetIndexParameters().Length > 0) continue;
            if (prop.PropertyType != typeof(string) && prop.PropertyType != typeof(List<string>)) continue;
            var value = prop.GetValue(target);
            if (value is null) { prop.SetValue(target, prop.GetValue(defaults) is List<string> l ? new List<string>(l) : prop.GetValue(defaults) ?? ""); continue; }
            if (value is List<string> list) list.RemoveAll(x => x is null);
        }
    }

    public static AppSettings CreateDefault() => new()
    {
        SchemaVersion = CurrentSchema,
        Profiles = DefaultProfiles(),
        SelectedProfile = "NVIDIA",
    };

    public static List<Profile> DefaultProfiles() => [Profile.Nvidia(), Profile.Amd(), Profile.Intel(), Profile.Cpu()];

    public bool Migrate()
    {
        if (SchemaVersion >= CurrentSchema) return false;
        if (SchemaVersion < 2) MigrateFrom1();
        if (Profiles.Count == 0) Profiles = DefaultProfiles();

        if (SchemaVersion < 5)
            foreach (var p in new[] { Profile.Intel(), Profile.Cpu() })
                if (!Profiles.Any(x => x.Encoder == p.Encoder) && FindProfile(p.Name) is null) Profiles.Add(p);

        if (FindProfile(SelectedProfile) is null) SelectedProfile = Profiles[0].Name;

        if (SchemaVersion < 5) FfmpegMode = Media.FfmpegMode.Auto;

        if (SchemaVersion < 6)
            foreach (var p in Profiles.Where(p => p.Extensions.Count == Profile.OldDefaultExtensions.Length
                                                  && Profile.OldDefaultExtensions.All(e => p.Extensions.Contains(e, StringComparer.OrdinalIgnoreCase))))
                p.Extensions = [.. Profile.DefaultExtensions];

        if (SchemaVersion < 7)
            foreach (var p in Profiles)
            {
                p.ConvertLosslessAudio = true;
                p.ConvertDts = true;
            }

        if (RenameTemplate == Rename.RenameOptions.OldDefaultTemplate) RenameTemplate = Rename.RenameOptions.DefaultTemplate;
        SchemaVersion = CurrentSchema;
        return true;
    }

    private void MigrateFrom1()
    {
        foreach (var (old, neu) in new[] { ("Serien (NVIDIA)", "NVIDIA"), ("Serien (AMD)", "AMD") })
        {
            var p = FindProfile(old);
            if (p is null || FindProfile(neu) is not null) continue;
            p.Name = neu;
            if (SelectedProfile.Equals(old, StringComparison.OrdinalIgnoreCase)) SelectedProfile = neu;
        }
    }
}

public sealed record WindowPlace(int Left, int Top, int Right, int Bottom, bool Maximized)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsUsable => Right - Left >= 200 && Bottom - Top >= 150;
}

public sealed class TotalStats
{
    public long FilesEncoded { get; set; }
    public long FilesReplaced { get; set; }
    public long BytesSaved { get; set; }
    public double EncodeSeconds { get; set; }
    public DateTime? FirstRun { get; set; }
    public DateTime? LastRun { get; set; }
}

public sealed class SettingsStore
{
    public const string FolderName = "GimboKonverter";
    public const string OldFolderName = "FilmKonverter";

    public string Folder { get; }
    public string SettingsFile => Path.Combine(Folder, "settings.json");
    public string StatsFile => Path.Combine(Folder, "stats.json");
    public string LogFolder => Path.Combine(Folder, "logs");
    public string ProbeCacheFile => Path.Combine(Folder, "analyse-cache.json.gz");
    public string SnapshotsFile => Path.Combine(Folder, "analyse-stand.json");

    /// <summary>Alter Datenordner (vor der Umbenennung); solange dort noch Dateien liegen, die im neuen fehlen, wird aus ihm gelesen.</summary>
    private readonly string? _oldFolder;

    public SettingsStore(string? folder = null, string? oldFolder = null)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Folder = folder ?? Path.Combine(appData, FolderName);
        oldFolder ??= folder is null ? Path.Combine(appData, OldFolderName) : null;
        if (oldFolder is not null)
        {
            MigrateFolder(oldFolder, Folder);
            _oldFolder = oldFolder;
        }
        Directory.CreateDirectory(Folder);
    }

    /// <summary>Datei zum Lesen: fehlt sie im neuen Ordner (Kopie beim Umzug gescheitert), die aus dem alten; sonst kämen die alten Profile nie mehr zurück.</summary>
    private string ReadPath(string file)
    {
        if (_oldFolder is null || File.Exists(file)) return file;
        try
        {
            var old = Path.Combine(_oldFolder, Path.GetRelativePath(Folder, file));
            return File.Exists(old) ? old : file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return file;
        }
    }

    public static void MigrateFolder(string oldFolder, string newFolder)
    {
        try
        {
            // Solange im neuen Ordner noch keine Einstellungen liegen, fehlende Dateien nachkopieren (holt einen abgebrochenen Umzug nach).
            if (!Directory.Exists(oldFolder) || File.Exists(Path.Combine(newFolder, "settings.json"))) return;
            Directory.CreateDirectory(newFolder);
            foreach (var f in Directory.EnumerateFiles(oldFolder, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var target = Path.Combine(newFolder, Path.GetRelativePath(oldFolder, f));
                    if (File.Exists(target)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(f, target, overwrite: false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch
        {
        }
    }

    public bool ReadOnlyFallback { get; private set; }

    /// <summary>Die bereitgelegte Sicherung ließ sich beim Start nicht übernehmen (Grund); verworfen, es gelten die bisherigen Einstellungen.</summary>
    public string? RestoreFailed { get; private set; }

    /// <summary>Meldung des letzten gescheiterten Speicherns (z. B. settings.json gesperrt), null nach einem gelungenen; die Oberfläche zeigt sie statt einer Fehlerbox.</summary>
    public string? LastSaveError { get; private set; }

    public AppSettings LoadSettings()
    {
        ApplyPendingRestore();
        var file = ReadPath(SettingsFile);
        // Fehlt die Datei (gelöscht, vom Virenscanner verschoben), erst die Sicherung: sonst wären alle Profile weg, und das
        // zweite Speichern überschriebe auch noch die Sicherung.
        _mainUnreadable = true;
        if (!File.Exists(file)) return TryLoadBackup() ?? AppSettings.CreateDefault();
        AppSettings? loaded = null;
        var migrated = false;
        // Gut 10 s: beim Anmelden halten Virenscanner oder Sicherung die Datei manchmal länger, danach liefe die Sitzung ohne Speichern.
        for (var attempt = 0; attempt < 20 && loaded is null; attempt++)
        {
            try
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file), JsonOptions.Default);
                s?.Normalize();
                if (s is not null && s.Profiles.Count > 0)
                {
                    migrated = s.Migrate();
                    loaded = s;
                    continue;
                }
                // Lesbar, aber ohne Profile (leer, "null", von Hand gekürzt): wie eine kaputte Datei, sonst bliebe das Speichern gesperrt.
                TryBackup(file);
                if (TryLoadBackup() is { } fromBackup) return fromBackup;
                if (s is null) return AppSettings.CreateDefault();
                s.Profiles = AppSettings.DefaultProfiles();
                s.Migrate();
                return s;
            }
            catch (JsonException)
            {
                TryBackup(file);
                return TryLoadBackup() ?? AppSettings.CreateDefault();
            }
            catch (IOException)
            {
                Thread.Sleep(500);
            }
            catch (Exception ex) when (ex is NullReferenceException or ArgumentException or InvalidOperationException)
            {
                TryBackup(file);
                return TryLoadBackup() ?? AppSettings.CreateDefault();
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(500);
            }
        }
        if (loaded is not null)
        {
            _mainUnreadable = false;
            // Das Speichern nach der Umstellung gehört nicht zum Lesen: scheitert es, sind die Einstellungen trotzdem gelesen
            // (sonst landete es in der Lese-Wiederholung und am Ende im Nur-Lesen-Modus).
            if (migrated) TrySaveSettings(loaded);
            return loaded;
        }
        ReadOnlyFallback = true;
        return TryLoadBackup() ?? AppSettings.CreateDefault();
    }

    /// <summary>Wie <see cref="SaveSettings"/>, wirft aber bei Schreibfehlern nicht: false und <see cref="LastSaveError"/> gesetzt.</summary>
    public bool TrySaveSettings(AppSettings settings)
    {
        try
        {
            SaveSettings(settings);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // settings.json war beim Laden kaputt oder weg: sie darf die Sicherung daneben nicht ersetzen.
    private bool _mainUnreadable;

    private AppSettings? TryLoadBackup(int attempt = 0)
    {
        try
        {
            var bak = ReadPath(SettingsFile + ".bak");
            if (!File.Exists(bak)) return null;
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(bak), JsonOptions.Default);
            s?.Normalize();
            if (s is null || s.Profiles.Count == 0) return null;
            s.Migrate();
            return s;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nur kurz gesperrt (Virenscanner beim Anmelden) ist nicht „gibt es nicht“: sonst überschrieben Standardwerte die eigenen Profile.
            if (attempt >= 10) { ReadOnlyFallback = true; return null; }
            Thread.Sleep(500);
            return TryLoadBackup(attempt + 1);
        }
        catch
        {
            return null;
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        if (ReadOnlyFallback)
        {
            LastSaveError = Util.L.T("die Einstellungsdatei war beim Start gesperrt, bitte das Programm neu starten", "the settings file was locked at startup, please restart the program");
            return;
        }
        try
        {
            WriteAtomic(SettingsFile, JsonSerializer.Serialize(settings, JsonOptions.Default), keepBackup: !_mainUnreadable);
            _mainUnreadable = false;
            LastSaveError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastSaveError = ex.Message;
            throw;
        }
    }

    public TotalStats LoadStats()
    {
        var file = ReadPath(StatsFile);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return File.Exists(file) ? JsonSerializer.Deserialize<TotalStats>(File.ReadAllText(file), JsonOptions.Default) ?? new() : new();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 20)
            {
                // Von einer Sicherung oder dem Virenscanner gesperrt: keine kaputte Datei. So lange wie bei den Einstellungen warten,
                // sonst speicherte die nächste Datei leere Gesamtzahlen über die alten.
                Thread.Sleep(500);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Weiter gesperrt, aber nicht kaputt: beim Speichern werden die alten Zahlen dazugezählt statt überschrieben.
                StatsLocked = true;
                return new();
            }
            catch
            {
                TryBackup(file);
                return new();
            }
        }
    }

    public bool StatsLocked { get; private set; }

    /// <summary><paramref name="replace"/>: beim Zurücksetzen die alten Zahlen nicht dazuzählen.</summary>
    public void SaveStats(TotalStats stats, bool replace = false)
    {
        if (StatsLocked && !replace)
        {
            var file = ReadPath(StatsFile);
            TotalStats? old = null;
            try { old = File.Exists(file) ? JsonSerializer.Deserialize<TotalStats>(File.ReadAllText(file), JsonOptions.Default) : null; }
            catch (JsonException) { }
            if (old is not null)
            {
                stats.FilesEncoded += old.FilesEncoded;
                stats.FilesReplaced += old.FilesReplaced;
                stats.BytesSaved += old.BytesSaved;
                stats.EncodeSeconds += old.EncodeSeconds;
                if (old.FirstRun is { } f && (stats.FirstRun is null || f < stats.FirstRun)) stats.FirstRun = f;
                if (old.LastRun is { } l && (stats.LastRun is null || l > stats.LastRun)) stats.LastRun = l;
            }
        }
        // Schon hier: die Zahlen im Speicher stimmen jetzt; scheitert das Schreiben, zählte der nächste Versuch sie sonst doppelt.
        StatsLocked = false;
        WriteAtomic(StatsFile, JsonSerializer.Serialize(stats, JsonOptions.Default));
    }

    public int CleanLogs(int days)
    {
        // So viele Tage gibt es im Kalender nicht („999999“ für nie): AddDays würfe, und das Programm startete nie mehr.
        if (days <= 0 || days >= (DateTime.Now - DateTime.MinValue).TotalDays || !Directory.Exists(LogFolder)) return 0;
        var cut = DateTime.Now.AddDays(-days);
        var n = 0;
        foreach (var f in Directory.EnumerateFiles(LogFolder, "*.log"))
        {
            try
            {
                if (File.GetLastWriteTime(f) >= cut) continue;
                File.Delete(f);
                n++;
            }
            catch { }
        }
        return n;
    }

    /// <summary>Sicherung, die beim nächsten Start <see cref="SettingsFile"/> ersetzt: das laufende Programm speichert beim Beenden noch einmal und überschriebe sie sonst.</summary>
    public string PendingRestoreFile => Path.Combine(Folder, "settings.wiederherstellen.json");

    /// <summary>Stand vor dem letzten Wiederherstellen, falls die Sicherung doch die falsche war.</summary>
    public string BeforeRestoreFile => Path.Combine(Folder, "settings.vor-wiederherstellung.json");

    public static void ExportSettings(string file, AppSettings settings) =>
        WriteExport(file, JsonSerializer.Serialize(settings, JsonOptions.Default));

    // Über eine Zwischendatei: bricht das Schreiben ab (NAS weg, Platte voll), bleibt die alte Sicherung ganz.
    private static void WriteExport(string file, string text)
    {
        if (Jobs.FileReplace.IsReadOnly(file)) throw new UnauthorizedAccessException(Util.L.T("Die Datei ist schreibgeschützt.", "The file is read-only."));
        WriteAtomic(file, text);
    }

    /// <summary>Prüft eine Sicherung (Einstellungen mit mindestens einem Profil) und gibt ihren Text zurück, ohne etwas abzulegen.
    /// Wirft InvalidDataException mit verständlicher Meldung, wenn die Datei keine Einstellungen von Gimbo enthält.</summary>
    public static string ReadBackup(string backup)
    {
        var text = File.ReadAllText(backup);
        AppSettings? s;
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            s = doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(nameof(AppSettings.Profiles), out _)
                ? doc.RootElement.Deserialize<AppSettings>(JsonOptions.Default)
                : null;
        }
        catch (JsonException)
        {
            s = null;
        }
        s?.Normalize();
        if (s is null || s.Profiles.Count == 0)
            throw new InvalidDataException(Util.L.T("Die Datei ist keine Sicherung der Einstellungen von Gimbo.", "The file is not a backup of Gimbo's settings."));
        return text;
    }

    /// <summary>Geprüfte Sicherung (ReadBackup) für den nächsten Start bereitlegen: erst nach der Zustimmung aufrufen.</summary>
    public void StageRestore(string text) => WriteAtomic(PendingRestoreFile, text);

    public void CancelRestore()
    {
        try { File.Delete(PendingRestoreFile); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Beim Start: bereitgelegte Sicherung übernehmen, den bisherigen Stand daneben aufheben.</summary>
    private void ApplyPendingRestore()
    {
        if (!File.Exists(PendingRestoreFile)) return;
        try
        {
            KeepLocalOnRestore();
            if (File.Exists(SettingsFile)) Util.AppUpdate.Retry(() => File.Copy(SettingsFile, BeforeRestoreFile, overwrite: true), 8);
            Jobs.FileReplace.SetReadOnly(SettingsFile, false);
            Util.AppUpdate.Retry(() => File.Move(PendingRestoreFile, SettingsFile, overwrite: true), 8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            // Nicht liegen lassen: sonst ersetzte die alte Sicherung Tage später still alles, was seitdem geändert wurde.
            try { Util.AppUpdate.Retry(() => File.Delete(PendingRestoreFile), 8); } catch { }
            RestoreFailed = ex.Message;
        }
    }

    // Was Programme startet oder Daten verschickt, bleibt beim Stand dieses PCs: eine fremde Sicherung könnte sonst einen
    // Update-Ordner mit automatischem Installieren (ohne Signatur), ein eigenes ffmpeg oder eine Push-Adresse mitbringen.
    private static readonly string[] LocalOnly =
    [
        nameof(AppSettings.AppUpdateFolder), nameof(AppSettings.AutoInstallUpdates), nameof(AppSettings.FfmpegMode), nameof(AppSettings.FfmpegDir),
        nameof(AppSettings.FfmpegUpdateDir), nameof(AppSettings.FfmpegPreviousDir), nameof(AppSettings.PushUrl),
    ];

    private void KeepLocalOnRestore()
    {
        var opt = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
        var backup = "";
        Util.AppUpdate.Retry(() => backup = File.ReadAllText(PendingRestoreFile), 8);
        if (System.Text.Json.Nodes.JsonNode.Parse(backup, documentOptions: opt) is not System.Text.Json.Nodes.JsonObject restored) return;
        // Ist settings.json kaputt, gelten die Werte aus der Sicherungskopie daneben.
        System.Text.Json.Nodes.JsonObject? current = null;
        foreach (var f in new[] { SettingsFile, SettingsFile + ".bak" })
        {
            try
            {
                // Beim Autostart hält ein Virenscanner die Datei oft kurz fest: sonst wäre die bereitgelegte Sicherung verworfen.
                string? text = null;
                if (File.Exists(f)) Util.AppUpdate.Retry(() => text = File.ReadAllText(f), 8);
                if (text is not null) current = System.Text.Json.Nodes.JsonNode.Parse(text, documentOptions: opt) as System.Text.Json.Nodes.JsonObject;
                // Doppelte Schlüssel (von Hand bearbeitet) fallen erst beim Zugriff auf.
                _ = current?.Count;
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { current = null; }
            if (current is not null) break;
        }
        foreach (var key in LocalOnly)
        {
            restored.Remove(key);
            if (current?[key] is { } v) restored[key] = v.DeepClone();
        }
        WriteAtomic(PendingRestoreFile, restored.ToJsonString(JsonOptions.Default));
    }

    public static void ExportProfiles(string file, IEnumerable<Profile> profiles) =>
        WriteExport(file, JsonSerializer.Serialize(profiles.ToList(), JsonOptions.Default));

    /// <summary>Liest Profile aus einer Exportdatei (Liste oder einzelnes Profil) oder einer settings.json. Alles andere ({}, [null], fremdes JSON)
    /// wird mit verständlicher Meldung abgelehnt (InvalidDataException) statt als Profil mit lauter Standardwerten importiert.</summary>
    public static List<Profile> ImportProfiles(string file)
    {
        static InvalidDataException NoProfiles() => new(Util.L.T("Die Datei enthält keine Profile von Gimbo.", "The file contains no Gimbo profiles."));
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException)
        {
            throw new InvalidDataException(Util.L.T("Die Datei ist keine gültige Profil-Datei (kein JSON).", "The file is not a valid profile file (no JSON)."));
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(nameof(AppSettings.Profiles), out var inner) && inner.ValueKind == JsonValueKind.Array)
                root = inner;
            List<JsonElement> items = root.ValueKind switch
            {
                JsonValueKind.Object => [root],
                JsonValueKind.Array => root.EnumerateArray().ToList(),
                _ => throw NoProfiles(),
            };
            if (items.Count == 0) throw NoProfiles();
            var known = JsonOptions.Default.GetTypeInfo(typeof(Profile)).Properties.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            var result = new List<Profile>();
            foreach (var e in items)
            {
                if (e.ValueKind != JsonValueKind.Object || !e.EnumerateObject().Any(p => known.Contains(p.Name))) throw NoProfiles();
                var p = e.Deserialize<Profile>(JsonOptions.Default) ?? throw NoProfiles();
                AppSettings.NormalizeProfile(p);
                result.Add(p);
            }
            return result;
        }
    }

    private static readonly object WriteLock = new();

    private static void WriteAtomic(string path, string content, bool keepBackup = false)
    {
        lock (WriteLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + "." + Environment.ProcessId + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var w = new StreamWriter(fs, new System.Text.UTF8Encoding(false)))
                {
                    w.Write(content);
                    w.Flush();
                    fs.Flush(flushToDisk: true);
                }
                if (keepBackup && File.Exists(path))
                {
                    try
                    {
                        Jobs.FileReplace.SetReadOnly(path + ".bak", false);
                        File.Copy(path, path + ".bak", overwrite: true);
                    }
                    catch { }
                }
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        // Schreibgeschützt (von Hand, Sicherung, Kopie von CD): File.Move könnte sie nie ersetzen.
                        Jobs.FileReplace.SetReadOnly(path, false);
                        File.Move(tmp, path, overwrite: true);
                        return;
                    }
                    catch (Exception ex) when (attempt < MoveAttempts && ex is IOException or UnauthorizedAccessException)
                    {
                        // Liest gerade ein anderer Prozess (zweite Kopie, Virenscanner, Sicherung), ist die Datei nur kurz belegt.
                        Thread.Sleep(40 * attempt);
                    }
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }

    private const int MoveAttempts = 8;

    private static void TryBackup(string path)
    {
        try { File.Copy(path, path + ".defekt", overwrite: true); } catch { }
    }
}
