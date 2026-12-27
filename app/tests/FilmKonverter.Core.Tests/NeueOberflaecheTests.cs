using FilmKonverter.App.Services;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;

namespace FilmKonverter.Core.Tests;

/// <summary>Logik hinter der neuen Oberfläche: Seitenleiste, Stand der Bibliothek, Wahl bei Updates, Nachfrage vor einem ffmpeg-Update.</summary>
public class NeueOberflaecheTests
{
    [Theory]
    [InlineData(640, true)] // kleinste Fensterhöhe
    [InlineData(640, false)]
    [InlineData(900, true)]
    [InlineData(1400, true)]
    public void Alle_Punkte_der_Seitenleiste_passen_ins_Fenster(double height, bool labels)
    {
        var (item, logo, _) = SidebarLayout.For(height, labels);
        Assert.True(logo + SidebarLayout.Items * item + 44 <= height);
        Assert.InRange(item, labels ? 44 : 34, labels ? 62 : 48);
    }

    [Fact]
    public void Ohne_Beschriftung_sind_die_Punkte_niedriger() =>
        Assert.True(SidebarLayout.For(1000, false).Item < SidebarLayout.For(1000, true).Item);

    private static StatsRecord Done(string file, DateTime utc, long source = 100, long gain = 60) =>
        new() { File = file, TimeUtc = utc, Outcome = "Encoded", SourceBytes = source, GainBytes = gain };

    [Fact]
    public void Stand_der_Bibliothek_wird_seit_der_Analyse_fortgeschrieben()
    {
        var t = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var snap = new AnalysisSnapshot { CreatedUtc = t, Files = 10, DoneFiles = 4, OpenFiles = 5, OpenBytes = 500, EstimatedOutputBytes = 200, OpenRelative = ["a.mkv", "b.mkv", "c.mkv", "d.mkv", "e.mkv"] };
        var p = LibraryProgress.From(snap,
        [
            Done("a.mkv", t.AddHours(1)), Done("A.MKV", t.AddHours(2)), // zweimal kodiert zählt einmal
            Done("b.mkv", t.AddHours(-1)),                              // vor der Analyse
            Done("neu.mkv", t.AddHours(1)),                             // stand nicht in der Analyse
            new StatsRecord { File = "c.mkv", TimeUtc = t.AddHours(1), Outcome = "Failed", SourceBytes = 100 },
        ])!;
        Assert.Equal((5, 4, 400L, 240L), (p.Done, p.OpenFiles, p.OpenBytes, p.ExpectedGain));
        Assert.Equal(50, p.Percent);
        // Analyse einer älteren Version ohne Gesamtzahl.
        Assert.Null(LibraryProgress.From(new AnalysisSnapshot { CreatedUtc = t, OpenFiles = 5 }, []));
    }

    [Fact]
    public void Letzte_Laeufe_je_Tag_neueste_zuerst()
    {
        var day = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Local);
        var r = RecentDay.From([Done("a", day.ToUniversalTime()), Done("b", day.AddHours(2).ToUniversalTime()), Done("c", day.AddDays(1).ToUniversalTime()), Done("d", day.AddDays(-5).ToUniversalTime())], 2);
        Assert.Equal([day.Date.AddDays(1), day.Date], r.Select(x => x.Date).ToArray());
        Assert.Equal((2, 120L, day.AddHours(2)), (r[1].Files, r[1].GainBytes, r[1].Last));
    }

    [Theory]
    [InlineData(true, true, UpdateMode.Automatic)]
    [InlineData(true, false, UpdateMode.Notify)]
    [InlineData(false, false, UpdateMode.Manual)]
    [InlineData(false, true, UpdateMode.Manual)]
    public void Wahl_bei_Updates_uebernimmt_die_alten_Schalter(bool check, bool install, UpdateMode mode)
    {
        Assert.Equal(mode, new AppSettings { CheckForAppUpdates = check, AutoInstallUpdates = install }.UpdateMode);
        var s = new AppSettings { UpdateMode = mode };
        Assert.Equal(mode, s.UpdateMode);
        Assert.Equal(mode != UpdateMode.Manual, s.CheckForAppUpdates);
    }

    [Fact]
    public void Vor_einem_ffmpeg_Update_wird_gefragt_ausser_nach_Spaeter_und_Ueberspringen()
    {
        var now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        var release = new FfmpegRelease("9.1.1", new Uri("https://example.org/a.zip"), "");
        bool Ask(string rolledBack = "", string skipped = "", DateTime later = default) => FfmpegUpdate.ShouldAsk(release, rolledBack, skipped, later, now);
        Assert.True(Ask());
        Assert.False(Ask(skipped: "9.1.1"));
        Assert.True(Ask(skipped: "9.1"));
        Assert.False(Ask(rolledBack: "9.1.1"));
        Assert.False(Ask(later: now.AddDays(2)));
        Assert.True(Ask(later: now.AddMinutes(-1)));
        Assert.True(Ask(later: now.AddYears(1))); // Uhr stand falsch
    }
}
