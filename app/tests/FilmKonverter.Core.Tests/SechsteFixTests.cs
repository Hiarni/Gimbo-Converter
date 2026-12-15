using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// Sechste Prüfung nach 3.2.7: Profil-Import, Einstellungen, Konvertieren, Duplikate, Fehlvermerke.
[Collection("DataStoreLocal")]
public sealed class SechsteFixTests
{
    private static ConvertCaps Caps() => new() { H264 = "libx264", Hevc = "libx265", Hevc10 = true, Av1 = "libsvtav1", Mp3 = true };

    private static StreamInfo Video() => new() { Index = 0, CodecType = "video", CodecName = "h264", PixFmt = "yuv420p", Width = 1920, Height = 1080 };

    [Fact]
    public void Importiertes_Profil_wird_auf_gueltige_Werte_begrenzt()
    {
        var p = new Profile { Quality = 99, Lookahead = 64, AqStrength = 0, EarlyAbortPercent = -5, NvencPreset = "p9", QsvPreset = "x", Extensions = [] };
        AppSettings.NormalizeProfile(p);
        Assert.Equal(Profile.MaxQuality(p.Encoder, p.TargetCodec), p.Quality);
        Assert.Equal((32, 1, 0), (p.Lookahead, p.AqStrength, p.EarlyAbortPercent));
        Assert.Equal(new Profile().NvencPreset, p.NvencPreset);
        Assert.Equal(new Profile().QsvPreset, p.QsvPreset);
        Assert.Equal(Profile.DefaultExtensions, p.Extensions);
    }

    [Fact]
    public void Fehlende_settings_json_laedt_die_Sicherung()
    {
        var dir = TestTemp.Dir("einst-bak-");
        var store = new SettingsStore(dir);
        var s = AppSettings.CreateDefault();
        s.RescanMinutes = 42;
        store.SaveSettings(s);
        store.SaveSettings(s); // legt settings.json.bak an
        Assert.True(File.Exists(store.SettingsFile + ".bak"));
        File.Delete(store.SettingsFile);
        Assert.Equal(42, new SettingsStore(dir).LoadSettings().RescanMinutes);
    }

    [Fact]
    public void Nur_Ton_behaelt_das_Titelbild_bei_MP3()
    {
        var info = new MediaInfo
        {
            Path = "x.flac", DurationSeconds = 10,
            Streams =
            [
                new StreamInfo { Index = 0, CodecType = "audio", CodecName = "flac", Channels = 2 },
                new StreamInfo { Index = 1, CodecType = "video", CodecName = "mjpeg", AttachedPic = true },
            ],
        };
        var mp3 = ConvertPlanner.Plan(info, ConvertTarget.AudioMp3, Caps(), "x.flac");
        Assert.Contains("attached_pic", mp3.Output);
        Assert.DoesNotContain("-vn", mp3.Output);
        Assert.True(mp3.Encodes);
        var m4a = ConvertPlanner.Plan(info, ConvertTarget.AudioM4a, Caps(), "x.flac");
        Assert.Contains("-vn", m4a.Output);
        Assert.NotEmpty(m4a.Warnings);
        // FLAC nach FLAC: der Ton wird kopiert, das mitkopierte Bild macht daraus keine Kodierung.
        Assert.False(ConvertPlanner.Plan(info, ConvertTarget.AudioFlac, Caps(), "x.flac").Encodes);
    }

    [Fact]
    public void Konvertieren_warnt_bei_Datenspur_und_zweiter_Videospur()
    {
        var info = new MediaInfo
        {
            Path = "x.m2ts", DurationSeconds = 10,
            Streams =
            [
                Video(),
                new StreamInfo { Index = 1, CodecType = "video", CodecName = "hevc", Width = 1920, Height = 1080 },
                new StreamInfo { Index = 2, CodecType = "data", CodecName = "bin_data" },
                new StreamInfo { Index = 3, CodecType = "audio", CodecName = "ac3", Channels = 6 },
            ],
        };
        var p = ConvertPlanner.Plan(info, ConvertTarget.RemuxMkv, Caps(), "x.m2ts");
        Assert.True(p.Ok);
        Assert.Contains(p.Warnings, w => w.Contains("#1, #2"));
        Assert.Contains("0:3", p.Output);
    }

    [Fact]
    public void Duplikat_mit_verlustfreiem_Ton_wird_nicht_geloescht()
    {
        MediaInfo M(string codec, string profile) => new()
        {
            Path = "x.mkv", DurationSeconds = 6000,
            Streams = [Video(), new StreamInfo { Index = 1, CodecType = "audio", CodecName = codec, Profile = profile, Channels = 6 }],
        };
        var why = DuplicateCleaner.WhyNot(M("ac3", ""), M("dts", "DTS-HD MA"), 4_000_000_000, 30_000_000_000);
        Assert.NotNull(why);
        Assert.Null(DuplicateCleaner.WhyNot(M("ac3", ""), M("ac3", ""), 4_000_000_000, 30_000_000_000));
    }

    [Fact]
    public void Fehlversuch_eines_gleichnamigen_anderen_PCs_zaehlt_nicht_als_eigener()
    {
        var root = TestTemp.Dir("fehl-name-");
        var src = Path.Combine(root, "in", "Film.mkv");
        var paths = new LibraryPaths(Path.Combine(root, "in"), Path.Combine(root, "out"), src);
        Assert.Equal(1, ErrorMarks.Add(paths, 500, "erster"));
        var file = ErrorMarks.FileFor(paths, 500);
        // Ältere Version auf diesem PC (nur Name) zählt mit, ein anderer PC mit gleichem gekürztem Namen nicht.
        File.AppendAllLines(file, [$"2 - 2026-12-01 10:00 - {FileLock.ComputerName} - alt", $"3 - 2026-12-01 11:00 - {FileLock.ComputerName} (zzzzzz) - fremd"]);
        var mark = ErrorMarks.Get(paths, 500)!;
        Assert.Equal((3, 2), (mark.Count, mark.OwnCount));
        Assert.Equal(FileLock.ComputerName, mark.Machine);
    }
}
