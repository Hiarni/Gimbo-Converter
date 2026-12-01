namespace FilmKonverter.Core.Util;

// Erreichbarkeit von Ordnern (NAS, Netzlaufwerk) mit Zeitlimit: Directory.Exists hängt auf einer weggefallenen
// SMB-Freigabe sonst bis zu einer Minute.
public static class NetPath
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    // Proben auf eigenem Thread statt im Threadpool: ist der Pool ausgelastet, startete die Probe sonst erst nach dem
    // Zeitlimit, und ein erreichbarer Ordner galt als weg.
    public static Task<T> OnOwnThread<T>(Func<T> probe) =>
        Task.Factory.StartNew(probe, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public static async Task<bool> DirReachableAsync(string? path, TimeSpan timeout, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var t = OnOwnThread(() => Directory.Exists(path));
        try
        {
            var done = await Task.WhenAny(t, Task.Delay(timeout, ct)).ConfigureAwait(false);
            // WhenAny liefert bei Abbruch die abgebrochene Warteaufgabe, ohne zu werfen: sonst hieße Abbruch "nicht erreichbar".
            ct.ThrowIfCancellationRequested();
            return done == t && await t.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    public static bool DirReachable(string? path, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var t = OnOwnThread(() => Directory.Exists(path));
        try { return t.Wait(timeout) && t.Result; }
        catch { return false; }
    }

    public static bool FileReachable(string? path, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var t = OnOwnThread(() => File.Exists(path));
        try { return t.Wait(timeout) && t.Result; }
        catch { return false; }
    }

    // Win32-Fehler, die auf ein weggefallenes Netz oder Laufwerk deuten (nicht auf die Datei selbst).
    private static readonly HashSet<int> NetworkCodes =
    [
        21,   // ERROR_NOT_READY
        51,   // ERROR_REM_NOT_LIST
        53,   // ERROR_BAD_NETPATH
        54,   // ERROR_NETWORK_BUSY
        55,   // ERROR_DEV_NOT_EXIST
        59,   // ERROR_UNEXP_NET_ERR
        64,   // ERROR_NETNAME_DELETED
        67,   // ERROR_BAD_NET_NAME
        121,  // ERROR_SEM_TIMEOUT
        1167, // ERROR_DEVICE_NOT_CONNECTED
        1222, // ERROR_NO_NETWORK
        1231, // ERROR_NETWORK_UNREACHABLE
        1232, // ERROR_HOST_UNREACHABLE
        1236, // ERROR_CONNECTION_ABORTED
        2250, // ERROR_NOT_CONNECTED
    ];

    public static bool IsNetworkError(Exception? ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is IOException io && (io.HResult & 0xFFFF0000) == 0x80070000 && NetworkCodes.Contains(io.HResult & 0xFFFF)) return true;
            if (e is System.ComponentModel.Win32Exception w && NetworkCodes.Contains(w.NativeErrorCode)) return true;
        }
        return false;
    }
}
