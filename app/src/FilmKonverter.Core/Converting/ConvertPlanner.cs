using System.Globalization;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Converting;

public enum ConvertTarget
{
    RemuxMkv,
    RemuxMp4,
    Compatible,
    Mobile,
    Apple,
    Av1,
    AudioMp3,
    AudioM4a,
    AudioFlac,
}

public sealed class ConvertCaps
{
    public string? H264 { get; init; }
    public string? Hevc { get; init; }
    public string? Av1 { get; init; }
    public bool Mp3 { get; init; }
    public bool Hevc10 { get; init; }
    public bool DoviStrip { get; init; }
    public bool DoviSafeH264 { get; init; }
    public bool Tonemap { get; init; }
    /// <summary>HDR → SDR über libplacebo (Vulkan, Grafikkarte); per Probelauf geprüft.</summary>
    public bool GpuTonemap { get; init; }
    /// <summary>ffmpeg kennt -hwaccel cuda (Dekodierung auf NVIDIA-Karten, Bilder bleiben für NVENC auf der Karte).</summary>
    public bool CudaDecode { get; init; }

    /// <summary>Dieselben Fähigkeiten ohne die Grafikkarten-Wege; Grundlage für den Ersatzplan, wenn der GPU-Weg scheitert.</summary>
    public ConvertCaps WithoutGpuPaths() => new()
    {
        H264 = H264, Hevc = Hevc, Av1 = Av1, Mp3 = Mp3, Hevc10 = Hevc10,
        DoviStrip = DoviStrip, DoviSafeH264 = DoviSafeH264, Tonemap = Tonemap,
    };

    public static readonly string[] H264Order = ["h264_nvenc", "h264_qsv", "h264_amf", "libx264"];
    public static readonly string[] HevcOrder = ["hevc_nvenc", "hevc_qsv", "hevc_amf", "libx265"];
    public static readonly string[] Av1Order = ["av1_nvenc", "av1_qsv", "libsvtav1"];

    public static bool IsCpu(string? encoder) => encoder is not null && encoder.StartsWith("lib", StringComparison.Ordinal);


    public static async Task<ConvertCaps> DetectAsync(FfmpegTools tools, CancellationToken ct = default)
    {
        async Task<string?> First(string[] order, bool tenBit = false)
        {
            foreach (var e in order)
            {
                if (!tools.Encoders.Contains(e)) continue;
                if ((await tools.TestCodecAsync(e, ct, tenBit)).Ok) return e;
            }
            return null;
        }
        var filters = "";
        try { filters = (await ProcessRunner.RunAsync(tools.FfmpegPath, ["-hide_banner", "-filters"], TimeSpan.FromSeconds(20), ct)).StdOut; }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        bool HasFilter(string name) => filters.Split('\n').Any(l =>
        {
            var p = l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return p.Length >= 2 && p[1] == name;
        });
        var hwaccels = "";
        try { hwaccels = (await ProcessRunner.RunAsync(tools.FfmpegPath, ["-hide_banner", "-hwaccels"], TimeSpan.FromSeconds(20), ct)).StdOut; }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        var hevc = await First(HevcOrder);
        var h264 = await First(H264Order);
        var av1 = await First(Av1Order, tenBit: true);
        var nvenc = new[] { h264, hevc, av1 }.Any(e => e?.EndsWith("_nvenc", StringComparison.Ordinal) == true);
        // HDR → SDR gibt es nur für 8-Bit-Ziele (H.264, HEVC ohne 10 Bit); geprüft wird mit dem Format, das der Plan dann schreibt.
        var gpuTonemap = false;
        if (HasFilter("libplacebo"))
        {
            gpuTonemap = true;
            foreach (var fmt in new[] { h264, hevc }.OfType<string>().Select(e => ConvertPlanner.PixFmt(e, false)).DefaultIfEmpty("yuv420p").Distinct())
                if (!await TestLibplaceboAsync(tools, ct, fmt)) { gpuTonemap = false; break; }
        }
        return new ConvertCaps
        {
            H264 = h264,
            Hevc = hevc,
            Hevc10 = hevc is not null && (await tools.TestCodecAsync(hevc, ct, tenBit: true)).Ok,
            Av1 = av1,
            Mp3 = tools.Encoders.Contains("libmp3lame"),
            DoviStrip = tools.CanStripDolbyVision,
            DoviSafeH264 = tools.Major >= 8,
            Tonemap = HasFilter("zscale") && HasFilter("tonemap"),
            GpuTonemap = gpuTonemap,
            CudaDecode = nvenc && hwaccels.Split('\n').Any(l => l.Trim() == "cuda"),
        };
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> PlaceboCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// libplacebo braucht ein funktionierendes Vulkan-Gerät; dass der Filter eingebaut ist, reicht nicht.
    /// Ein Einzelbild aus einer HDR-markierten 10-Bit-Testquelle wird genau mit der Kette umgerechnet, die die Planung nutzt.
    /// Das Ergebnis gilt je ffmpeg-Datei und Ausgabeformat (yuv420p, bei QSV/AMF nv12) für die Laufzeit der App;
    /// gemerkt wird nur ein echtes Ergebnis (Exit-Code), nicht ein Hänger beim ersten Start des Vulkan-Treibers.
    /// </summary>
    public static async Task<bool> TestLibplaceboAsync(FfmpegTools tools, CancellationToken ct = default, string pixFmt = "yuv420p")
    {
        var key = tools.FfmpegPath + "|" + pixFmt;
        if (PlaceboCache.TryGetValue(key, out var known)) return known;
        bool ok;
        try
        {
            var r = await ProcessRunner.RunAsync(tools.FfmpegPath,
            [
                "-hide_banner", "-nostdin", "-v", "error", .. ConvertPlanner.PlaceboDevice,
                "-f", "lavfi", "-i", "testsrc2=size=320x180:rate=1:duration=1,format=yuv420p10le,setparams=color_primaries=bt2020:color_trc=smpte2084:colorspace=bt2020nc:range=tv",
                "-vf", ConvertPlanner.PlaceboTonemap(0, 0, pixFmt) + ",format=" + pixFmt, "-frames:v", "1", "-f", "null", "-",
            ], TimeSpan.FromSeconds(30), ct);
            ok = r.ExitCode == 0;
        }
        catch (TimeoutException)
        {
            // Zeitüberschreitung ist kein Ergebnis: diesmal ohne libplacebo, beim nächsten Erkennen neu prüfen.
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // ffmpeg ließ sich gar nicht starten: auch kein Ergebnis über libplacebo.
            return false;
        }
        PlaceboCache[key] = ok;
        return ok;
    }

    public bool Available(ConvertTarget t) => t switch
    {
        ConvertTarget.Compatible or ConvertTarget.Mobile => H264 is not null,
        ConvertTarget.Apple => Hevc is not null,
        ConvertTarget.Av1 => Av1 is not null,
        ConvertTarget.AudioMp3 => Mp3,
        _ => true,
    };
}

public sealed class ConvertPlan
{
    public string? Error { get; init; }
    public string Extension { get; init; } = "";
    public List<string> PreInput { get; init; } = [];
    public List<string> Output { get; init; } = [];
    public List<string> Changes { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
    public bool HasVideo { get; init; }
    public int AudioCount { get; init; }
    public bool Encodes { get; init; }
    /// <summary>Plan ohne Grafikkarten-Wege (libplacebo, CUDA-Dekodierung); FileConverter nimmt ihn, wenn der GPU-Lauf scheitert.</summary>
    public ConvertPlan? Fallback { get; init; }
    /// <summary>Warum es trotz Grafikkarten-Weg keinen Ersatzplan gibt (z. B. ohne zscale keine HDR-Umrechnung auf dem Prozessor); wird an Fehlermeldungen angehängt.</summary>
    public string? NoFallbackReason { get; init; }
    /// <summary>
    /// Titelbilder (attached_pic) für MKV-Ziele: Der Matroska-Muxer würde sie als eigene Videospur schreiben, deshalb zieht
    /// FileConverter sie vorher heraus und hängt sie mit -attach an (nach <see cref="AttachmentCount"/> übernommenen Anhängen).
    /// </summary>
    public IReadOnlyList<StreamInfo> CoverAttachments { get; init; } = [];
    /// <summary>Anzahl der aus der Quelle übernommenen Anhänge (Schriftarten); die Titelbild-Anhänge zählen dahinter weiter.</summary>
    public int AttachmentCount { get; init; }
    /// <summary>
    /// Nur MP4: soll die n-te Untertitelspur der Ausgabe Standard sein? Der mov-Muxer schaltet je Typ die erste Spur ein, wenn
    /// keine Standard ist; FileConverter löscht danach das enabled-Kennzeichen der übrigen (<see cref="Mp4TrackFlags"/>).
    /// </summary>
    public IReadOnlyList<bool>? Mp4SubtitleDefaults { get; init; }

    public bool Ok => Error is null;

    public static ConvertPlan Fail(string error) => new() { Error = error };
}

public static class ConvertPlanner
{
    private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

