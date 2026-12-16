using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

// Zwanzigste Prüfung nach 3.2.8: Medienangaben und Profilgrenzen.
public sealed class ZwanzigsteFixTests
{
    private static MediaInfo Media(StreamInfo v, long size = 0, double seconds = 0, params StreamInfo[] more) =>
        new() { SizeBytes = size, DurationSeconds = seconds, Streams = [v, .. more] };

    [Fact]
    public void Alte_BPS_Angabe_groesser_als_die_Datei_gilt_nicht()
    {
        // 3 Mbit/s Datei (1350 MB in 3600 s), die Videospur trägt noch die 30 Mbit/s der Quelle.
        var v = new StreamInfo { Index = 0, CodecType = "video", CodecName = "hevc", Tags = new() { ["BPS"] = "30000000" } };
        var rate = Media(v, 1_350_000_000, 3600).VideoRate;
        Assert.Equal("geschaetzt", rate.Source);
        Assert.InRange(rate.Kbit!.Value, 2900, 3100);
        // Ton-Angabe größer als alles: unbekannt statt 0 (sonst „zu niedrige Datenrate“).
        var a = new StreamInfo { Index = 1, CodecType = "audio", CodecName = "eac3", Tags = new() { ["BPS"] = "9000000" } };
        Assert.Null(Media(new StreamInfo { Index = 0, CodecType = "video", CodecName = "hevc" }, 1_350_000_000, 3600, a).VideoRate.Kbit);
    }

    [Fact]
    public void Bildrate_faellt_auf_r_frame_rate_zurueck()
    {
        var v = new StreamInfo { Index = 0, CodecType = "video", CodecName = "h264", AvgFrameRate = "0/0", RFrameRate = "50/1" };
        Assert.Equal(50, Media(v).Fps);
    }

    [Fact]
    public void Dolby_Vision_mit_SDR_Basis_ist_kein_HDR()
    {
        var sdr = new StreamInfo { Index = 0, CodecType = "video", CodecName = "hevc", SideDataTypes = ["DOVI configuration record"], DvProfile = 8, DvCompatibility = 2, ColorTransfer = "bt709" };
        Assert.Equal(HdrKind.None, Media(sdr).Hdr);
        var hdr = new StreamInfo { Index = 0, CodecType = "video", CodecName = "hevc", SideDataTypes = ["DOVI configuration record"], DvProfile = 8, DvCompatibility = 1 };
        Assert.Equal(HdrKind.DolbyVision, Media(hdr).Hdr);
    }

    [Fact]
    public void Sprachcode_mit_Region_wird_erkannt() =>
        Assert.Equal(Languages.Normalize("ger"), Languages.Normalize("de-DE"));

    [Fact]
    public void Ausgleich_je_Aufloesung_bleibt_in_Grenzen()
    {
        var p = new Profile { Quality = 27, QualityAdjust4K = -30 };
        Assert.Equal(7, p.AdjustedFor(2160).Quality);
        var imported = new Profile { CpuPreset = "Medium", TargetSsim = 0.5, SsimMin = 95 };
        AppSettings.NormalizeProfile(imported);
        Assert.Equal(new Profile().CpuPreset, imported.CpuPreset);
        Assert.Equal(0.9, imported.TargetSsim);
        Assert.Equal(0.999, imported.SsimMin);
    }
}
