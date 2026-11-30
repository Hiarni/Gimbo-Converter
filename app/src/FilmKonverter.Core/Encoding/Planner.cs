using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Encoding;

public enum SkipReason
{
    None,
    NoVideo,
    RateTooLow,
    RateUnknown,
    Av1,
    Hevc,
    Hdr,
    PixelFormat,
    DolbyVision,
}

public sealed record EncodePlan(
    StreamInfo Video,
    string? VideoFilter,
    int BitDepth,
    string PixFmtOut,
    string CodecProfile,
    AudioPlan Audio,
    string ScaleText,
    string RateText,
    SubtitlePlan? Subtitles = null,
    IReadOnlyList<int>? Attachments = null,
    double OutputFps = 0,
    bool VideoCopy = false)
{
    public SubtitlePlan Subs => Subtitles ?? SubtitlePlan.Empty;

    public HevcLevel.Level? FixLevel { get; init; }

    // "cuda": die Bilder bleiben auf der NVIDIA-Karte (NVDEC → CUDA-Filter → NVENC), kein -pix_fmt.
    public string? HwFrames { get; init; }

    // AMF mit B-Frames (nur wenn der Test mit -bf 3 gelang).
    public bool AmfBFrames { get; init; }

    public (int W, int H) OutputSize(Settings.Profile p)
    {
        if (!p.LimitsResolution) return (Video.DisplayWidth, Video.DisplayHeight);
        var (maxW, maxH) = Planner.MaxSize(Video, p);
        return HevcLevel.Fit(Video.DisplayWidth, Video.DisplayHeight, maxW, maxH);
    }

    public HevcLevel.Level TargetLevel(Settings.Profile p)
    {
        var (w, h) = OutputSize(p);
        return HevcLevel.For(w, h, OutputFps > 0 ? OutputFps : HevcLevel.FpsFor(Video));
    }

    public IReadOnlyList<int> ExtraVideo { get; init; } = [];

    public IReadOnlyList<CoverFile> Covers { get; init; } = [];

    public IReadOnlyList<int> AttachmentIndexes => Attachments ?? [];
}

public sealed record CoverFile(string File, string MimeType, string FileName, string Title = "");

public sealed record Decision(SkipReason Skip, string Message, EncodePlan? Plan)
{
    public bool Encode => Plan is not null;
}

public static class Planner
{
    public const string ScaleFilterTemplate =
        "scale={0}:{1}:force_original_aspect_ratio=decrease:force_divisible_by=2:flags=lanczos";

    public static (int W, int H) MaxSize(StreamInfo video, Profile p) =>
        video.DisplayHeight > video.DisplayWidth ? (p.MaxHeight, p.MaxWidth) : (p.MaxWidth, p.MaxHeight);

    public static string DeinterlaceFilter(bool all) => $"bwdif=mode=send_frame:parity=auto:deint={(all ? "all" : "interlaced")}";

    public static string CudaDeinterlaceFilter(bool all) => $"bwdif_cuda=mode=send_frame:parity=auto:deint={(all ? "all" : "interlaced")}";

    public static string CudaScaleFilter(int w, int h, string format) => string.Format(Fmt.Inv,
        "scale_cuda=w={0}:h={1}:interp_algo=lanczos:format={2}:force_original_aspect_ratio=decrease:force_divisible_by=2", w, h, format);

    public const string CudaHwFrames = "cuda";

    // Was NVDEC sicher dekodiert (4:2:0, 8 Bit; HEVC/AV1/VP9 auch 10 Bit). Gedrehte Videos nicht:
    // ffmpeg dreht sie mit einem Prozessor-Filter, der keine Grafikkarten-Bilder annimmt.
    public static bool NvdecCanDecode(StreamInfo v)
    {
        if (v.Rotation != 0) return false;
        var pix = v.PixFmt.ToLowerInvariant();
        var eight = pix is "yuv420p" or "yuvj420p";
        var ten = pix is "yuv420p10le" or "p010le";
        return v.CodecName.ToLowerInvariant() switch
        {
            "h264" or "mpeg2video" or "vc1" => eight,
            "hevc" or "av1" or "vp9" => eight || ten,
            _ => false,
        };
    }

