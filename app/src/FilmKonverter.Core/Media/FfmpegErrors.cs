namespace FilmKonverter.Core.Media;

public static class FfmpegErrors
{
    private static readonly string[] ReadPatterns =
    [
        "Error during demuxing",
        "Read error",
        "I/O error",
        "Input/output error",
        "Error retrieving a packet",
        "error reading",
    ];

    private static readonly string[] DiskFullPatterns =
    [
        "No space left on device",
        "not enough space on the disk",
        "Disk quota exceeded",
        "nicht genügend Speicherplatz",
    ];

    public static bool IsReadError(string line) =>
        ReadPatterns.Any(p => line.Contains(p, StringComparison.OrdinalIgnoreCase));

    public static List<string> ReadErrors(IEnumerable<string> lines) => lines.Where(IsReadError).ToList();

    public static bool IsDiskFull(IEnumerable<string> lines) =>
        lines.Any(l => DiskFullPatterns.Any(p => l.Contains(p, StringComparison.OrdinalIgnoreCase)));

    // Zeilen, in denen ffmpeg ins Ziel schreibt.
    private static readonly string[] WriteContexts =
    [
        "Error writing trailer",
        "Error writing header",
        "av_interleaved_write_frame()",
        "Error muxing a packet",
        "Error submitting a packet to the muxer",
        "Error closing file",
        "Error writing",
    ];

    // Nur Ursachen, die nach Datenträger oder Netz klingen. "Invalid argument" bleibt bewusst draußen: so meldet der Muxer
    // auch kaputte Zeitstempel der Quelle, das wäre dann sehr wohl ein Fehler der Datei.
    private static readonly string[] WriteCauses =
    [
        "Input/output error",
        "I/O error",
        "network",
        "Broken pipe",
        "Bad file descriptor",
        "Connection",
        "semaphore timeout",
        "No such file or directory",
        "Permission denied",
    ];

    /// <summary>Schreiben ins Ziel scheiterte an Datenträger oder Netz (nicht an der Quelle).</summary>
    public static bool IsWriteError(IEnumerable<string> lines) =>
        lines.Any(l => WriteContexts.Any(c => l.Contains(c, StringComparison.OrdinalIgnoreCase))
                    && WriteCauses.Any(c => l.Contains(c, StringComparison.OrdinalIgnoreCase)));
}
