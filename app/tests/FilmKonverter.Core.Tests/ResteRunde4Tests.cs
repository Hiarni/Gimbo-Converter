using System.Globalization;
using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Tests;

/// <summary>
/// Reste der Bugsuche Runde 4: Probe-Ausschnitte der Zielqualität in TS-Quellen mit langen GOPs.
/// </summary>
[Collection("media")]
public sealed class ResteRunde4Tests(TestMedia m)
{
    private string NewDir()
    {
        var d = Path.Combine(m.Dir, "rr4-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static EncodePlan PlanFor(MediaInfo info) => new(info.Video!, null, 8, "yuv420p", "main", new AudioPlan([]), "", "");

    [Fact]
    public async Task Zielqualitaet_Probe_in_Ts_mit_langem_GOP_beginnt_beim_Ausschnitt()
    {
        var dir = NewDir();
        var ts = Path.Combine(dir, "langgop.ts");
        // 25 fps, Schlüsselbilder nur bei 0 und 40 s: -ss vor -i landet bei jedem Suchpunkt dazwischen erst auf 40 s.
        // Rauschen je Bild: ein um Bilder verschobener Ausschnitt fiele in der SSIM-Messung auf.
        await m.Ff(["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=25,noise=alls=30:allf=t", "-t", "46", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "18",
            "-g", "1000", "-keyint_min", "1000", "-sc_threshold", "0", "-f", "mpegts", ts]);
        var info = (await m.Tools.ProbeAsync(ts))!;
        Assert.True(info.DurationFromTimestamps);
        // Ein fester Vorlauf von 30 s (Sprung auf 5 s) landete für den Ausschnitt bei 35 s erst auf dem Schlüsselbild bei 40 s.
        Assert.Equal(0, await QualityCheck.TimestampSeekPointAsync(m.Tools, ts, info.Video!.Index, 35, CancellationToken.None));

        foreach (var start in new[] { 3.5, 15.0, 21.0, 35.0, 41.0 })
        {
            var clip = new ProbeClip(start, 3);
            var (pre, cut) = await LibraryRun.ProbeCutAsync(m.Tools, ts, info, info.Video!.Index, clip, CancellationToken.None);
            var output = Path.Combine(dir, "probe" + start.ToString("0.#", CultureInfo.InvariantCulture) + ".mkv");
            // Wie EncodeProbeAsync: PreInput vor -i, der genaue Schnitt nach der Eingabe.
            await m.Ff([.. pre, "-i", ts, "-map", "0:v:0", .. cut, "-c:v", "libx264", "-preset", "ultrafast", "-qp", "0", output]);
            var o = (await m.Tools.ProbeAsync(output))!;
            Assert.InRange(o.DurationSeconds, 2.9, 3.1);
            var q = await QualityCheck.MeasureAsync(m.Tools, ts, output, PlanFor(info), 320, 180, start, 3, 1, CancellationToken.None, 3, sourceSeeksByTimestamps: true);
            Assert.NotNull(q);
            Assert.True(q!.Average > 0.999, $"ab {start}: {q.Text}");
        }
    }
}
