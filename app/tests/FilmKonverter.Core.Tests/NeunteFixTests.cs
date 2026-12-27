using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

public sealed class NeunteFixTests
{
    [Theory]
    [InlineData("Pilot H.265-Sparks", "Pilot")]
    [InlineData("Pilot HDR10-Sparks", "Pilot")]
    [InlineData("Pilot 1080p-Sparks", "Pilot")]
    [InlineData("Der MP3-Player", "Der MP3-Player")]
    [InlineData("Der HDR-Fernseher", "Der HDR-Fernseher")]
    [InlineData("WS.PDTV.XviD-GRP", "")]
    [InlineData("Der.Anfang.DSR.XviD-GRP", "Der Anfang")]
    [InlineData("Der.Anfang.UNRATED.720p", "Der Anfang")]
    [InlineData("Der.Anfang.REAL.PROPER.720p", "Der Anfang")]
    [InlineData("Der.Anfang.READ.NFO.720p", "Der Anfang")]
    [InlineData("The.Limited", "The Limited")]
    [InlineData("Keep It Real", "Keep It Real")]
    public void Release_Angaben_bleiben_nicht_im_Titel(string rest, string title) =>
        Assert.Equal(title, EpisodeParser.CleanTitle(rest));

    [Theory]
    [InlineData("[Gruppe] Show [E3A1B2C4]", null)]
    [InlineData("[Gruppe] Show E03 [E3A1B2C4]", 3)]
    [InlineData("Show Ep03v2", 3)]
    [InlineData("Show Folge 5a", 5)]
    public void Hash_ist_keine_Folgennummer(string name, int? episode) =>
        Assert.Equal(episode, EpisodeParser.Parse(name, null).Episode);

    [Theory]
    [InlineData("Show - S01E05 - Caught in the Web WEBDL-1080p", null, "Caught in the Web", "")]
    [InlineData("Show - S02E10 - Mission Complete HDTV-720p", null, "Mission Complete", "")]
    [InlineData("Show - S02E10 - Mission Complete Bluray-1080p Proper", null, "Mission Complete", "")]
    [InlineData("Show - S01E03v2 [1080p]", null, "", "")]
    [InlineData("Show.S01E03.v2.720p", null, "", "")]
    [InlineData("Show - S01E03v2 - Pilot", null, "Pilot", "")]
    [InlineData("Show Ep03v2", "Staffel 1", "", "")]
    [InlineData("Show Folge 5a", "Staffel 1", "", "a")]
    [InlineData("Show Folge 5b - Zweiter Teil", "Staffel 1", "Zweiter Teil", "b")]
    [InlineData("Show.S01E01.HDRip.XviD-GRP", null, "", "")]
    [InlineData("Show.S01E02.SATRip.x264-GRP", null, "", "")]
    [InlineData("Show.S01E03.German.DVBRip.XviD-GRP", null, "", "")]
    [InlineData("Show.S01E04.HDTVRip.x264-GRP", null, "", "")]
    [InlineData("Show.S01E05.WEBHD.x264-GRP", null, "", "")]
    [InlineData("Show.S01E06.HYBRID.1080p.WEB-GRP", null, "", "")]
    [InlineData("Show.S03E07.The.Hybrid.1080p.WEB-DL.x264-GRP", null, "The Hybrid", "")]
    [InlineData("[Group] Show - S01E05 [ABCD1234]", null, "", "")]
    [InlineData("Show S01E05 [v2] [1080p]", null, "", "")]
    [InlineData("Show S01E01 [Group]", null, "", "")]
    [InlineData("Show - S01E02 - Pilot [ABCD1234]", null, "Pilot", "")]
    [InlineData("Show.S01E01.Pilot.TURKISH.1080p", null, "Pilot", "")]
    public void Titel_ohne_Qualitaet_Version_und_Teil(string name, string? folder, string title, string part)
        => TitelUndTeil(name, folder, title, part);

