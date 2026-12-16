using System.Text.Json;
using System.Text.Json.Serialization;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Settings;

public enum EncoderKind
{
    Nvenc,
    Amf,
    Qsv,
    Cpu,
}

public enum VideoCodec
{
    Hevc,
    Av1,
}

public enum RateBasis
{
    Video,
    Total,
}

public enum ForcedSubtitleMode
{
    Keep,
    Auto,
    First,
}

public enum DeinterlaceMode
{
    Auto,
    Off,
    Always,
}

public enum AudioTarget
{
    Eac3,
    Ac3,
}

public enum FileOrder
{
    Name,
    LargestFirst,
    NewestFirst,
    OldestFirst,
    HighestRateFirst,
}

public sealed class Profile : IJsonOnDeserialized
{
    public string Name { get; set; } = L.T("Neues Profil", "New profile");
    public string InputDir { get; set; } = "";
    public string OutputDir { get; set; } = "";

    // ---------------- Encoder ----------------
    public EncoderKind Encoder { get; set; } = EncoderKind.Nvenc;

    // Zielformat der Bibliothek. Fehlt in alten Einstellungen: HEVC.
    public VideoCodec TargetCodec { get; set; } = VideoCodec.Hevc;

    [JsonIgnore]
    public bool IsAv1 => TargetCodec == VideoCodec.Av1;

    public int Quality { get; set; } = 27;

    public int QpI { get; set; } = 23;

    public int QpP { get; set; } = 25;

    public string NvencPreset { get; set; } = "p7";

    public static readonly string[] NvencPresets = ["p1", "p2", "p3", "p4", "p5", "p6", "p7"];
    public static readonly string[] CpuPresets = ["ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"];
    public static readonly string[] QsvPresets = ["veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"];
    public int AqStrength { get; set; } = 8;
    public int Lookahead { get; set; } = 32;
    public string CpuPreset { get; set; } = "medium";
    public string QsvPreset { get; set; } = "slower";

    // ---------------- Bild ----------------
    public int MaxWidth { get; set; } = 1920;
    public int MaxHeight { get; set; } = 1080;

    public int MaxFps { get; set; }

    public DeinterlaceMode Deinterlace { get; set; } = DeinterlaceMode.Auto;

    public bool TenBit { get; set; }

    public bool HardwareDecode { get; set; }

    // NVIDIA: Dekodieren, Deinterlacing, Skalieren und Kodieren bleiben auf der Grafikkarte. Fehlt in alten Einstellungen: an.
    public bool GpuPipeline { get; set; } = true;

    [JsonIgnore]
    // Unabhängig vom Schalter „Hardware-Dekodierung“ (Standard aus): die Kette dekodiert selbst auf der Karte
    // und fällt bei Problemen automatisch auf die normale Kette zurück.
    public bool UsesGpuPipeline => GpuPipeline && Encoder == EncoderKind.Nvenc;

    [JsonIgnore]
    public bool LimitsResolution => MaxWidth > 0 && MaxHeight > 0;

    // ---------------- Untertitel ----------------
    public ForcedSubtitleMode ForcedSubtitles { get; set; } = ForcedSubtitleMode.Auto;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ForceFirstSubtitle
    {
        get => null;
        set { if (value is bool b) ForcedSubtitles = b ? ForcedSubtitleMode.First : ForcedSubtitleMode.Keep; }
    }

    public bool ForcedSubtitlesDefault { get; set; }

    public string SubtitleLanguages { get; set; } = "";

    public bool RemoveImageSubtitles { get; set; }

    public bool KeepAttachments { get; set; } = true;

    // ---------------- Ueberspringen ----------------
    public bool SkipAv1 { get; set; } = true;
    public bool SkipHevc { get; set; }

    public bool SkipHdr { get; set; }

    public bool AudioOnlyForSkipped { get; set; } = true;

    // ---------------- Qualitaet nach Aufloesung der Quelle ----------------
    public int QualityAdjustSd { get; set; }
    public int QualityAdjust720 { get; set; }
    public int QualityAdjust1080 { get; set; }
    public int QualityAdjust4K { get; set; }