    public static Decision Decide(MediaInfo media, Profile profile, EncodeCaps? caps = null)
    {
        caps ??= EncodeCaps.Unknown;
        var v = media.Video;
        if (v is null) return new(SkipReason.NoVideo, L.T("Kein Videostream.", "No video stream."), null);

        var audio = AudioPlanner.Plan(media, profile);
        var (videoKbit, rateSource) = media.VideoRate;
        var totalKbit = media.TotalRateKbit;
        var rateText = RateText(videoKbit, rateSource, totalKbit);

        if (profile.MinRateMbit > 0)
        {
            var rate = profile.RateBasis == RateBasis.Total ? totalKbit : videoKbit;
            var rateOk = rate is double r && r > profile.MinRateMbit * 1000d;
            if (!rateOk && audio.Converted > 0 && profile.AudioOnlyForSkipped)
                return SkipOrAudioOnly(SkipReason.RateTooLow, L.T($"{rateText}: Video nicht über {profile.MinRateMbit} Mbit/s.", $"{rateText}: video not above {profile.MinRateMbit} Mbit/s."));
            var pass = rateOk || audio.Converted > 0;
            if (!pass)
            {
                var basis = profile.RateBasis == RateBasis.Total ? L.T("gesamt", "total") : "Video";
                return rate is null
                    ? new(SkipReason.RateUnknown, L.T("Datenrate unbekannt, kein Ton zum Umwandeln.", "Bitrate unknown, no audio to convert."), null)
                    : new(SkipReason.RateTooLow, L.T($"{rateText}: {basis} nicht über {profile.MinRateMbit} Mbit/s, kein Ton zum Umwandeln.",
                                                     $"{rateText}: {basis} not above {profile.MinRateMbit} Mbit/s, no audio to convert."), null);
            }
        }

        Decision SkipOrAudioOnly(SkipReason reason, string message)
        {
            if (profile.AudioOnlyForSkipped && (audio.Converted > 0 || audio.Removed.Count > 0))
            {
                var depth = v.PixFmt.Contains("10", StringComparison.Ordinal) ? 10 : 8;
                return new(SkipReason.None, message, new EncodePlan(v, null, depth, v.PixFmt, "",
                    audio, L.T("Video unverändert kopiert", "video copied unchanged"), rateText,
                    AudioPlanner.PlanSubtitles(media, profile), AudioPlanner.PlanAttachments(media, profile), media.Fps, VideoCopy: true)
                    { FixLevel = HevcLevel.FixFor(media) });
            }
            return new(reason, message, null);
        }

        // Ziel AV1: eine AV1-Quelle wird nie noch einmal nach AV1 kodiert.
        if ((profile.SkipAv1 || profile.IsAv1) && v.CodecName.Equals("av1", StringComparison.OrdinalIgnoreCase))
            return SkipOrAudioOnly(SkipReason.Av1, L.T("Video ist bereits AV1.", "Video is already AV1."));

        if (profile.SkipHevc && v.CodecName.Equals("hevc", StringComparison.OrdinalIgnoreCase))
            return SkipOrAudioOnly(SkipReason.Hevc, L.T("Video ist bereits HEVC.", "Video is already HEVC."));

        if (media.DolbyVisionWithoutBase)
            return SkipOrAudioOnly(SkipReason.DolbyVision, L.T("Dolby Vision Profil 5 hat keine HDR10-Basis: ohne DV-Daten wären die Farben falsch.",
                                                   "Dolby Vision profile 5 has no HDR10 base layer: without DV data the colours would be wrong."));

        var hdr = media.Hdr;
        if (profile.SkipsHdr(caps) && hdr != HdrKind.None)
            return SkipOrAudioOnly(SkipReason.Hdr, $"{MediaInfo.HdrText(hdr)}: " + (profile.Encoder == EncoderKind.Amf && !caps.AmfHdr
                ? L.T("AMD kann HDR nicht erhalten.", "AMD cannot keep HDR.")
                : L.T("HDR wird übersprungen.", "HDR is skipped.")));

        var srcDepth = v.PixFmt.ToLowerInvariant() switch
        {
            "yuv420p" or "yuvj420p" => 8,
            "yuv420p10le" or "p010le" => 10,
            _ => 0,
        };
        int depth;
        string pixOut;
        if (profile.Encoder == EncoderKind.Amf)
        {
            // AMF wandelt jedes Format selbst um (format=…); 10 Bit nur, wenn die Karte es kann.
            depth = caps.AmfTenBit && (srcDepth == 10 || profile.TenBit) ? 10 : 8;
            pixOut = depth == 10 ? "p010le" : "nv12";
        }
        else
        {
            if (srcDepth == 0)
                return SkipOrAudioOnly(SkipReason.PixelFormat, L.T($"Pixelformat nicht unterstützt: {v.PixFmt}", $"Pixel format not supported: {v.PixFmt}"));
            depth = profile.TenBit ? 10 : srcDepth;
            // SVT-AV1 kodiert immer 10 Bit: kaum größer, weniger Farbstufen.
            if (profile.IsAv1 && profile.Encoder == EncoderKind.Cpu) depth = 10;
            pixOut = depth == 10
                ? (profile.Encoder == EncoderKind.Cpu ? "yuv420p10le" : "p010le")
                : (profile.Encoder == EncoderKind.Qsv ? "nv12" : "yuv420p");
        }
        // AV1 Main umfasst 8 und 10 Bit.
        var codecProfile = profile.IsAv1 ? "main" : depth == 10 ? "main10" : "main";

        // GPU-Kette (NVIDIA): Bilder bleiben auf der Karte. Für Intel/AMD hier später eigene Zweige (scale_qsv/vpp_qsv, …).
        var gpu = profile.UsesGpuPipeline && caps.CudaFilters && NvdecCanDecode(v);
        var onCard = L.T(" (Grafikkarte)", " (graphics card)");

        var filters = new List<string>();
        var notes = new List<string>();
        var deint = profile.Deinterlace == DeinterlaceMode.Always || (profile.Deinterlace == DeinterlaceMode.Auto && v.IsInterlaced);
        if (deint)
        {
            var all = profile.Deinterlace == DeinterlaceMode.Always;
            filters.Add(gpu ? CudaDeinterlaceFilter(all) : DeinterlaceFilter(all));
            notes.Add(L.T("Deinterlacing (bwdif)", "deinterlacing (bwdif)") + (gpu ? onCard : ""));
        }
        var srcFps = media.Fps;
        var outFps = srcFps;
        if (profile.MaxFps > 0 && srcFps > profile.MaxFps + 0.5)
        {
            filters.Add("fps=" + profile.MaxFps.ToString(Fmt.Inv));
            outFps = profile.MaxFps;
            notes.Add(L.T($"{srcFps.ToString("0.###", Fmt.De)} → {profile.MaxFps} fps", $"{srcFps.ToString("0.###", Fmt.De)} → {profile.MaxFps} fps"));
        }
        var (maxW, maxH) = MaxSize(v, profile);
        var scale = profile.LimitsResolution && (v.DisplayWidth > maxW || v.DisplayHeight > maxH);
        if (gpu)
        {
            // scale_cuda auch ohne Größenänderung, wenn das Bitformat wechselt (8 → 10 Bit); NVDEC liefert nv12 bzw. p010le.
            var cudaFormat = depth == 10 ? "p010le" : "nv12";
            if (scale) filters.Add(CudaScaleFilter(maxW, maxH, cudaFormat));
            else if (depth != srcDepth) filters.Add("scale_cuda=format=" + cudaFormat);
            if (scale) notes.Add(L.T($"skaliert auf max. {maxW}x{maxH}, Lanczos", $"scaled to max. {maxW}x{maxH}, Lanczos") + onCard);
            else if (depth != srcDepth) notes.Add(L.T("10 Bit", "10 bit") + onCard);
        }
        else
        {
            if (scale)
            {
                filters.Add(string.Format(Fmt.Inv, ScaleFilterTemplate, maxW, maxH));
                notes.Add(L.T($"skaliert auf max. {maxW}x{maxH}, Lanczos", $"scaled to max. {maxW}x{maxH}, Lanczos"));
            }
            if (profile.Encoder == EncoderKind.Amf) filters.Add("format=" + pixOut);
        }
        var filter = filters.Count == 0 ? null : string.Join(",", filters);
        var scaleText = notes.Count == 0 ? L.T("keine Skalierung", "no scaling") : string.Join(" · ", notes);
        if (gpu) scaleText += L.T(" · GPU-Kette", " · GPU pipeline");

        return new(SkipReason.None, "", new EncodePlan(v, filter, depth, pixOut, codecProfile, audio, scaleText, rateText,
            AudioPlanner.PlanSubtitles(media, profile), AudioPlanner.PlanAttachments(media, profile), outFps)
            {
                HwFrames = gpu ? CudaHwFrames : null,
                AmfBFrames = profile.Encoder == EncoderKind.Amf && caps.AmfBFrames,
            });
    }

    // Derselbe Plan ohne GPU-Kette (Rückfall, wenn ffmpeg mit der GPU-Kette scheitert).
    public static Decision DecideWithoutGpu(MediaInfo media, Profile profile, EncodeCaps? caps = null) =>
        Decide(media, profile, (caps ?? EncodeCaps.Unknown) with { CudaFilters = false });

    public static string RateText(double? videoKbit, string source, double? totalKbit)
    {
        var v = videoKbit is double vk ? (source == "geschaetzt" ? L.T("ca. ", "approx. ") : "") + Fmt.Mbit(vk) : "?";
        var t = totalKbit is double tk ? Fmt.Mbit(tk) : "?";
        return L.T($"Video {v} / gesamt {t} Mbit/s", $"video {v} / total {t} Mbit/s");
    }
}
