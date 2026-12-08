using FilmKonverter.Core.Jobs;

namespace FilmKonverter.Core.Tests;

// Fehler aus der Praxis (3.2.0): Karte und Menü am Infobereich zählten nur fertige Dateien. Bei einer einzelnen Datei
// blieben sie bis zum Schluss auf 0 %, obwohl die Datei schon zur Hälfte kodiert war.
public sealed class ListenFortschrittTests
{
    [Fact]
    public void Eine_einzelne_Datei_zeigt_ihren_Fortschritt()
    {
        Assert.Equal(0, RunTexts.ListPercent(0, 0, 1));
        Assert.Equal(38, RunTexts.ListPercent(0, 0.38, 1), 3);
        Assert.Equal(100, RunTexts.ListPercent(1, 0, 1));
    }

    [Fact]
    public void Fertige_und_laufende_Dateien_zusammen()
    {
        // 182 von 618 fertig, zwei laufen bei 38 % und 71 %.
        Assert.Equal((182 + 0.38 + 0.71) * 100 / 618, RunTexts.ListPercent(182, 0.38 + 0.71, 618), 6);
    }

    [Fact]
    public void Erst_ganz_fertig_ist_hundert_Prozent()
    {
        // Die letzte Datei bei 100 % Kodieren, aber noch nicht abgeschlossen (Prüfung läuft): knapp unter 100 %.
        Assert.True(RunTexts.ListPercent(0, 1, 1) < 100);
        Assert.Equal(99, Math.Floor(RunTexts.ListPercent(0, 1, 1)));
        // Mehr laufender Anteil als offen (Zähler kurz versetzt): nie über 100 %, kein Rückschritt unter "fertig".
        Assert.Equal(100, RunTexts.ListPercent(3, 2, 3));
        Assert.True(RunTexts.ListPercent(2, 5, 3) <= 100);
        Assert.True(RunTexts.ListPercent(2, 5, 3) >= RunTexts.ListPercent(2, 0, 3));
    }

    [Fact]
    public void Ohne_Liste_oder_mit_Unsinn_null()
    {
        Assert.Equal(0, RunTexts.ListPercent(0, 0.5, 0));
        Assert.Equal(0, RunTexts.ListPercent(0, double.NaN, 1));
        Assert.Equal(0, RunTexts.ListPercent(0, -1, 1));
    }
}
