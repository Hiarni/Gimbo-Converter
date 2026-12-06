using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

/// <summary>Läufe, in denen sich die gerade bearbeitete Datei einzeln überspringen lässt (der Lauf geht mit der nächsten weiter).</summary>
public interface IFileSkip
{
    /// <summary>Bricht nur die Datei auf diesem Platz ab. false: dort läuft gerade keine.</summary>
    bool SkipFile(int slot);
}

/// <summary>Abbruch nur der aktuellen Datei in Läufen, die eine Datei nach der anderen bearbeiten (Prüfen, Nachbessern).
/// Je Datei ein eigenes, mit dem Lauf verknüpftes Abbruchsignal: ein Abbruch des Laufs bricht auch die Datei ab, nicht umgekehrt.</summary>
public sealed class FileSkipper
{
    private readonly object _lock = new();
    private CancellationTokenSource? _cts;

    public CancellationToken Begin(CancellationToken run)
    {
        lock (_lock)
        {
            _cts?.Dispose();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(run);
            return _cts.Token;
        }
    }

    public bool Skip()
    {
        lock (_lock)
        {
            if (_cts is null || _cts.IsCancellationRequested) return false;
            _cts.Cancel();
            return true;
        }
    }

    /// <summary>Datei fertig. true: sie wurde von Hand übersprungen (nicht der ganze Lauf abgebrochen).</summary>
    public bool End(CancellationToken run)
    {
        lock (_lock)
        {
            var skipped = _cts is { IsCancellationRequested: true } && !run.IsCancellationRequested;
            _cts?.Dispose();
            _cts = null;
            return skipped;
        }
    }

    public static FileEnd Skipped() => new(Outcome.Skipped,
        L.T("Von Hand übersprungen, nichts verändert.", "Skipped by hand, nothing changed."));
}