    [Theory]
    [InlineData("One.Piece.S01E1000-E1001.1080p.WEB", 1000, 1001)]
    [InlineData("One.Piece.S01E999-E1000.1080p.WEB", 999, 1000)]
    [InlineData("One.Piece.S01E999-1000.1080p.WEB", 999, 1000)]
    [InlineData("Friends - 1x16 - 1x17 - The One With Two Parts", 16, 17)]
    [InlineData("Friends - 1x16 & 1x17 - Title", 16, 17)]
    [InlineData("Friends.1x16+1x17.Title", 16, 17)]
    [InlineData("Show.1x01.1x02.Title", 1, 2)]
    public void Doppelfolgen_ab_1000(string name, int first, int last)
    {
        var i = EpisodeParser.Parse(name, null);
        Assert.Equal((first, last), (i.Episode ?? -1, i.EpisodeEnd ?? -1));
    }

    [Fact]
    public void Nur_anders_normalisierter_Name_ist_derselbe_Name()
    {
        var nfc = "C:\\x\\Caf\u00e9.S01E01.mkv";
        Assert.True(RenamePlanner.SameName(nfc, nfc.Normalize(System.Text.NormalizationForm.FormD).ToUpperInvariant()));
        Assert.False(RenamePlanner.SameName(nfc, "C:\\x\\Cafe.S01E01.mkv"));
    }

    [Theory]
    [InlineData("13 Reasons Why - E01 - Tape 1", "Season 1", 1, 1)]
    [InlineData("24 - Folge 5 - Titel", "Staffel 2", 2, 5)]
    [InlineData("2 Broke Girls Folge 3", "Staffel 1", 1, 3)]
    [InlineData("4 Blocks Ep03", "Staffel 1", 1, 3)]
    [InlineData("4 Blocks E12", "Staffel 1", 1, 12)]
    [InlineData("3 Der BMW E 300", "Staffel 1", 1, 3)]
    [InlineData("01 - Rose", "Series 1", 1, 1)]
    [InlineData("One.Piece.S01E1000.1080p.WEB", null, 1, 1000)]
    [InlineData("07 - Mercedes E 300 im Test", "Staffel 1", 1, 7)]
    [InlineData("05 - E3 Spezial", "Staffel 3", 3, 5)]
    [InlineData("07 - Mercedes E 300", "Staffel 1", 1, 7)]
    [InlineData("05 - Der BMW E30", "Staffel 3", 3, 5)]
    [InlineData("02 - Rückblick auf Folge 1", "Staffel 1", 1, 2)]
    [InlineData("Tatort - S2023E05 - Der Fall", "Season 2023", 2023, 5)]
    [InlineData("05 - Der Fall", "Season 2023", 2023, 5)]
    public void Staffel_und_Folge_bei_Sonderfaellen(string name, string? folder, int season, int episode)
    {
        var i = EpisodeParser.Parse(name, folder);
        Assert.Equal((season, episode), (i.Season ?? -1, i.Episode ?? -1));
    }

    private static void TitelUndTeil(string name, string? folder, string title, string part)
    {
        var i = EpisodeParser.Parse(name, folder);
        Assert.Equal((title, part), (i.Title, i.PartLetter));
    }

    [Theory]
    [InlineData("Film (2010) Dual Audio Hindi 720p", "")]
    [InlineData("Film (2010) German Line Dubbed 720p", "")]
    [InlineData("Film (2010) Directors Cut German 720p", "Director's Cut")]
    [InlineData("Film.2010.HDRip.XviD-GRP", "")]
    [InlineData("Dune.2021.Hybrid.2160p.UHD.BluRay.REMUX.HDR.HEVC-GRP", "")]
    [InlineData("Film.2019.UHDRip.x265-GRP", "")]
    [InlineData("Film.2019.iTunes.1080p.WEB-DL-GRP", "")]
    [InlineData("Film.2019.BDRemux.1080p-GRP", "")]
    [InlineData("Film.2019.HDCAM.x264-GRP", "")]
    [InlineData("Film.2019.TS.x264-GRP", "")]
    [InlineData("Film.2019.VOSTFR.1080p.WEB-GRP", "")]
    [InlineData("Film.2010.SATRip.x264-GRP", "")]
    public void Fassung_endet_an_Sprachangaben(string name, string edition) =>
        Assert.Equal(edition, EpisodeParser.ParseMovie(name).Edition);