    // Dolby Vision ohne kompatible Basis (Profil 5) braucht in MP4 „dvh1“: mit „hvc1“ zeigen Apple-Geräte nur die Basis, grün und lila.
    // Der Eintrag gilt bei ffmpeg als inoffiziell, daher -strict unofficial.
    public static string[] HevcMp4Tag(MediaInfo m) => m.DolbyVisionWithoutBase ? ["-tag:v", "dvh1", "-strict", "unofficial"] : ["-tag:v", "hvc1"];

    public static readonly HashSet<string> Mp4Video = new(StringComparer.OrdinalIgnoreCase) { "h264", "hevc", "av1", "mpeg4", "mpeg2video", "mpeg1video", "vp9" };

    public static readonly HashSet<string> Mp4Audio = new(StringComparer.OrdinalIgnoreCase) { "aac", "mp3", "ac3", "eac3", "alac", "flac", "opus" };

    public static readonly HashSet<string> MkvAudioToFlac = new(StringComparer.OrdinalIgnoreCase) { "pcm_bluray", "pcm_dvd", "s302m" };

    public static readonly HashSet<string> MkvSubs = new(StringComparer.OrdinalIgnoreCase) { "subrip", "srt", "ass", "ssa", "webvtt", "hdmv_pgs_subtitle", "dvd_subtitle", "dvb_subtitle" };

    public static readonly HashSet<string> TextSubs = new(StringComparer.OrdinalIgnoreCase) { "subrip", "srt", "ass", "ssa", "mov_text", "webvtt", "text", "tx3g" };

    public static string Extension(ConvertTarget t) => t switch
    {
        ConvertTarget.RemuxMkv or ConvertTarget.Av1 => ".mkv",
        ConvertTarget.AudioMp3 => ".mp3",
        ConvertTarget.AudioM4a => ".m4a",
        ConvertTarget.AudioFlac => ".flac",
        _ => ".mp4",
    };

    public static string Tag(ConvertTarget t) => t switch
    {
        ConvertTarget.RemuxMkv or ConvertTarget.RemuxMp4 => "remux",
        ConvertTarget.Compatible => L.T("kompatibel", "compatible"),
        ConvertTarget.Mobile => L.T("Handy", "mobile"),
        ConvertTarget.Apple => "Apple",
        ConvertTarget.Av1 => "AV1",
        _ => L.T("Ton", "audio"),
    };

    public static bool IsAudioOnly(ConvertTarget t) => t is ConvertTarget.AudioMp3 or ConvertTarget.AudioM4a or ConvertTarget.AudioFlac;

    public static string Describe(MediaInfo m)
    {
        var parts = new List<string>();
        if (m.Video is { } v)
        {
            var res = v.DisplayHeight >= 2000 ? "4K" : v.DisplayHeight > 0 ? $"{v.DisplayHeight}p" : "";
            parts.Add($"{CodecName(v.CodecName)} {res}".Trim());
            if (m.Hdr != HdrKind.None) parts.Add(MediaInfo.HdrText(m.Hdr));
        }
        var audio = m.Audio.ToList();
        if (audio.Count == 1) parts.Add($"{CodecName(audio[0].CodecName)} {Channels(audio[0].Channels)}".Trim());
        else if (audio.Count > 1) parts.Add(L.T($"{audio.Count} Tonspuren", $"{audio.Count} audio tracks"));
        var subs = m.Subtitles.Count();
        if (subs > 0) parts.Add(L.T($"{subs} UT", $"{subs} subs"));
        if (m.DurationSeconds > 0) parts.Add(Fmt.Time(m.DurationSeconds));
        return string.Join(" · ", parts);
    }

