using System.Globalization;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Encoding;

public static class ArgsBuilder
{
    private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

    public static readonly string[] StatsTags =
    [
        "BPS", "BPS-eng", "NUMBER_OF_BYTES", "NUMBER_OF_BYTES-eng", "NUMBER_OF_FRAMES", "NUMBER_OF_FRAMES-eng",
        "_STATISTICS_TAGS", "_STATISTICS_TAGS-eng", "_STATISTICS_WRITING_APP", "_STATISTICS_WRITING_APP-eng",
        "_STATISTICS_WRITING_DATE_UTC", "_STATISTICS_WRITING_DATE_UTC-eng",
    ];

    public static List<string> BuildEncode(Profile p, EncodePlan plan, string input, string output, IEnumerable<string>? preInput = null)
    {
        var a = new List<string> { "-hide_banner", "-y" };
        if (p.Encoder == EncoderKind.Amf)
            a.AddRange(["-analyzeduration", "100M", "-probesize", "100M"]);
        if (!plan.VideoCopy && plan.HwFrames == Planner.CudaHwFrames) a.AddRange(CudaInput);
        else if (p.HardwareDecode && !plan.VideoCopy) a.AddRange(["-hwaccel", "auto"]);
        if (preInput is not null) a.AddRange(preInput);
        if (plan.VideoCopy && System.IO.Path.GetExtension(input).ToLowerInvariant() is ".avi" or ".divx" or ".xvid") a.AddRange(["-fflags", "+genpts"]);
        a.AddRange(["-i", input]);

        a.AddRange(["-map", "0:" + I(plan.Video.Index)]);
        foreach (var t in plan.ExtraVideo) a.AddRange(["-map", "0:" + I(t)]);
        if (plan.Audio.AllMapped) a.AddRange(["-map", "0:a?"]);
        else foreach (var t in plan.Audio.Tracks) a.AddRange(["-map", "0:" + I(t.SourceIndex)]);
        if (plan.Subs.AllMapped) a.AddRange(["-map", "0:s?"]);
        else foreach (var t in plan.Subs.Tracks) a.AddRange(["-map", "0:" + I(t.SourceIndex)]);
        foreach (var t in plan.AttachmentIndexes) a.AddRange(["-map", "0:" + I(t)]);
        a.AddRange(["-map_metadata", "0", "-map_chapters", "0"]);
        if (plan.VideoFilter is not null && !plan.VideoCopy) a.AddRange(["-vf", plan.VideoFilter]);

        var bsf = new List<string>();
        // dovi_rpu kann HEVC und AV1 bereinigen.
        if (!plan.VideoCopy && plan.Video.HasDolbyVision) bsf.Add("dovi_rpu=strip=1");
        var av1 = p.IsAv1;
        // GPU-Kette: das Format kommt schon aus scale_cuda (nv12/p010le), ein -pix_fmt würde die Bilder zurück in den Speicher holen.
        string[] pix = plan.HwFrames is not null ? [] : ["-pix_fmt", plan.PixFmtOut];

        switch (plan.VideoCopy ? (EncoderKind)(-1) : p.Encoder)
        {
            case (EncoderKind)(-1):
                a.AddRange(["-c:v", "copy"]);
                if (plan.FixLevel is { } fix) bsf.Add("hevc_metadata=level=" + I(fix.Idc));
                if (plan.Video.CodecName.Equals("mpeg4", StringComparison.OrdinalIgnoreCase)) bsf.Add("mpeg4_unpack_bframes");
                break;
            case EncoderKind.Nvenc:
                a.AddRange([
                    "-c:v", av1 ? "av1_nvenc" : "hevc_nvenc",
                    "-preset", p.NvencPreset,
                    "-tune", "hq",
                    "-rc", "vbr",
                    "-cq", I(p.Quality),
                    "-b:v", "0",
                ]);
                // av1_nvenc kennt kein -profile (Main ergibt sich aus 8/10 Bit 4:2:0).
                if (!av1) a.AddRange(["-profile:v", plan.CodecProfile]);
                a.AddRange(pix);
                a.AddRange(["-spatial-aq", "1"]);
                if (!p.NvencLegacy) a.AddRange(["-temporal-aq", "1"]);
                a.AddRange(["-aq-strength", I(p.AqStrength), "-rc-lookahead", I(p.Lookahead)]);
                a.AddRange(p.NvencLegacy ? ["-bf", "0"] : ["-bf", "3", "-b_ref_mode", "middle"]);
                if (!av1) bsf.Add(LevelLabel(p, plan));
                break;
            case EncoderKind.Amf:
                var ten = plan.BitDepth == 10;
                a.AddRange([
                    "-c:v", av1 ? "av1_amf" : "hevc_amf",
                    "-usage", "transcoding",
                    "-quality", "quality",
                    "-rc", "cqp",
                    "-qp_i", I(av1 ? Av1AmfQ(p.QpI) : p.QpI),
                    "-qp_p", I(av1 ? Av1AmfQ(p.QpP) : p.QpP),
                    "-profile:v", av1 ? "main" : ten ? "main10" : "main",
                    "-pix_fmt", ten ? "p010le" : "nv12",
                ]);
                // av1_amf: B-Frames brauchen -max_b_frames (sonst wirkt -bf nicht) und ein eigenes -qp_b, sonst nimmt der Treiber
                // seinen Standard-QP und Profil/Zielqualität wirken nicht auf sie. hevc_amf kennt keine B-Frame-Optionen: -bf 0.
                a.AddRange(av1 && plan.AmfBFrames ? AmfAv1BFrameArgs(p.QpP) : ["-bf", "0"]);
                if (!av1)
                {
                    a.AddRange(["-level:v", plan.TargetLevel(p).Name]);
                    bsf.Add(LevelLabel(p, plan));
                }
                break;
            case EncoderKind.Qsv:
                a.AddRange([
                    "-c:v", av1 ? "av1_qsv" : "hevc_qsv",
                    "-preset", p.QsvPreset,
                    "-global_quality", I(p.Quality),
                ]);
                if (!av1) a.AddRange(["-profile:v", plan.CodecProfile]);
                a.AddRange(pix);
                break;
            default:
                if (av1)
                {
                    a.AddRange([
                        "-c:v", "libsvtav1",
                        "-preset", I(SvtPreset(p.CpuPreset)),
                        "-crf", I(p.Quality),
                    ]);
                    a.AddRange(pix);
                    break;
                }
                a.AddRange([
                    "-c:v", "libx265",
                    "-preset", p.CpuPreset,
                    "-crf", I(p.Quality),
                    "-profile:v", plan.CodecProfile,
                    "-pix_fmt", plan.PixFmtOut,
                    "-x265-params", "log-level=error",
                ]);
                break;
        }

        if (bsf.Count > 0) a.AddRange([plan.ExtraVideo.Count > 0 ? "-bsf:v:0" : "-bsf:v", string.Join(",", bsf)]);

        if (!plan.VideoCopy) foreach (var tag in StatsTags) a.AddRange(["-metadata:s:v:0", tag + "="]);
        foreach (var t in plan.Audio.Tracks.Where(t => t.Convert))
            foreach (var tag in StatsTags) a.AddRange([$"-metadata:s:a:{t.OutputIndex}", tag + "="]);

        a.AddRange(["-c:a", "copy"]);
        a.AddRange(plan.Audio.Args());
        a.AddRange(["-c:s", "copy"]);
        a.AddRange(plan.Subs.Args());
        if (plan.AttachmentIndexes.Count > 0 || plan.Covers.Count > 0) a.AddRange(["-c:t", "copy"]);
        for (var k = 0; k < plan.Covers.Count; k++)
        {
            var c = plan.Covers[k];
            var spec = "-metadata:s:t:" + I(plan.AttachmentIndexes.Count + k);
            a.AddRange(["-attach", c.File, spec, "mimetype=" + c.MimeType, spec, "filename=" + c.FileName]);
            if (c.Title.Length > 0) a.AddRange([spec, "title=" + c.Title]);
        }
        a.AddRange(["-max_muxing_queue_size", "9999", output]);
        return a;
    }

