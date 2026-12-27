namespace FilmKonverter.App.Services;

public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\GimboKonverter.Instanz";
    private const string EventName = @"Local\GimboKonverter.Anzeigen";
    private const string ShownName = @"Local\GimboKonverter.Angezeigt";

    private readonly Mutex? _mutex;
    private readonly EventWaitHandle? _event;
    private readonly EventWaitHandle? _shown;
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
            _shown = new EventWaitHandle(false, EventResetMode.ManualReset, ShownName);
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

    /// <summary>Die laufende Instanz hat ihr Fenster gezeigt.</summary>
    public void ConfirmShown()
    {
        try { _shown?.Set(); } catch { }
    }

    /// <summary>Holt das Fenster der laufenden Instanz nach vorne (false). Beendet sie sich gerade, wartet dieser Start und übernimmt (true), sonst verpuffte er ohne Fenster.</summary>
    public bool ShowFirstOrTakeOver(TimeSpan wait)
    {
        if (_mutex is null || _shown is null) { SignalFirst(); return false; }
        try
        {
            _shown.Reset();
            SignalFirst();
            _owner = WaitHandle.WaitAny([_shown, _mutex], wait) == 1;
        }
        catch (AbandonedMutexException) { _owner = true; }
        catch { return false; }
        return _owner;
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
        _shown?.Dispose();
        if (_owner)
        {
            try { _mutex?.ReleaseMutex(); } catch { }
        }
        _mutex?.Dispose();
    }
}
