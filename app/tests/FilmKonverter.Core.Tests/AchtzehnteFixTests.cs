using FilmKonverter.Core.Jobs;

namespace FilmKonverter.Core.Tests;

// Achtzehnte Prüfung nach 3.2.8: Hänger-Schutz beim Durchdekodieren bis zum Ausschnitt.
public sealed class AchtzehnteFixTests
{
    [Theory]
    [InlineData(new[] { "-i", "a.ts", "-filter_complex", "[0:v]trim=start=125.5:duration=5,setpts=PTS-STARTPTS[a];[1:v]trim=start=3:duration=5[b]" }, 125.5)]
    [InlineData(new[] { "-ss", "10", "-i", "a.mkv", "-t", "5" }, 0)]
    public void Ausschnitt_Beginn_wird_aus_den_Argumenten_gelesen(string[] args, double expected) =>
        Assert.Equal(expected, LibraryRun.TrimStart(args));
}
