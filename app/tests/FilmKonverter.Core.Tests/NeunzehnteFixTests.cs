using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

// Neunzehnte Prüfung nach 3.2.8: reines Ton-Umwandeln alter AVI-Dateien.
public sealed class NeunzehnteFixTests
{
    [Fact]
    public void AVI_mit_kopiertem_Video_bekommt_Zeitstempel_und_entpackte_B_Bilder()
    {
        var v = new StreamInfo { Index = 0, CodecType = "video", CodecName = "mpeg4", Width = 640, Height = 352, PixFmt = "yuv420p" };
        var plan = new EncodePlan(v, null, 8, "yuv420p", "main", new AudioPlan([]), "", "") with { VideoCopy = true };
        var avi = ArgsBuilder.BuildEncode(Profile.Nvidia(), plan, "film.avi", "out.mkv");
        Assert.Contains("+genpts", avi);
        Assert.True(avi.IndexOf("+genpts") < avi.IndexOf("-i"));
        Assert.Contains("mpeg4_unpack_bframes", avi[avi.IndexOf("-bsf:v") + 1]);
        var mkv = ArgsBuilder.BuildEncode(Profile.Nvidia(), plan with { Video = new StreamInfo { Index = 0, CodecType = "video", CodecName = "h264" } }, "film.mkv", "out.mkv");
        Assert.DoesNotContain("+genpts", mkv);
        Assert.DoesNotContain(mkv, a => a.Contains("mpeg4_unpack"));
    }
}
