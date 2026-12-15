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
    MultiVideo,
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

    // av1_amf mit B-Frames (nur wenn der Fähigkeitstest mit -max_b_frames 3 -bf 3 -qp_b gelang).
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

    /// <summary>
    /// Größe der übernommenen Anhänge (Schriften) laut ffprobe; sie stehen fest im MKV-Kopf. Für RunOptions.FixedBytes, damit die
    /// Frühabbruch-Prognose den Kopf nicht hochrechnet (Titelbilder aus Covers zählt FfmpegRun über -attach selbst).
    /// </summary>
    public long AttachmentBytes { get; init; }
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
    // Außerhalb der Bildgrößen bricht ffmpeg ab ("Video width 5120 not within range from 48 to 4096"), der Rückfall kostet Zeit.
    public static bool NvdecCanDecode(StreamInfo v)
    {
        if (v.Rotation != 0) return false;
        var pix = v.PixFmt.ToLowerInvariant();
        var eight = pix is "yuv420p" or "yuvj420p";
        var ten = pix is "yuv420p10le" or "p010le";
        var codec = v.CodecName.ToLowerInvariant();
        var formatOk = codec switch
        {
            "h264" or "mpeg2video" or "vc1" => eight,
            "hevc" or "av1" or "vp9" => eight || ten,
            _ => false,
        };
        return formatOk && NvdecSizeOk(codec, v.Width, v.Height);
    }

    // Grenzen laut NVIDIA (NVDEC Application Note, alle Generationen ab Pascal, vorsichtig gewählt):
    // H.264 48x16–4096x4096, MPEG-2 48x16–4080x4080, HEVC 144x144–8192x8192, VP9/AV1 128x128–8192x8192.
    // VC-1 steht dort mit 2048x1024, das ist eine Makroblock-Grenze (8192 MB): 1920x1080 (8160 MB) geht, 2560x1440 nicht.
    // Unbekannte Größe (0): wie bisher erlaubt, der Rückfall fängt es ab.
    public static (int MinW, int MinH, int MaxW, int MaxH, int MaxMacroblocks) NvdecLimits(string codec) => codec.ToLowerInvariant() switch
    {
        "h264" => (48, 16, 4096, 4096, 0),
        "mpeg2video" => (48, 16, 4080, 4080, 0),
        "vc1" => (48, 16, 2048, 2048, 8192),
        "hevc" => (144, 144, 8192, 8192, 0),
        "vp9" or "av1" => (128, 128, 8192, 8192, 0),
        _ => (0, 0, 0, 0, 0),
    };

    public static bool NvdecSizeOk(string codec, int w, int h)
    {
        if (w <= 0 || h <= 0) return true;
        var (minW, minH, maxW, maxH, maxMb) = NvdecLimits(codec);
        var macroblocks = ((w + 15) / 16) * ((h + 15) / 16);
        return w >= minW && h >= minH && w <= maxW && h <= maxH && (maxMb == 0 || macroblocks <= maxMb);
    }

    // 4:2:0 in 8 bzw. 10 Bit: das kodieren alle Encoder ohne Farbverlust; 0 = nicht unterstützt (4:2:2, 4:4:4, 12 Bit, RGB …).
    public static int SupportedSourceDepth(string pixFmt) => pixFmt.ToLowerInvariant() switch
    {
        "yuv420p" or "yuvj420p" => 8,
        "yuv420p10le" or "p010le" => 10,
        _ => 0,
    };

    // Bittiefe eines beliebigen Pixelformats für die Kodierung: 8 oder 10 (alles über 8 Bit, auch 12/16 Bit und p010/p016), 0 = unbekannt.
    // Formate mit mehreren Bytes je Wert enden auf le/be; die Zahl davor ist die Tiefe (yuv420p10le, p016le, gray12le, rgb48le).
    public static int PixelDepth(string pixFmt)
    {
        var p = pixFmt.Trim().ToLowerInvariant();
        if (p.Length == 0) return 0;
        if (!p.EndsWith("le", StringComparison.Ordinal) && !p.EndsWith("be", StringComparison.Ordinal)) return 8;
        var end = p.Length - 2;
        var start = end;
        while (start > 0 && char.IsAsciiDigit(p[start - 1])) start--;
        if (start == end || !int.TryParse(p.AsSpan(start, end - start), out var bits)) return 8;
        // rgb565le, bgr444le: gepackte Formate mit weniger als 8 Bit je Farbe.
        return bits > 8 && bits <= 64 ? 10 : 8;
    }

    public static Decision Decide(MediaInfo media, Profile profile, EncodeCaps? caps = null)
    {
        caps ??= EncodeCaps.Unknown;
        var v = media.Video;
        if (v is null) return new(SkipReason.NoVideo, L.T("Kein Videostream.", "No video stream."), null);

        var audio = AudioPlanner.Plan(media, profile);
        // Weitere echte Videospuren (zweiter Blickwinkel, Bild im Bild): beim Kopieren mitnehmen, beim Kodieren gingen sie verloren.
        // Die Zusatzschicht von Dolby Vision Profil 7 (UHD-Blu-ray als .m2ts) zeigt ffprobe als eigene Spur: ohne die DV-Daten wertlos, zählt nicht.
        var extraVideo = media.Streams.Where(s => s.CodecType == "video" && !s.AttachedPic && s.Index != v.Index
                                                  && !s.SideDataTypes.Any(t => t.Contains("DOVI", StringComparison.OrdinalIgnoreCase)))
                                      .Select(s => s.Index).ToList();
        var (videoKbit, rateSource) = media.VideoRate;
        var totalKbit = media.TotalRateKbit;
        var rateText = RateText(videoKbit, rateSource, totalKbit);

        if (profile.MinRateMbit > 0)
        {
            var rate = profile.RateBasis == RateBasis.Total ? totalKbit : videoKbit;
            var rateOk = rate is double r && r > profile.MinRateMbit * 1000d;
            // Wie bei den anderen Überspringen-Gründen: auch nur entfernte Spuren lohnen „nur den Ton“ (Remux ohne sie).
            if (!rateOk && (audio.Converted > 0 || audio.Removed.Count > 0) && profile.AudioOnlyForSkipped)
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
                var depth = PixelDepth(v.PixFmt) == 10 ? 10 : 8;
                var keptAttachments = AudioPlanner.PlanAttachments(media, profile);
                return new(SkipReason.None, message, new EncodePlan(v, null, depth, v.PixFmt, "",
                    audio, L.T("Video unverändert kopiert", "video copied unchanged"), rateText,
                    AudioPlanner.PlanSubtitles(media, profile), keptAttachments, media.Fps, VideoCopy: true)
                    { FixLevel = HevcLevel.FixFor(media), AttachmentBytes = AttachmentBytes(media, keptAttachments), ExtraVideo = extraVideo });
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

        if (extraVideo.Count > 0)
            return SkipOrAudioOnly(SkipReason.MultiVideo, L.T($"{extraVideo.Count + 1} Videospuren: kodiert würde nur die erste, die weiteren gingen verloren.",
                                                              $"{extraVideo.Count + 1} video tracks: only the first would be encoded, the others would be lost."));

        var hdr = media.Hdr;
        if (profile.SkipsHdr(caps) && hdr != HdrKind.None)
            return SkipOrAudioOnly(SkipReason.Hdr, $"{MediaInfo.HdrText(hdr)}: " + (profile.Encoder == EncoderKind.Amf && !caps.AmfHdr
                ? L.T("AMD kann HDR nicht erhalten.", "AMD cannot keep HDR.")
                : L.T("HDR wird übersprungen.", "HDR is skipped.")));

        // Alle Encoder gleich: 4:2:2/4:4:4/12 Bit werden übersprungen statt still auf 4:2:0 bzw. 8 Bit verkleinert.
        // (AMF hat sie früher per format=nv12 umgewandelt, bei HDR sogar in 8 Bit.)
        var srcDepth = SupportedSourceDepth(v.PixFmt);
        if (srcDepth == 0)
            return SkipOrAudioOnly(SkipReason.PixelFormat, L.T($"Pixelformat nicht unterstützt: {v.PixFmt}", $"Pixel format not supported: {v.PixFmt}"));
        int depth;
        string pixOut;
        var eightOnly = false;
        if (profile.Encoder == EncoderKind.Amf)
        {
            // AMF braucht nv12/p010le (format=…); 10 Bit nur, wenn die Karte es kann.
            depth = caps.AmfTenBit && (srcDepth == 10 || profile.TenBit) ? 10 : 8;
            pixOut = depth == 10 ? "p010le" : "nv12";
            // HDR nie in weniger Bit als die Quelle (ohne erkannte 10-Bit-Fähigkeit).
            if (hdr != HdrKind.None && depth < srcDepth)
                return SkipOrAudioOnly(SkipReason.Hdr, $"{MediaInfo.HdrText(hdr)}: " + L.T("AMD kann HDR nicht erhalten.", "AMD cannot keep HDR."));
        }
        else
        {
            depth = profile.TenBit ? 10 : srcDepth;
            // SVT-AV1 kodiert immer 10 Bit: kaum größer, weniger Farbstufen.
            if (profile.IsAv1 && profile.Encoder == EncoderKind.Cpu) depth = 10;
            // NVENC/QSV ohne 10 Bit (ältere Karten, siehe EncodeCaps.HwTenBit): wie bei AMF SDR in 8 Bit, HDR nie in weniger Bit
            // als die Quelle (sonst bräche jede 10-Bit-Datei ab bzw. ginge HDR verloren).
            if (profile.Encoder is EncoderKind.Nvenc or EncoderKind.Qsv && !caps.HwTenBit && depth == 10)
            {
                depth = 8;
                eightOnly = true;
                if (hdr != HdrKind.None && depth < srcDepth)
                    return SkipOrAudioOnly(SkipReason.Hdr, $"{MediaInfo.HdrText(hdr)}: " + L.T("Die Grafikkarte kodiert kein 10 Bit, HDR ginge verloren.", "The graphics card cannot encode 10 bit, HDR would be lost."));
            }
            pixOut = depth == 10
                ? (profile.Encoder == EncoderKind.Cpu ? "yuv420p10le" : "p010le")
                : (profile.Encoder == EncoderKind.Qsv ? "nv12" : "yuv420p");
        }
        // AV1 Main umfasst 8 und 10 Bit.
        var codecProfile = profile.IsAv1 ? "main" : depth == 10 ? "main10" : "main";

        var (maxW, maxH) = MaxSize(v, profile);
        var scale = profile.LimitsResolution && (v.DisplayWidth > maxW || v.DisplayHeight > maxH);
        // Ungerade Bildmaße: 4:2:0 braucht gerade Breite und Höhe, sonst brechen libx265, SVT-AV1 und NVENC ab. Die Verkleinerung
        // rundet selbst (force_divisible_by=2); ohne sie wird die letzte Spalte bzw. Zeile abgeschnitten.
        var odd = !scale && (v.Width % 2 != 0 || v.Height % 2 != 0);

        // GPU-Kette (NVIDIA): Bilder bleiben auf der Karte. Für Intel/AMD hier später eigene Zweige (scale_qsv/vpp_qsv, …).
        // Ungerade Maße ohne Verkleinerung laufen über den Prozessor-Weg (crop gibt es dort nicht für CUDA-Bilder).
        var gpu = profile.UsesGpuPipeline && caps.CudaFilters && NvdecCanDecode(v) && !odd;
        var onCard = L.T(" (Grafikkarte)", " (graphics card)");

        var filters = new List<string>();
        var notes = new List<string>();
        if (eightOnly) notes.Add(L.T("8 Bit (Grafikkarte kodiert kein 10 Bit)", "8 bit (graphics card cannot encode 10 bit)"));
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
            var (num, den) = LimitedRate(srcFps, profile.MaxFps);
            filters.Add("fps=" + FpsText(num, den));
            outFps = (double)num / den;
            notes.Add($"{srcFps.ToString("0.###", Fmt.De)} → {outFps.ToString("0.###", Fmt.De)} fps");
        }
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
            if (odd)
            {
                filters.Add(EvenCropFilter);
                var (w, h) = (v.DisplayWidth / 2 * 2, v.DisplayHeight / 2 * 2);
                notes.Add(L.T($"auf gerade Maße beschnitten ({w}x{h})", $"cropped to even size ({w}x{h})"));
            }
            if (profile.Encoder == EncoderKind.Amf) filters.Add("format=" + pixOut);
        }
        var filter = filters.Count == 0 ? null : string.Join(",", filters);
        var scaleText = notes.Count == 0 ? L.T("keine Skalierung", "no scaling") : string.Join(" · ", notes);
        if (gpu) scaleText += L.T(" · GPU-Kette", " · GPU pipeline");

        var attachments = AudioPlanner.PlanAttachments(media, profile);
        return new(SkipReason.None, "", new EncodePlan(v, filter, depth, pixOut, codecProfile, audio, scaleText, rateText,
            AudioPlanner.PlanSubtitles(media, profile), attachments, outFps)
            {
                AttachmentBytes = AttachmentBytes(media, attachments),
                HwFrames = gpu ? CudaHwFrames : null,
                // Nur av1_amf hat eigene B-Frame-Optionen (-max_b_frames, -qp_b); hevc_amf bleibt ohne.
                AmfBFrames = profile.Encoder == EncoderKind.Amf && profile.IsAv1 && caps.AmfBFrames,
            });
    }

    // Schneidet die letzte Spalte bzw. Zeile ab, wenn Breite oder Höhe ungerade ist (crop mittig: x = y = 0).
    public const string EvenCropFilter = "crop=trunc(iw/2)*2:trunc(ih/2)*2";

    public static long AttachmentBytes(MediaInfo media, IReadOnlyList<int> indexes) =>
        media.Streams.Where(s => indexes.Contains(s.Index)).Sum(s => Math.Max(0, s.ExtradataSize));

    /// <summary>
    /// Bildrate als Bruch: ganze Zahl (N/1), NTSC-Wert (N·1000/1001, z. B. 59,94 = 60000/1001) oder auf Tausendstel genau.
    /// </summary>
    public static (long Num, long Den) CleanRate(double fps)
    {
        var whole = Math.Round(fps);
        if (whole > 0 && Math.Abs(fps - whole) < 0.01) return ((long)whole, 1);
        var ntsc = Math.Round(fps * 1.001);
        if (ntsc > 0 && Math.Abs(fps - ntsc * 1000 / 1001) < 0.01) return ((long)ntsc * 1000, 1001);
        return Reduce((long)Math.Round(fps * 1000), 1000);
    }

    /// <summary>
    /// Zielbildrate für fps=… bei einer Obergrenze: Ein ganzzahliger Teil der Quellrate, der die Grenze trifft (59,94 → 29,97,
    /// 120 → 30), lässt gleichmäßig jedes n-te Bild weg; eine ganze Zahl wie 30 bei 59,94 fps würde etwa alle 33 Sekunden ein
    /// Bild zusätzlich verwerfen (Ruckler). Sonst die Grenze selbst, bei NTSC-Quellen als NTSC-Wert (24 → 24000/1001).
    /// </summary>
    public static (long Num, long Den) LimitedRate(double srcFps, int maxFps)
    {
        var (num, den) = CleanRate(srcFps);
        var src = (double)num / den;
        var n = (long)Math.Ceiling(src / (maxFps * 1.002));
        if (n >= 2 && src / n >= maxFps * 0.998) return Reduce(num, den * n);
        var ntscSource = den == 1001;
        return ntscSource && maxFps is 24 or 30 or 48 or 60 or 120 ? (maxFps * 1000L, 1001) : (maxFps, 1);
    }

    public static string FpsText(long num, long den) =>
        den == 1 ? num.ToString(Fmt.Inv) : num.ToString(Fmt.Inv) + "/" + den.ToString(Fmt.Inv);

    private static (long, long) Reduce(long num, long den)
    {
        var g = (long)System.Numerics.BigInteger.GreatestCommonDivisor(num, den);
        return g > 1 ? (num / g, den / g) : (num, den);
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
