using System.Text;
using System.Text.RegularExpressions;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Library;

// Owned: die Sperre gehoert nachweislich noch diesem Aufruf. Lost: nachweislich weg oder einem anderen uebergeben.
// Unknown: nicht pruefbar (Ziel gerade nicht erreichbar, Lesefehler) - das ist kein Beleg fuer einen anderen PC.
public enum LockState { Owned, Lost, Unknown }

public sealed class FileLock : IDisposable
{
    private static readonly TimeSpan Heartbeat = TimeSpan.FromMinutes(10);
    private static readonly UTF8Encoding Utf8 = new(false);

    public string Folder { get; }
    private readonly string _token;
    private readonly string _purpose;
    private readonly Timer _timer;
    private volatile bool _released;
    private int _beating;

    private FileLock(string folder, string token, string purpose)
    {
        Folder = folder;
        _token = token;
        _purpose = purpose;
        _timer = new Timer(_ => Beat(), null, Heartbeat, Heartbeat);
    }

    public static string ComputerName => Environment.MachineName;

    // Eindeutig je Installation: gleiche Rechnernamen (15 Zeichen, geklonte PCs) gelten so nicht als derselbe PC.
    private static string? _machineId;

    public static string MachineId
    {
        get => _machineId ??= LoadMachineId();
        set => _machineId = value;
    }

    // Nur fuer Tests: verstellte PC-Uhr nachstellen.
    public static Func<DateTime> LocalUtcNow { get; set; } = () => DateTime.UtcNow;

    private static readonly TimeSpan StillOwnedRetry = TimeSpan.FromMilliseconds(200);

    private static readonly TimeSpan HeartbeatStale = TimeSpan.FromHours(1);

    private static string InfoFile(string folder) => Path.Combine(folder, "info.txt");

    private static string? ReadShared(string file) => ReadShared(file, out _);

    private static string? ReadShared(string file, out bool missing) => ReadShared(file, out missing, out _);

    // Austauschbar, damit Tests einen Netzfehler nachstellen können.
    private static Func<string, Stream> OpenShared = f => new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    // busy: Datei ist da, aber gerade geöffnet oder gesperrt (Virenscanner), im Unterschied zu einem Netzfehler.
    private static string? ReadShared(string file, out bool missing, out bool busy)
    {
        missing = busy = false;
        try
        {
            using var fs = OpenShared(file);
            using var r = new StreamReader(fs);
            return r.ReadToEnd();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            missing = true;
            return null;
        }
        catch (Exception ex)
        {
            busy = Jobs.FileReplace.IsInUse(ex);
            return null;
        }
    }

    public bool StillOwned() => Check() == LockState.Owned;

    public LockState Check()
    {
        if (_released) return LockState.Lost;
        var text = ReadShared(InfoFile(Folder), out var missing, out var busy);
        // Leerer Text: ein Lesen genau zwischen zwei Schreibschritten (aeltere Versionen kuerzen erst, dann schreiben sie).
        // Einmal kurz warten und nochmal lesen, bevor die Sperre als verloren gilt. Ebenso nach einem Lesefehler: der erste
        // Zugriff nach dem Standby scheitert oft, und die Sperre kann inzwischen einem anderen PC gehoeren.
        if ((text is { Length: 0 } || text is null && !missing) && !_released)
        {
            Thread.Sleep(StillOwnedRetry);
            text = ReadShared(InfoFile(Folder), out missing, out busy);
        }
        if (text is not null) return text.Contains(_token, StringComparison.Ordinal) ? LockState.Owned : LockState.Lost;
        // Nicht lesbar: nur bei Freigabeverletzung (Virenscanner) und sichtbarem Sperrordner gilt sie als gehalten;
        // bei einem Netzfehler ist sie offen, nicht verloren.
        if (!missing) return busy && Directory.Exists(Folder) ? LockState.Owned : LockState.Unknown;
        // info.txt fehlt: nur verloren, wenn der Ordner darueber erreichbar ist. Ist das ganze Ziel weg (NAS, WLAN,
        // Laufwerk getrennt), meldet Windows ebenfalls "nicht gefunden".
        return ParentReachable(Folder) ? LockState.Lost : LockState.Unknown;
    }

