using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Tests;

// Zwölfte Prüfung nach 3.2.7: SSIM-Probe bei gesenkter Bildrate.
public sealed class ZwoelfteFixTests
{
    [Theory]
    [InlineData(60000.0 / 1001, 30000.0 / 1001)]
    [InlineData(50.0, 25.0)]
    [InlineData(120.0, 30.0)]
    public void Probe_beginnt_auf_einem_Bild_das_die_Kodierung_behalten_hat(double src, double outFps)
    {
        var step = (int)Math.Round(src / outFps);
        for (var t0 = 0.37; t0 < 600; t0 += 13.71)
        {
            var t = QualityCheck.OnOutputGrid(t0, outFps, src);
            // Das erste Quellbild ab t: dessen Nummer muss auf dem Raster der Kodierung liegen (jedes step-te Bild ab 0).
            var first = (long)Math.Ceiling(t * src - 1e-9);
            Assert.Equal(0, first % step);
            Assert.True(t >= t0 - 1 / outFps && t <= t0 + 1 / outFps, $"{t0} -> {t}");
        }
    }
}
