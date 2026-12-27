using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

// Ersetzt eine Datei durch das fertige Ergebnis. Hält ein Player, Medienserver oder Virenscanner die alte Datei gerade offen,
// scheitert das oft nur für Sekunden: dann einige Male mit Pause erneut versuchen, statt das Ergebnis gleich zu verwerfen.
public static class FileReplace
{
    public const int Attempts = 5;

    /// <summary>Größe und Änderungszeit: gleich heißt „dieselbe Fassung“. -1 = fehlt, -2 = nicht lesbar.</summary>
    public static (long Bytes, DateTime WrittenUtc) Stamp(string file)
    {
        try { var fi = new FileInfo(file); return fi.Exists ? (fi.Length, fi.LastWriteTimeUtc) : (-1, default); }
        catch { return (-2, default); }
    }

    /// <summary>Hilfs- und Restdateien entfernen; scheitert das, bleibt die Datei eben liegen.</summary>
    public static void TryDelete(string file)
    {
        try { if (File.Exists(file)) File.Delete(file); } catch { }
    }

    public static string OnlyIn(string temp) => L.T($" Das Original fehlt, das Ergebnis liegt in {temp}.", $" The original is missing, the result is in {temp}.");

    // Der Temp-Name ist für alle PCs gleich: nach einer Sperrübernahme gehört die Datei dem anderen PC.
    public static void TryDeleteOwned(Library.FileLock? lk, string temp)
    {
        if (lk is null || lk.StillOwned()) TryDelete(temp);
    }

    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(2);

    // keepReadOnly: Schreibschutz kurz entfernen und an der neuen Datei wieder setzen; sonst sofort ReadOnlyFileException statt fünfmal warten.
    /// <param name="unchanged">Vor jedem weiteren Versuch: ist das Ziel noch die Fassung von vorher? Sonst (ein anderes Programm
    /// hat es inzwischen neu geschrieben) wird abgebrochen, statt die neue Fassung zu überschreiben.</param>
    public static async Task MoveAsync(string from, string to, TimeSpan delay, CancellationToken ct, bool keepReadOnly = false, Func<bool>? unchanged = null)
    {
        var readOnly = IsReadOnly(to);
        if (readOnly && !keepReadOnly) throw new ReadOnlyFileException(to);
        if (readOnly) SetReadOnly(to, false);
        var moved = false;
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(from, to, overwrite: true);
                    moved = true;
                    return;
                }
                catch (Exception ex) when (attempt < Attempts && IsInUse(ex))
                {
                    await Task.Delay(delay, ct).ConfigureAwait(false);
                    if (unchanged is not null && !unchanged())
                        throw new IOException(L.T("Die Datei wurde während des Ersetzens von außen geändert. Ergebnis verworfen, die neue Fassung bleibt.",
                                                  "The file was changed from outside while replacing. Result discarded, the new version stays."));
                }
            }
        }
        finally
        {
            // Nach dem Ersetzen gilt der Schutz für die neue Datei, nach einem Fehlschlag weiter für die alte.
            if (readOnly && (moved || File.Exists(to))) SetReadOnly(to, true);
        }
    }

    // Zugriff verweigert, Freigabe- oder Sperrverletzung: die Datei ist gerade geöffnet, nicht kaputt.
    // Ein schreibgeschütztes Ziel ist nicht "gerade geöffnet": das meldet ReadOnlyFileException.
    public static bool IsInUse(Exception ex) =>
        ex is not ReadOnlyFileException && (ex is UnauthorizedAccessException || (ex is IOException io && (io.HResult & 0xFFFF) is 5 or 32 or 33));

    // Freigabe- oder Sperrverletzung (Windows-Fehler 32/33): wirklich von jemandem geöffnet, nicht bloß fehlende Rechte.
    public static bool IsLocked(Exception ex) => ex is IOException io && (io.HResult & 0xFFFF) is 32 or 33;

    // Ersetzen meldet auch bei einer geöffneten Zieldatei nur „Zugriff verweigert“ (Fehler 5). Ob sie wirklich jemand offen hält,
    // zeigt erst der Versuch, sie exklusiv zu öffnen; fehlen nur die Rechte, scheitert der mit „Zugriff verweigert“.
    public static bool HeldOpen(string file)
    {
        try
        {
            using var _ = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (Exception ex)
        {
            return IsLocked(ex);
        }
    }

    public static bool IsReadOnly(string file)
    {
        try
        {
            var fi = new FileInfo(file);
            return fi.Exists && (fi.Attributes & FileAttributes.ReadOnly) != 0;
        }
        catch
        {
            return false;
        }
    }

    public static void SetReadOnly(string file, bool on)
    {
        try
        {
            var a = File.GetAttributes(file);
            var b = on ? a | FileAttributes.ReadOnly : a & ~FileAttributes.ReadOnly;
            if (a != b) File.SetAttributes(file, b);
        }
        catch
        {
        }
    }
}

public sealed class ReadOnlyFileException(string file)
    : UnauthorizedAccessException(Util.L.T($"Datei ist schreibgeschützt: {file}", $"File is read-only: {file}"))
{
    public string File { get; } = file;
}
