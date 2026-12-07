using FilmKonverter.App.Services;

namespace FilmKonverter.Core.Tests;

/// <summary>„Fenstergröße zurücksetzen“: ursprüngliche Größe mittig im Arbeitsbereich, je Bildschirmmaßstab, nie größer als der Bildschirm.</summary>
public class FenstergroesseTests
{
    [Fact]
    public void Full_HD_bei_100_Prozent_mittig()
        => Assert.Equal((300, 90, 1320, 860), WindowPlacement.CenteredDefault(0, 0, 1920, 1040, 1320, 860, 1.0));

    [Fact]
    public void Maßstab_150_Prozent_rechnet_in_Pixel_um()
        => Assert.Equal((290, 55, 1980, 1290), WindowPlacement.CenteredDefault(0, 0, 2560, 1400, 1320, 860, 1.5));

    [Fact]
    public void Kleiner_Bildschirm_begrenzt_auf_den_Arbeitsbereich()
        => Assert.Equal((0, 0, 1280, 720), WindowPlacement.CenteredDefault(0, 0, 1280, 720, 1320, 860, 1.0));

    [Fact]
    public void Zweiter_Bildschirm_links_mit_Taskleiste_oben()
        => Assert.Equal((-1920 + 300, 40 + 90, 1320, 860), WindowPlacement.CenteredDefault(-1920, 40, 1920, 1040, 1320, 860, 1.0));

    [Theory]
    [InlineData(0.0)]
    [InlineData(double.NaN)]
    public void Ungültiger_Maßstab_zählt_als_100_Prozent(double scale)
        => Assert.Equal((300, 90, 1320, 860), WindowPlacement.CenteredDefault(0, 0, 1920, 1040, 1320, 860, scale));
}
