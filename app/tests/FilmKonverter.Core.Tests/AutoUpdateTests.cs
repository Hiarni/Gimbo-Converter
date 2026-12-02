using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

public class AutoUpdateTests
{
    [Theory]
    // eingeschaltet, Update läuft, andere Arbeit, Lauf aktiv, zwischen Durchläufen → erlaubt
    [InlineData(true, false, false, false, false, true)]
    [InlineData(false, false, false, false, false, false)]
    [InlineData(true, true, false, false, false, false)]
    [InlineData(true, false, true, false, false, false)]
    [InlineData(true, false, false, true, false, false)]
    [InlineData(true, false, false, true, true, true)]
    [InlineData(true, false, true, true, true, false)]
    public void NurWennNichtsBearbeitetWird(bool enabled, bool updateBusy, bool otherWork, bool runBusy, bool betweenPasses, bool expected) =>
        Assert.Equal(expected, AutoUpdatePolicy.MayInstall(enabled, updateBusy, otherWork, runBusy, betweenPasses));
}
