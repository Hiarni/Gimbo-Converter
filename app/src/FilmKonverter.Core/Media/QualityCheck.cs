using System.Globalization;
using System.Text.RegularExpressions;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Media;

public sealed record SsimResult(double Average, double Worst, int Samples)
{
    public string Text => L.T(
        $"SSIM {Average.ToString("0.000", Fmt.De)} (schlechteste Stelle {Worst.ToString("0.000", Fmt.De)}, {Samples} Stichproben)",
        $"SSIM {Average.ToString("0.000", Fmt.De)} (worst spot {Worst.ToString("0.000", Fmt.De)}, {Samples} samples)");
}

public static partial class QualityCheck
{
    [GeneratedRegex(@"All:(?<v>[0-9.]+)")]
    private static partial Regex SsimAll();

    // Startet einen Messlauf mit den übergebenen ffmpeg-Argumenten und liefert dessen stderr.
    // Läufe (Bibliothek, Test) reichen hier ihren eigenen Start herein: angemeldet, pausierbar und mit ihrer Priorität.
    public delegate Task<string> FfmpegRunner(IReadOnlyList<string> args, CancellationToken ct);

    /// <summary>
    /// SSIM zwischen Quelle (ab <paramref name="sourceOffset"/>) und Ausgabe an <paramref name="samples"/> Stellen.
    /// <paramref name="sourceSeeksByTimestamps"/>: Quelle ist MPEG-TS/-PS (ungenaue Suche); null = selbst per ffprobe ermitteln.
    /// </summary>
    public static async Task<SsimResult?> MeasureAsync(FfmpegTools tools, string source, string output, EncodePlan plan,
        int outWidth, int outHeight, double sourceOffset, double outputDuration, int samples, CancellationToken ct, double sampleSeconds = 5,
        FfmpegRunner? run = null, bool? sourceSeeksByTimestamps = null, double? encodeOrigin = null)
    {
        run ??= async (args, token) => (await ProcessRunner.RunAsync(tools.FfmpegPath, args, TimeSpan.FromMinutes(5), token).ConfigureAwait(false)).StdErr;
        if (plan.VideoCopy || outWidth <= 0 || outHeight <= 0 || outputDuration <= 2) return null;
        samples = Math.Clamp(samples, 1, 10);
        var len = Math.Clamp(sampleSeconds, 1, Math.Max(1, outputDuration));
        var inexact = sourceSeeksByTimestamps ?? await IsTimestampFormatAsync(tools, source, ct).ConfigureAwait(false);
        var grid = Math.Max(Fmt.ParseRate(plan.Video.AvgFrameRate), plan.OutputFps);
        var values = new List<double>();
        for (var i = 0; i < samples; i++)
        {
            ct.ThrowIfCancellationRequested();
            var t = Math.Max(0, outputDuration * (i + 1) / (samples + 1) - len / 2);
            if (t + len > outputDuration) t = Math.Max(0, outputDuration - len);
            // Senkt das Profil die Bildrate, behält die Kodierung ein festes Raster von Quellbildern. Die Probe muss genau auf so
            // einem Bild beginnen, sonst vergleicht sie jedes Mal das Nachbarbild (SSIM fällt bei Bewegung, Kodierung verworfen).
            var src = Fmt.ParseRate(plan.Video.AvgFrameRate);
            // Das Raster der Kodierung beginnt an ihrem Sprungpunkt (TS-Proben: vor dem Ausschnitt), nicht unbedingt bei Ausgabezeit 0.
            var lead = sourceOffset - (encodeOrigin ?? sourceOffset);
            t = plan.OutputFps > 0 && src > plan.OutputFps * 1.01 ? OnOutputGrid(t + lead, plan.OutputFps, src) - lead : MidFrame(t, grid);
            double? seek = inexact ? await TimestampSeekPointAsync(tools, source, plan.Video.Index, sourceOffset + t, ct).ConfigureAwait(false) : null;
            var stderr = await run(Args(source, output, plan, outWidth, outHeight, sourceOffset + t, t, len, seek, encodeOrigin), ct).ConfigureAwait(false);
            var m = SsimAll().Matches(stderr).LastOrDefault();
            if (m is not null && double.TryParse(m.Groups["v"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0)
                values.Add(v);
        }
        return values.Count == 0 ? null : new SsimResult(values.Average(), values.Min(), values.Count);
    }

    /// <summary>
    /// Ein Messlauf. Beide Seiten werden nach dem Zuschnitt auf die Bildnummer umgestellt (setpts=N/TB): ssim paart Bilder über
    /// Zeitstempel, und die auf Millisekunden gerundeten MKV-Zeitstempel der Ausgabe träfen sonst bei 23,976/29,97 fps jedes
    /// zweite bis dritte Mal das Nachbarbild der Quelle. ssim=shortest=1: endet eine Seite ein Bild früher (-t und trim runden das
    /// Ende verschieden), wird nicht deren letztes Bild gegen das nächste der anderen Seite verglichen.
    /// <paramref name="timestampSeek"/> (TS/PS-Quellen): -ss vor -i landet dort auf dem nächsten Schlüsselbild nach dem Suchpunkt,
    /// bei langen GOPs Sekunden hinter dem Ziel. Gesucht wird deshalb nur bis zu diesem Punkt davor (siehe
    /// <see cref="TimestampSeekPointAsync"/>), genau geschnitten mit trim im Graphen: Nach -ss tragen die Bilder Zeitstempel
    /// relativ zum Suchpunkt, auch wenn das erste Bild erst später kommt.
    /// </summary>
    public static string[] Args(string source, string output, EncodePlan plan, int outWidth, int outHeight, double sourceStart, double outputStart, double len, double? timestampSeek = null,
        double? encodeOrigin = null)
    {
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        // round(): setpts schneidet sonst ab, ein Takt zu früh kippt bei 50→25 oder 59,94→29,97 die Wahl von fps= (Gleichstand).
        static string Shift(double s) => s == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"setpts=PTS{(s < 0 ? "-" : "+")}round({Math.Abs(s):0.###}/TB),");
        var origin = encodeOrigin ?? sourceStart - outputStart;
        var pre = PreFilter(plan.VideoFilter) is { Length: > 0 } f ? f + "," : "";
        string[] sourceInput;
        var cut = "";
        // Zeitstempel der Quelle auf den Ursprung der Kodierung zurückschieben: fps= wählt Bilder nach absoluten Zeitstempeln,
        // nach -ss zählten sie sonst ab dem Suchpunkt, und bei 50→30 o. ä. käme ein anderes Bild heraus. Mit dem Wert, den -ss bekommt.
        var anchor = Math.Round(sourceStart, 3) - origin;
        if (timestampSeek is double seek)
        {
            seek = Math.Clamp(Math.Round(seek, 3), 0, Math.Max(0, sourceStart));
            var inner = sourceStart - seek;
            sourceInput = seek > 0 ? ["-ss", N(seek), "-t", N(inner + len + 1), "-i", source] : ["-t", N(inner + len + 1), "-i", source];
            cut = string.Create(CultureInfo.InvariantCulture, $"trim=start={inner:0.######}:duration={len:0.######},");
            anchor = seek - origin;
        }
        else sourceInput = ["-ss", N(sourceStart), "-t", N(len), "-i", source];
        var graph = string.Create(CultureInfo.InvariantCulture,
            $"[0:{plan.Video.Index}]{cut}{Shift(anchor)}{pre}setpts=N/TB,scale={outWidth}:{outHeight}:flags=bicubic,format=yuv420p[a];" +
            $"[1:v:0]setpts=N/TB,format=yuv420p[b];[a][b]ssim=shortest=1");
        // "-v info" ausdrücklich: das SSIM-Ergebnis steht auf Info-Ebene, und FfmpegRun stellt vorher "-v error" ein.
        return
        [
            "-v", "info", "-hide_banner", "-nostdin", "-nostats",
            .. sourceInput,
            "-ss", N(outputStart), "-t", N(len), "-i", output,
            "-lavfi", graph, "-f", "null", FfmpegTools.NullTarget,
        ];
    }

    /// <summary>
    /// Verschiebt eine Messstelle (&gt; 0) in die Mitte eines Bildes: liegt sie fast genau auf einem Bild, entschieden die
    /// Rundungen der Zeitstempel (Quelle 1/90000, MKV 1/1000), ob dieses Bild in Quelle und Ausgabe noch dazugehört.
    /// </summary>
    /// <summary>Kurz vor einem Bild des Zielrasters: das erste Quellbild danach ist eines, das die Kodierung behalten hat.</summary>
    public static double OnOutputGrid(double t, double outFps, double srcFps) =>
        t <= 0 || !(outFps > 0) || !(srcFps > 0) ? t : (Math.Floor(t * outFps) + 1) / outFps - 0.5 / srcFps;

    public static double MidFrame(double t, double fps) =>
        t <= 0 || !(fps > 0) || double.IsInfinity(fps) ? t : (Math.Floor(t * fps) + 0.5) / fps;

    /// <summary>Abstände vor dem Ziel, ab denen in TS/PS-Quellen gesucht wird, bis das erste Bild nicht hinter dem Ziel liegt.</summary>
    public static readonly double[] TimestampSeekMargins = [10, 30, 90];

    /// <summary>
    /// Suchpunkt für eine TS/PS-Quelle, ab dem ffmpeg mit -ss vor -i spätestens beim Bild an <paramref name="target"/> (Sekunden ab
    /// Dateianfang wie bei -ss) zu dekodieren beginnt. Probiert die Abstände aus <see cref="TimestampSeekMargins"/> und prüft
    /// jeweils mit einem Einzelbild, wo ffmpeg landet; 0 (von vorn) ist immer richtig, aber langsam.
    /// </summary>
    public static async Task<double> TimestampSeekPointAsync(FfmpegTools tools, string source, int videoIndex, double target, CancellationToken ct)
    {
        foreach (var margin in TimestampSeekMargins)
        {
            var seek = Math.Round(target - margin, 3);
            if (seek <= 0) return 0;
            if (await FirstFrameAfterSeekAsync(tools, source, videoIndex, seek, ct).ConfigureAwait(false) is double first && seek + first <= target + 0.0005)
                return seek;
        }
        return 0;
    }

    [GeneratedRegex(@"pts_time:(?<t>-?[0-9.]+)")]
    private static partial Regex PtsTime();

    // Zeit (relativ zum Suchpunkt) des ersten Bildes, das ffmpeg nach -ss vor -i liefert; null, wenn nicht ermittelbar.
    private static async Task<double?> FirstFrameAfterSeekAsync(FfmpegTools tools, string source, int videoIndex, double seek, CancellationToken ct)
    {
        try
        {
            var r = await ProcessRunner.RunAsync(tools.FfmpegPath,
            [
                "-hide_banner", "-nostdin", "-nostats", "-v", "info", "-ss", seek.ToString("0.###", CultureInfo.InvariantCulture), "-i", source,
                "-map", "0:" + videoIndex.ToString(CultureInfo.InvariantCulture), "-vf", "showinfo", "-frames:v", "1", "-f", "null", FfmpegTools.NullTarget,
            ], TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
            var m = PtsTime().Match(r.StdErr);
            return m.Success && double.TryParse(m.Groups["t"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>MPEG-TS/-PS (wie <see cref="MediaInfo.DurationFromTimestamps"/>): Suche mit -ss vor -i ist dort nicht bildgenau.</summary>
    public static async Task<bool> IsTimestampFormatAsync(FfmpegTools tools, string file, CancellationToken ct)
    {
        try
        {
            var r = await ProcessRunner.RunAsync(tools.FfprobePath, ["-v", "error", "-show_entries", "format=format_name", "-of", "default=nw=1:nk=1", file],
                TimeSpan.FromMinutes(1), ct).ConfigureAwait(false);
            return new MediaInfo { FormatName = r.StdOut.Trim() }.DurationFromTimestamps;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    // Die Kette des Plans für die Quelle nachbilden, aber auf dem Prozessor: der Vergleich dekodiert ohne Grafikkarte.
    // GPU-Kette: bwdif_cuda wird bwdif, scale_cuda entfällt (skaliert wird danach ohnehin auf die Ausgabegröße).
    public static string PreFilter(string? videoFilter)
    {
        if (string.IsNullOrEmpty(videoFilter)) return "";
        var parts = new List<string>();
        foreach (var raw in videoFilter.Split(','))
        {
            var f = raw.Trim();
            if (f.Length == 0 || f.StartsWith("scale_cuda", StringComparison.Ordinal)) continue;
            if (f.StartsWith("bwdif_cuda", StringComparison.Ordinal)) f = "bwdif" + f["bwdif_cuda".Length..];
            else if (f == "format=nv12") f = "null";
            parts.Add(f);
        }
        return string.Join(",", parts);
    }

    public static async Task<bool> ExtractFrameAsync(FfmpegTools tools, string input, double seconds, int width, int height, string outPng, CancellationToken ct)
    {
        var vf = width > 0 && height > 0
            ? string.Create(CultureInfo.InvariantCulture, $"bwdif=deint=interlaced,scale={width}:{height}:flags=lanczos,setsar=1")
            : "bwdif=deint=interlaced,scale=iw*sar:ih,setsar=1";
        string[] args =
        [
            "-hide_banner", "-v", "error", "-nostdin", "-y",
            "-ss", seconds.ToString("0.###", CultureInfo.InvariantCulture), "-i", input,
            "-map", "0:v:0", "-frames:v", "1", "-vf", vf, outPng,
        ];
        var r = await ProcessRunner.RunAsync(tools.FfmpegPath, args, TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        return r.ExitCode == 0 && File.Exists(outPng);
    }
}
