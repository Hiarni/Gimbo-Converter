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
            // Startet ffmpeg gar nicht (z. B. shared-Build ohne seine DLLs daneben), ist der Ordner nicht nutzbar.
            if (!m.Success && ver.ExitCode != 0) return null;
            // Vor 4.4 fehlt „-stats_period“: jede Kodierung bräche ab und zählte als Fehler der Datei.
            if (m.Success && TooOld(m.Groups[1].Value)) return null;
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
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return null;
        }
    }

    public static bool TooOld(string version) =>
        OldVersion().Match(version) is { Success: true } old && int.TryParse(old.Groups[1].Value, out var major) && int.TryParse(old.Groups[2].Value, out var minor)
        && (major, minor).CompareTo((4, 4)) < 0;

    // Fassung aus „-version“, null wenn ffmpeg nicht startet.
    public static async Task<string?> VersionOfAsync(string folder)
    {
        try
        {
            var ver = await ProcessRunner.RunAsync(new FfmpegTools(folder).FfmpegPath, ["-hide_banner", "-version"], TimeSpan.FromSeconds(20), CancellationToken.None);
            return VersionRegex().Match(ver.StdOut) is { Success: true } m ? m.Groups[1].Value : null;
        }
        catch
        {
            return null;
        }
    }

    [GeneratedRegex(@"^n?([0-9]+)\.([0-9]+)")]
    private static partial Regex OldVersion();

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

    // Gescheiterte Prüfungen (NVENC-Sitzungen kurz belegt, Zeitüberschreitung unter Last) gelten nur so lange, Erfolge bleiben gemerkt.
    public static readonly TimeSpan CapsRetryAfter = TimeSpan.FromMinutes(10);

    // Uhr für die Wiederholung (Tests stellen sie vor).
    public Func<DateTime> Clock { get; set; } = () => DateTime.UnixEpoch.AddMilliseconds(Environment.TickCount64);

    private sealed class CapsEntry(Func<Task<(Encoding.EncodeCaps Caps, bool Final)>> detect, DateTime created)
    {
        public Lazy<Task<(Encoding.EncodeCaps Caps, bool Final)>> Result { get; } = new(detect);
        public DateTime Created { get; } = created;
    }

    private readonly ConcurrentDictionary<string, CapsEntry> _caps = new();
    private Lazy<Task<HashSet<string>>>? _filters;

    public Task<HashSet<string>> FiltersAsync(CancellationToken ct = default)
    {
        var lazy = _filters;
        // Leere Liste: ffmpeg -filters ist gescheitert. Nicht merken, beim nächsten Aufruf neu fragen.
        if (lazy is null || (lazy.IsValueCreated && lazy.Value.IsCompleted && (!lazy.Value.IsCompletedSuccessfully || lazy.Value.Result.Count == 0)))
        {
            var fresh = new Lazy<Task<HashSet<string>>>(() => LoadFiltersAsync());
            var prev = Interlocked.CompareExchange(ref _filters, fresh, lazy);
            lazy = ReferenceEquals(prev, lazy) ? fresh : prev!;
        }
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
                // Kopfzeilen wie „T.. = Timeline support“ sind keine Filter: Merkmale (2–4 Zeichen), Name, Ein-/Ausgänge.
                var parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3 && parts[0].Length is >= 2 and <= 4 && parts[1] != "=") set.Add(parts[1]);
            }
        }
        catch (Exception) { }
        return set;
    }

    public Task<Encoding.EncodeCaps> EncodeCapsAsync(Profile p, CancellationToken ct = default)
    {
        var (kind, codec) = (p.Encoder, p.TargetCodec);
        var key = kind + "|" + codec;
        var entry = _caps.GetOrAdd(key, _ => NewCapsEntry(kind, codec));
        if (NeedsRecheck(entry))
        {
            var fresh = NewCapsEntry(kind, codec);
            entry = _caps.TryUpdate(key, fresh, entry) ? fresh : _caps.GetOrAdd(key, _ => fresh);
        }
        var task = CapsOf(entry.Result.Value);
        return ct.CanBeCanceled ? task.WaitAsync(ct) : task;
    }

    private CapsEntry NewCapsEntry(EncoderKind kind, VideoCodec codec) => new(() => DetectCapsAsync(kind, codec), Clock());

    private bool NeedsRecheck(CapsEntry e)
    {
        if (!e.Result.IsValueCreated || !e.Result.Value.IsCompleted) return false;
        if (!e.Result.Value.IsCompletedSuccessfully) return true;
        return !e.Result.Value.Result.Final && Clock() - e.Created >= CapsRetryAfter;
    }

    private static async Task<Encoding.EncodeCaps> CapsOf(Task<(Encoding.EncodeCaps Caps, bool Final)> t) => (await t.ConfigureAwait(false)).Caps;

    // Ohne CancellationToken, damit ein Abbruch nicht das gemerkte Ergebnis verdirbt.
    // Final = keine Prüfung ist gescheitert (dann dauerhaft gemerkt); sonst nach CapsRetryAfter neu.
    private async Task<(Encoding.EncodeCaps Caps, bool Final)> DetectCapsAsync(EncoderKind kind, VideoCodec codec)
    {
        var filters = await FiltersAsync().ConfigureAwait(false);
        var final = filters.Count > 0;
        var caps = new Encoding.EncodeCaps { CudaFilters = filters.Contains("scale_cuda") && filters.Contains("bwdif_cuda") };
        var name = EncoderName(kind, codec);
        bool? eightBitOk = null;
        if (codec == VideoCodec.Av1)
        {
            // Kennt dieses ffmpeg den Encoder nicht, ändert sich das bis zum nächsten ffmpeg nicht: endgültig.
            if (!Encoders.Contains(name))
                caps = caps with { Av1 = false, Av1Message = Av1Text(kind, L.T($"Dieses ffmpeg ({Version}) kennt {name} nicht.", $"This ffmpeg ({Version}) does not know {name}.")) };
            else
            {
                var t = await TestCodecAsync(name, tenBit: kind == EncoderKind.Cpu).ConfigureAwait(false);
                if (!t.Ok && kind != EncoderKind.Cpu)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                    t = await TestCodecAsync(name).ConfigureAwait(false);
                }
                if (kind != EncoderKind.Cpu) eightBitOk = t.Ok;
                if (!t.Ok)
                {
                    caps = caps with { Av1 = false, Av1Message = Av1Text(kind, t.Message) };
                    final = false;
                }
            }
        }
        if (kind is EncoderKind.Nvenc or EncoderKind.Qsv && Encoders.Contains(name))
        {
            // 10 Bit zuerst; scheitert es und läuft 8 Bit, kann die Karte kein 10 Bit (neu prüfen nach CapsRetryAfter, falls nur
            // kurz alle Sitzungen belegt waren). Scheitert auch 8 Bit, ist nichts bekannt und 10 Bit bleibt angenommen.
            if (!(await TestCodecAsync(name, tenBit: true).ConfigureAwait(false)).Ok
                && (eightBitOk ?? (await TestCodecAsync(name).ConfigureAwait(false)).Ok)
                && !(await TestCodecAsync(name, tenBit: true).ConfigureAwait(false)).Ok)
            {
                caps = caps with { HwTenBit = false };
                final = false;
            }
        }
        if (kind == EncoderKind.Amf && Encoders.Contains(name))
        {
            var ten = (await TestCodecAsync(name, tenBit: true).ConfigureAwait(false)).Ok;
            // B-Frames nur für av1_amf: hevc_amf hat in ffmpeg keine B-Frame-Optionen, ein -bf 3 dort sagt nichts aus.
            var bf = false;
            if (codec == VideoCodec.Av1)
            {
                var (ran, supported) = await AmfBFramesTestAsync(name).ConfigureAwait(false);
                bf = supported;
                final &= ran;
            }
            final &= ten;
            caps = caps with { AmfTenBit = ten, AmfHdr = ten && Major >= 8, AmfBFrames = bf };
        }
        return (caps, final);
    }

    // Derselbe B-Frame-Aufruf wie beim Kodieren. Mit -v warning, weil av1_amf eine nicht unterstützte B-Frame-Zahl nur
    // mit einer Warnung umstellt ("B-frames=3 is not supported by this GPU, switched to 0") und trotzdem durchläuft.
    public static List<string> AmfBFramesTestArgs(string encoder, string nullTarget) =>
    [
        "-hide_banner", "-v", "warning", "-nostdin", "-f", "lavfi", "-i", "color=black:s=640x360:d=0.5", "-pix_fmt", "nv12",
        "-c:v", encoder, "-usage", "transcoding", "-rc", "cqp",
        "-qp_i", Encoding.ArgsBuilder.Av1AmfQ(23).ToString(Fmt.Inv), "-qp_p", Encoding.ArgsBuilder.Av1AmfQ(25).ToString(Fmt.Inv),
        .. Encoding.ArgsBuilder.AmfAv1BFrameArgs(25),
        "-f", "null", nullTarget,
    ];

    public static bool AmfBFramesRejected(string stderr) =>
        stderr.Contains("not supported", StringComparison.OrdinalIgnoreCase) || stderr.Contains("switched to", StringComparison.OrdinalIgnoreCase);

    // Ran: der Aufruf lief durch (Antwort gilt); Supported: dabei keine Ablehnung der B-Frames.
    private async Task<(bool Ran, bool Supported)> AmfBFramesTestAsync(string encoder)
    {
        try
        {
            var r = await ProcessRunner.RunAsync(FfmpegPath, AmfBFramesTestArgs(encoder, NullTarget), TimeSpan.FromSeconds(60)).ConfigureAwait(false);
            return r.ExitCode == 0 ? (true, !AmfBFramesRejected(r.StdErr)) : (false, false);
        }
        catch (Exception)
        {
            return (false, false);
        }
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

    // Liest die ganze Datei und kann lange dauern. -1: nicht zählbar. Bricht das Netz mittendrin ab, endet ffprobe trotzdem
    // mit 0 und nennt die Zahl bis dahin, nur die Fehlerzeile verrät es.
    public async Task<long> CountVideoPacketsAsync(string file, System.Diagnostics.ProcessPriorityClass? priority = null,
        CancellationToken ct = default)
    {
        // Mindestens 30 Minuten, bei großen Dateien so lange, wie 5 MB/s brauchen: sonst endete das Zählen einer 100-GB-Datei
        // auf dem NAS als „nicht die Datei“ und die Datei würde bei jedem Lauf von vorn umgebaut.
        var bytes = Math.Max(0, Jobs.FileReplace.Stamp(file).Bytes);
        var r = await ProcessRunner.RunAsync(FfprobePath,
            ["-v", "error", "-select_streams", "v:0", "-count_packets", "-show_entries", "stream=nb_read_packets", "-of", "csv=p=0", file],
            TimeSpan.FromSeconds(Math.Max(1800, bytes / 5_000_000)), ct, priority).ConfigureAwait(false);
        if (r.ExitCode != 0 || r.StdErr.Split('\n').Any(FfmpegErrors.IsReadError)) return -1;
        // Bei MPEG-TS nennen manche Versionen die Zahl doppelt (Programm und Spur).
        return long.TryParse(r.StdOut.Split('\n').Select(l => l.Trim().TrimEnd(',')).FirstOrDefault(l => l.Length > 0), out var n) ? n : -1;
    }

    // Kopie eines schon beschädigten Originals: ein paar verlorene Bilder (Schäden) sind in Ordnung, mehr nicht.
    public static bool NotWorse(long sourcePackets, long outputPackets) =>
        sourcePackets > 0 && outputPackets >= sourcePackets - Math.Max(10, (long)(sourcePackets * 0.005));

    // ffmpeg überbrückt Zeitsprünge ab 10 s (-dts_delta_threshold), kleinere Lücken bleiben.
    private const double TimestampJump = 10;

    /// <summary>Spielzeit des Videos aus den Zeitstempeln ohne Sprünge. -1: nicht lesbar. Liest die ganze Datei.</summary>
    public async Task<double> RealVideoSecondsAsync(string file, System.Diagnostics.ProcessPriorityClass? priority = null, CancellationToken ct = default)
    {
        var bytes = Math.Max(0, Jobs.FileReplace.Stamp(file).Bytes);
        var r = await ProcessRunner.RunAsync(FfprobePath,
            ["-v", "error", "-select_streams", "v:0", "-show_entries", "packet=dts_time", "-of", "csv=p=0", file],
            TimeSpan.FromSeconds(Math.Max(1800, bytes / 5_000_000)), ct, priority).ConfigureAwait(false);
        if (r.ExitCode != 0 || r.StdErr.Split('\n').Any(FfmpegErrors.IsReadError)) return -1;
        double sum = 0;
        double? last = null;
        foreach (var line in r.StdOut.AsSpan().EnumerateLines())
        {
            if (!double.TryParse(line.Trim().TrimEnd(','), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)) continue;
            if (last is { } l && t > l && t - l < TimestampJump) sum += t - l;
            last = t;
        }
        return sum;
    }

    /// <summary>Summe der Tonpakete; -1: nicht lesbar.</summary>
    public async Task<double> RealAudioSecondsAsync(string file, CancellationToken ct = default)
    {
        var r = await ProcessRunner.RunAsync(FfprobePath,
            ["-v", "error", "-select_streams", "a:0", "-show_entries", "packet=duration_time", "-of", "csv=p=0", file], TimeSpan.FromMinutes(30), ct).ConfigureAwait(false);
        if (r.ExitCode != 0 || r.StdErr.Split('\n').Any(FfmpegErrors.IsReadError)) return -1;
        double sum = 0;
        foreach (var line in r.StdOut.AsSpan().EnumerateLines())
            if (double.TryParse(line.Trim().TrimEnd(','), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) sum += d;
        return sum;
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

    // Keine festen Ordner direkt unter C:\ (C:\ffmpeg\bin): die kann jedes andere Windows-Konto anlegen. Nur über PATH.
    public static IEnumerable<string> SearchFolders(string? path)
    {
        if (OperatingSystem.IsWindows())
        {
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            yield return Path.Combine(pf, "Jellyfin", "Server");
            yield return Path.Combine(pf, "ffmpeg", "bin");
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var winget = Path.Combine(local, "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(winget))
            {
                foreach (var pkg in SafeDirs(winget).Where(d => System.IO.Path.GetFileName(d).StartsWith("Gyan.FFmpeg", StringComparison.OrdinalIgnoreCase)))
                    foreach (var sub in SafeDirs(pkg))
                        yield return Path.Combine(sub, "bin");
            }
        }
        foreach (var p in (path ?? "").Split(System.IO.Path.PathSeparator))
            if (!string.IsNullOrWhiteSpace(p)) yield return p.Trim();
    }

    public static IEnumerable<string> FindCandidateFolders()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in SearchFolders(Environment.GetEnvironmentVariable("PATH")))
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

public sealed record HdrMetadata(string Transfer, bool Mastering, bool ContentLight, bool Dynamic = false)
{
    public static HdrMetadata Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var transfer = "";
        bool mastering = false, light = false, dynamic = false;
        void Side(JsonElement e)
        {
            if (!e.TryGetProperty("side_data_list", out var list) || list.ValueKind != JsonValueKind.Array) return;
            foreach (var sd in list.EnumerateArray())
            {
                var t = sd.TryGetProperty("side_data_type", out var v) ? v.GetString() ?? "" : "";
                if (t.Contains("Mastering display", StringComparison.OrdinalIgnoreCase)) mastering = true;
                if (t.Contains("Content light level", StringComparison.OrdinalIgnoreCase)) light = true;
                if (t.Contains("2094-40", StringComparison.OrdinalIgnoreCase) || t.Contains("HDR10+", StringComparison.OrdinalIgnoreCase)) dynamic = true;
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
        return new HdrMetadata(transfer, mastering, light, dynamic);
    }
}