    private static string LevelLabel(Profile p, EncodePlan plan) => "hevc_metadata=level=" + I(plan.TargetLevel(p).Idc);

    public static readonly string[] CudaInput = ["-hwaccel", "cuda", "-hwaccel_output_format", "cuda"];

    // AMF AV1 rechnet in Quantisierungsindex 0–255, die Profile in HEVC-QP 0–51: etwa Faktor 5.
    public static int Av1AmfQ(int hevcQp) => Math.Clamp(hevcQp * 5, 0, 255);

    // B-Frames zwei HEVC-Stufen gröber als P-Frames (übliche Staffelung), auf der AV1-Skala.
    public const int AmfBQpOffset = 2;

    public static string[] AmfAv1BFrameArgs(int qpP) =>
        ["-qp_b", I(Av1AmfQ(qpP + AmfBQpOffset)), "-max_b_frames", "3", "-bf", "3"];

    // SVT-AV1: 6 = gründlich, 8 = schnell; die x265-Namen des Profils grob übertragen.
    public static int SvtPreset(string x265Preset) => x265Preset switch
    {
        "veryslow" or "slower" or "slow" => 6,
        "medium" => 7,
        _ => 8,
    };

    public static List<string> DecodeErrors(IEnumerable<string> lines) =>
        lines.Where(l => !l.TrimStart().StartsWith("[null @", StringComparison.Ordinal)).ToList();

    // hwaccel "cuda": dekodiert auf der NVIDIA-Karte (deutlich schneller). Fehlermeldungen zur Hardware selbst
    // (siehe IsHwaccelFailure) heißen: noch einmal mit dem Prozessor prüfen.
    public static List<string> BuildDecodeTest(string file, bool full, string nullTarget, string? hwaccel = null)
    {
        var a = new List<string> { "-hide_banner", "-v", "error" };
        if (hwaccel == Planner.CudaHwFrames) a.AddRange(CudaInput);
        a.AddRange(["-i", file, "-map", "0:v:0"]);
        if (!full) a.AddRange(["-frames:v", "10"]);
        a.AddRange(["-f", "null", nullTarget]);
        return a;
    }

    // Meldungen, bei denen die Hardware-Dekodierung (nicht die Datei) das Problem ist.
    public static bool IsHwaccelFailure(IEnumerable<string> lines) => lines.Any(l =>
        l.Contains("hwaccel", StringComparison.OrdinalIgnoreCase)
        || l.Contains("cuda", StringComparison.OrdinalIgnoreCase)
        || l.Contains("nvdec", StringComparison.OrdinalIgnoreCase)
        || l.Contains("Hardware is lacking", StringComparison.OrdinalIgnoreCase)
        || l.Contains("hardware device", StringComparison.OrdinalIgnoreCase)
        || l.Contains("Device creation failed", StringComparison.OrdinalIgnoreCase));
}
