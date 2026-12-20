namespace FilmKonverter.Core.Encoding;

// Geprüft in FfmpegTools.EncodeCapsAsync. Unknown: AMD 8 Bit ohne B-Frames und HDR, GPU-Kette erlaubt (fällt bei Fehler selbst zurück).
public sealed record EncodeCaps
{
    // scale_cuda und bwdif_cuda vorhanden.
    public bool CudaFilters { get; init; } = true;

    // AMF kodiert 10 Bit (p010le, main10).
    public bool AmfTenBit { get; init; }

    // Ältere Karten (z. B. NVIDIA vor Pascal bei HEVC) können nur 8 Bit: SDR dann in 8 Bit, HDR wird übersprungen. Ungeprüft: angenommen.
    public bool HwTenBit { get; init; } = true;

    // AMF 10 Bit und ffmpeg ab 8 (übernimmt Mastering/MaxCLL): HDR-Quellen werden kodiert.
    public bool AmfHdr { get; init; }

    // Nur av1_amf wird geprüft; hevc_amf kodiert ohne B-Frames (ffmpeg hat dort keine B-Frame-Optionen).
    public bool AmfBFrames { get; init; }

    // Nur geprüft, wenn das Profil AV1 kodiert.
    public bool Av1 { get; init; } = true;

    public string Av1Message { get; init; } = "";

    public static readonly EncodeCaps Unknown = new();
}
