using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Jobs;

public static class DurationCheck
{
    public const double CopyTolerance = 0.5;

    public static double EncodeTolerance(MediaInfo source) => source.DurationFromTimestamps
        ? Math.Max(3, source.DurationSeconds * 0.015)
        : Math.Max(1, source.DurationSeconds * 0.002);

    public static bool Matches(MediaInfo source, double outputSeconds, double tolerance) =>
        Math.Abs(source.DurationSeconds - outputSeconds) <= tolerance
        || (source.StartSeconds > 0 && Math.Abs(source.DurationSeconds - source.StartSeconds - outputSeconds) <= tolerance);

    /// <summary>
    /// Wie oben, zusätzlich über die Laufzeiten der Spuren: Die Behälter-Laufzeit zählt je nach Format Untertitel mit, die über
    /// das Video hinauslaufen (MKV ja, MP4 nein). Passen Video und Ton (soweit bei beiden bekannt, mindestens eins davon), ist die
    /// Ausgabe vollständig, auch wenn die Behälter-Laufzeiten deshalb auseinanderliegen. Abgeschnittenes Video oder abgeschnittener
    /// Ton fällt weiter auf.
    /// </summary>
    public static bool Matches(MediaInfo source, MediaInfo output, double tolerance) =>
        !VideoCut(source, output, tolerance)
        && (Matches(source, output.DurationSeconds, tolerance) || TracksMatch(source, output, tolerance));

    // Video endet früher als in der Quelle, der Ton läuft weiter: die Behälter-Laufzeit (längste Spur) allein verdeckt das.
    // Der Startversatz der Quelle bleibt wie oben erlaubt.
    private static bool VideoCut(MediaInfo s, MediaInfo o, double tol) =>
        s.VideoSeconds > 0 && o.VideoSeconds > 0 && o.VideoSeconds < s.VideoSeconds - Math.Max(0, s.StartSeconds) - tol;

    public static bool TracksMatch(MediaInfo source, MediaInfo output, double tolerance)
    {
        var compared = 0;
        foreach (var (s, o) in new[] { (source.VideoSeconds, output.VideoSeconds), (source.AudioSeconds, output.AudioSeconds) })
        {
            if (s <= 0 || o <= 0) continue;
            if (Math.Abs(s - o) > tolerance) return false;
            compared++;
        }
        return compared > 0;
    }
}
