using FilmKonverter.Core.Encoding;
using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Tests;

// Zwölfte/dreizehnte Prüfung: SSIM-Probe bei gesenkter Bildrate.
[Collection("media")]
public sealed class ZwoelfteFixTests(TestMedia m)
{
    [Theory]
    [InlineData(60000.0 / 1001, 30000.0 / 1001)]
    [InlineData(50.0, 25.0)]
    [InlineData(120.0, 30.0)]
    [InlineData(50.0, 30.0)]
    [InlineData(60000.0 / 1001, 25.0)]
    [InlineData(60000.0 / 1001, 50.0)]
    public void Probe_beginnt_auf_dem_Quellbild_das_die_Kodierung_behalten_hat(double src, double outFps)
    {
        for (var t0 = 0.37; t0 < 600; t0 += 13.71)
        {
            var t = QualityCheck.OnOutputGrid(t0, outFps, src);
            var g = Math.Round((t + 0.5 / src) * outFps) / outFps; // das Bild der Kodierung, auf dem die Probe beginnt
            var exact = g * src;
            if (Math.Abs(exact - Math.Floor(exact) - 0.5) < 1e-6) continue; // genau dazwischen: fps= entscheidet beliebig
            var kept = (long)Math.Round(exact, MidpointRounding.AwayFromZero); // fps=: das nächste Quellbild
            var first = (long)Math.Ceiling(t * src - 1e-9); // das erste Quellbild der Probe
            Assert.Equal(kept, first);
            Assert.True(t >= t0 - 1 / outFps && t <= t0 + 1 / outFps, $"{t0} -> {t}");
        }
    }

    [Theory]
    [InlineData(50, "30")]
    [InlineData(50, "25")]
    public async Task Ssim_bei_gesenkter_Bildrate_vergleicht_dieselben_Bilder(int srcRate, string outRate)
    {
        var dir = Path.Combine(m.Dir, "ssim-fps-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);
        var src = Path.Combine(dir, "quelle.mkv");
        var output = Path.Combine(dir, "ausgabe.mkv");
        // Rauschen je Bild: ein Nachbarbild fiele in der SSIM deutlich auf.
        await m.Ff(["-f", "lavfi", "-i", $"testsrc2=size=320x180:rate={srcRate},noise=alls=30:allf=t", "-t", "14", "-c:v", "libx264", "-preset", "ultrafast", "-qp", "0", src]);
        await m.Ff(["-i", src, "-vf", "fps=" + outRate, "-c:v", "libx264", "-preset", "ultrafast", "-qp", "0", output]);
        var info = (await m.Tools.ProbeAsync(src))!;
        var plan = new EncodePlan(info.Video!, "fps=" + outRate, 8, "yuv420p", "main", new AudioPlan([]), "", "", OutputFps: double.Parse(outRate));
        var q = await QualityCheck.MeasureAsync(m.Tools, src, output, plan, 320, 180, 0, 14, 4, CancellationToken.None, 2, sourceSeeksByTimestamps: false);
        Assert.NotNull(q);
        Assert.True(q!.Worst > 0.999, q.Text);
    }
}
