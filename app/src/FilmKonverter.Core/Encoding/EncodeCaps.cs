namespace FilmKonverter.Core.Encoding;

// Was ffmpeg und Grafikkarte für die Bibliothek können (je ffmpeg und Encoder geprüft, siehe FfmpegTools.EncodeCapsAsync;
// gescheiterte Prüfungen werden nach FfmpegTools.CapsRetryAfter wiederholt).
// Ohne Prüfung (Unknown) gilt das Verhalten von früher: AMD 8 Bit ohne B-Frames und ohne HDR, GPU-Kette erlaubt
// (sie fällt in der Bibliothek bei einem Fehler von selbst auf die normale Kette zurück).
public sealed record EncodeCaps
{
    // scale_cuda und bwdif_cuda vorhanden.
    public bool CudaFilters { get; init; } = true;

    // AMF kodiert 10 Bit (p010le, main10).
    public bool AmfTenBit { get; init; }

    // NVENC/QSV kodieren 10 Bit (p010le, main10). Ältere Karten (z. B. NVIDIA vor Pascal bei HEVC) können nur 8 Bit: dann SDR
    // in 8 Bit, HDR wird übersprungen (wie AMF). Ohne Prüfung oder wenn schon 8 Bit scheitert: angenommen (Verhalten von früher).
    public bool HwTenBit { get; init; } = true;

    // AMF 10 Bit und ffmpeg ab 8 (übernimmt Mastering/MaxCLL): HDR-Quellen werden kodiert.
    public bool AmfHdr { get; init; }

    // av1_amf nimmt B-Frames an (-max_b_frames 3 -bf 3 mit eigenem -qp_b, ohne Warnung des Treibers).
    // hevc_amf wird nicht geprüft und kodiert ohne B-Frames (ffmpeg hat dort keine B-Frame-Optionen).
    public bool AmfBFrames { get; init; }

    // Der AV1-Encoder des Profils läuft (nur geprüft, wenn das Profil AV1 kodiert).
    public bool Av1 { get; init; } = true;

    public string Av1Message { get; init; } = "";

    public static readonly EncodeCaps Unknown = new();
}