    // Auflösungsklasse unabhängig von der Ausrichtung (wie Planner.MaxSize): Hochkant 1080x1920 ist 1080p, nicht 4K.
    public static int ClassHeight(int width, int height)
    {
        var (longSide, shortSide) = (Math.Max(width, height), Math.Min(width, height));
        // Lange Seite nach Kino-Maß (2048 breit = 2K/1080p, 4096 = 4K): 2048x858 ist 1080p, nicht 1440p.
        return Math.Max(shortSide, (int)Math.Round(longSide * 1080 / 2048d));
    }

    public int QualityAdjustFor(int width, int height) => QualityAdjustFor(ClassHeight(width, height));

    public int QualityAdjustFor(int height) => height switch
    {
        <= 0 => 0,
        <= 576 => QualityAdjustSd,
        <= 720 => QualityAdjust720,
        <= 1080 => QualityAdjust1080,
        _ => QualityAdjust4K,
    };

    public Profile AdjustedFor(int width, int height) => AdjustedFor(ClassHeight(width, height));

    public Profile AdjustedFor(int height)
    {
        var d = QualityAdjustFor(height);
        if (d == 0) return this;
        return WithQuality(d);
    }

    // Größter Wert für Quality (größte Zahl = kleinste Datei): av1_nvenc -cq und libsvtav1 -crf gehen bis 63,
    // av1_qsv -global_quality (ICQ) wie HEVC bis 51. AMF nutzt QpI/QpP auf der HEVC-Skala (AV1: ×5 auf 0–255), also 51.
    public static int MaxQuality(EncoderKind encoder, VideoCodec codec) =>
        codec == VideoCodec.Av1 && encoder is EncoderKind.Nvenc or EncoderKind.Cpu ? 63 : 51;

    public const int MaxQp = 51;

    private Profile WithQuality(int d)
    {
        var c = Clone();
        d = Math.Clamp(d, -20, 20);
        c.Quality = Math.Clamp(Quality + d, 1, MaxQuality(Encoder, TargetCodec));
        c.QpI = Math.Clamp(QpI + d, 0, MaxQp);
        c.QpP = Math.Clamp(QpP + d, 0, MaxQp);
        return c;
    }

    // ---------------- Qualitaetskontrolle ----------------
    public bool SsimCheck { get; set; }

    public double SsimMin { get; set; } = 0.95;

    public int SsimSamples { get; set; } = 3;

    // Zielqualität je Datei: vor dem Kodieren wird an kurzen Ausschnitten der sparsamste Wert gesucht
    // (Quality bzw. QpI/QpP bis +TargetQualityRange), der TargetSsim noch erreicht. Fehlt in alten Einstellungen: aus.
    public bool TargetQualityMode { get; set; }

    public double TargetSsim { get; set; } = 0.985;

    public const int TargetQualityRange = 8;

    // Derselbe Profilwert, um d Stufen sparsamer (größere Zahl = kleinere Datei). AMF: QpI und QpP gemeinsam.
    public Profile WithQualityOffset(int d)
    {
        return d == 0 ? this : WithQuality(d);
    }

    // Der reine Qualitätswert ohne Encodernamen, z. B. "CQ 31", "CRF 24", "QP 23/25".
    [JsonIgnore]
    public string QualityValueText => Encoder switch
    {
        EncoderKind.Amf => $"QP {QpI}/{QpP}",
        EncoderKind.Nvenc => $"CQ {Quality}",
        EncoderKind.Qsv => Util.L.T($"Qualität {Quality}", $"quality {Quality}"),
        _ => $"CRF {Quality}",
    };

    // ---------------- Regeln ----------------
    public int EarlyAbortPercent { get; set; } = 95;

    public int EarlyAbortFromPercent { get; set; } = 10;

    public bool CheckExisting { get; set; } = true;

    public bool UseMarkList { get; set; } = true;

    public bool FullDecodeTest { get; set; } = true;

    public int LockStaleHours { get; set; } = 24;

    public int MinFreeSpaceGb { get; set; } = 20;

    public bool PreserveDates { get; set; } = true;

    public bool CopySidecars { get; set; } = true;

    // ---------------- Auswahl ----------------
    public string ExcludePatterns { get; set; } = "*sample*;*trailer*";

