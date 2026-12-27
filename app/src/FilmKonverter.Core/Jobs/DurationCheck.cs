using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

public static class DurationCheck
{
    public const double CopyTolerance = 0.5;

    public static double EncodeTolerance(MediaInfo source) => source.DurationFromTimestamps
        ? Math.Max(3, source.DurationSeconds * 0.015)
        : Math.Max(1, source.DurationSeconds * 0.002);

    public static bool Matches(MediaInfo source, double outputSeconds, double tolerance) =>
        Math.Abs(source.DurationSeconds - outputSeconds) <= tolerance
        || (StartOffset(source) > 0 && Math.Abs(source.DurationSeconds - StartOffset(source) - outputSeconds) <= tolerance);

    // Nur bei MKV und Co. steckt der Startversatz in der Laufzeit. Bei MPEG-TS/-PS ist sie schon Ende minus Start, und der Start
    // liegt oft bei Stunden: abgezogen gälte jedes abgeschnittene Video als vollständig.
    private static double StartOffset(MediaInfo source) => source.DurationFromTimestamps ? 0 : Math.Max(0, source.StartSeconds);

    /// <summary>
    /// Zusätzlich über die Spuren: MKV zählt überlange Untertitel zur Behälter-Laufzeit, MP4 nicht. Passen Video und Ton, ist die
    /// Ausgabe vollständig; abgeschnittenes Video oder abgeschnittener Ton fällt weiter auf.
    /// </summary>
    public static bool Matches(MediaInfo source, MediaInfo output, double tolerance) =>
        !VideoCut(source, output, tolerance)
        && (Matches(source, output.DurationSeconds, tolerance) || TracksMatch(source, output, tolerance));

    /// <summary>
    /// Zweite Meinung bei MPEG-TS/-PS, wenn die Laufzeit nicht passt: ein Zeitsprung in der Aufnahme macht aus einer Stunde leicht
    /// einen Tag. Liest die ganze Quelle. null: sie war auch beim zweiten Versuch nicht lesbar (NAS weg), die Laufzeit ist also unklar.
    /// </summary>
    public static async Task<bool?> MatchesRealTimeAsync(FfmpegTools tools, string file, MediaInfo source, MediaInfo output,
        System.Diagnostics.ProcessPriorityClass? priority = null, CancellationToken ct = default)
    {
        if (!source.DurationFromTimestamps) return false;
        var real = await RealSecondsAsync().ConfigureAwait(false);
        if (real < 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
            real = await RealSecondsAsync().ConfigureAwait(false);
            if (real < 0) return null;
        }
        var have = output.VideoSeconds > 0 ? output.VideoSeconds : output.DurationSeconds;
        return real > 0 && have > 0 && Math.Abs(real - have) <= Math.Max(3, real * 0.015);

        async Task<double> RealSecondsAsync()
        {
            try { return await tools.RealVideoSecondsAsync(file, priority, ct).ConfigureAwait(false); }
            catch (TimeoutException) { return -1; }
        }
    }

    // Video endet früher als in der Quelle, der Ton läuft weiter: die Behälter-Laufzeit (längste Spur) allein verdeckt das.
    // Der Startversatz der Quelle bleibt wie oben erlaubt.
    private static bool VideoCut(MediaInfo s, MediaInfo o, double tol) =>
        s.VideoSeconds > 0 && o.VideoSeconds > 0 && o.VideoSeconds < s.VideoSeconds - StartOffset(s) - tol;

    /// <summary>
    /// Umgewandelter Ton mit größeren Lücken: ffmpeg endet auch dann mit 0, wenn die halbe Spur nicht dekodierbar war. Nur für Läufe,
    /// die das Video kopieren (dann stammen die Meldungen vom Ton). Gesunder Ton meldet nichts, eine einzelne Störstelle wenige Zeilen.
    /// </summary>
    public static bool AudioDamaged(MediaInfo source, RunResult run) =>
        Math.Max(run.DecodeErrorCount, run.ErrorLines.Count) > Math.Max(20, source.DurationSeconds / 10);

    /// <summary>Einzelne Störstellen unter der Grenze von <see cref="AudioDamaged"/>: das Ergebnis gilt, der Hinweis nennt sie.</summary>
    public static string AudioFlawText(RunResult run) => Math.Max(run.DecodeErrorCount, run.ErrorLines.Count) > 0
        ? L.T("der Ton hatte schon im Original Störstellen, dort sind kurze Aussetzer möglich", "the audio already had faults in the original, short dropouts are possible there") : "";

    public static bool AudioCut(MediaInfo source, StreamInfo? from, StreamInfo? to) =>
        from is { DurationSeconds: > 0 } && to is { DurationSeconds: > 0 } && to.DurationSeconds < from.DurationSeconds - StartOffset(source) - 1;

    public static string AudioDamagedText() => L.T("der Ton ist beschädigt und ginge beim Umwandeln teilweise verloren", "the audio is damaged and would be partly lost when converting");

    public static bool TracksMatch(MediaInfo source, MediaInfo output, double tolerance)
    {
        var compared = 0;
        if (source.VideoSeconds > 0 && output.VideoSeconds > 0)
        {
            if (Math.Abs(source.VideoSeconds - output.VideoSeconds) > tolerance) return false;
            compared++;
        }
        // Der Ton der Ausgabe muss zu einer Quellspur passen, nicht zur längsten: eine weggelassene Spur kann länger laufen.
        var sourceAudio = source.Audio.Select(a => a.DurationSeconds).Where(d => d > 0).ToList();
        if (sourceAudio.Count > 0 && output.AudioSeconds > 0)
        {
            if (!sourceAudio.Any(s => Math.Abs(s - output.AudioSeconds) <= tolerance)) return false;
            compared++;
        }
        return compared > 0;
    }
}
