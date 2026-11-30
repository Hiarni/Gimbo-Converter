using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Media;

public sealed partial class FfmpegTools
{
    public string Folder { get; }
    public string FfmpegPath { get; }
    public string FfprobePath { get; }
    public string Version { get; private set; } = "";
    public HashSet<string> Encoders { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Bsfs { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int Major => MajorOf(Version);

    public static int MajorOf(string? version)
    {
        version ??= "";
        if (version.StartsWith("N-", StringComparison.Ordinal)) return 99;
        if (FfmpegLocator.ParseVersion(version) is { } v) return v.Major;
        var digits = new string(version.TakeWhile(char.IsAsciiDigit).ToArray());
        return int.TryParse(digits, out var m) ? m : 0;
    }

    public bool CanStripDolbyVision => Bsfs.Contains("dovi_rpu");

    public static string NullTarget => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    private static string ExeName(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;

    private FfmpegTools(string folder)
    {
        Folder = folder;
        FfmpegPath = Path.Combine(folder, ExeName("ffmpeg"));
        FfprobePath = Path.Combine(folder, ExeName("ffprobe"));
    }

    public static async Task<FfmpegTools?> TryLoadAsync(string folder, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        var t = new FfmpegTools(folder);
        if (!File.Exists(t.FfmpegPath) || !File.Exists(t.FfprobePath)) return null;
        try
        {
            var ver = await ProcessRunner.RunAsync(t.FfmpegPath, ["-hide_banner", "-version"], TimeSpan.FromSeconds(20), ct);
            var m = VersionRegex().Match(ver.StdOut);
            t.Version = m.Success ? m.Groups[1].Value : L.T("unbekannt", "unknown");
            var enc = await ProcessRunner.RunAsync(t.FfmpegPath, ["-hide_banner", "-encoders"], TimeSpan.FromSeconds(20), ct);
            foreach (var line in enc.StdOut.Split('\n'))
            {
                var parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[0].Length == 6) t.Encoders.Add(parts[1]);
            }
            try
            {
                var bsf = await ProcessRunner.RunAsync(t.FfmpegPath, ["-hide_banner", "-bsfs"], TimeSpan.FromSeconds(20), ct);
                foreach (var line in bsf.StdOut.Split('\n').Select(l => l.Trim()))
                    if (line.Length > 0 && !line.Contains(' ') && !line.EndsWith(':')) t.Bsfs.Add(line);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
            return t;
        }
        catch
        {
            return null;
        }
    }

    [GeneratedRegex(@"ffmpeg version (\S+)")]
    private static partial Regex VersionRegex();

    public static string EncoderName(EncoderKind k) => k switch
    {
        EncoderKind.Nvenc => "hevc_nvenc",
        EncoderKind.Amf => "hevc_amf",
        EncoderKind.Qsv => "hevc_qsv",
        _ => "libx265",
    };

    public static string EncoderName(EncoderKind k, VideoCodec codec) => codec != VideoCodec.Av1 ? EncoderName(k) : k switch
    {
        EncoderKind.Nvenc => "av1_nvenc",
        EncoderKind.Amf => "av1_amf",
        EncoderKind.Qsv => "av1_qsv",
        _ => "libsvtav1",
    };

    public static string EncoderName(Profile p) => EncoderName(p.Encoder, p.TargetCodec);

    public bool HasEncoder(EncoderKind k) => Encoders.Contains(EncoderName(k));

    public bool HasEncoder(Profile p) => Encoders.Contains(EncoderName(p));

    // ---------------- Fähigkeiten für die Bibliothek (je Encoder und Codec einmal geprüft) ----------------

    private readonly ConcurrentDictionary<string, Lazy<Task<Encoding.EncodeCaps>>> _caps = new();
    private Lazy<Task<HashSet<string>>>? _filters;

    public Task<HashSet<string>> FiltersAsync(CancellationToken ct = default)
    {
        var lazy = _filters ??= new Lazy<Task<HashSet<string>>>(() => LoadFiltersAsync());
        return ct.CanBeCanceled ? lazy.Value.WaitAsync(ct) : lazy.Value;
    }

    private async Task<HashSet<string>> LoadFiltersAsync()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var r = await ProcessRunner.RunAsync(FfmpegPath, ["-hide_banner", "-filters"], TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            foreach (var line in r.StdOut.Split('\n'))
            {
                var parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2) set.Add(parts[1]);
            }
        }
        catch (Exception) { }
        return set;
    }

    public Task<Encoding.EncodeCaps> EncodeCapsAsync(Profile p, CancellationToken ct = default)
    {
        var key = p.Encoder + "|" + p.TargetCodec;
        var lazy = _caps.GetOrAdd(key, _ => new Lazy<Task<Encoding.EncodeCaps>>(() => DetectCapsAsync(p.Encoder, p.TargetCodec)));
        return ct.CanBeCanceled ? lazy.Value.WaitAsync(ct) : lazy.Value;
    }

    // Ohne CancellationToken, damit ein Abbruch nicht das gemerkte Ergebnis verdirbt.
    private async Task<Encoding.EncodeCaps> DetectCapsAsync(EncoderKind kind, VideoCodec codec)
    {
        var filters = await FiltersAsync().ConfigureAwait(false);
        var caps = new Encoding.EncodeCaps { CudaFilters = filters.Contains("scale_cuda") && filters.Contains("bwdif_cuda") };
        var name = EncoderName(kind, codec);
        if (codec == VideoCodec.Av1)
        {
            if (!Encoders.Contains(name))
                caps = caps with { Av1 = false, Av1Message = Av1Text(kind, L.T($"Dieses ffmpeg ({Version}) kennt {name} nicht.", $"This ffmpeg ({Version}) does not know {name}.")) };
            else if ((await TestCodecAsync(name, tenBit: kind == EncoderKind.Cpu).ConfigureAwait(false)) is { Ok: false } t)
                caps = caps with { Av1 = false, Av1Message = Av1Text(kind, t.Message) };
        }
        if (kind == EncoderKind.Amf && Encoders.Contains(name))
        {
            var ten = (await TestCodecAsync(name, tenBit: true).ConfigureAwait(false)).Ok;
            var bf = (await TestCodecAsync(name, extra: ["-bf", "3"]).ConfigureAwait(false)).Ok;
            caps = caps with { AmfTenBit = ten, AmfHdr = ten && Major >= 8, AmfBFrames = bf };
        }
        return caps;
    }

    public static string Av1Text(EncoderKind kind, string detail)
    {
        var need = kind switch
        {
            EncoderKind.Nvenc => L.T("NVIDIA kodiert AV1 erst ab RTX 40", "NVIDIA encodes AV1 from RTX 40 on"),
            EncoderKind.Amf => L.T("AMD kodiert AV1 erst ab Radeon RX 7000", "AMD encodes AV1 from Radeon RX 7000 on"),
            EncoderKind.Qsv => L.T("Intel kodiert AV1 erst ab Arc bzw. Core Ultra", "Intel encodes AV1 from Arc or Core Ultra on"),
            _ => L.T("SVT-AV1 fehlt in diesem ffmpeg", "SVT-AV1 is missing in this ffmpeg"),
        };
        return L.T($"AV1 läuft auf diesem PC nicht ({need}). Im Profil HEVC wählen. ", $"AV1 does not work on this PC ({need}). Choose HEVC in the profile. ") + detail;
    }

    public async Task<(bool Ok, string Message)> TestEncoderAsync(EncoderKind k, CancellationToken ct = default)
    {
        var pix = k == EncoderKind.Amf ? "nv12" : "yuv420p";
        ProcessResult r;
        try
        {
            r = await ProcessRunner.RunAsync(FfmpegPath,
                ["-hide_banner", "-v", "error", "-nostdin", "-f", "lavfi", "-i", "color=black:s=640x360:d=0.5",
                 "-pix_fmt", pix, "-c:v", EncoderName(k), "-f", "null", NullTarget],
                TimeSpan.FromSeconds(60), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, ex.Message);
        }
        var err = r.StdErr.Trim();
        return r.ExitCode == 0 ? (true, L.T("funktioniert", "works")) : (false, string.IsNullOrEmpty(err) ? $"Exit-Code {r.ExitCode}" : err.Split('\n').Last().Trim());
    }

    public async Task<(bool Ok, string Message)> TestCodecAsync(string encoder, CancellationToken ct = default, bool tenBit = false, IEnumerable<string>? extra = null)
    {
        var cpu = encoder.StartsWith("lib", StringComparison.Ordinal);
        var pix = tenBit ? (cpu ? "yuv420p10le" : "p010le")
            : encoder.EndsWith("_amf", StringComparison.Ordinal) || encoder.EndsWith("_qsv", StringComparison.Ordinal) ? "nv12" : "yuv420p";
        List<string> args = ["-hide_banner", "-v", "error", "-nostdin", "-f", "lavfi", "-i", "color=black:s=640x360:d=0.5", "-pix_fmt", pix, "-c:v", encoder];
        if (tenBit && (encoder.StartsWith("hevc", StringComparison.Ordinal) || encoder == "libx265")) args.AddRange(["-profile:v", "main10"]);
        if (extra is not null) args.AddRange(extra);
        args.AddRange(["-f", "null", NullTarget]);
        ProcessResult r;
        try
        {
            r = await ProcessRunner.RunAsync(FfmpegPath, args, TimeSpan.FromSeconds(60), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, ex.Message);
        }
        var err = r.StdErr.Trim();
        return r.ExitCode == 0 ? (true, "") : (false, string.IsNullOrEmpty(err) ? $"Exit-Code {r.ExitCode}" : err.Split('\n').Last().Trim());
    }

    public async Task<(bool Ok, string Message)> TestProfileAsync(Profile p, CancellationToken ct = default)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "gimbo-test-" + Guid.NewGuid().ToString("N")[..8] + ".mkv");
        try
        {
            if (p.IsAv1 && !HasEncoder(p))
                return (false, Av1Text(p.Encoder, L.T($"Dieses ffmpeg ({Version}) kennt {EncoderName(p)} nicht.", $"This ffmpeg ({Version}) does not know {EncoderName(p)}.")));
            var depth = p.Encoder == EncoderKind.Amf ? 8 : p.TenBit || (p.IsAv1 && p.Encoder == EncoderKind.Cpu) ? 10 : 8;
            var pix = depth == 10 ? (p.Encoder == EncoderKind.Cpu ? "yuv420p10le" : "p010le") : (p.Encoder is EncoderKind.Qsv or EncoderKind.Amf ? "nv12" : "yuv420p");
            var video = new StreamInfo { Index = 0, CodecType = "video", CodecName = "rawvideo", Width = 640, Height = 360, PixFmt = "yuv420p" };
            var plan = new Encoding.EncodePlan(video, p.Encoder == EncoderKind.Amf ? "format=nv12" : null, depth, pix, depth == 10 && !p.IsAv1 ? "main10" : "main",
                new Encoding.AudioPlan([]), "", "");
            var test = p.Clone();
            test.HardwareDecode = false;
            var args = Encoding.ArgsBuilder.BuildEncode(test, plan, "testsrc2=size=640x360:rate=24", tmp, ["-f", "lavfi", "-t", "1"]);
            args.InsertRange(0, ["-v", "error", "-nostdin"]);
            var r = await ProcessRunner.RunAsync(FfmpegPath, args, TimeSpan.FromMinutes(1), ct);
            var err = r.StdErr.Trim();
            if (r.ExitCode == 0) return (true, "");
            var last = string.IsNullOrEmpty(err) ? $"Exit-Code {r.ExitCode}" : err.Split('\n').Last().Trim();
            return (false, p.IsAv1 ? Av1Text(p.Encoder, last) : last);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, ex.Message);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    // HDR-Helligkeitsangaben am ersten Bild (dort stehen sie bei HEVC/AV1 im Datenstrom) und an der Spur (MKV-Colour-Element).
    public async Task<HdrMetadata?> ProbeHdrMetadataAsync(string file, CancellationToken ct = default)
    {
        try
        {
            var r = await ProcessRunner.RunAsync(FfprobePath,
                ["-v", "error", "-select_streams", "v:0", "-read_intervals", "%+#1", "-show_frames",
                 "-show_entries", "frame=color_transfer:frame_side_data=side_data_type:stream_side_data=side_data_type", "-of", "json", file],
                TimeSpan.FromMinutes(2), ct);
            return string.IsNullOrWhiteSpace(r.StdOut) ? null : HdrMetadata.Parse(r.StdOut);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    public async Task<long> CountVideoPacketsAsync(string file, CancellationToken ct = default)
    {
        var r = await ProcessRunner.RunAsync(FfprobePath,
            ["-v", "error", "-select_streams", "v:0", "-count_packets", "-show_entries", "stream=nb_read_packets", "-of", "csv=p=0", file],
            TimeSpan.FromMinutes(30), ct);
        return long.TryParse(r.StdOut.Trim().TrimEnd(','), out var n) ? n : -1;
    }

    public async Task<MediaInfo?> ProbeAsync(string file, CancellationToken ct = default)
    {
        long size = 0, writeTicks = 0;
        try
        {
            var fi = new FileInfo(file);
            if (fi.Exists) { size = fi.Length; writeTicks = fi.LastWriteTimeUtc.Ticks; }
        }
        catch { }
        var r = await ProcessRunner.RunAsync(FfprobePath,
            ["-v", "error", "-show_format", "-show_streams", "-of", "json", file],
            TimeSpan.FromMinutes(2), ct);
        if (string.IsNullOrWhiteSpace(r.StdOut)) return null;
        try
        {
            var info = MediaInfo.Parse(file, r.StdOut, size, writeTicks);
            return info.Streams.Count == 0 && info.DurationSeconds <= 0 ? null : info;
        }
        catch
        {
            return null;
        }
    }

    public static IEnumerable<string> FindCandidateFolders()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> Raw()
        {
            if (OperatingSystem.IsWindows())
            {
                var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                yield return Path.Combine(pf, "Jellyfin", "Server");
                yield return Path.Combine(pf, "ffmpeg", "bin");
                yield return @"C:\ffmpeg\bin";
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var winget = Path.Combine(local, "Microsoft", "WinGet", "Packages");
                if (Directory.Exists(winget))
                {
                    foreach (var pkg in SafeDirs(winget).Where(d => System.IO.Path.GetFileName(d).StartsWith("Gyan.FFmpeg", StringComparison.OrdinalIgnoreCase)))
                        foreach (var sub in SafeDirs(pkg))
                            yield return Path.Combine(sub, "bin");
                }
            }
            foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator))
                if (!string.IsNullOrWhiteSpace(p)) yield return p.Trim();
        }
        foreach (var d in Raw())
        {
            if (!seen.Add(d)) continue;
            if (File.Exists(Path.Combine(d, ExeName("ffmpeg"))) && File.Exists(Path.Combine(d, ExeName("ffprobe"))))
                yield return d;
        }
    }

    private static IEnumerable<string> SafeDirs(string dir)
    {
        try { return Directory.GetDirectories(dir); } catch { return []; }
    }
}

public sealed record HdrMetadata(string Transfer, bool Mastering, bool ContentLight)
{
    public static HdrMetadata Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var transfer = "";
        bool mastering = false, light = false;
        void Side(JsonElement e)
        {
            if (!e.TryGetProperty("side_data_list", out var list) || list.ValueKind != JsonValueKind.Array) return;
            foreach (var sd in list.EnumerateArray())
            {
                var t = sd.TryGetProperty("side_data_type", out var v) ? v.GetString() ?? "" : "";
                if (t.Contains("Mastering display", StringComparison.OrdinalIgnoreCase)) mastering = true;
                if (t.Contains("Content light level", StringComparison.OrdinalIgnoreCase)) light = true;
            }
        }
        foreach (var section in new[] { "frames", "streams" })
        {
            if (!doc.RootElement.TryGetProperty(section, out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
            foreach (var e in arr.EnumerateArray())
            {
                if (transfer.Length == 0 && e.TryGetProperty("color_transfer", out var ct)) transfer = ct.GetString() ?? "";
                Side(e);
            }
        }
        return new HdrMetadata(transfer, mastering, light);
    }
}