    private static string NewDir(string tag)
    {
        var d = Path.Combine(TestTemp.Root, "n9-" + tag + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void Neuere_Begleitdatei_der_Quelle_ersetzt_die_im_Ziel()
    {
        var src = NewDir("src");
        var dst = NewDir("dst");
        var video = Path.Combine(src, "Film.mkv");
        File.WriteAllText(video, "v");
        var srt = Path.Combine(src, "Film.de.srt");
        File.WriteAllText(srt, "neu");
        File.SetLastWriteTimeUtc(srt, DateTime.UtcNow.AddHours(-1));
        var old = Path.Combine(dst, "Film.de.srt");
        File.WriteAllText(old, "alt");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1));
        // Im Ziel von Hand oder vom Medienserver geändert: bleibt.
        File.WriteAllText(Path.Combine(src, "Film.nfo"), "quelle");
        File.SetLastWriteTimeUtc(Path.Combine(src, "Film.nfo"), DateTime.UtcNow.AddDays(-2));
        File.WriteAllText(Path.Combine(dst, "Film.nfo"), "ziel");

        Assert.Equal(1, Sidecars.Copy(video, dst));
        Assert.Equal("neu", File.ReadAllText(old));
        Assert.Equal("ziel", File.ReadAllText(Path.Combine(dst, "Film.nfo")));
        Assert.Equal(0, Sidecars.Copy(video, dst));
        // Vom NAS auf 2 s gerundet: gilt als dieselbe Datei.
        File.SetLastWriteTimeUtc(old, File.GetLastWriteTimeUtc(srt).AddSeconds(-1));
        Assert.Equal(0, Sidecars.Copy(video, dst));
    }

    [Fact]
    public void Begleitdateien_wie_beim_Umbenennen_werden_mitkopiert()
    {
        var src = NewDir("src");
        var dst = NewDir("dst");
        var video = Path.Combine(src, "Film.mkv");
        File.WriteAllText(video, "v");
        foreach (var n in new[] { "Film.de.ttml", "Film.smi", "Film.tbn", "Film-chapters.xml" })
            File.WriteAllText(Path.Combine(src, n), "x");
        Assert.Equal(4, Sidecars.Copy(video, dst));
    }

    [Fact]
    public void Gleichnamige_Zweitdatei_wird_beim_Umbenennen_als_Konflikt_gezeigt()
    {
        var root = NewDir("dup");
        var dir = Path.Combine(root, "Serie", "Staffel 1");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "Serie.S01E01.Pilot.mkv"), new byte[2000]);
        File.WriteAllBytes(Path.Combine(dir, "Serie.S01E01.Pilot.mp4"), new byte[1000]);
        var items = RenamePlanner.Analyze([root], new RenameOptions { LocalJournalDir = Path.Combine(root, "_lokal") });
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.Equal(RenameStatus.Conflict, i.Status));
    }

    [Fact]
    public void Zwei_Quellen_ein_Ziel_Lauf_und_Anzeige_nutzen_dieselbe_Ablage()
    {
        var root = Path.Combine(TestTemp.Root, "n9-link-" + Guid.NewGuid().ToString("N")[..8]);
        var output = Path.Combine(root, "Ziel");
        var filme = Path.Combine(root, "Filme");
        var serien = Path.Combine(root, "Serien");
        DataStore.Link(output, filme);
        DataStore.Link(output, serien);
        var shown = DataStore.SourceOf(output);
        using (DataStore.KeepLinked(output, serien))
            Assert.Equal(shown, DataStore.SourceOf(output));
        Assert.Equal(shown, DataStore.SourceOf(output));
    }
}