    private static bool ParentReachable(string folder)
    {
        try
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(folder).TrimEnd('\\', '/'));
            return !string.IsNullOrEmpty(parent) && Directory.Exists(parent);
        }
        catch
        {
            return false;
        }
    }

    private void Beat()
    {
        if (_released) return;
        if (Interlocked.Exchange(ref _beating, 1) == 1) return;
        try
        {
            BeatCore();
        }
        finally
        {
            Volatile.Write(ref _beating, 0);
        }
    }

    private void BeatCore()
    {
        if (_released) return;
        try
        {
            // Lesen, pruefen und schreiben ueber dieselbe offene Datei: solange sie offen ist, kann kein anderer PC
            // den Sperrordner wegschieben, und ein alter Token landet nie in der Sperre eines neuen Besitzers.
            using var fs = new FileStream(InfoFile(Folder), FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            string text;
            using (var r = new StreamReader(fs, Utf8, false, 1024, leaveOpen: true)) text = r.ReadToEnd();
            if (!text.Contains(_token, StringComparison.Ordinal)) { _timer.Change(Timeout.Infinite, Timeout.Infinite); return; }
            if (_released) return;
            var bytes = Utf8.GetBytes(InfoText(_token, _purpose));
            // Erst ueberschreiben, dann auf die neue Laenge kuerzen: so steht zu jedem Zeitpunkt ein Text mit dem Token in der
            // Datei (zwei getrennte SMB-Schritte; erst kuerzen liesse dazwischen eine leere Datei sehen).
            fs.Position = 0;
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush();
            if (fs.Length != bytes.Length) fs.SetLength(bytes.Length);
        }
        catch
        {
        }
    }

    private static readonly string ProcessTag = MakeProcessTag();

    private static string MakeProcessTag()
    {
        try
        {
            using var me = System.Diagnostics.Process.GetCurrentProcess();
            return $"pid={me.Id}:{me.StartTime.ToUniversalTime().Ticks}";
        }
        catch
        {
            return $"pid={Environment.ProcessId}:0";
        }
    }

    private static string LoadMachineId()
    {
        string? stored = null;
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Settings.SettingsStore.FolderName);
            var file = Path.Combine(dir, "maschine-id.txt");
            stored = ReadShared(file)?.Trim();
            if (stored is not { Length: >= 16 })
            {
                stored = Guid.NewGuid().ToString("N");
                try
                {
                    Directory.CreateDirectory(dir);
                    using var fs = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    fs.Write(Utf8.GetBytes(stored));
                }
                catch (IOException) when (ReadShared(file)?.Trim() is { Length: >= 16 } other)
                {
                    stored = other;
                }
            }
        }
        catch
        {
            stored ??= Guid.NewGuid().ToString("N");
        }
        var machine = "";
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var hive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
                using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                machine = key?.GetValue("MachineGuid") as string ?? "";
            }
            catch { }
        }
        var hash = System.Security.Cryptography.SHA256.HashData(Utf8.GetBytes(stored + "|" + machine));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    private static readonly Regex MachineIdRx = new(@"(?:^|\s)mid=(?<m>[0-9A-Za-z]+)", RegexOptions.Compiled);

    // Derselbe PC nur, wenn Kennung UND Rechnername passen: geklonte PCs (ohne sysprep) teilen MachineGuid und maschine-id.txt,
    // ihre fremde PID waere hier nicht zu finden. Ohne Kennung (Sperren aelterer Versionen) gilt nur die Zeitregel.
    private static bool SamePc(string infoText, string owner)
    {
        if (owner.Length == 0 || !owner.Equals(ComputerName, StringComparison.OrdinalIgnoreCase)) return false;
        var m = MachineIdRx.Match(infoText);
        return m.Success && m.Groups["m"].Value.Equals(MachineId, StringComparison.OrdinalIgnoreCase);
    }

    private static bool SameName(string owner) => owner.Length > 0 && owner.Equals(ComputerName, StringComparison.OrdinalIgnoreCase);

    private static bool OwnerProcessAlive(string infoText)
    {
        var m = Regex.Match(infoText, @"pid=(?<pid>\d+):(?<t>\d+)");
        if (!m.Success) return false;
        System.Diagnostics.Process p;
        try { p = System.Diagnostics.Process.GetProcessById(int.Parse(m.Groups["pid"].Value)); }
        catch { return false; }
        using (p)
        {
            try
            {
                var t = long.Parse(m.Groups["t"].Value);
                return t == 0 || p.StartTime.ToUniversalTime().Ticks == t;
            }
            catch
            {
                return true;
            }
        }
    }

    public static FileLock? TryAcquire(string lockFolder, int staleHours, out string owner, string purpose = "")
    {
        var key = Key(lockFolder);
        var token = "#" + Guid.NewGuid().ToString("N")[..10];
        bool reserved;
        // Held nur zum Reservieren des Schluessels sperren: die Ein-/Ausgabe auf dem NAS (Ordner anlegen, verschieben, warten)
        // laeuft ausserhalb, sonst blockiert ein haengendes SMB alle Sperren dieses Prozesses.
        // Den Token vorab als lebend eintragen: eine andere Schreibweise desselben Ordners (Z:\ oder \\nas\) sieht die
        // frisch geschriebene info.txt so nie als verwaiste Sperre dieses Prozesses.
        lock (Held)
        {
            reserved = Held.Add(key);
            if (reserved) LiveTokens.Add(token);
        }
        if (!reserved)
        {
            owner = ReadOwner(lockFolder) is { Length: > 0 } o ? o : ComputerName;
            return null;
        }
        FileLock? l = null;
        try
        {
            l = TryAcquireCore(lockFolder, staleHours, out owner, purpose, token);
            return l;
        }
        finally
        {
            if (l is null)
                lock (Held)
                {
                    Held.Remove(key);
                    LiveTokens.Remove(token);
                }
        }
    }

    private static readonly HashSet<string> Held = new(StringComparer.OrdinalIgnoreCase);

    // Tokens aller lebenden Sperren dieses Prozesses, unabhaengig von der Schreibweise des Pfads (Z:\ oder \\nas\).
    private static readonly HashSet<string> LiveTokens = new(StringComparer.Ordinal);

    private static bool HeldByThisProcess(string infoText)
    {
        lock (Held) return LiveTokens.Any(t => infoText.Contains(t, StringComparison.Ordinal));
    }

    private static string Key(string folder)
    {
        try { return Path.GetFullPath(folder).TrimEnd('\\', '/'); }
        catch { return folder; }
    }

    private static readonly HashSet<string> ShellLitter = new(StringComparer.OrdinalIgnoreCase) { ".DS_Store", "Thumbs.db", "desktop.ini" };

    private static FileLock? TryAcquireCore(string lockFolder, int staleHours, out string owner, string purpose, string token)
    {
        owner = "";
        if (Native.TryCreateDirectoryExclusive(lockFolder)) return Take(lockFolder, purpose, token, out owner);

        // info.txt genau einmal lesen und Prüfung wie Vergleich darauf stützen: nach der langsamen Prüfung gelesen, könnte es schon
        // die frische Sperre eines anderen PCs sein, und dessen lebende Sperre würde verschoben und gelöscht.
        var seen = ReadShared(InfoFile(lockFolder)) ?? "";
        owner = OwnerOf(seen);
        if (IsStale(lockFolder, owner, staleHours, seen))
        {
            // Sehr lange Namen gekürzt: mit dem Anhang passte der Name auf vielen NAS nicht mehr, und die Sperre ließe sich nie übernehmen.
            var aside = Path.Combine(Path.GetDirectoryName(lockFolder)!, MarkList.NameFor(Path.GetFileNameWithoutExtension(lockFolder)) + Path.GetExtension(lockFolder) + ".alt-");
            var grave = aside + Guid.NewGuid().ToString("N")[..8];
            var movedAway = false;
            try
            {
                Directory.Move(lockFolder, grave);
                movedAway = true;
                var moved = ReadShared(InfoFile(grave)) ?? "";
                // Fremdes, das Finder oder Explorer anlegen (.DS_Store, Thumbs.db), macht daraus keinen fremden Ordner.
                var isLock = Directory.GetDirectories(grave).All(d => Path.GetFileName(d).Equals("@eaDir", StringComparison.OrdinalIgnoreCase))
                             && Directory.GetFiles(grave).All(f => Path.GetFileName(f) is var n
                                 && (n.Equals("info.txt", StringComparison.OrdinalIgnoreCase) || ShellLitter.Contains(n) || n.StartsWith("._", StringComparison.Ordinal)));
                if (moved != seen || !isLock)
                {
                    if (!Directory.Exists(lockFolder)) Directory.Move(grave, lockFolder);
                    owner = ReadOwner(lockFolder);
                    if (owner.Length == 0) owner = L.T("anderem PC", "another PC");
                    return null;
                }
                try { Directory.Delete(grave, recursive: true); } catch { }
                // Früher übernommene, deren Löschen scheiterte: sonst blieben sie für immer im Medienordner.
                try
                {
                    foreach (var old in Directory.EnumerateDirectories(Path.GetDirectoryName(lockFolder)!, Path.GetFileName(aside) + "*"))
                        if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(old) > TimeSpan.FromDays(1)) try { Directory.Delete(old, recursive: true); } catch { }
                }
                catch { }
            }
            catch
            {
                // Verschoben, aber nicht geprüft: das kann die lebende Sperre eines gerade aufgewachten PCs sein. Zurücklegen, nicht übernehmen.
                if (movedAway && Directory.Exists(grave))
                {
                    try { if (!Directory.Exists(lockFolder)) Directory.Move(grave, lockFolder); } catch { }
                    owner = L.T("anderem PC", "another PC");
                    return null;
                }
            }
            if (Native.TryCreateDirectoryExclusive(lockFolder)) return Take(lockFolder, purpose, token, out owner);
            owner = ReadOwner(lockFolder);
        }
        if (owner.Length == 0) owner = L.T("anderem PC", "another PC");
        return null;
    }

    private static FileLock? Take(string folder, string purpose, string token, out string owner)
    {
        owner = "";
        var bytes = Utf8.GetBytes(InfoText(token, purpose));
        var info = InfoFile(folder);
        for (var i = 0; ; i++)
        {
            FileStream fs;
            try
            {
                // CreateNew: hat ein alter Besitzer (aeltere Version) inzwischen seine info.txt hineingeschrieben, gehoert die Sperre ihm.
                fs = new FileStream(info, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            }
            catch (IOException) when (File.Exists(info))
            {
                // Den Ordner hat dieser Aufruf exklusiv angelegt; eine leere info.txt darin heißt: das NAS hat CreateNew ausgefuehrt,
                // nur die Antwort ging verloren. Uebernehmen statt den Ordner eine Stunde blockierend liegen zu lassen.
                if (TakeOwnEmpty(folder, bytes, token, purpose) is { } mine) return mine;
                owner = ReadOwner(folder) is { Length: > 0 } o ? o : L.T("anderem PC", "another PC");
                return null;
            }
            catch when (i < 2)
            {
                Thread.Sleep(200);
                continue;
            }
            catch
            {
                try { Directory.Delete(folder); } catch { }
                throw;
            }
            try
            {
                using (fs) fs.Write(bytes, 0, bytes.Length);
                return new FileLock(folder, token, purpose);
            }
            catch
            {
                try { Directory.Delete(folder, recursive: true); } catch { }
                throw;
            }
        }
    }

    private static FileLock? TakeOwnEmpty(string folder, byte[] bytes, string token, string purpose)
    {
        var info = InfoFile(folder);
        if (ReadShared(info) is not { } first || first.Trim().Length > 0) return null;
        try
        {
            // Eine aeltere Version koennte gerade selbst hineinschreiben: kurz warten, dann nur eine weiterhin leere Datei nehmen.
            Thread.Sleep(StillOwnedRetry);
            using var fs = new FileStream(info, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            if (fs.Length > 0)
            {
                string text;
                using (var r = new StreamReader(fs, Utf8, false, 1024, leaveOpen: true)) text = r.ReadToEnd();
                if (text.Trim().Length > 0) return null;
            }
            fs.Position = 0;
            fs.Write(bytes, 0, bytes.Length);
            fs.SetLength(bytes.Length);
        }
        catch
        {
            return null;
        }
        return new FileLock(folder, token, purpose);
    }

    private static string InfoText(string token, string purpose) =>
        $"{ComputerName} {DateTime.Now:yyyy-MM-dd HH:mm}" + (purpose.Length > 0 ? " " + purpose : "") + " " + token + " " + ProcessTag + " mid=" + MachineId;

    public static string ReadOwner(string folder) => OwnerOf(ReadShared(InfoFile(folder)));

    private static string OwnerOf(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var first = text.Split('\n').FirstOrDefault() ?? "";
        return first.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
    }

    private static DateTime LastSignUtc(string folder)
    {
        var t = Directory.GetCreationTimeUtc(folder);
        // Ohne File.Exists: das meldet auch bei einem kurzen SMB-Aussetzer „fehlt“, dann zählte nur die Erstellzeit, und eine
        // stundenlang laufende Kodierung sähe verwaist aus. Fehlt die Datei wirklich, liefert dies 1601; ein Netzfehler wirft,
        // und IsStale meldet „nicht verwaist“.
        var w = File.GetLastWriteTimeUtc(InfoFile(folder));
        if (w > t) t = w;
        return t;
    }

    // Die Zeitstempel der Sperre setzt der Server (NAS). Statt der PC-Uhr zaehlt dann dessen Uhr: eine frisch angelegte
    // Probedatei neben der Sperre zeigt in ihrer Erstellzeit das "Jetzt" des Servers.
    private static DateTime? ServerUtcNow(string folder)
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(folder).TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(dir)) return null;
            var probe = Path.Combine(dir, ".gimbo-uhr-" + Guid.NewGuid().ToString("N")[..8] + ".tmp");
            using var fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
            var t = File.GetCreationTimeUtc(fs.SafeFileHandle);
            return t.Year < 2000 ? null : t;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsStale(string folder, string owner, int staleHours, string info)
    {
        // Nachweislich dieser Prozess (PID und Startzeit stimmen, gleicher Rechnername): auch ohne Kennung entscheidet,
        // ob er die Sperre noch haelt.
        if (SameName(owner) && info.Contains(ProcessTag, StringComparison.Ordinal)) return !HeldByThisProcess(info);
        // Eine fremde PID nur bei passender Kennung lokal nachsehen, sonst koennte sie zu einem anderen PC gehoeren.
        if (SamePc(info, owner) && !OwnerProcessAlive(info)) return true;
        try
        {
            TimeSpan? limit = info.Contains("pid=", StringComparison.Ordinal) || info.Length == 0 ? HeartbeatStale : null;
            if (staleHours > 0 && (limit is null || TimeSpan.FromHours(staleHours) < limit)) limit = TimeSpan.FromHours(staleHours);
            if (limit is null) return false;
            var last = LastSignUtc(folder);
            var silent = LocalUtcNow() - last;
            if (silent >= TimeSpan.Zero && silent < limit.Value) return false;
            // Sieht nach verwaist aus oder liegt in der Zukunft: gegen die Uhr des Servers pruefen, damit eine falsch
            // gehende PC-Uhr keine lebende Sperre uebernimmt. Server-Zeit unbekannt: nicht verwaist, der naechste Versuch prueft neu.
            if (ServerUtcNow(folder) is not { } server) return false;
            silent = server - last;
            return silent >= limit.Value;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_released) return;
        _released = true;
        // Ohne WaitHandle: haengt ein Herzschlag laenger an SMB, wuerde die Laufzeit ein schon freigegebenes Ereignis
        // signalisieren (ObjectDisposedException im Threadpool beendet den Prozess). Beat prueft _released selbst.
        _timer.Dispose();
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (Volatile.Read(ref _beating) == 1 && DateTime.UtcNow < until) Thread.Sleep(20);
        var infoGone = false;
        try
        {
            // Ziel nicht erreichbar: nicht still aufgeben (die Sperre laege sonst bis zur Stundenregel fuer alle PCs da),
            // sondern das Loeschen nachholen, sobald es wieder geht.
            if (!TryRelease(Folder, _token, ref infoGone)) AddPending(Folder, _token, infoGone);
        }
        catch
        {
            AddPending(Folder, _token, infoGone);
        }
        finally
        {
            lock (Held)
            {
                Held.Remove(Key(Folder));
                LiveTokens.Remove(_token);
            }
        }
    }

    // true: erledigt (geloescht, schon weg oder inzwischen fremd). false: nicht pruefbar oder nicht loeschbar, spaeter erneut.
    // infoGone: die eigene info.txt ist schon geloescht, nur der Ordner blieb liegen. Ohne diesen Merker saehe er wie ein fremder aus.
    private static bool TryRelease(string folder, string token, ref bool infoGone)
    {
        string? text = null;
        var missing = false;
        for (var i = 0; i < 3; i++)
        {
            text = ReadShared(InfoFile(folder), out missing);
            if (text is not null || missing) break;
            Thread.Sleep(200);
        }
        if (text is null)
        {
            if (!missing || !ParentReachable(folder)) return false;
            if (infoGone) { try { DeleteEmptied(folder); } catch { } }
            return !infoGone || !Directory.Exists(folder);
        }
        if (!text.Contains(token, StringComparison.Ordinal)) return true;
        for (var i = 0; ; i++)
        {
            try
            {
                // Kennung auf der offenen Datei prüfen und so löschen: solange sie offen ist, kann niemand die Sperre übernehmen
                // (Ordner verschieben). Den Ordner danach nicht rekursiv: hat ihn inzwischen ein anderer neu belegt, bleibt seine Sperre.
                var info = InfoFile(folder);
                if (File.Exists(info))
                    using (var fs = new FileStream(info, FileMode.Open, FileAccess.Read, FileShare.Delete))
                    {
                        if (!new StreamReader(fs).ReadToEnd().Contains(token, StringComparison.Ordinal)) return true;
                        File.Delete(info);
                        infoGone = true;
                    }
                if (infoGone) DeleteEmptied(folder);
                else Directory.Delete(folder);
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return ParentReachable(folder);
            }
            catch when (i < 3)
            {
                Thread.Sleep(200);
            }
            catch
            {
                return !Directory.Exists(folder) && ParentReachable(folder);
            }
        }
    }

    private static void DeleteEmptied(string folder)
    {
        try { Directory.Delete(folder); }
        // Fremdes im Ordner (.DS_Store, Thumbs.db …): sonst bliebe eine Sperre ohne info.txt, die niemand mehr übernimmt.
        // Sicher: eine neue Sperre entsteht erst, wenn der Ordner weg ist, und schreibt zuerst ihre info.txt.
        catch (IOException) when (!File.Exists(InfoFile(folder))) { Directory.Delete(folder, recursive: true); }
    }

    // Freigaben, die wegen eines Aussetzers nachgeholt werden.

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Folder, bool InfoGone)> Pending = new(StringComparer.Ordinal);
    private static Timer? _pendingTimer;
    private static int _pendingBusy;

    public static TimeSpan PendingRetryInterval { get; set; } = TimeSpan.FromSeconds(30);

    public static int PendingReleaseCount => Pending.Count;

    private static void AddPending(string folder, string token, bool infoGone)
    {
        Pending[token] = (folder, infoGone);
        lock (Pending)
        {
            _pendingTimer ??= new Timer(_ => RetryPendingReleases(), null, PendingRetryInterval, PendingRetryInterval);
        }
    }

    // Holt liegen gebliebene Freigaben nach (im Takt und am Laufende). Nie gleichzeitig zweimal. Eine eigene liegen
    // gebliebene Sperre haelt diesen Prozess ohnehin nicht auf: IsStale erkennt sie als nicht mehr gehalten.
    public static void RetryPendingReleases()
    {
        if (Pending.IsEmpty || Interlocked.Exchange(ref _pendingBusy, 1) == 1) return;
        try
        {
            foreach (var (token, (folder, gone)) in Pending.ToArray())
            {
                bool done;
                var infoGone = gone;
                try { done = TryRelease(folder, token, ref infoGone); }
                catch { done = false; }
                if (done) Pending.TryRemove(token, out _);
                else Pending[token] = (folder, infoGone);
            }
            if (Pending.IsEmpty)
                lock (Pending)
                {
                    if (Pending.IsEmpty)
                    {
                        _pendingTimer?.Dispose();
                        _pendingTimer = null;
                    }
                }
        }
        finally
        {
            Volatile.Write(ref _pendingBusy, 0);
        }
    }
}
