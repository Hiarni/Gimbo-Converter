using FilmKonverter.Core.Library;
using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

// Vierzehnte Prüfung nach 3.2.8: Fassung aus Release-Namen, ANSI-.nfo, verwaiste Vermerke beim Umbenennen, NAS-Papierkorb.
[Collection("DataStoreLocal")]
public sealed class VierzehnteFixTests
{
    [Theory]
    [InlineData("Inception (2010) [1080p] [BluRay] [5.1] [YTS.MX]", "")]
    [InlineData("Inception (2010) {imdb-tt1375666} [Bluray-1080p][DTS 5.1][x264]-FraMeSToR", "")]
    [InlineData("Film (1999) SDTV", "")]
    [InlineData("Film (1999) Extended [1080p] [5.1]", "Extended")]
    [InlineData("Film (2010) 4K HDR Remaster", "4K HDR Remaster")]
    public void Ton_Gruppe_und_Kennungen_hinter_der_Qualitaet_sind_keine_Fassung(string name, string edition)
    {
        var i = EpisodeParser.ParseMovie(name);
        Assert.Equal(edition, i.Edition);
    }

    [Fact]
    public void Nfo_im_ANSI_Format_behaelt_ihre_Umlaute()
    {
        var nfo = Path.Combine(TestTemp.Dir("nfo-ansi-"), "movie.nfo");
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        File.WriteAllText(nfo, "<movie><title>Die Brücke – Teil 2</title><year>1959</year></movie>", System.Text.Encoding.GetEncoding(1252));
        Assert.Equal("Die Brücke – Teil 2", EpisodeParser.ReadMovieNfo(nfo)?.Title);
    }

    [Fact]
    public void Eckige_Klammern_im_Titel_bleiben()
    {
        Assert.Equal("Mission Impossible [Fallout]", EpisodeParser.ParseMovie("Mission Impossible [Fallout] (2018)").Title);
    }

    [Theory]
    [InlineData(@"#recycle\Film.mkv", "#recycle")]
    [InlineData(@"#snapshot\GMT+01_2026-12-01\Film.mkv", "#snapshot")]
    [InlineData(@"Filme\@eaDir\Film.mkv", "@eaDir")]
    public void Papierkorb_und_Schnappschuesse_des_NAS_werden_nicht_durchsucht(string rel, string hit)
    {
        Assert.Equal(hit, Scanner.ExcludedFolderOf(rel));
    }

    [Fact]
    public void Verwaister_Vermerk_unter_dem_neuen_Namen_blockiert_das_Umbenennen_nicht()
    {
        var root = Path.Combine(TestTemp.Root, "gimbo-v14-" + Guid.NewGuid().ToString("N")[..8]);
        var source = Path.Combine(root, "Serien");
        var target = Path.Combine(root, "Komprimiert");
        var file = Path.Combine(source, "Insel", "Staffel 1", "Insel.S01E04.German.DL.720p.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Directory.CreateDirectory(target);
        DataStore.Link(target, source);
        DataStore.Sync(target, force: true);
        File.WriteAllText(file, "x");
        Assert.True(MarkList.Mark(new LibraryPaths(source, target, file), "G95", "neu", "CQ 27", 95));

        var opt = new RenameOptions { UseNfo = false, LocalJournalDir = Path.Combine(root, "_lokal"), Libraries = [new RenameLibrary(source, target)] };
        var item = Assert.Single(RenamePlanner.Analyze([source], opt));
        item.Selected = true;
        // Ein früher gelöschtes Video mit dem neuen Namen hat seinen Vermerk liegen lassen.
        var renamed = Path.Combine(Path.GetDirectoryName(file)!, item.NewName + ".mkv");
        Assert.True(MarkList.Mark(new LibraryPaths(source, target, renamed), "G95", "alt", "CQ 27", 95));

        // Liegt unter dem neuen Namen noch die Ausgabe des alten Videos, gehört der Vermerk dazu: nicht still ersetzen.
        var oldOutput = new LibraryPaths(source, target, renamed).Output;
        Directory.CreateDirectory(Path.GetDirectoryName(oldOutput)!);
        File.WriteAllText(oldOutput, "hevc");
        Assert.Equal(0, RenamePlanner.Execute([item], opt).Renamed);
        Assert.True(File.Exists(file));
        File.Delete(oldOutput);

        var res = RenamePlanner.Execute([item], opt);
        Assert.Equal(1, res.Renamed);
        Assert.True(File.Exists(renamed));
        Assert.True(MarkList.IsMarked(new LibraryPaths(source, target, renamed), "G95"));
    }
}