    public int MinSizeMb { get; set; } = 50;

    public int SkipNewerThanMinutes { get; set; } = 30;

    public FileOrder Order { get; set; } = FileOrder.Name;

    public int MinRateMbit { get; set; }

    public RateBasis RateBasis { get; set; } = RateBasis.Video;

    // ---------------- Ton ----------------
    public bool ConvertLosslessAudio { get; set; } = true;

    public int AudioBitrateKbit { get; set; } = 640;

    public bool ConvertDts { get; set; } = true;

    private AudioTarget? _audioTarget;

    public AudioTarget AudioTarget
    {
        get => _audioTarget ?? AudioTarget.Ac3;
        set => _audioTarget = value;
    }

    void IJsonOnDeserialized.OnDeserialized() => _audioTarget ??= AudioTarget.Eac3;

    public string AudioLanguages { get; set; } = "";

    public string DefaultAudioLanguage { get; set; } = "";

    public bool RemoveCommentary { get; set; }

    public bool RemoveAudioDescription { get; set; }

    // ---------------- Dateien ----------------
    public List<string> Extensions { get; set; } = [.. DefaultExtensions];

    public static readonly string[] DefaultExtensions = [".mkv", ".m2ts", ".mp4", ".avi", ".ts", ".m4v", ".mov", ".mpg", ".mpeg", ".wmv"];

    public static readonly string[] OldDefaultExtensions = [".mkv", ".m2ts", ".mp4", ".avi"];

    // ---------------- Testmodus ----------------
    public int TestStartSeconds { get; set; } = 600;
    public int TestLengthSeconds { get; set; } = 120;

    public string TestValues { get; set; } = "25 26 27 28 29";

    // HDR bei AMD nur, wenn 10 Bit erkannt wurde und ffmpeg die HDR-Angaben sicher übernimmt (ab 8).
    public bool SkipsHdr(Encoding.EncodeCaps? caps) => SkipHdr || (Encoder == EncoderKind.Amf && caps?.AmfHdr != true);

    public bool NvencLegacy { get; set; }

    [JsonIgnore]
    public string QualityText => IsAv1
        ? Encoder switch
        {
            EncoderKind.Amf => $"AMF AV1 QP {QpI}/{QpP}",
            EncoderKind.Nvenc => $"NVENC AV1 CQ {Quality}",
            EncoderKind.Qsv => Util.L.T($"QSV AV1 Qualität {Quality}", $"QSV AV1 quality {Quality}"),
            _ => $"SVT-AV1 CRF {Quality}",
        }
        : Encoder switch
        {
            EncoderKind.Amf => $"AMF QP {QpI}/{QpP}",
            EncoderKind.Nvenc => $"NVENC CQ {Quality}",
            EncoderKind.Qsv => Util.L.T($"QSV Qualität {Quality}", $"QSV quality {Quality}"),
            _ => $"x265 CRF {Quality}",
        };

    [JsonIgnore]
    public string MarkTag => "G" + EarlyAbortPercent;

    public Profile Clone()
    {
        var json = JsonSerializer.Serialize(this, JsonOptions.Default);
        return JsonSerializer.Deserialize<Profile>(json, JsonOptions.Default)!;
    }

    // ---------------- Voreinstellungen ----------------

    public static Profile Nvidia() => new()
    {
        Name = "NVIDIA",
        Encoder = EncoderKind.Nvenc,
        Quality = 27,
        SkipHevc = false,
        TestValues = "25 26 27 28 29",
    };

    public static Profile Amd() => new()
    {
        Name = "AMD",
        Encoder = EncoderKind.Amf,
        QpI = 23,
        QpP = 25,
        SkipHevc = true,
        SkipHdr = true,
        FullDecodeTest = false,
        TestValues = "20/22 22/24 23/25 24/26",
    };

    public static Profile Intel() => new()
    {
        Name = "Intel",
        Encoder = EncoderKind.Qsv,
        Quality = 25,
        TestValues = "23 25 27 29",
    };

    public static Profile Cpu() => new()
    {
        Name = L.T("Prozessor", "CPU"),
        Encoder = EncoderKind.Cpu,
        Quality = 24,
        CpuPreset = "medium",
        TestValues = "22 24 26 28",
    };
}

