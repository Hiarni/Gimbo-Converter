namespace FilmKonverter.Core.Jobs;

// Ersetzt eine Datei durch das fertige Ergebnis. Hält ein Player, Medienserver oder Virenscanner die alte Datei gerade offen,
// scheitert das oft nur für Sekunden: dann einige Male mit Pause erneut versuchen, statt das Ergebnis gleich zu verwerfen.
public static class FileReplace
{
    public const int Attempts = 5;

    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(2);

    public static async Task MoveAsync(string from, string to, TimeSpan delay, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(from, to, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < Attempts && IsInUse(ex))
            {
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
        }
    }

    // Zugriff verweigert, Freigabe- oder Sperrverletzung: die Datei ist gerade geöffnet, nicht kaputt.
    public static bool IsInUse(Exception ex) =>
        ex is UnauthorizedAccessException || (ex is IOException io && (io.HResult & 0xFFFF) is 5 or 32 or 33);
}
