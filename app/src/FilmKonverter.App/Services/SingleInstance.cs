namespace FilmKonverter.App.Services;

public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\GimboKonverter.Instanz";
    private const string EventName = @"Local\GimboKonverter.Anzeigen";

    private readonly Mutex? _mutex;
    private readonly EventWaitHandle? _event;
    private bool _owner;
    private RegisteredWaitHandle? _wait;

    public SingleInstance(TimeSpan wait = default)
    {
        try
        {
            _mutex = new Mutex(false, MutexName);
            try
            {
                _owner = _mutex.WaitOne(wait);
            }
            catch (AbandonedMutexException)
            {
                _owner = true;
            }
        }
        catch (UnauthorizedAccessException)
        {
            // Eine Instanz mit Adminrechten hält den Mutex, eine normale darf ihn nicht einmal öffnen: gilt als „läuft schon“.
            _mutex = null;
            _owner = false;
            OtherIsElevated = true;
        }
        try
        {
            _event = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        }
        catch (UnauthorizedAccessException)
        {
            _event = null;
            if (!_owner) OtherIsElevated = true;
        }
    }

    public bool IsFirst => _owner;

    /// <summary>Die laufende Instanz hat Administratorrechte: sie lässt sich von hier aus nicht nach vorne holen.</summary>
    public bool OtherIsElevated { get; }

    public void SignalFirst()
    {
        try { _event?.Set(); } catch { }
    }

    /// <summary>Wartet, bis die laufende Instanz den Auftrag abgeholt hat (false) oder sich beendet (true, diese übernimmt), sonst ginge ein Rechtsklick-Auftrag beim Beenden verloren.</summary>
    public bool TakeOverIfFreed(string requestFile, TimeSpan wait)
    {
        if (_mutex is null) return false;
        var until = DateTime.UtcNow + wait;
        while (DateTime.UtcNow < until && File.Exists(requestFile))
        {
            try { _owner = _mutex.WaitOne(250); }
            catch (AbandonedMutexException) { _owner = true; }
            catch { return false; }
            if (_owner) return true;
        }
        return false;
    }

    public void OnShowRequested(Action action)
    {
        if (_event is null) return;
        _wait = ThreadPool.RegisterWaitForSingleObject(_event, (_, _) => action(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _event?.Dispose();
        if (_owner)
        {
            try { _mutex?.ReleaseMutex(); } catch { }
        }
        _mutex?.Dispose();
    }
}