    public static string CodecName(string c) => c.ToLowerInvariant() switch
    {
        "h264" => "H.264",
        "hevc" => "HEVC",
        "av1" => "AV1",
        "mpeg4" => "MPEG-4",
        "msmpeg4v3" or "msmpeg4v2" => "DivX 3",
        "mpeg2video" => "MPEG-2",
        "vc1" => "VC-1",
        "wmv3" => "WMV",
        "vp9" => "VP9",
        "aac" => "AAC",
        "aac_latm" => "AAC-LATM",
        "ac3" => "AC3",
        "eac3" => "E-AC3",
        "dts" or "dca" => "DTS",
        "truehd" => "TrueHD",
        "flac" => "FLAC",
        "mp3" => "MP3",
        "opus" => "Opus",
        "vorbis" => "Vorbis",
        "alac" => "ALAC",
        var x when x.StartsWith("pcm_", StringComparison.Ordinal) => "PCM",
        var x when x.StartsWith("wma", StringComparison.Ordinal) => "WMA",
        "subrip" => "SRT",
        "ass" or "ssa" => "ASS",
        "mov_text" => "Text",
        "hdmv_pgs_subtitle" => "PGS",
        "dvd_subtitle" => "VobSub",
        "dvb_subtitle" => "DVB",
        _ => c.ToUpperInvariant(),
    };

    private static string Channels(int ch) => ch switch { <= 0 => "", 1 => "Mono", 2 => "Stereo", 6 => "5.1", 8 => "7.1", _ => ch + "ch" };

    public static int AacKbit(int channels) => channels <= 1 ? 128 : channels <= 2 ? 192 : 384;

    /// <summary>Kanäle der AAC-Ausgabe: wie die Quelle, höchstens <paramref name="max"/>; 3–5 Kanäle werden 5.1, unbekannt Stereo.</summary>
    public static int AacChannels(int sourceChannels, int max)
    {
        if (sourceChannels <= 0) return 2;
        var ch = Math.Min(max, sourceChannels);
        return ch is 3 or 4 or 5 ? 6 : ch;
    }

    public static StreamInfo? MainAudio(MediaInfo m, bool decodableOnly = false)
    {
        var list = decodableOnly && m.Audio.Any(AudioPlanner.CanDecode) ? m.Audio.Where(AudioPlanner.CanDecode).ToList() : m.Audio.ToList();
        return list.FirstOrDefault(a => a.IsDefault) ?? list.FirstOrDefault();
    }

