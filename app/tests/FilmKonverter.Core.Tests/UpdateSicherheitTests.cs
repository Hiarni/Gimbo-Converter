using System.IO.Compression;
using FilmKonverter.Core.Converting;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Util;
using Xunit;

namespace FilmKonverter.Core.Tests;

// Sicherheitsgrenzen beim Update (ffmpeg-Paket, Prüfsummendatei) und Dolby Vision Profil 5 in MP4.
public sealed class UpdateSicherheitTests
{
    private static string NewDir()
    {
        var d = Path.Combine(TestTemp.Root, "upd-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void Aus_dem_ffmpeg_Paket_nur_die_Dateien_neben_ffmpeg_ohne_ffplay_und_ohne_Ausbrecher()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var n in new[] { "ff-9/bin/ffmpeg.exe", "ff-9/bin/ffprobe.exe", "ff-9/bin/avcodec.dll", "ff-9/bin/ffplay.exe",
                                      "ff-9/bin/../../boese.exe", "ff-9/doc/readme.dll", "ff-9/bin/sub/x.dll" })
                zip.CreateEntry(n);
        ms.Position = 0;
        using var read = new ZipArchive(ms, ZipArchiveMode.Read);
        var names = FfmpegUpdate.BinEntries(read).Select(e => e.FullName).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["ff-9/bin/avcodec.dll", "ff-9/bin/ffmpeg.exe", "ff-9/bin/ffprobe.exe"], names);
    }

    [Fact]
    public void Pruefsummendatei_wird_gelesen_und_eine_kaputte_gilt_als_beschaedigt()
    {
        var dir = NewDir();
        var exe = Path.Combine(dir, "Gimbo Converter.exe");
        Assert.Null(AppUpdate.SidecarSha256(exe));

        var hash = new string('A', 64);
        File.WriteAllText(exe + ".sha256", hash + " *Gimbo Converter.exe\n");
        Assert.Equal(new string('a', 64), AppUpdate.SidecarSha256(exe));

        File.WriteAllText(exe + ".sha256", "<html>404</html>");
        Assert.Throws<InvalidOperationException>(() => AppUpdate.SidecarSha256(exe));
    }

    [Fact]
    public void Dolby_Vision_Profil_5_bekommt_in_MP4_dvh1()
    {
        static MediaInfo Hevc(string sideData) => MediaInfo.Parse("x.mkv", $$"""{"format":{"duration":"10","size":"1000"},"streams":[{"index":0,"codec_type":"video","codec_name":"hevc","pix_fmt":"yuv420p10le","width":3840,"height":2160,"avg_frame_rate":"24/1"{{sideData}}}]}""", 1000);
        var dv5 = Hevc(""","side_data_list":[{"side_data_type":"DOVI configuration record","dv_profile":5,"dv_bl_signal_compatibility_id":0}]""");
        Assert.Equal(["-tag:v", "dvh1", "-strict", "unofficial"], ConvertPlanner.HevcMp4Tag(dv5));
        Assert.Equal(["-tag:v", "hvc1"], ConvertPlanner.HevcMp4Tag(Hevc("")));
        var dv8 = Hevc(""","side_data_list":[{"side_data_type":"DOVI configuration record","dv_profile":8,"dv_bl_signal_compatibility_id":1}]""");
        Assert.Equal(["-tag:v", "hvc1", "-strict", "unofficial"], ConvertPlanner.HevcMp4Tag(dv8));
        // Mit Titelbild wird auf die erste Videospur beschränkt: -strict muss trotzdem beim Muxer ankommen.
        Assert.Equal(["-tag:v:0", "dvh1", "-strict", "unofficial"], ConvertPlanner.ScopeToFirstVideo(ConvertPlanner.HevcMp4Tag(dv5)));
    }
}