public static class JsonOptions
{
    /// <summary>
    /// Für Einstellungen, Profile und Statistik. Von Hand bearbeitete Dateien sollen nicht gleich ganz als „defekt“ gelten:
    /// Kommentare, ein abschließendes Komma und Zahlen in Anführungszeichen werden angenommen; ein einzelnes Feld mit
    /// falschem Typ oder unbekanntem Wert behält seinen Vorgabewert (<see cref="TolerantProperties"/>), der Rest wird gelesen.
    /// </summary>
    public static readonly JsonSerializerOptions Default = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new TolerantEnumConverterFactory() },
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver { Modifiers = { TolerantProperties.Apply } },
    };
}

/// <summary>
/// Liest jedes Feld für sich: passt der Wert nicht (falscher Typ, unbekannter Aufzählungswert, Objekt statt Zahl,
/// Text statt Fensterlage), wird er übersprungen und das Feld bekommt den Vorgabewert der Eigenschaft (aus einem frisch
/// erzeugten Objekt), statt die ganze Datei unlesbar zu machen. Eine unbrauchbare Profilliste wird so leer und die
/// Datei wie bisher als defekt behandelt (Sicherung).
/// </summary>
public static class TolerantProperties
{
    public static void Apply(System.Text.Json.Serialization.Metadata.JsonTypeInfo info)
    {
        if (info.Kind != System.Text.Json.Serialization.Metadata.JsonTypeInfoKind.Object) return;
        var create = info.CreateObject;
        foreach (var p in info.Properties)
        {
            if (p.CustomConverter is not null) continue;
            var get = p.Get;
            var type = p.PropertyType;
            // Vorgabewert aus einem frischen Objekt: Listen und Unterobjekte werden so nie zwischen zwei Dateien geteilt.
            Func<object?> fallback = () =>
            {
                try
                {
                    if (create is not null && get is not null && create() is { } fresh) return get(fresh);
                }
                catch
                {
                }
                return type.IsValueType ? Activator.CreateInstance(type) : null;
            };
            p.CustomConverter = (JsonConverter)Activator.CreateInstance(typeof(TolerantValueConverter<>).MakeGenericType(type), fallback)!;
        }
    }

    private sealed class TolerantValueConverter<T>(Func<object?> fallback) : JsonConverter<T>
    {
        public override T? Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var start = r;
            try
            {
                return JsonSerializer.Deserialize<T>(ref r, o);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException)
            {
                // Zurück an den Anfang des Werts und ihn ganz überspringen (auch ein Objekt oder eine Liste), dann weiterlesen.
                r = start;
                r.Skip();
                return (T?)fallback();
            }
        }

        public override void Write(Utf8JsonWriter w, T value, JsonSerializerOptions o) => JsonSerializer.Serialize(w, value, o);
    }
}

public sealed class TolerantEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type t) => t.IsEnum;

    public override JsonConverter CreateConverter(Type t, JsonSerializerOptions o) =>
        (JsonConverter)Activator.CreateInstance(typeof(TolerantEnumConverter<>).MakeGenericType(t))!;

    /// <summary>Liest Namen (ohne Groß/Klein) und Zahlen. Ein unbekannter Wert wirft JsonException, nachdem er übersprungen wurde:
    /// <see cref="TolerantProperties"/> setzt dann den Vorgabewert der Eigenschaft (nicht default(T), das z. B. aus „Dunkel“ „System“ machte).</summary>
    private sealed class TolerantEnumConverter<T> : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            if (r.TokenType == JsonTokenType.String && Enum.TryParse<T>(r.GetString(), true, out var v) && Enum.IsDefined(v)) return v;
            if (r.TokenType == JsonTokenType.Number && r.TryGetInt32(out var n) && Enum.IsDefined(typeof(T), n)) return (T)Enum.ToObject(typeof(T), n);
            if (r.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) r.Skip();
            throw new JsonException($"Unbekannter Wert für {typeof(T).Name}.");
        }

        public override void Write(Utf8JsonWriter w, T value, JsonSerializerOptions o) => w.WriteStringValue(value.ToString());
    }
}
