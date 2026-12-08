using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

/// <summary>Läufe, in denen sich die gerade bearbeitete Datei einzeln überspringen lässt (der Lauf geht mit der nächsten weiter).</summary>
public interface IFileSkip
{
    /// <summary>
    /// Bricht nur die Datei auf diesem Platz ab, und nur, wenn dort noch die Datei mit dieser Nummer (<see cref="FileStart.Number"/>)
    /// läuft: zwischen Klick und Rückfrage kann schon die nächste nachgerückt sein. false: dort läuft gerade keine oder eine andere.
    /// </summary>
    bool SkipFile(int slot, int number);
}

/// <summary>Abbruch nur der aktuellen Datei in Läufen, die eine Datei nach der anderen bearbeiten (Prüfen, Nachbessern).
/// Je Datei ein eigenes, mit dem Lauf verknüpftes Abbruchsignal: ein Abbruch des Laufs bricht auch die Datei ab, nicht umgekehrt.</summary>
public sealed class FileSkipper
{
    private readonly object _lock = new();
    private CancellationTokenSource? _cts;
    private int _number;
    private bool _committed;

    public CancellationToken Begin(CancellationToken run, int number)
    {
        lock (_lock)
        {
            _cts?.Dispose();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(run);
            _number = number;
            _committed = false;
            return _cts.Token;
        }
    }

    public bool Skip(int number)
    {
        lock (_lock)
        {
            if (_cts is null || _cts.IsCancellationRequested || _committed || number != _number) return false;
            // Gilt sofort (IsCancellationRequested), die Fortsetzungen laufen aber im Hintergrund statt im Lock und auf dem UI-Thread.
            _ = _cts.CancelAsync();
            return true;
        }
    }

    /// <summary>
    /// Ab hier verändert die Datei etwas (verschieben, ersetzen, Prüfbericht): Überspringen geht nicht mehr, das Ergebnis zählt.
    /// false: sie wurde schon übersprungen, dann nichts mehr verändern.
    /// </summary>
    public bool Commit()
    {
        lock (_lock)
        {
            if (_cts is { IsCancellationRequested: true }) return false;
            _committed = true;
            return true;
        }
    }

    /// <summary>Datei fertig. true: sie wurde von Hand übersprungen (nicht der ganze Lauf abgebrochen).</summary>
    public bool End(CancellationToken run)
    {
        lock (_lock)
        {
            var skipped = !_committed && _cts is { IsCancellationRequested: true } && !run.IsCancellationRequested;
            _cts?.Dispose();
            _cts = null;
            _committed = false;
            return skipped;
        }
    }

    public static FileEnd Skipped() => new(Outcome.Skipped,
        L.T("Von Hand übersprungen, nichts verändert.", "Skipped by hand, nothing changed."));
}