    public static ConvertPlan Plan(MediaInfo m, ConvertTarget target, ConvertCaps caps, string sourcePath)
    {
        if (!caps.Available(target)) return ConvertPlan.Fail(L.T("Auf diesem PC nicht verfügbar (kein passender Encoder).", "Not available on this PC (no suitable encoder)."));
        if (IsAudioOnly(target)) return PlanAudioOnly(m, target);
        var v = m.Video;
        if (v is null) return ConvertPlan.Fail(L.T("Kein Video gefunden. Für reine Tondateien „Nur Ton“ wählen.", "No video found. For audio-only files choose “Audio only”."));

        var pre = new List<string>();
        var ext = System.IO.Path.GetExtension(sourcePath).ToLowerInvariant();
        if (ext is ".avi" or ".divx" or ".xvid") pre.AddRange(["-fflags", "+genpts"]);

        var mp4 = Extension(target) == ".mp4";
        var output = new List<string> { "-map", "0:" + I(v.Index) };
        var changes = new List<string>();
        var warnings = new List<string>();
        var encodes = false;
        bool gpuDecode = false, gpuPath = false;
        string? noFallback = null;

        // ---------------- Video ----------------
        var videoArgs = new List<string>();
        switch (target)
        {
            case ConvertTarget.RemuxMkv:
            case ConvertTarget.RemuxMp4:
                if (mp4 && !Mp4Video.Contains(v.CodecName))
                    return ConvertPlan.Fail(L.T($"Video {CodecName(v.CodecName)} passt nicht in MP4. Die Vorlage „Maximal kompatibel“ wandelt es um.",
                                                $"Video {CodecName(v.CodecName)} does not fit into MP4. The “Maximum compatibility” preset converts it."));
                videoArgs.AddRange(["-c:v", "copy"]);
                if (v.CodecName.Equals("mpeg4", StringComparison.OrdinalIgnoreCase)) videoArgs.AddRange(["-bsf:v", "mpeg4_unpack_bframes"]);
                if (mp4 && v.CodecName.Equals("hevc", StringComparison.OrdinalIgnoreCase)) videoArgs.AddRange(HevcMp4Tag(m));
                changes.Add(L.T($"Video kopiert ({CodecName(v.CodecName)})", $"video copied ({CodecName(v.CodecName)})"));
                break;
            case ConvertTarget.Apple when v.CodecName.Equals("hevc", StringComparison.OrdinalIgnoreCase):
                videoArgs.AddRange(["-c:v", "copy", .. HevcMp4Tag(m)]);
                changes.Add(L.T("Video kopiert (HEVC)", "video copied (HEVC)"));
                break;
            case ConvertTarget.Compatible when IsCompatibleH264(m):
                videoArgs.AddRange(["-c:v", "copy"]);
                changes.Add(L.T("Video kopiert (schon H.264)", "video copied (already H.264)"));
                break;
            default:
            {
                if (m.DolbyVisionWithoutBase)
                    return ConvertPlan.Fail(L.T("Dolby Vision ohne kompatible Basis: neu kodiert wären die Farben falsch.", "Dolby Vision without a compatible base layer: re-encoded, the colours would be wrong."));
                var (encoder, codec) = target switch
                {
                    ConvertTarget.Apple => (caps.Hevc!, "HEVC"),
                    ConvertTarget.Av1 => (caps.Av1!, "AV1"),
                    _ => (caps.H264!, "H.264"),
                };
                var dv = v.HasDolbyVision;
                if (dv && (codec == "H.264" ? !caps.DoviSafeH264 : !caps.DoviStrip))
                    return ConvertPlan.Fail(L.T("Dolby Vision: mit diesem ffmpeg nicht sauber umwandelbar (die DV-Kennung bliebe ohne DV-Daten stehen). Das integrierte ffmpeg kann es.",
                                                "Dolby Vision: cannot be converted cleanly with this ffmpeg (the DV flag would remain without DV data). The bundled ffmpeg can do it."));
                var (maxW, maxH) = target switch
                {
                    ConvertTarget.Mobile => (1280, 720),
                    ConvertTarget.Compatible => (1920, 1080),
                    _ => (0, 0),
                };
                if (v.DisplayHeight > v.DisplayWidth) (maxW, maxH) = (maxH, maxW);
                var hdr = m.Hdr != HdrKind.None;
                var tenBit = target == ConvertTarget.Av1 || (hdr && target == ConvertTarget.Apple && caps.Hevc10);
                var tonemap = hdr && !tenBit;
                var pix = PixFmt(encoder, tenBit);
                var filters = new List<string>();
                if (v.IsInterlaced) { filters.Add("bwdif=mode=send_frame"); changes.Add(L.T("Halbbilder entfernt", "deinterlaced")); }
                var scale = maxW > 0 && (v.DisplayWidth > maxW || v.DisplayHeight > maxH);
                // libplacebo rechnet HDR → SDR auf der Grafikkarte und verkleinert dabei gleich mit.
                var placebo = tonemap && caps.GpuTonemap;
                if (scale)
                {
                    if (!placebo) filters.Add($"scale={I(maxW)}:{I(maxH)}:force_original_aspect_ratio=decrease:force_divisible_by=2");
                    changes.Add(L.T($"verkleinert auf höchstens {Math.Min(maxW, maxH)}p", $"scaled down to at most {Math.Min(maxW, maxH)}p"));
                }
                if (tonemap)
                {
                    if (placebo)
                    {
                        pre.AddRange(PlaceboDevice);
                        // Ohne Prozessor-Filter davor (Halbbilder, Drehung) dekodiert schon Vulkan: die 10-Bit-Bilder müssen dann nicht
                        // erst in den Arbeitsspeicher und wieder hoch, zurück kommt nur das fertige 8-Bit-Bild.
                        if (filters.Count == 0 && v.Rotation == 0) pre.AddRange(VulkanDecode);
                        filters.Add(PlaceboTonemap(scale ? maxW : 0, scale ? maxH : 0, pix));
                        changes.Add(L.T("HDR → SDR umgerechnet (Grafikkarte)", "HDR → SDR converted (GPU)"));
                    }
                    else if (caps.Tonemap)
                    {
                        filters.Add(ZscaleTonemap);
                        changes.Add(L.T("HDR → SDR umgerechnet", "HDR → SDR converted"));
                    }
                    else warnings.Add(L.T("HDR → SDR ohne Farbumrechnung (Farben wirken blass)", "HDR → SDR without colour conversion (colours look washed out)"));
                    // Die SDR-Ausgabe darf keine HDR-Angaben mehr tragen (Mastering-Display, Lichtwerte, HDR10+/DV), sonst schalten
                    // Fernseher in den HDR-Modus oder Medienserver halten die Datei für HDR. Steht hinter hwdownload: CPU-Bilder.
                    filters.Add(DropHdrSideData(dv));
                }
                else if (hdr && m.Hdr == HdrKind.DolbyVision) warnings.Add(L.T("Dolby Vision entfällt, HDR10 bleibt", "Dolby Vision is dropped, HDR10 stays"));
                // Ungerade Breite oder Höhe ohne Verkleinerung: 4:2:0 braucht gerade Maße, libx264/libx265 brechen sonst ab
                // (wie Planner). Steht hinter einem libplacebo (hwdownload): CPU-Bilder. Schaltet die reine GPU-Kette ab.
                if (!scale && (v.Width % 2 != 0 || v.Height % 2 != 0)) filters.Add(Planner.EvenCropFilter);
                // Ohne jeden Filter bleiben die Bilder vom NVIDIA-Dekoder bis zum NVENC-Encoder auf der Karte.
                gpuDecode = filters.Count == 0 && caps.CudaDecode && encoder.EndsWith("_nvenc", StringComparison.Ordinal) && NvdecFeedsEncoder(v, tenBit);
                gpuPath = placebo || gpuDecode;
                if (placebo && !caps.Tonemap)
                {
                    // Ohne zscale könnte der Ersatzplan HDR nicht umrechnen (blasse Farben): dann lieber kein Rückfall.
                    gpuPath = false;
                    noFallback = L.T("Kein Ersatz ohne Grafikkarte: dieses ffmpeg kann HDR sonst nicht umrechnen (zscale fehlt), die Farben wären blass.",
                                     "No fallback without the GPU: this ffmpeg cannot convert HDR otherwise (zscale missing), the colours would look washed out.");
                }
                if (gpuDecode)
                {
                    pre.AddRange(["-hwaccel", "cuda", "-hwaccel_output_format", "cuda"]);
                    changes.Add(L.T("Dekodierung auf der Grafikkarte", "decoded on the GPU"));
                }
                else
                {
                    filters.Add("format=" + pix);
                    videoArgs.AddRange(["-vf", string.Join(",", filters)]);
                }
                var (outW, outH) = maxW > 0 ? HevcLevel.Fit(v.DisplayWidth, v.DisplayHeight, maxW, maxH) : (v.DisplayWidth, v.DisplayHeight);
                var level = NeedsLevelLabel(encoder) ? HevcLevel.For(outW, outH, HevcLevel.FpsFor(v)) : null;
                videoArgs.AddRange(VideoEncoderArgs(encoder, target, tenBit, level));
                if (!gpuDecode) videoArgs.AddRange(["-pix_fmt", pix]);
                if (tonemap) videoArgs.AddRange(["-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709"]);
                if (mp4 && codec == "HEVC") videoArgs.AddRange(["-tag:v", "hvc1"]);
                if (VideoBitstreamFilters(encoder, dv && codec != "H.264", level) is { } bsf) videoArgs.AddRange(["-bsf:v", bsf]);
                var cpu = ConvertCaps.IsCpu(encoder) ? L.T(", Prozessor", ", CPU") : "";
                changes.Insert(0, $"Video → {codec}{(tenBit ? " 10 Bit" : "")}{cpu}");
                encodes = true;
                break;
            }
        }

        // ---------------- Ton ----------------
        var audioIn = target == ConvertTarget.Mobile ? (MainAudio(m, decodableOnly: true) is { } main ? [main] : []) : m.Audio.ToList();
        if (target == ConvertTarget.Mobile && m.Audio.Count() > 1 && audioIn.Count > 0) changes.Add(L.T($"nur Tonspur „{TrackName(audioIn[0])}“", $"only audio track “{TrackName(audioIn[0])}”"));
        var audioArgs = new List<string>();
        var converted = new List<string>();
        var undecodable = new List<string>();
        var mappedAudio = new List<StreamInfo>();
        var i = 0;
        foreach (var a in audioIn)
        {
            if (!mp4 && MkvAudioToFlac.Contains(a.CodecName))
            {
                output.AddRange(["-map", "0:" + I(a.Index)]);
                mappedAudio.Add(a);
                audioArgs.AddRange([$"-c:a:{I(i)}", "flac"]);
                converted.Add($"{CodecName(a.CodecName)} → FLAC");
                i++;
                continue;
            }
            var copy = target switch
            {
                // AAC-LATM (DVB-T2) würde in MKV als A_MS/ACM abgelegt: nicht kopieren, sondern nach AAC kodieren.
                ConvertTarget.RemuxMkv or ConvertTarget.Av1 => !AudioPlanner.IsLatm(a),
                ConvertTarget.RemuxMp4 => Mp4Audio.Contains(a.CodecName),
                ConvertTarget.Apple => a.CodecName is "aac" or "ac3" or "eac3" or "alac" && a.Channels <= 8,
                ConvertTarget.Compatible => a.CodecName == "aac" && a.Channels <= 6,
                _ => a.CodecName == "aac" && a.Channels <= 2,
            };
            if (!copy && !AudioPlanner.CanDecode(a)) { undecodable.Add(TrackName(a) is { Length: > 0 } n ? n : "#" + I(a.Index)); continue; }
            output.AddRange(["-map", "0:" + I(a.Index)]);
            mappedAudio.Add(a);
            if (copy) { audioArgs.AddRange([$"-c:a:{I(i)}", "copy"]); i++; continue; }
            var ch = AacChannels(a.Channels, target == ConvertTarget.Mobile ? 2 : 6);
            audioArgs.AddRange([$"-c:a:{I(i)}", "aac", $"-b:a:{I(i)}", I(AacKbit(ch)) + "k"]);
            if (ch != a.Channels) audioArgs.AddRange([$"-ac:a:{I(i)}", I(ch)]);
            converted.Add($"{CodecName(a.CodecName)} → AAC{(ch != a.Channels ? " " + Channels(ch) : "")}"
                          + (!mp4 && AudioPlanner.IsLatm(a) ? L.T(" (LATM ist in MKV nicht standardgemäß)", " (LATM is not standard in MKV)") : ""));
            foreach (var tag in ArgsBuilder.StatsTags) audioArgs.AddRange([$"-metadata:s:a:{I(i)}", tag + "="]);
            i++;
        }
        var audioOut = i;
        // Kennzeichen immer ausdrücklich: ohne jedes -disposition setzt ffmpeg bei zwei und mehr Spuren eines Typs ohne Standard
        // die erste selbst auf „default“ – bei Untertiteln hieße das: werden plötzlich immer eingeblendet.
        var audioDisp = AudioPlanner.KeptAudioDispositions(mappedAudio);
        for (var k = 0; k < audioDisp.Count; k++) audioArgs.AddRange([$"-disposition:a:{I(k)}", audioDisp[k]]);
        if (converted.Count > 0) changes.Add(L.T("Ton ", "audio ") + string.Join(", ", converted.Distinct()));
        else if (audioOut > 0) changes.Add(L.T("Ton kopiert", "audio copied"));
        if (undecodable.Count > 0)
            warnings.Add(L.T($"Tonspur entfällt (Format nicht lesbar, z.B. AC-4/MPEG-H): {string.Join(", ", undecodable)}",
                             $"audio track dropped (format cannot be decoded, e.g. AC-4/MPEG-H): {string.Join(", ", undecodable)}"));

        // ---------------- Untertitel ----------------
        var subArgs = new List<string>();
        var subOut = 0;
        var subDefaults = new List<bool>();
        int droppedImage = 0, droppedOther = 0;
        foreach (var s in m.Subtitles)
        {
            string? codec;
            if (mp4) codec = TextSubs.Contains(s.CodecName) ? "mov_text" : null;
            else codec = MkvSubs.Contains(s.CodecName) ? "copy" : TextSubs.Contains(s.CodecName) ? "srt" : null;
            if (codec is null)
            {
                if (mp4 && s.IsImageSubtitle) droppedImage++;
                else droppedOther++;
                continue;
            }
            output.AddRange(["-map", "0:" + I(s.Index)]);
            subArgs.AddRange([$"-c:s:{I(subOut)}", codec, $"-disposition:s:{I(subOut)}", AudioPlanner.CurrentDisposition(s)]);
            subDefaults.Add(s.IsDefault);
            subOut++;
        }
        if (droppedImage > 0)
            warnings.Add(L.T($"{droppedImage} Bild-Untertitel entfallen (MP4 kann keine PGS/VobSub)", $"{droppedImage} image subtitles are dropped (MP4 cannot hold PGS/VobSub)"));
        if (droppedOther > 0)
            warnings.Add(L.T($"{droppedOther} Untertitel entfallen (Format nicht übertragbar, z.B. Videotext)", $"{droppedOther} subtitles are dropped (format cannot be carried over, e.g. teletext)"));

        // ---------------- Anhaenge (Schriftarten) ----------------
        var attach = m.Attachments.ToList();
        if (attach.Count > 0)
        {
            if (mp4) warnings.Add(L.T($"{attach.Count} Anhänge entfallen (z.B. Schriftarten)", $"{attach.Count} attachments are dropped (e.g. fonts)"));
            else foreach (var t in attach) output.AddRange(["-map", "0:" + I(t.Index)]);
        }

        // ---------------- Titelbilder ----------------
        // Ein Titelbild ist eine Videospur mit attached_pic (MP4: covr; MKV: Bild-Anhang, den ffprobe als solche Spur zeigt).
        // MP4: als attached_pic-Spur kopieren (der mov-Muxer kann JPEG, PNG, BMP). MKV: der Matroska-Muxer würde daraus eine
        // gewöhnliche Videospur mit einem Bild machen, deshalb zieht FileConverter das Bild heraus und hängt es an.
        var pictures = m.Streams.Where(s => s.CodecType == "video" && s.AttachedPic).ToList();
        var coverArgs = new List<string>();
        var mkvCovers = new List<StreamInfo>();
        if (pictures.Count > 0)
        {
            var droppedCovers = 0;
            if (mp4)
            {
                var vi = 1;
                foreach (var p in pictures)
                {
                    if (!Mp4Covers.Contains(p.CodecName)) { droppedCovers++; continue; }
                    output.AddRange(["-map", "0:" + I(p.Index)]);
                    coverArgs.AddRange([$"-c:v:{I(vi)}", "copy", $"-disposition:v:{I(vi)}", "attached_pic"]);
                    vi++;
                }
                // Alle Video-Angaben gelten sonst auch für die Titelbild-Spur (Encoder, Filter, hvc1, Bitstream-Filter).
                if (vi > 1) videoArgs = ScopeToFirstVideo(videoArgs);
            }
            else
            {
                foreach (var p in pictures)
                    if (CoverMime(p) is null) droppedCovers++;
                    else mkvCovers.Add(p);
            }
            var kept = pictures.Count - droppedCovers;
            if (kept > 0) changes.Add(kept == 1 ? L.T("Titelbild übernommen", "cover picture kept") : L.T($"{kept} Titelbilder übernommen", $"{kept} cover pictures kept"));
            if (droppedCovers > 0)
                warnings.Add(L.T($"{droppedCovers} Titelbild{(droppedCovers == 1 ? "" : "er")} entfällt (Bildformat passt nicht in {(mp4 ? "MP4" : "MKV")})",
                                 $"{droppedCovers} cover picture{(droppedCovers == 1 ? " is" : "s are")} dropped (image format does not fit into {(mp4 ? "MP4" : "MKV")})"));
        }

        // ---------------- Nicht erkannte Spuren ----------------
        // ffprobe erkennt manche Spuren beim kurzen Anlesen nicht (z.B. AAC-LATM in TS-Aufnahmen mit sehr hoher Video-Datenrate):
        // ohne Codec lässt sich nichts übernehmen, die Spur entfiele sonst stillschweigend.
        // Weitere Videospuren (Dolby-Vision-Zusatzschicht einer Blu-ray) und Datenspuren (Kamera-Telemetrie, Zeitcode) übernimmt
        // die Umwandlung nicht: nicht stillschweigend.
        var extra = m.Streams.Where(s => s.CodecType == "data" || (s.CodecType == "video" && !s.AttachedPic && s.Index != v.Index)).ToList();
        if (extra.Count > 0)
            warnings.Add(L.T($"{extra.Count} weitere Video- oder Datenspur{(extra.Count == 1 ? "" : "en")} entfällt (#{string.Join(", #", extra.Select(s => I(s.Index)))}, z.B. Dolby-Vision-Zusatzschicht, Kamera-Telemetrie, Zeitcode)",
                             $"{extra.Count} further video or data track{(extra.Count == 1 ? " is" : "s are")} dropped (#{string.Join(", #", extra.Select(s => I(s.Index)))}, e.g. Dolby Vision enhancement layer, camera telemetry, timecode)"));
        var unknown = m.Streams.Where(s => s.CodecType is "" or "unknown").ToList();
        if (unknown.Count > 0)
            warnings.Add(L.T($"{unknown.Count} Spur{(unknown.Count == 1 ? "" : "en")} nicht erkannt, entfällt (#{string.Join(", #", unknown.Select(s => I(s.Index)))}, z.B. Ton in Aufnahmen mit sehr hoher Datenrate)",
                             $"{unknown.Count} track{(unknown.Count == 1 ? " was" : "s were")} not recognised and {(unknown.Count == 1 ? "is" : "are")} dropped (#{string.Join(", #", unknown.Select(s => I(s.Index)))}, e.g. audio in recordings with a very high data rate)"));

        output.AddRange(["-map_metadata", "0", "-map_chapters", "0"]);
        output.AddRange(videoArgs);
        if (encodes && !mp4) foreach (var tag in ArgsBuilder.StatsTags) output.AddRange(["-metadata:s:v:0", tag + "="]);
        output.AddRange(coverArgs);
        output.AddRange(audioArgs);
        output.AddRange(subArgs);
        if (!mp4 && (attach.Count > 0 || mkvCovers.Count > 0)) output.AddRange(["-c:t", "copy"]);
        if (mp4) output.AddRange(["-movflags", "+faststart"]);
        output.AddRange(["-max_muxing_queue_size", "9999"]);

        return new ConvertPlan
        {
            Extension = Extension(target), PreInput = pre, Output = output, Changes = changes, Warnings = warnings,
            HasVideo = true, AudioCount = audioOut, Encodes = encodes || converted.Count > 0,
            Fallback = gpuPath ? Plan(m, target, caps.WithoutGpuPaths(), sourcePath) : null,
            NoFallbackReason = noFallback,
            CoverAttachments = mkvCovers,
            AttachmentCount = mp4 ? 0 : attach.Count,
            Mp4SubtitleDefaults = mp4 && subOut > 0 ? subDefaults : null,
        };
    }

    /// <summary>Bildformate, die der mov-Muxer als Titelbild (covr) schreiben kann.</summary>
    public static readonly HashSet<string> Mp4Covers = new(StringComparer.OrdinalIgnoreCase) { "mjpeg", "png", "bmp" };

    /// <summary>MIME-Typ eines Titelbilds für den MKV-Anhang (wie CleanupRun.ExtractCoverAsync); null, wenn unbekannt.</summary>
    public static string? CoverMime(StreamInfo pic) =>
        pic.MimeType.Length > 0 ? pic.MimeType : pic.CodecName.ToLowerInvariant() switch
        {
            "mjpeg" => "image/jpeg",
            "png" => "image/png",
            "gif" => "image/gif",
            "tiff" => "image/tiff",
            "bmp" => "image/bmp",
            "webp" => "image/webp",
            _ => null,
        };

    /// <summary>
    /// Bindet Video-Angaben (Paare aus Option und Wert) an die erste Videospur der Ausgabe: „-c:v“ wird „-c:v:0“, „-vf“ wird
    /// „-filter:v:0“, Optionen ohne Spurangabe („-preset“, „-pix_fmt“) bekommen „:v:0“. Nötig, sobald weitere Videospuren
    /// (Titelbilder) mitlaufen, die nur kopiert werden.
    /// </summary>
    public static List<string> ScopeToFirstVideo(IReadOnlyList<string> args)
    {
        var result = new List<string>(args.Count);
        for (var k = 0; k < args.Count; k++)
        {
            var a = args[k];
            if (k % 2 == 0 && a.StartsWith('-'))
            {
                if (a == "-vf") a = "-filter:v:0";
                // -strict gilt (auch) für den Muxer: mit Spurangabe käme es dort nicht an (dvh1 ohne dvcC bei Dolby Vision 5).
                else if (a == "-strict") { }
                else if (a.EndsWith(":v", StringComparison.Ordinal)) a += ":0";
                else if (!a.Contains(':')) a += ":v:0";
            }
            result.Add(a);
        }
        return result;
    }

    /// <summary>Löscht die HDR-Seitendaten der Bilder (sidedata-Filter); bei Dolby Vision auch die DV-Daten.</summary>
    public static string DropHdrSideData(bool dolbyVision)
    {
        string[] types = dolbyVision
            ? ["MASTERING_DISPLAY_METADATA", "CONTENT_LIGHT_LEVEL", "DYNAMIC_HDR_PLUS", "DOVI_METADATA", "DOVI_RPU_BUFFER"]
            : ["MASTERING_DISPLAY_METADATA", "CONTENT_LIGHT_LEVEL", "DYNAMIC_HDR_PLUS"];
        return string.Join(",", types.Select(t => "sidedata=mode=delete:type=" + t));
    }

    public const string ZscaleTonemap ="zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv";

    /// <summary>Vulkan-Gerät „vk“ für libplacebo (vor -i).</summary>
    public static readonly string[] PlaceboDevice = ["-init_hw_device", "vulkan=vk", "-filter_hw_device", "vk"];

    /// <summary>Dekodierung über Vulkan; die Bilder bleiben bis libplacebo auf der Karte. Kann der Dekoder den Codec nicht, dekodiert ffmpeg selbst auf dem Prozessor weiter.</summary>
    public static readonly string[] VulkanDecode = ["-hwaccel", "vulkan", "-hwaccel_device", "vk", "-hwaccel_output_format", "vulkan"];

    /// <summary>
    /// HDR → SDR (BT.709, begrenzter Bereich) mit libplacebo; mit maxW/maxH &gt; 0 zugleich verkleinert wie scale=…:force_original_aspect_ratio=decrease.
    /// Ergebnis sind Vulkan-Bilder, hwdownload holt sie in den Arbeitsspeicher (danach muss format=… folgen).
    /// </summary>
    public static string PlaceboTonemap(int maxW, int maxH, string pixFmt)
    {
        var size = maxW > 0 && maxH > 0 ? $"w={I(maxW)}:h={I(maxH)}:force_original_aspect_ratio=decrease:force_divisible_by=2:" : "";
        return $"libplacebo={size}tonemapping=bt.2390:colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv:format={pixFmt},hwdownload";
    }

    /// <summary>
    /// Kann der NVIDIA-Dekoder dem Encoder die Bilder direkt liefern (ohne Umwandlung des Pixelformats)?
    /// 8 Bit 4:2:0 für 8-Bit-Ziele, 10 Bit 4:2:0 für 10-Bit-Ziele; H.264 nur in 8 Bit (NVDEC kann kein High 10).
    /// Gedrehte Videos brauchen den transpose-Filter und bleiben deshalb auf dem Prozessor.
    /// </summary>
    public static bool NvdecFeedsEncoder(StreamInfo v, bool tenBit)
    {
        if (v.Rotation != 0 || v.IsInterlaced || v.Width <= 0 || v.Height <= 0) return false;
        var codec = v.CodecName.ToLowerInvariant();
        // Außerhalb der NVDEC-Bildgrößen bricht ffmpeg ab; der Rückfall auf den Prozessor kostet dann einen ganzen Versuch.
        if (!Planner.NvdecSizeOk(codec, v.Width, v.Height)) return false;
        return tenBit
            ? v.PixFmt == "yuv420p10le" && codec is "hevc" or "av1" or "vp9"
            : v.PixFmt == "yuv420p" && codec is "h264" or "hevc" or "av1" or "vp9" or "mpeg2video";
    }

    public static bool IsCompatibleH264(MediaInfo m) => m.Video is { } v
        && v.CodecName.Equals("h264", StringComparison.OrdinalIgnoreCase)
        && v.PixFmt is "yuv420p" or "yuvj420p"
        && Math.Max(v.DisplayWidth, v.DisplayHeight) <= 1920 && Math.Min(v.DisplayWidth, v.DisplayHeight) <= 1080
        && !v.IsInterlaced && m.Hdr == HdrKind.None;

    private static ConvertPlan PlanAudioOnly(MediaInfo m, ConvertTarget target)
    {
        var a = MainAudio(m, decodableOnly: true);
        if (a is null) return ConvertPlan.Fail(L.T("Keine Tonspur gefunden.", "No audio track found."));
        if (!AudioPlanner.CanDecode(a)) return ConvertPlan.Fail(L.T($"Tonspur nicht lesbar ({CodecName(a.CodecName)}), z.B. AC-4/MPEG-H.", $"Audio track cannot be decoded ({CodecName(a.CodecName)}), e.g. AC-4/MPEG-H."));
        // Titelbild (Cover) mitnehmen: MP3 und FLAC können JPEG/PNG einbetten. Bei M4A nur ein Hinweis.
        var cover = m.Streams.FirstOrDefault(s => s.AttachedPic && s.CodecName is "mjpeg" or "png");
        var keepCover = cover is not null && target is ConvertTarget.AudioMp3 or ConvertTarget.AudioFlac;
        var output = new List<string> { "-map", "0:" + I(a.Index) };
        output.AddRange(keepCover ? ["-map", "0:" + I(cover!.Index), "-c:v", "copy", "-disposition:v", "attached_pic"] : ["-vn"]);
        output.AddRange(["-sn", "-dn", "-map_metadata", "0"]);
        var changes = new List<string>();
        var warnings = new List<string>();
        if (keepCover) changes.Add(L.T("Titelbild übernommen", "cover kept"));
        else if (m.Streams.Any(s => s.AttachedPic)) warnings.Add(L.T("Titelbild entfällt", "cover is dropped"));
        var ch = a.Channels <= 0 ? 2 : a.Channels;
        var audioCopied = false;
        switch (target)
        {
            case ConvertTarget.AudioMp3:
                output.AddRange(["-c:a", "libmp3lame", "-q:a", "2"]);
                if (ch > 2) output.AddRange(["-ac", "2"]);
                changes.Add($"{CodecName(a.CodecName)} → MP3{(ch > 2 ? " Stereo" : "")}");
                break;
            case ConvertTarget.AudioM4a:
                if (a.CodecName == "aac" && ch <= 2) { output.AddRange(["-c:a", "copy"]); audioCopied = true; changes.Add(L.T("AAC kopiert", "AAC copied")); }
                else
                {
                    output.AddRange(["-c:a", "aac", "-b:a", "192k"]);
                    if (ch > 2) output.AddRange(["-ac", "2"]);
                    changes.Add($"{CodecName(a.CodecName)} → AAC{(ch > 2 ? " Stereo" : "")}");
                }
                output.AddRange(["-movflags", "+faststart", "-map_chapters", "0"]);
                break;
            default:
                if (a.CodecName == "flac") { output.AddRange(["-c:a", "copy"]); audioCopied = true; changes.Add(L.T("FLAC kopiert", "FLAC copied")); }
                else
                {
                    output.AddRange(["-c:a", "flac"]);
                    changes.Add($"{CodecName(a.CodecName)} → FLAC");
                }
                break;
        }
        var count = m.Audio.Count();
        if (count > 1) changes.Add(L.T($"Tonspur „{TrackName(a)}“ von {count}", $"audio track “{TrackName(a)}” of {count}"));
        return new ConvertPlan
        {
            Extension = Extension(target), Output = output, Changes = changes, Warnings = warnings,
            HasVideo = false, AudioCount = 1, Encodes = !audioCopied,
        };
    }

    public static string TrackName(StreamInfo a)
    {
        var lang = Languages.Display(a.Language);
        if (a.Title.Length > 0) return a.Title;
        return lang.Length > 0 ? $"{lang}, {CodecName(a.CodecName)}" : CodecName(a.CodecName);
    }

    public static string PixFmt(string encoder, bool tenBit) => encoder switch
    {
        "libx264" => "yuv420p",
        "libx265" or "libsvtav1" => tenBit ? "yuv420p10le" : "yuv420p",
        _ when encoder.EndsWith("_amf", StringComparison.Ordinal) || encoder.EndsWith("_qsv", StringComparison.Ordinal) => tenBit ? "p010le" : "nv12",
        _ => tenBit ? "p010le" : "yuv420p",
    };

    public static int QualityFor(ConvertTarget t, string encoder) => (t, encoder) switch
    {
        (ConvertTarget.Mobile, _) => 25,
        (ConvertTarget.Apple, "libx265") => 23,
        (ConvertTarget.Apple, _) => 24,
        (ConvertTarget.Av1, "libsvtav1") => 32,
        (ConvertTarget.Av1, _) => 32,
        _ => 21,
    };

    public static bool NeedsLevelLabel(string encoder) => encoder is "hevc_nvenc" or "hevc_amf";

    public static string? VideoBitstreamFilters(string encoder, bool stripDolbyVision, HevcLevel.Level? level)
    {
        var chain = new List<string>();
        if (stripDolbyVision) chain.Add("dovi_rpu=strip=1");
        if (level is not null && NeedsLevelLabel(encoder)) chain.Add("hevc_metadata=level=" + I(level.Idc));
        return chain.Count == 0 ? null : string.Join(",", chain);
    }

    public static List<string> VideoEncoderArgs(string encoder, ConvertTarget target, bool tenBit, HevcLevel.Level? level = null)
    {
        var q = QualityFor(target, encoder);
        var hevc = encoder.StartsWith("hevc", StringComparison.Ordinal) || encoder == "libx265";
        var av1 = encoder.StartsWith("av1", StringComparison.Ordinal) || encoder == "libsvtav1";
        var profile = av1 ? null : hevc ? (tenBit ? "main10" : "main") : "high";
        var a = new List<string> { "-c:v", encoder };
        switch (encoder)
        {
            case "libx264":
                a.AddRange(["-preset", "medium", "-crf", I(q)]);
                break;
            case "libx265":
                a.AddRange(["-preset", "medium", "-crf", I(q), "-x265-params", "log-level=error"]);
                break;
            case "libsvtav1":
                a.AddRange(["-preset", "8", "-crf", I(q)]);
                break;
            case var e when e.EndsWith("_nvenc", StringComparison.Ordinal):
                a.AddRange(["-preset", "p5", "-tune", "hq", "-rc", "vbr", "-cq", I(q), "-b:v", "0", "-spatial-aq", "1"]);
                break;
            case var e when e.EndsWith("_qsv", StringComparison.Ordinal):
                a.AddRange(["-preset", "medium", "-global_quality", I(q)]);
                break;
            case var e when e.EndsWith("_amf", StringComparison.Ordinal):
                a.AddRange(["-usage", "transcoding", "-quality", "quality", "-rc", "cqp", "-qp_i", I(q - 1), "-qp_p", I(q + 1)]);
                if (hevc) a.AddRange(["-bf", "0"]);
                if (hevc && level is not null) a.AddRange(["-level:v", level.Name]);
                break;
        }
        if (profile is not null) a.AddRange(["-profile:v", profile]);
        return a;
    }

    private static readonly HashSet<char> InvalidNameChars = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    public static string OutputPath(string source, string? baseDir, string? outputDir, bool keepStructure, ConvertTarget target, string suffix)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(source);
        var dir = System.IO.Path.GetDirectoryName(source) ?? "";
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            dir = outputDir;
            if (keepStructure && !string.IsNullOrEmpty(baseDir))
            {
                var rel = System.IO.Path.GetRelativePath(baseDir, System.IO.Path.GetDirectoryName(source) ?? baseDir);
                if (rel != "." && !rel.StartsWith("..", StringComparison.Ordinal) && !System.IO.Path.IsPathRooted(rel)) dir = System.IO.Path.Combine(outputDir, rel);
            }
        }
        suffix = new string((suffix ?? "").Where(c => !InvalidNameChars.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimEnd('.');
        var file = name + (suffix.Length > 0 ? " " + suffix : "") + Extension(target);
        var path = System.IO.Path.Combine(dir, file);
        if (string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
            path = System.IO.Path.Combine(dir, $"{name} ({Tag(target)}){Extension(target)}");
        return path;
    }
}
