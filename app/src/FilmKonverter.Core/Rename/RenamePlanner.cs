using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Rename;

public enum RenameStatus
{
    Unchanged,
    Ready,
    Check,
    Unknown,
    Conflict,
}

public enum RenameKind
{
    Series,
    Movies,
}

public sealed record FileMove(string From, string To);

public sealed record OrphanFile(string File, string Suffix);

public sealed record RenameLibrary(string InputRoot, string OutputRoot);

public sealed class RenameItem
{
    public required string Source { get; init; }
    public required string RelativeSource { get; init; }
    public required EpisodeInfo Info { get; set; }
    public RenameLibrary? Library { get; init; }

    // Weitere Bibliotheken mit derselben Quelle, aber anderem Ziel: jedes Ziel hat eine eigene Ablage, deren Vermerke ebenfalls mitziehen.
    public IReadOnlyList<RenameLibrary> SameSource { get; init; } = [];

    public string OldName => Path.GetFileNameWithoutExtension(Source);

    public string NewName { get; set; } = "";
    public bool Edited { get; set; }
    public RenameStatus Status { get; set; }
    public List<string> AnalysisNotes { get; } = [];
    public List<string> Notes { get; } = [];
    public bool Selected { get; set; }

    public List<OrphanFile> Orphans { get; } = [];

    // Sieht nach der anderen Art aus (im Modus Filme eine Serienfolge, im Modus Serien ein Film mit Jahr).
    public bool OtherKind { get; set; }

    // Sample oder Trailer: sagt nichts über die Art.
    public bool Sample { get; set; }

    // Serie aus dem Dateinamen statt aus dem Ordner (der Ordner heißt anders, z. B. "Downloads").
    public bool SeriesFromName { get; set; }

    // Im selben Ordner liegen Folgen verschiedener Serien.
    public bool MixedSeries { get; set; }

    // Verwaiste Begleitdateien, die beim jetzigen neuen Namen wirklich verschoben würden (ist ihr Zielname belegt, überspringt
    // das Umbenennen sie). null: noch nicht gezählt, dann zählen alle.
    public int? MovableOrphans { get; set; }

    public bool NameChanges => !string.Equals(OldName, NewName, StringComparison.Ordinal) && NewName.Length > 0;
    public bool Changes => NewName.Length > 0 && (NameChanges || (MovableOrphans ?? Orphans.Count) > 0);
    public bool CanRename => Status is RenameStatus.Ready or RenameStatus.Check && Changes;

    // Arbeitskopie fuer Hintergrund-Aufgaben: die Oberflaeche darf das Original derweil bearbeiten, ohne dass beide Seiten dieselben Felder schreiben.
    public RenameItem Clone()
    {
        var c = new RenameItem
        {
            Source = Source, RelativeSource = RelativeSource, Info = Info, Library = Library, SameSource = SameSource,
            NewName = NewName, Edited = Edited, Status = Status, Selected = Selected,
            OtherKind = OtherKind, Sample = Sample, SeriesFromName = SeriesFromName, MixedSeries = MixedSeries, MovableOrphans = MovableOrphans,
        };
        c.AnalysisNotes.AddRange(AnalysisNotes);
        c.Notes.AddRange(Notes);
        c.Orphans.AddRange(Orphans);
        return c;
    }

    // Ergebnis einer Arbeitskopie uebernehmen (Name, Status, Hinweise, Auswahl).
    public void TakeResult(RenameItem from)
    {
        NewName = from.NewName;
        Status = from.Status;
        Selected = from.Selected;
        MovableOrphans = from.MovableOrphans;
        Notes.Clear();
        Notes.AddRange(from.Notes);
    }
}

public sealed record RenamePreset(string Name, string Template, bool BuiltIn = false);

public sealed class RenameOptions
{
    public string Template { get; init; } = DefaultTemplate;

    public const string DefaultTemplate = "S{S}E{E} - {Titel}";

    public const string OldDefaultTemplate = "{Serie} - S{S}E{E} - {Titel}";

    public RenameKind Kind { get; init; } = RenameKind.Series;

    public const string DefaultMovieTemplate = "{Titel} ({Jahr}) - {Edition}";

    public static string DefaultFor(RenameKind k) => k == RenameKind.Movies ? DefaultMovieTemplate : DefaultTemplate;

    public static IReadOnlyList<RenamePreset> BuiltInFor(RenameKind k) => k == RenameKind.Movies ? BuiltInMoviePresets : BuiltInPresets;

    public static IReadOnlyList<RenamePreset> BuiltInMoviePresets =>
    [
        new(L.T("Standard", "Standard"), DefaultMovieTemplate, true),
        new(L.T("Titel und Jahr", "Title and year"), "{Titel} ({Jahr})", true),
        new(L.T("Fassung in Klammern", "Edition in brackets"), "{Titel} ({Jahr}) [{Edition}]", true),
        new(L.T("Nur Titel", "Title only"), "{Titel}", true),
        new(L.T("Jahr zuerst", "Year first"), "{Jahr} - {Titel} - {Edition}", true),
    ];

    public static IReadOnlyList<RenamePreset> BuiltInPresets =>
    [
        new(L.T("Standard", "Standard"), DefaultTemplate, true),
        new(L.T("Nur Staffel und Folge", "Season and episode only"), "S{S}E{E}", true),
        new(L.T("Mit Serie", "With series"), "{Serie} - S{S}E{E} - {Titel}", true),
        new(L.T("Mit Serie und Jahr", "With series and year"), "{Serie} ({Jahr}) - S{S}E{E} - {Titel}", true),
        new(L.T("Kurz 2x09", "Short 2x09"), "{Staffel}x{E} - {Titel}", true),
    ];

    public bool UseNfo { get; init; } = true;

    /// <summary>Ergebnis der Analyse: Dateien, die wegen Punkt oder Leerzeichen am Namensende ausgelassen wurden.</summary>
    public int OddNames { get; set; }

    public bool IncludeTarget { get; init; } = true;

    public string SeriesFilter { get; init; } = "";

    public IEnumerable<string> Extensions { get; init; } = [".mkv", ".mp4", ".m2ts", ".avi"];

    public IReadOnlyList<RenameLibrary> Libraries { get; init; } = [];

    public string? LocalJournalDir { get; init; }
}

public static partial class RenamePlanner
{
    public const string JournalFolder = "_Umbenennung";

    public static List<string> CollectFiles(IEnumerable<string> sources, IEnumerable<string> extensions, CancellationToken ct = default, Action<int>? oddNames = null)
    {
        var exts = new HashSet<string>(extensions.Select(e => e.StartsWith('.') ? e : "." + e), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var src in sources.Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            ct.ThrowIfCancellationRequested();
            IEnumerable<string> files;
            if (Directory.Exists(src))
            {
                // Auch die vom Scanner verworfene gleichnamige Zweitdatei: sonst bliebe sie beim alten Namen und käme danach als eigene Quelle dran.
                var r = Scanner.Find(src, new ScanFilter { Extensions = exts, Cancel = ct });
                files = r.Files.Concat(r.DroppedDuplicates);
                if (r.OddNames > 0) oddNames?.Invoke(r.OddNames);
            }
            else files = File.Exists(src) && exts.Contains(Path.GetExtension(src)) ? [Path.GetFullPath(src)] : [];
            foreach (var f in files)
                if (seen.Add(f)) list.Add(f);
        }
        return list;
    }

    public static (string SeriesDir, string? SeasonFolder) ResolveFolders(string file)
    {
        var dir = Path.GetDirectoryName(file) ?? "";
        var name = Path.GetFileName(dir);
        if (EpisodeParser.SeasonFromFolderName(name) is not null)
            return (Path.GetDirectoryName(dir) is { Length: > 0 } parent ? parent : dir, name);
        return (dir, null);
    }

    public static List<RenameItem> Analyze(IEnumerable<string> sources, RenameOptions opt, CancellationToken ct = default)
    {
        var chosen = sources as IReadOnlyCollection<string> ?? sources.ToList();
        var files = CollectFiles(chosen, opt.Extensions, ct, n => opt.OddNames += n);
        if (opt.IncludeTarget) files = WithoutPulledOutputs(files, opt.Libraries);
        var otherSpelling = OtherSpellingFor(chosen, opt.Libraries);
        if (opt.Kind == RenameKind.Movies) return AnalyzeMovies(files, opt, otherSpelling, ct);
        var shows = new Dictionary<string, (string Title, string Year, bool FromFolder)>(StringComparer.OrdinalIgnoreCase);
        var items = new List<RenameItem>();
        var folders = new FolderFiles();
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            var (seriesDir, seasonFolder) = ResolveFolders(f);
            var seriesFolder = Path.GetFileName(seriesDir);
            if (opt.SeriesFilter.Length > 0 && !seriesFolder.Contains(opt.SeriesFilter, StringComparison.OrdinalIgnoreCase)) continue;

            var stem = Path.GetFileNameWithoutExtension(f);
            var info = EpisodeParser.Parse(stem, seasonFolder);
            var notes = new List<string>(info.Notes);

            // Samples und Trailer nicht als Folge umbenennen: sonst Konflikt mit der echten Folge oder ein Sample unter deren Namen.
            if (IsSeriesSample(f))
            {
                var sampleLib = opt.IncludeTarget ? LibraryFor(f, opt.Libraries) : null;
                var sampleItem = new RenameItem
                {
                    Source = f, Sample = true, Info = info with { Season = null, Episode = null }, Library = sampleLib, SameSource = SameSourceAs(sampleLib, opt.Libraries),
                    RelativeSource = Path.GetRelativePath(Path.GetDirectoryName(seriesDir) is { Length: > 0 } sp ? sp : seriesDir, f),
                };
                sampleItem.AnalysisNotes.Add(SampleText);
                items.Add(sampleItem);
                continue;
            }

            if (!shows.TryGetValue(seriesDir, out var show))
            {
                var title = "";
                var year = "";
                var nfoFile = Path.Combine(seriesDir, "tvshow.nfo");
                if (opt.UseNfo && EpisodeParser.ReadNfo(nfoFile) is { } tv)
                {
                    title = tv.Title;
                    year = tv.Year;
                }
                var fromFolder = title.Length == 0;
                // Kennungen am Ende gehören nicht zum Namen: "Doctor Who (2005) [tvdbid-78804]".
                if (fromFolder) title = FolderIds.Replace(seriesFolder, "") is { Length: > 0 } plain ? plain : seriesFolder;
                // Staffelpaket als Serienordner („Breaking.Bad.S01.1080p.BluRay-GRP“): nur der Teil vor der Staffel ist der Name.
                if (fromFolder && SeasonPack().Match(title) is { Success: true } pack && EpisodeParser.CleanSeries(pack.Groups["t"].Value) is { Length: > 0 } packTitle)
                    title = packTitle;
                if (year.Length == 0 && Regex.Match(seriesFolder, @"\((?<y>[0-9]{4})\)") is { Success: true } fy) year = fy.Groups["y"].Value;
                shows[seriesDir] = show = (title, year, fromFolder);
            }

            // Ohne Staffelordner kann der Ordner auch eine Ablage sein ("Downloads"): steht vor der Kennung ein Serienname,
            // der nicht zum Ordner passt, gilt der aus dem Dateinamen.
            var seriesTitle = show.Title;
            var seriesYear = show.Year;
            var seriesFromName = false;
            if (seasonFolder is null && show.FromFolder && EpisodeParser.SeriesFromName(stem) is { Series.Length: > 0 } byName)
            {
                var fileKey = DuplicateNames.Episode(stem).SeriesKey;
                var folderKey = DuplicateNames.SeriesKey(seriesFolder);
                if (fileKey.Length > 0 && folderKey.Length > 0 && !fileKey.Contains(folderKey, StringComparison.Ordinal) && !folderKey.Contains(fileKey, StringComparison.Ordinal))
                {
                    seriesTitle = byName.Series;
                    seriesYear = byName.Year;
                    seriesFromName = true;
                }
            }

            if (opt.UseNfo && Sibling(f, ".nfo", folders) is { } nfoPath && EpisodeParser.ReadNfo(nfoPath) is { } nfo)
            {
                if (nfo.Title.Length > 0 && !(nfo.TitleIsFallback && info.Title.Length > 0) && !LooksLikeFileName(nfo.Title, Path.GetFileNameWithoutExtension(f))) info = info with { Title = nfo.Title, TitleSource = "nfo" };
                if (info.SeasonFromFolder && nfo.Season == info.Season && nfo.Episode == info.Episode) info = info with { SeasonFromFolder = false };
                if (info.Season is null && nfo.Season is not null) info = info with { Season = nfo.Season };
                if (info.Episode is null && nfo.Episode is not null) info = info with { Episode = nfo.Episode };
                if (nfo.Season is not null && info.Season is not null && nfo.Season != info.Season
                    || nfo.Episode is not null && info.Episode is not null && nfo.Episode != info.Episode && info.EpisodeEnd is null)
                    notes.Add(L.T($".nfo sagt S{nfo.Season:00}E{nfo.Episode:00}, der Dateiname etwas anderes", $".nfo says S{nfo.Season:00}E{nfo.Episode:00}, the file name says otherwise"));
            }
            info = info with { Series = seriesTitle, Year = seriesYear };

            var library = opt.IncludeTarget ? LibraryFor(f, opt.Libraries) : null;
            if (library is null && opt.IncludeTarget && opt.Libraries.Count > 0 && otherSpelling(seriesDir) is { } otherRoot)
                notes.Add(OtherSpellingNote(otherRoot));
            var display = Path.GetRelativePath(Path.GetDirectoryName(seriesDir) is { Length: > 0 } p ? p : seriesDir, f);
            if (SourceStillThere(f, opt.Libraries, folders)) notes.Add(SourceStillThereNote);
            var item = new RenameItem { Source = f, RelativeSource = display, Info = info, Library = library, SameSource = SameSourceAs(library, opt.Libraries), SeriesFromName = seriesFromName };
            item.AnalysisNotes.AddRange(notes);
            items.Add(item);
        }
        SinglePartsAsTitle(items);
        MarkMixedSeries(items);
        var movieFolders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            var info = item.Info;
            if (item.Sample) continue;
            if (info.Season is null || info.Episode is null)
            {
                item.AnalysisNotes.Add(L.T("Staffel/Folge nicht erkennbar", "Season/episode not recognised"));
                if (EpisodeParser.EpisodeMarker(item.OldName).Length == 0
                    && (EpisodeParser.ParseMovie(item.OldName) is { Year.Length: > 0, Title.Length: > 0 } || InMovieFolder(item.Source, folders, movieFolders)))
                {
                    item.OtherKind = true;
                    item.AnalysisNotes.Add(L.T("sieht nach Film aus: Modus Filme verwenden", "looks like a movie: use the Movies mode"));
                }
            }
            else
            {
                if (info.SeasonFromFolder) item.AnalysisNotes.Add(L.T("Staffel aus dem Ordnernamen", "Season taken from the folder name"));
                if (info.Title.Length == 0) item.AnalysisNotes.Add(L.T("kein Folgentitel gefunden", "no episode title found"));
            }
        }
        PreferNameTitles(items);
        FindOrphans(items, ct);
        Render(items, opt.Template, initial: true);
        Validate(items, null, ct);
        return items;
    }

    // „Film.2026.German.1080p-GRP\grp-film.mkv“: das Jahr steht nur im Ordner und das Video liegt dort allein.
    private static bool InMovieFolder(string file, FolderFiles folders, Dictionary<string, bool> known)
    {
        var dir = Path.GetDirectoryName(file) ?? "";
        if (known.TryGetValue(dir, out var movie)) return movie;
        var name = Path.GetFileName(dir);
        return known[dir] = EpisodeParser.SeasonFromFolderName(name) is null && !SeasonPack().IsMatch(name) && EpisodeParser.EpisodeMarker(name).Length == 0
            && EpisodeParser.ParseMovie(name) is { Year.Length: > 0, Title.Length: > 0, YearUncertain: false }
            && folders.Named(dir, "tvshow.nfo") is null
            && folders.Of(dir).Count(f => DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(f))
                && !f.EndsWith(".part.mkv", StringComparison.OrdinalIgnoreCase) && !IsMovieSample(f)) == 1;
    }

    private static string SampleText => L.T("Sample oder Trailer: wird nicht umbenannt", "Sample or trailer: not renamed");

    [GeneratedRegex(@"(?<![a-z0-9])sample(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex SampleWord();

    // Serien: "sample" irgendwo im Namen, "trailer" nur am Ende ("…-trailer") oder ein Ordner "Sample"/"Samples"/"Trailer".
    // Ein Folgentitel wie "Trailer Park" bleibt eine Folge.
    // Filme: wie bei Serien, „trailer“ aber überall außer am Anfang („Film (2010) - Trailer 2“); „Trailer Park Boys“ bleibt ein Film.
    private static bool IsMovieSample(string file) =>
        IsSeriesSample(file) || Regex.IsMatch(Path.GetFileNameWithoutExtension(file), @"(?<=.)(?<![a-z])trailer(?![a-z])", RegexOptions.IgnoreCase);

    private static bool IsSeriesSample(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file);
        var folder = Path.GetFileName(Path.GetDirectoryName(file) ?? "");
        return SampleWord().IsMatch(stem) || Regex.IsMatch(stem, @"[ ._-]trailer$", RegexOptions.IgnoreCase)
               || Regex.IsMatch(folder, BonusFolders, RegexOptions.IgnoreCase);
    }

    // Bonusmaterial-Ordner (Jellyfin/Plex): keine Folgen, werden nicht umbenannt.
    private const string BonusFolders = @"^(samples?|trailers?|extras|featurettes|behind the scenes|deleted scenes|interviews)$";

    // Liegen in einem Ordner ohne Staffelordner Folgen verschiedener Serien (Name vor der Kennung)? Dann geht mit einer
    // Vorlage ohne {Serie} der Serienname verloren (siehe Render).
    private static void MarkMixedSeries(List<RenameItem> items)
    {
        foreach (var g in items.Where(i => i.Info.Recognized && !i.Info.Movie && ResolveFolders(i.Source).SeasonFolder is null)
                     .GroupBy(i => Path.GetDirectoryName(i.Source) ?? "", StringComparer.OrdinalIgnoreCase))
        {
            var keys = g.Select(i => DuplicateNames.Episode(i.OldName).SeriesKey).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).Count();
            if (keys < 2) continue;
            foreach (var it in g) it.MixedSeries = true;
        }
    }

    private static bool LooksLikeFileName(string title, string fileName)
    {
        if (title.Contains(' ') || title.IndexOfAny(['.', '-', '_']) < 0) return false;
        static string N(string x) => Regex.Replace(x.ToLowerInvariant(), "[^a-z0-9äöüß]", "");
        var t = N(title);
        return t.Length > 0 && N(fileName).StartsWith(t, StringComparison.Ordinal);
    }

    // "Teil N" macht nur dann einen Teil-Buchstaben (S02E01a), wenn es zur selben Folge im selben Ordner auch andere Teile
    // gibt; allein ist es Titel, sonst entstuende "S02E01a" mit leerem Titel und Status "sicher".
    private static void SinglePartsAsTitle(List<RenameItem> items)
    {
        foreach (var g in items.Where(i => i.Info.Recognized && !i.Info.Movie)
                     .GroupBy(i => (Dir: (Path.GetDirectoryName(i.Source) ?? "").ToLowerInvariant(), i.Info.Season, i.Info.Episode)))
        {
            if (g.Select(i => i.Info.PartLetter).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) continue;
            foreach (var it in g.Where(i => i.Info.PartFromText))
            {
                var title = it.Info.TitleSource == "nfo" ? it.Info.Title : it.Info.TitleWithPart;
                it.Info = it.Info with
                {
                    PartLetter = "", PartFromText = false, Title = title,
                    TitleSource = it.Info.TitleSource == "nfo" ? "nfo" : title.Length > 0 ? "name" : "",
                };
            }
        }
    }

    private static void PreferNameTitles(List<RenameItem> items)
    {
        var groups = items.Where(i => i.Info.Recognized && i.Info.TitleSource == "nfo")
            .GroupBy(i => (Path.GetDirectoryName(i.Source)!.ToLowerInvariant(), i.Info.Season, i.Info.Episode, i.Info.EpisodeEnd, i.Info.PartLetter, i.Info.Title.ToLowerInvariant()))
            .Where(g => g.Count() > 1);
        foreach (var g in groups)
        {
            var named = g.Select(i => (Item: i, Name: EpisodeParser.Parse(Path.GetFileNameWithoutExtension(i.Source), ResolveFolders(i.Source).SeasonFolder).Title)).ToList();
            var withName = named.Where(n => n.Name.Length > 0).ToList();
            if (withName.Count == 0 || named.Count - withName.Count > 1) continue;
            if (withName.Select(n => n.Name.ToLowerInvariant()).Distinct().Count() < withName.Count) continue;
            foreach (var (item, name) in withName)
            {
                item.Info = item.Info with { Title = name, TitleSource = "name" };
                item.AnalysisNotes.Add(L.T("Mehrere Dateien zu dieser Folge: Titel aus dem Dateinamen statt aus der .nfo", "Several files for this episode: title from the file name instead of the .nfo"));
            }
        }
    }

    // Jahr in Klammern am Ende des Ordnernamens, auch vor Fassung oder Kennung: "Avatar (2009) [Extended]", "Inception (2010) {imdb-tt1375666}".
    private static readonly Regex FolderIds = new(@"(?:\s*(?:\[[^\]]*\]|\{[^}]*\}))+\s*$", RegexOptions.Compiled);

    private static readonly Regex FolderYear = new(@"\((?<y>(?:19|20)[0-9]{2})\)(?:\s*(?:\[[^\]]*\]|\{[^}]*\}))*\s*$", RegexOptions.Compiled);

    private static List<RenameItem> AnalyzeMovies(List<string> files, RenameOptions opt, Func<string, string?> otherSpelling, CancellationToken ct)
    {
        var items = new List<RenameItem>();
        var folders = new FolderFiles();
        var exts = new HashSet<string>(opt.Extensions.Select(e => e.StartsWith('.') ? e : "." + e), StringComparer.OrdinalIgnoreCase);
        var perFolder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int VideosIn(string dir)
        {
            if (perFolder.TryGetValue(dir, out var n)) return n;
            try
            {
                n = Directory.EnumerateFiles(dir).Count(f => exts.Contains(Path.GetExtension(f))
                    && !f.EndsWith(".part.mkv", StringComparison.OrdinalIgnoreCase)
                    && !IsMovieSample(f));
            }
            catch
            {
                n = 99;
            }
            return perFolder[dir] = n;
        }
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            var dir = Path.GetDirectoryName(f) ?? "";
            var folder = Path.GetFileName(dir);
            var stem = Path.GetFileNameWithoutExtension(f);
            if (opt.SeriesFilter.Length > 0 && !folder.Contains(opt.SeriesFilter, StringComparison.OrdinalIgnoreCase)
                && !stem.Contains(opt.SeriesFilter, StringComparison.OrdinalIgnoreCase)) continue;

            var notes = new List<string>();
            var info = EpisodeParser.ParseMovie(stem);
            var library = opt.IncludeTarget ? LibraryFor(f, opt.Libraries) : null;
            if (library is null && opt.IncludeTarget && opt.Libraries.Count > 0 && otherSpelling(dir) is { } otherRoot)
                notes.Add(OtherSpellingNote(otherRoot));
            var display = Path.GetRelativePath(Path.GetDirectoryName(dir) is { Length: > 0 } p ? p : dir, f);

            // Serienfolgen gehören in den Modus Serien: als Film umbenannt wäre die Folgenangabe weg ("Serie (2019)\S01E01 - Pilot" → "Serie (2019)").
            var nfoPath = opt.UseNfo ? Sibling(f, ".nfo", folders) : null;
            if (EpisodeHint(f, stem, nfoPath) is { Length: > 0 } why)
            {
                var ep = new RenameItem { Source = f, RelativeSource = display, Info = info with { Title = "" }, Library = library, SameSource = SameSourceAs(library, opt.Libraries), OtherKind = true };
                ep.AnalysisNotes.Add(L.T($"sieht nach Serienfolge aus ({why}): Modus Serien verwenden", $"looks like a TV episode ({why}): use the Series mode"));
                items.Add(ep);
                continue;
            }

            var fromFolder = EpisodeParser.ParseMovie(folder);
            var ownFolder = VideosIn(dir) == 1 || info.Part is not null;
            if (ownFolder && fromFolder.Year.Length > 0 && FolderYear.IsMatch(folder))
            {
                if (info.Year.Length > 0 && info.Year != fromFolder.Year)
                    notes.Add(L.T($"Ordner sagt {fromFolder.Year}, der Dateiname {info.Year}", $"folder says {fromFolder.Year}, the file name says {info.Year}"));
                // „Neuzugänge (2024)\Oppenheimer.mkv“: der Ordner kann auch eine Ablage sein.
                else if (info.Year.Length == 0 && !SharesWord(info.Title, fromFolder.Title))
                    notes.Add(L.T($"Titel aus dem Ordner, die Datei heißt „{info.Title}“", $"title from the folder, the file is called “{info.Title}”"));
                info = info with { Title = fromFolder.Title, Year = fromFolder.Year, TitleSource = "folder",
                                   Edition = info.Edition.Length > 0 ? info.Edition : fromFolder.Edition };
            }
            // „Neu 2024\Oppenheimer.mkv“: ein Ordner mit Jahr am Ende kann auch eine Ablage sein; nur bei gemeinsamem Wort übernehmen.
            else if (info.Year.Length == 0 && ownFolder && fromFolder.Year.Length > 0 && (!fromFolder.YearUncertain || SharesWord(info.Title, fromFolder.Title)))
            {
                info = info with { Title = fromFolder.Title, Year = fromFolder.Year, TitleSource = "folder" };
            }

            if (opt.UseNfo)
            {
                // Aus dem schon gelesenen Ordnerinhalt: eigene Abfragen je Film wären bei 5000 Filmen auf dem NAS 10000 Zugriffe mehr.
                var nfo = (nfoPath is not null ? EpisodeParser.ReadMovieNfo(nfoPath) : null)
                          ?? (ownFolder && folders.Named(dir, "movie.nfo") is { } movieNfo ? EpisodeParser.ReadMovieNfo(movieNfo) : null);
                if (nfo is not null)
                {
                    if (nfo.Title.Length > 0) info = info with { Title = nfo.Title, TitleSource = "nfo" };
                    if (nfo.Year.Length > 0)
                    {
                        if (info.Year.Length > 0 && info.Year != nfo.Year)
                            notes.Add(L.T($".nfo sagt {nfo.Year}, der Name {info.Year}", $".nfo says {nfo.Year}, the name says {info.Year}"));
                        info = info with { Year = nfo.Year };
                    }
                    if (nfo.Edition.Length > 0 && info.Edition.Length == 0) info = info with { Edition = nfo.Edition };
                }
            }

            // Wie bei Serien: „Trailer“ nur am Ende („Film-trailer“), „Trailer Park Boys“ ist ein Film.
            var sample = IsMovieSample(f);
            if (sample)
            {
                info = info with { Title = "" };
                notes.Add(SampleText);
            }

            if (SourceStillThere(f, opt.Libraries, folders)) notes.Add(SourceStillThereNote);
            var item = new RenameItem { Source = f, RelativeSource = display, Info = info, Library = library, SameSource = SameSourceAs(library, opt.Libraries), Sample = sample };
            item.AnalysisNotes.AddRange(notes);
            if (sample) { items.Add(item); continue; }
            if (!info.Recognized) item.AnalysisNotes.Add(L.T("Titel nicht erkennbar", "Title not recognised"));
            else if (info.Year.Length == 0) item.AnalysisNotes.Add(L.T("kein Jahr gefunden", "no year found"));
            else if (info.YearUncertain && info.TitleSource == "name")
                item.AnalysisNotes.Add(L.T($"{info.Year} könnte zum Titel gehören (z.B. „Wonder Woman 1984“)", $"{info.Year} could be part of the title (e.g. “Wonder Woman 1984”)"));
            items.Add(item);
        }
        Render(items, opt.Template, initial: true);
        Validate(items, null, ct);
        return items;
    }

    // Warum eine Datei im Modus Filme nach Serienfolge aussieht ("S01E01", Ordner "Staffel 1", .nfo mit <episodedetails>),
    // sonst "". Ein Staffelordner zählt nur ohne Jahr in Klammern im Namen ("Staffel 1\24 Stunden (2005)" bleibt ein Film).
    private static string EpisodeHint(string file, string stem, string? nfoPath)
    {
        if (EpisodeParser.EpisodeMarker(stem) is { Length: > 0 } marker) return marker;
        var season = ResolveFolders(file).SeasonFolder;
        if (season is not null && EpisodeParser.SeasonFromFolderName(season) > 0 && !EpisodeParser.HasParenYear(stem))
            return L.T($"Ordner „{season}“", $"folder “{season}”");
        if (nfoPath is not null && EpisodeParser.IsEpisodeNfo(nfoPath)) return L.T(".nfo einer Folge", "episode .nfo");
        return "";
    }

    /// <summary>Passt die Art nicht? Sieht mehr als die Hälfte (ohne Samples) nach der anderen Art aus, die vorgeschlagene Art, sonst null.</summary>
    public static RenameKind? SuggestedKind(IReadOnlyCollection<RenameItem> items, RenameKind kind)
    {
        if (items.Count(i => i.OtherKind) * 2 <= items.Count(i => i.OtherKind || !i.Sample)) return null;
        return kind == RenameKind.Movies ? RenameKind.Series : RenameKind.Movies;
    }

    private static bool UsesSeries(string template) => Regex.IsMatch(template ?? "", @"\{(Serie|Series)\}", RegexOptions.IgnoreCase);

    public static void Render(IEnumerable<RenameItem> items, string template, bool initial = false)
    {
        var usesSeries = UsesSeries(template);
        // Ein Ordnerinhalt je Anzeige: sonst listete jeder Eintrag mit Begleitdateien seinen Ordner neu auf (auf dem NAS O(n²)).
        var folders = new FolderFiles();
        foreach (var it in items)
        {
            it.Notes.Clear();
            it.Notes.AddRange(it.AnalysisNotes);
            // Von Hand benannt zählt auch ohne erkannte Folge.
            if (!it.Info.Recognized && !(it.Edited && it.NewName != it.OldName))
            {
                it.NewName = it.OldName;
                it.Status = RenameStatus.Unknown;
            }
            else
            {
                if (!it.Edited) it.NewName = BuildName(template, it.Info);
                it.MovableOrphans = null;
                if (it.Orphans.Count > 0)
                {
                    // Ist der Zielname schon belegt, bleibt die Begleitdatei liegen (wie in Moves): nur was wirklich verschoben wird,
                    // zählt als Änderung, sonst stünde der Eintrag nach jedem Lauf wieder als „sicher“ da.
                    var movable = MovableOrphanFiles(it, folders);
                    it.MovableOrphans = movable.Count;
                    if (movable.Count > 0)
                        it.Notes.Add(movable.Count == 1
                            ? L.T($"1 Begleitdatei mit altem Namen wird mit umbenannt ({Path.GetFileName(movable[0])})", $"1 companion file with an old name is renamed as well ({Path.GetFileName(movable[0])})")
                            : L.T($"{movable.Count} Begleitdateien mit altem Namen werden mit umbenannt", $"{movable.Count} companion files with an old name are renamed as well"));
                    var stays = it.Orphans.Where(o => !SameName(o.File, Path.Combine(Path.GetDirectoryName(o.File)!, it.NewName + o.Suffix))).Select(o => o.File)
                        .Where(f => !movable.Contains(f, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (stays.Count > 0)
                        it.Notes.Add(stays.Count == 1
                            ? L.T($"1 Begleitdatei mit altem Namen bleibt liegen, ihr neuer Name ist schon belegt ({Path.GetFileName(stays[0])})", $"1 companion file with an old name stays, its new name is already taken ({Path.GetFileName(stays[0])})")
                            : L.T($"{stays.Count} Begleitdateien mit altem Namen bleiben liegen, ihr neuer Name ist schon belegt", $"{stays.Count} companion files with an old name stay, their new name is already taken"));
                }
                // Hängt von der Vorlage ab: ohne {Serie} gehen bei gemischten Ordnern die Seriennamen verloren, mit {Serie}
                // stammt der Name aus dem Dateinamen statt aus dem Ordner.
                var seriesNote = it.Info.Movie ? null
                    : it.MixedSeries && !usesSeries ? L.T("mehrere Serien im selben Ordner: ohne {Serie} in der Vorlage geht der Serienname verloren", "several series in the same folder: without {Serie} in the scheme the series name is lost")
                    : it.SeriesFromName && usesSeries ? L.T($"Serie „{it.Info.Series}“ aus dem Dateinamen, der Ordner heißt anders", $"series “{it.Info.Series}” taken from the file name, the folder is named differently")
                    : null;
                if (seriesNote is not null) it.Notes.Add(seriesNote);
                it.Status = !it.Changes ? RenameStatus.Unchanged
                    : it.Edited ? RenameStatus.Ready
                    : it.AnalysisNotes.Count > 0 || seriesNote is not null ? RenameStatus.Check
                    : RenameStatus.Ready;
            }
            if (initial) it.Selected = it.Status == RenameStatus.Ready;
            else if (!it.CanRename) it.Selected = false;
        }
    }

    public static readonly string[] Tokens = ["{S}", "{E}", "{Titel}", "{Serie}", "{Jahr}", "{Staffel}", "{Folge}"];

    public static readonly string[] MovieTokens = ["{Titel}", "{Jahr}", "{Edition}", "{Teil}"];

    public static IReadOnlyList<string> TokensFor(RenameKind k) => k == RenameKind.Movies ? MovieTokens : Tokens;

    public static string? TemplateProblem(string template, RenameKind kind = RenameKind.Series)
    {
        var t = template ?? "";
        if (kind == RenameKind.Movies)
        {
            var bad = Regex.Matches(t, @"\{(?<k>[^}]*)\}").Select(m => m.Groups["k"].Value)
                .Where(k => !new[] { "Titel", "Title", "Jahr", "Year", "Edition", "Fassung", "Teil", "Part" }.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
            if (bad.Count > 0) return L.T($"Unbekannter Platzhalter: {{{bad[0]}}}", $"Unknown placeholder: {{{bad[0]}}}");
            if (!Regex.IsMatch(t, @"\{(Titel|Title)\}", RegexOptions.IgnoreCase)) return L.T("Ohne {Titel} bekommen alle Filme denselben Namen.", "Without {Titel} all movies get the same name.");
            return null;
        }
        var hasSeason = Regex.IsMatch(t, @"\{(S|Staffel|Season)\}", RegexOptions.IgnoreCase);
        var hasEpisode = Regex.IsMatch(t, @"\{(E|Folge|Episode)\}", RegexOptions.IgnoreCase);
        var unknown = Regex.Matches(t, @"\{(?<k>[^}]*)\}").Select(m => m.Groups["k"].Value)
            .Where(k => !new[] { "S", "E", "Titel", "Title", "Serie", "Series", "Jahr", "Year", "Staffel", "Season", "Folge", "Episode" }
                .Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unknown.Count > 0) return L.T($"Unbekannter Platzhalter: {{{unknown[0]}}}", $"Unknown placeholder: {{{unknown[0]}}}");
        if (!hasEpisode) return L.T("Ohne {E} oder {Folge} bekommen alle Folgen einer Staffel denselben Namen.", "Without {E} or {Folge} all episodes of a season get the same name.");
        if (!hasSeason) return L.T("Ohne {S} oder {Staffel} ist die Staffel nur noch am Ordner erkennbar.", "Without {S} or {Staffel} the season can only be told by the folder.");
        return null;
    }

    public static string BuildName(string template, EpisodeInfo info)
    {
        if (info.Movie) return BuildMovieName(template, info);
        var t = string.IsNullOrWhiteSpace(template) ? RenameOptions.DefaultTemplate : template;
        // Steht das Jahr schon im Seriennamen ("Doctor Who (2005)", aus dem Ordner) und die Vorlage hat {Jahr}, nicht doppelt.
        var series = info.Series;
        if (info.Year.Length > 0 && Regex.IsMatch(t, @"\{(Jahr|Year)\}", RegexOptions.IgnoreCase)
            && Regex.Replace(series, $@"\s*[(\[]{Regex.Escape(info.Year)}[)\]]\s*$", "").Trim() is { Length: > 0 } plain)
            series = plain;
        var digits = info.Episode >= 100 || info.EpisodeEnd >= 100 ? "000" : "00";
        var e = info.Episode!.Value.ToString(digits);
        if (info.EpisodeEnd is int e2) e += "-E" + e2.ToString(digits);
        e += info.PartLetter;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["S"] = info.Season!.Value.ToString("00"),
            ["E"] = e,
            ["Staffel"] = info.Season!.Value.ToString(), ["Season"] = info.Season!.Value.ToString(),
            ["Folge"] = info.Episode!.Value + (info.EpisodeEnd is int x ? "-" + x : "") + info.PartLetter,
            ["Episode"] = info.Episode!.Value + (info.EpisodeEnd is int y ? "-" + y : "") + info.PartLetter,
            ["Serie"] = series, ["Series"] = series,
            ["Titel"] = info.Title, ["Title"] = info.Title,
            ["Jahr"] = info.Year, ["Year"] = info.Year,
        };
        return Finish(Regex.Replace(t, @"\{(?<k>[A-Za-z]+)\}", m => values.TryGetValue(m.Groups["k"].Value, out var v) ? v : m.Value));
    }

    private static string BuildMovieName(string template, EpisodeInfo info)
    {
        var t = string.IsNullOrWhiteSpace(template) ? RenameOptions.DefaultMovieTemplate : template;
        var part = info.Part is int n ? n.ToString() : "";
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Titel"] = info.Title, ["Title"] = info.Title,
            ["Jahr"] = info.Year, ["Year"] = info.Year,
            ["Edition"] = info.Edition, ["Fassung"] = info.Edition,
            ["Teil"] = part, ["Part"] = part,
        };
        var name = Regex.Replace(t, @"\{(?<k>[A-Za-z]+)\}", m => values.TryGetValue(m.Groups["k"].Value, out var v) ? v : m.Value);
        if (info.Part is int p && !Regex.IsMatch(t, @"\{(Teil|Part)\}", RegexOptions.IgnoreCase)) name += $" - CD{p}";
        return Finish(name);
    }

    private static string Finish(string name)
    {
        // Erst ungültige Zeichen entfernen, dann die Trenner aufräumen: ein .nfo-Titel "?" darf kein "S01E07 -" hinterlassen.
        name = Sanitize(name);
        name = Regex.Replace(name, @"\(\s*\)|\[\s*\]", "");
        name = Regex.Replace(name, @"(\s*[-–—]\s*){2,}", " - ");
        name = Regex.Replace(name, @"\s{2,}", " ").Trim(' ', '-', '.', '_', '–', '—');
        name = Regex.Replace(name, @"\s+[-–—]$", "");
        return Sanitize(Shorten(name));
    }

    // Höchstlänge eines neuen Namens: Begleitdateien (".de.forced.srt") und Vermerke (".ok_G3_<Größe>_<Größe>.txt") hängen noch
    // etwas an, und mehr als 255 Zeichen je Name kann Windows nicht.
    public const int MaxNameLength = 180;

    public static string Shorten(string name)
    {
        if (name.Length <= MaxNameLength) return name;
        // Die Folgenangabe bleibt: ohne sie erkennten Plex, Jellyfin und das Umbenennen selbst die Folge nicht mehr.
        var ep = Regex.Match(name, @"\bS\d{1,3}E\d{1,4}(?:-?E\d{1,4})*[a-i]?\b", RegexOptions.IgnoreCase);
        var cut = ep.Success && ep.Index + ep.Length > MaxNameLength
            ? Cut(name, MaxNameLength - ep.Length - 3).TrimEnd(' ', '-', '.', '_', '–', '—') + " - " + ep.Value
            : Cut(name, MaxNameLength);
        return cut.TrimEnd(' ', '-', '.', '_', '–', '—');

        static string Cut(string s, int n) => char.IsHighSurrogate(s[n - 1]) ? s[..(n - 1)] : s[..n];
    }

    public static string Sanitize(string name)
    {
        var sb = new StringBuilder(name.Length);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            switch (c)
            {
                case ':':
                    if (i > 0 && char.IsDigit(name[i - 1]) && i + 1 < name.Length && char.IsDigit(name[i + 1])) sb.Append('.');
                    else { TrimEnd(sb); sb.Append(" - "); while (i + 1 < name.Length && name[i + 1] == ' ') i++; }
                    break;
                case '/' or '\\' or '|': sb.Append('-'); break;
                case '"': sb.Append('\''); break;
                case '?' or '*' or '<' or '>': break;
                default:
                    if (c >= 32) sb.Append(c);
                    break;
            }
        }
        var s = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s{2,}", " ");
        s = s.Replace(" - - ", " - ");
        return s.Trim().TrimEnd('.', ' ');
    }

    private static void TrimEnd(StringBuilder sb)
    {
        while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
    }

    public static List<string> Companions(string videoFile, FolderFiles? folders = null)
    {
        folders ??= new FolderFiles();
        var name = Nfc(Path.GetFileNameWithoutExtension(videoFile));
        var result = new List<string>();
        var candidates = folders.StartingWith(Path.GetDirectoryName(videoFile)!, name);
        var longer = candidates.Where(f => !string.Equals(f, videoFile, StringComparison.OrdinalIgnoreCase)
                                           && DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(f)))
            .Select(f => Path.GetFileNameWithoutExtension(folders.NameOf(f))).Where(n => n.Length > name.Length).ToList();
        foreach (var f in candidates)
        {
            if (string.Equals(f, videoFile, StringComparison.OrdinalIgnoreCase)) continue;
            var own = folders.NameOf(f);
            if (longer.Any(l => StartsWithName(own, l))) continue;
            if (own.Length <= name.Length) continue;
            var next = own[name.Length];
            if (next != '.' && next != '-' && next != '_') continue;
            if (!Sidecars.Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) continue;
            var rest = own[(name.Length + 1)..];
            if (next == '-' && !Sidecars.ArtworkMarks.Any(a => rest.StartsWith(a, StringComparison.OrdinalIgnoreCase))) continue;
            if (next == '_' && !rest.StartsWith("chapters", StringComparison.OrdinalIgnoreCase)) continue;
            result.Add(f);
        }
        return result;
    }

    private static bool StartsWithName(string fileName, string videoName) =>
        fileName.Length > videoName.Length && fileName.StartsWith(videoName, StringComparison.OrdinalIgnoreCase) && fileName[videoName.Length] is '.' or '-' or '_';

    private static string Nfc(string s) => s.IsNormalized(NormalizationForm.FormC) ? s : s.Normalize(NormalizationForm.FormC);

    // Manche Server (macOS, SMB) sehen „é“ als ein oder zwei Zeichen als dieselbe Datei: dann ist der neue Name kein anderer.
    public static bool SameName(string a, string b) => string.Equals(Nfc(a), Nfc(b), StringComparison.OrdinalIgnoreCase);

    public static string SuffixAfter(string fileName, string baseName)
    {
        var f = Nfc(fileName);
        var b = Nfc(baseName);
        return f.Length >= b.Length && f.StartsWith(b, StringComparison.OrdinalIgnoreCase) ? f[b.Length..] : Path.GetExtension(fileName);
    }

    public static string? Sibling(string file, string ext, FolderFiles? folders = null)
    {
        var exact = Path.ChangeExtension(file, ext);
        // Mit Ordnerinhalt keine eigene Abfrage: bei 2000 Folgen auf dem NAS wären das 2000 Zugriffe mehr.
        if (folders is null && File.Exists(exact)) return exact;
        return (folders ?? new FolderFiles()).Named(Path.GetDirectoryName(file)!, Nfc(Path.GetFileName(exact)));
    }

    /// <summary>Ordnerinhalt einmal je Ordner lesen: sonst fragte jede Datei den ganzen Ordner ab (2000 Folgen auf dem NAS = Millionen Einträge).
    /// Eigene Verschiebungen trägt Moved nach.</summary>
    public sealed class FolderFiles
    {
        private readonly Dictionary<string, List<string>> _dirs = new(StringComparer.OrdinalIgnoreCase);
        // Normalisierte Namen je Ordner, einmal gebildet: sonst normalisierte jede Datei den ganzen Ordner neu (quadratisch).
        // Sorted: nach Namen sortiert, damit Begleitdateien ohne Durchsuchen des ganzen Ordners gefunden werden.
        private readonly Dictionary<string, (Dictionary<string, string> NameOf, Dictionary<string, string> ByName, List<(string Name, string File)> Sorted)> _index = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Of(string dir)
        {
            if (_dirs.TryGetValue(dir, out var files)) return files;
            // Nicht lesbar (NAS-Aussetzer) wird nicht gemerkt: sonst gälte der Ordner für den ganzen Lauf als leer.
            try
            {
                _failed.Remove(dir);
                return Directory.Exists(dir) ? _dirs[dir] = Directory.EnumerateFiles(dir).ToList() : [];
            }
            catch
            {
                _failed.Add(dir);
                return [];
            }
        }

        private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Letztes Lesen scheiterte (nicht: Ordner fehlt): „keine Ausgabe da“ wäre dann nur geraten.</summary>
        public bool Unreadable(string dir) => _failed.Contains(dir);

        /// <summary>Der Ordner wurde wirklich gelesen (nicht: er fehlte gerade).</summary>
        public bool Listed(string dir) => _dirs.ContainsKey(dir);

        private (Dictionary<string, string> NameOf, Dictionary<string, string> ByName, List<(string Name, string File)> Sorted) Index(string dir)
        {
            if (_index.TryGetValue(dir, out var idx)) return idx;
            var files = Of(dir);
            idx = (new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase), new(files.Count));
            foreach (var f in files)
            {
                var n = Nfc(Path.GetFileName(f));
                idx.NameOf[f] = n;
                idx.ByName.TryAdd(n, f);
                idx.Sorted.Add((n, f));
            }
            idx.Sorted.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
            if (_dirs.ContainsKey(dir)) _index[dir] = idx;
            return idx;
        }

        /// <summary>Dateiname in Form C (macOS-Freigaben liefern zerlegte Umlaute).</summary>
        public string NameOf(string file) =>
            Index(Path.GetDirectoryName(file)!).NameOf.TryGetValue(file, out var n) ? n : Nfc(Path.GetFileName(file));

        /// <summary>Alle Dateien des Ordners, deren Name (Form C) so beginnt.</summary>
        public List<string> StartingWith(string dir, string prefix)
        {
            var sorted = Index(dir).Sorted;
            int lo = 0, hi = sorted.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (StringComparer.OrdinalIgnoreCase.Compare(sorted[mid].Name, prefix) < 0) lo = mid + 1; else hi = mid;
            }
            var result = new List<string>();
            for (; lo < sorted.Count && sorted[lo].Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase); lo++) result.Add(sorted[lo].File);
            return result;
        }

        public bool Has(string dir, string file) => Index(dir).NameOf.ContainsKey(file);

        public string? Named(string dir, string name) => Index(dir).ByName.GetValueOrDefault(Nfc(name));

        public void Forget(string dir)
        {
            _dirs.Remove(dir);
            _index.Remove(dir);
        }

        public void Moved(string from, string to)
        {
            if (_dirs.TryGetValue(Path.GetDirectoryName(from)!, out var a)) a.RemoveAll(f => string.Equals(f, from, StringComparison.OrdinalIgnoreCase));
            if (_dirs.TryGetValue(Path.GetDirectoryName(to)!, out var b)) b.Add(to);
            _index.Remove(Path.GetDirectoryName(from)!);
            _index.Remove(Path.GetDirectoryName(to)!);
        }
    }

    private static readonly string[] SuffixMarks = ["_chapters", ".chapters", .. Sidecars.ArtworkMarks.Select(a => "-" + a)];
    private static readonly HashSet<string> SubtitleExtensions = new(StringComparer.OrdinalIgnoreCase) { ".srt", ".ass", ".ssa", ".sub", ".idx", ".vtt", ".sup" };
    private static readonly HashSet<string> SubtitleFlags = new(StringComparer.OrdinalIgnoreCase) { "forced", "sdh", "hi", "cc", "default", "full" };

    [GeneratedRegex(@"^(?<t>.+?)[ ._-]+(?:S(?:eason|eries|taffel)?[ ._-]*[0-9]{1,2}|(?:S|(?:Season|Staffel)[ ._-]*)(?:19|20)[0-9]{2})(?:[ ._-]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonPack();

    // Regionale Kennung wie „pt-BR“ oder „es-419“.
    [GeneratedRegex(@"^(?<l>[A-Za-z]{2,3})-[A-Za-z0-9]{2,3}$")]
    private static partial Regex RegionalCode();

    public static string OrphanSuffix(string file)
    {
        var ext = Path.GetExtension(file);
        var stem = Path.GetFileNameWithoutExtension(file);
        foreach (var mark in SuffixMarks)
            if (stem.EndsWith(mark, StringComparison.OrdinalIgnoreCase)) return stem[^mark.Length..] + ext;
        var tokens = stem.Split('.');
        var tail = new List<string>();
        for (var i = tokens.Length - 1; i > 0; i--)
        {
            var t = tokens[i];
            if (SubtitleFlags.Contains(t) || t.Length is 2 or 3 && (Languages.IsKnown(t) || t.All(char.IsLower) && Languages.IsCode(t))
                || RegionalCode().Match(t) is { Success: true } rc && Languages.IsCode(rc.Groups["l"].Value))
                tail.Insert(0, t);
            // Ausgeschriebene Sprache („German“) nur bei Untertiteln und nur ganz am Ende oder vor einem Zusatz wie „forced“; sonst ist
            // es eher ein Titelwort oder die Tonspur des Releases („….GERMAN.xml“).
            else if (t.Length > 3 && SubtitleExtensions.Contains(ext) && Languages.IsCode(t) && (i == tokens.Length - 1 || tail.Count > 0 && SubtitleFlags.Contains(tail[0])))
            {
                tail.Insert(0, t);
                break;
            }
            else break;
        }
        return (tail.Count > 0 ? "." + string.Join(".", tail) : "") + ext;
    }

    private static void FindOrphans(List<RenameItem> items, CancellationToken ct = default)
    {
        var places = new List<(string Dir, RenameItem Item)>();
        var exists = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        bool Exists(string dir) => exists.TryGetValue(dir, out var e) ? e : exists[dir] = Directory.Exists(dir);
        foreach (var it in items.Where(i => i.Info.Recognized))
        {
            places.Add((Path.GetDirectoryName(it.Source)!, it));
            if (it.Library is { } lib && Exists(lib.OutputRoot))
            {
                var target = new LibraryPaths(lib.InputRoot, lib.OutputRoot, it.Source).TargetDir;
                if (Exists(target)) places.Add((target, it));
            }
        }
        foreach (var group in places.GroupBy(p => p.Dir, p => p.Item, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            List<string> files;
            try { files = Directory.EnumerateFiles(group.Key).ToList(); }
            catch { continue; }
            var videos = files.Where(f => DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(f)))
                .Select(f => Nfc(Path.GetFileNameWithoutExtension(f))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                if (!Sidecars.Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) continue;
                var own = Nfc(Path.GetFileName(f));
                if (Enumerable.Range(1, own.Length - 1).Any(i => own[i] is '.' or '-' or '_' && videos.Contains(own[..i]))) continue;
                var info = EpisodeParser.Parse(Path.GetFileNameWithoutExtension(f), null);
                if (info.Season is null || info.Episode is null) continue;
                // Nennt die Begleitdatei eine andere Serie als das Video (Sammelordner wie „Downloads“), gehört sie nicht dazu,
                // auch wenn Staffel und Folge passen. Ohne Seriennamen auf einer Seite zählt nur die Kennung.
                var orphanKey = DuplicateNames.Episode(Path.GetFileNameWithoutExtension(f)).SeriesKey;
                // Distinct: bei Quelle = Ziel steht jede Folge zweimal in derselben Gruppe.
                var match = group.Distinct().Where(i => i.Info.Season == info.Season && i.Info.Episode == info.Episode && SameSeries(orphanKey, i)).ToList();
                if (match.Count != 1) continue;
                match[0].Orphans.Add(new OrphanFile(f, OrphanSuffix(f)));
            }
        }
    }

    private static bool SameSeries(string orphanKey, RenameItem item)
    {
        if (orphanKey.Length == 0) return true;
        var videoKey = DuplicateNames.Episode(item.OldName).SeriesKey;
        return videoKey.Length == 0 || videoKey.Contains(orphanKey, StringComparison.Ordinal) || orphanKey.Contains(videoKey, StringComparison.Ordinal);
    }

    private static List<string> MovableOrphanFiles(RenameItem item, FolderFiles folders)
    {
        try
        {
            return Moves(item, folders, marks: false).Select(m => m.From).Where(f => item.Orphans.Any(o => string.Equals(o.File, f, StringComparison.OrdinalIgnoreCase))).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return item.Orphans.Select(o => o.File).ToList();
        }
    }

    // marks: false lässt Merkliste und Prüfvermerke weg (zwei Ordnersuchen je Folge auf dem NAS), wo nur Videos und Begleitdateien zählen.
    public static List<FileMove> Moves(RenameItem item, FolderFiles? folders = null, bool marks = true)
    {
        folders ??= new FolderFiles();
        var moves = new List<FileMove>();
        var oldName = item.OldName;
        var newName = item.NewName;
        string Swap(string file) => Path.Combine(Path.GetDirectoryName(file)!, newName + SuffixAfter(Path.GetFileName(file), oldName));

        moves.Add(new FileMove(item.Source, Swap(item.Source)));
        foreach (var c in Companions(item.Source, folders)) moves.Add(new FileMove(c, Swap(c)));

        if (item.Library is not null)
        {
            // Die Ausgabe in jedem Ziel derselben Quelle umbenennen, nicht nur im ersten. Merkliste und Prüfvermerke liegen im
            // .gimbo der Quelle, nicht im Zielordner: auch ohne Zielordner mitziehen, ebenso in den Ablagen weiterer Ziele.
            foreach (var store in DistinctStores(item))
            {
                var p = new LibraryPaths(store.InputRoot, store.OutputRoot, item.Source);
                if (folders.Has(p.TargetDir, p.Output))
                {
                    moves.Add(new FileMove(p.Output, Path.Combine(p.TargetDir, newName + ".mkv")));
                    foreach (var c in Companions(p.Output, folders)) moves.Add(new FileMove(c, Swap(c)));
                }
                if (!marks) continue;
                // Vermerke sehr langer Namen tragen den gekürzten Namen.
                var (oldMark, newMark) = (MarkList.NameFor(oldName), MarkList.NameFor(newName));
                string SwapMark(string file) => Path.Combine(Path.GetDirectoryName(file)!, newMark
                    + SuffixAfter(Path.GetFileName(file), Path.GetFileName(file).StartsWith(oldMark, StringComparison.OrdinalIgnoreCase) ? oldMark : oldName));
                foreach (var f in MarkList.OwnMarks(p.MarkDir, oldName).DistinctBy(SwapMark)) moves.Add(new FileMove(f, SwapMark(f)));
                var verifyDir = p.RelativeDir.Length == 0
                    ? DataStore.VerifyMarks(p.OutputRoot)
                    : Path.Combine(DataStore.VerifyMarks(p.OutputRoot), p.RelativeDir);
                foreach (var f in MarkList.Names(oldName).SelectMany(n => SafeEnum(verifyDir, $"{n}.mkv.*.ok")).DistinctBy(SwapMark)) moves.Add(new FileMove(f, SwapMark(f)));
            }
        }

        foreach (var o in item.Orphans)
        {
            var to = Path.Combine(Path.GetDirectoryName(o.File)!, newName + o.Suffix);
            if (!File.Exists(o.File) || File.Exists(to) || moves.Any(m => string.Equals(m.To, to, StringComparison.OrdinalIgnoreCase))) continue;
            moves.Add(new FileMove(o.File, to));
        }
        return moves.Where(m => !string.Equals(m.From, m.To, StringComparison.Ordinal))
            .DistinctBy(m => m.From, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static IEnumerable<string> SafeEnum(string dir, string pattern)
    {
        try { return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, pattern).ToList() : []; }
        catch { return []; }
    }

    // Liegt das Ziel im gewählten Ordner, zieht jede Quelle ihre Ausgabe mit: die nicht noch einmal als eigene Folge zeigen.
    // Ausgaben ohne Quelle (Original gelöscht) bleiben in der Liste, sonst behielten sie still den alten Namen.
    private static List<string> WithoutPulledOutputs(List<string> files, IReadOnlyList<RenameLibrary> libraries)
    {
        var pulled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            // Quelle = Ziel: „Ep.mp4“ zieht „Ep.mkv“ daneben mit, sonst ergäben beide denselben Namen.
            if (LibraryFor(f, libraries) is not { } lib || Scanner.IsInside(f, lib.OutputRoot) && !PathText.Same(lib.InputRoot, lib.OutputRoot)) continue;
            foreach (var store in SameSourceAs(lib, libraries).Prepend(lib).Where(l => !string.IsNullOrWhiteSpace(l.OutputRoot)))
                if (new LibraryPaths(store.InputRoot, store.OutputRoot, f).Output is var output && !string.Equals(output, f, StringComparison.OrdinalIgnoreCase))
                    pulled.Add(output);
        }
        return pulled.Count == 0 ? files : files.Where(f => !pulled.Contains(f)).ToList();
    }

    private static string SourceStillThereNote => L.T("die Quelle dazu heißt noch so: besser im Quellordner umbenennen, sonst wird sie neu kodiert",
        "its source still has this name: better rename in the source folder, otherwise it is encoded again");

    // Nur die fertige Datei umbenannt: der nächste Lauf fände zur Quelle keine Ausgabe mehr.
    private static bool SourceStillThere(string file, IReadOnlyList<RenameLibrary> libraries, FolderFiles folders)
    {
        if (libraries.Where(l => !string.IsNullOrWhiteSpace(l.OutputRoot) && !PathText.Same(l.InputRoot, l.OutputRoot) && Scanner.IsInside(file, l.OutputRoot))
                .MaxBy(l => PathText.TrimEnd(l.OutputRoot).Length) is not { } lib) return false;
        var rel = Path.GetRelativePath(lib.OutputRoot, Path.GetDirectoryName(file)!);
        var stem = Path.GetFileNameWithoutExtension(file);
        return folders.StartingWith(rel == "." ? lib.InputRoot : Path.Combine(lib.InputRoot, rel), Nfc(stem) + ".")
            .Any(f => DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(f)) && SameName(Path.GetFileNameWithoutExtension(f), stem));
    }

    private static bool SharesWord(string a, string b)
    {
        static IEnumerable<string> Words(string s) => Regex.Split(s.ToLowerInvariant(), @"[^\p{L}\p{N}]+").Where(w => w.Length >= 3);
        return a.Length == 0 || string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase) || Words(a).Intersect(Words(b)).Any();
    }

    // Gewählt über einen anderen Pfad als im Profil (Z:\ statt \\nas\…): ohne Bibliothek würde die Ausgabe nicht mit umbenannt.
    // Je gewähltem Ordner einmal, nicht je Unterordner: jede Prüfung legt eine Markierdatei in jedem Profil-Quellordner an.
    // Liegt der Profilordner unter dem gewählten (Z:\ statt \\nas\daten\Serien), merkt sich die Prüfung, wo genau.
    private static Func<string, string?> OtherSpellingFor(IReadOnlyCollection<string> chosen, IReadOnlyList<RenameLibrary> libraries)
    {
        var cache = new Dictionary<string, List<(string Alias, string Root)>>(StringComparer.OrdinalIgnoreCase);
        return dir =>
        {
            var root = chosen.Where(c => Scanner.IsInside(dir, c)).OrderByDescending(c => c.Length).FirstOrDefault() ?? dir;
            if (!cache.TryGetValue(root, out var aliases))
            {
                aliases = [];
                foreach (var l in libraries.Where(l => !Scanner.IsInside(root, l.InputRoot)))
                {
                    if (Scanner.RelativeInside(root, l.InputRoot) is not null) aliases.Add((root, l.InputRoot));
                    else if (Scanner.RelativeInside(l.InputRoot, root) is { } rel) aliases.Add((rel.Length == 0 ? root : Path.Combine(root, rel), l.InputRoot));
                }
                cache[root] = aliases;
            }
            return aliases.FirstOrDefault(a => Scanner.IsInside(dir, a.Alias)).Root;
        };
    }

    private static string OtherSpellingNote(string root) =>
        L.T($"liegt im Profil-Quellordner {root}, aber unter anderem Pfad: die Ausgabe würde nicht mit umbenannt. Ordner über {root} wählen",
            $"inside the profile source folder {root}, but under another path: the output would not be renamed. Pick the folder via {root}");

    public static RenameLibrary? LibraryFor(string file, IEnumerable<RenameLibrary> libraries) =>
        libraries.Where(l => Scanner.IsInside(file, l.InputRoot)).OrderByDescending(l => l.InputRoot.TrimEnd('\\', '/').Length).FirstOrDefault();

    // Die übrigen Bibliotheken, die die Dateien von lib auch bearbeiten: dieselbe Quelle mit anderem Ziel oder eine Quelle,
    // die lib enthält („Serien“ um „Serien\Kinder“). Jede hat eigene Ausgaben und Ablagen der Vermerke.
    public static IReadOnlyList<RenameLibrary> SameSourceAs(RenameLibrary? lib, IEnumerable<RenameLibrary> libraries)
    {
        if (lib is null) return [];
        static string Full(string p)
        {
            try { return Path.GetFullPath(p).TrimEnd('\\', '/'); }
            catch { return p.TrimEnd('\\', '/'); }
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Full(lib.OutputRoot) };
        return libraries.Where(l => !string.IsNullOrWhiteSpace(l.OutputRoot) && Scanner.IsInside(lib.InputRoot, l.InputRoot)
                                    && seen.Add(Full(l.OutputRoot))).ToList();
    }

    // Alle Bibliotheken, in deren Ablagen Vermerke dieser Datei liegen können: die gewählte zuerst.
    private static IEnumerable<RenameLibrary> StoresOf(RenameItem item) =>
        item.Library is { } lib ? [lib, .. item.SameSource] : [];

    // Zwei Profile mit derselben Quelle und demselben Ziel: die Ausgabe nur einmal verschieben und sperren.
    private static IEnumerable<RenameLibrary> DistinctStores(RenameItem item) =>
        StoresOf(item).DistinctBy(s => s.OutputRoot.TrimEnd('\\', '/'), StringComparer.OrdinalIgnoreCase);

    /// <summary>Zielordner erreichbar? Fehlt nur er selbst bei lesbarem Elternordner, wurde noch nichts komprimiert; fehlt auch der Elternordner
    /// (Laufwerk, Freigabe weg) oder ist er nicht lesbar, darf die Quelle nicht umbenannt werden.</summary>
    public static bool TargetReachable(RenameLibrary lib)
    {
        if (Directory.Exists(lib.OutputRoot)) return true;
        try
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(lib.OutputRoot).TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return false;
            using var e = Directory.EnumerateFileSystemEntries(parent).GetEnumerator();
            e.MoveNext();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string TargetUnreachableText(RenameLibrary lib) =>
        L.T($"Zielordner nicht erreichbar ({lib.OutputRoot}): die komprimierte Fassung würde nicht mit umbenannt. Gibt es dieses Ziel nicht mehr, das Profil dafür löschen oder ändern.",
            $"target folder not reachable ({lib.OutputRoot}): the compressed version would not be renamed along. If this target is gone, delete or change its profile.");

    public static void Validate(List<RenameItem> items) => Validate(items, null);

    public static void Validate(List<RenameItem> items, IReadOnlyCollection<RenameItem>? only, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        void Conflict(RenameItem it, string note)
        {
            it.Status = RenameStatus.Conflict;
            it.Selected = false;
            if (!it.Notes.Contains(note)) it.Notes.Add(note);
        }

        var wanted = new Dictionary<string, List<RenameItem>>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in items.Where(i => i.Status != RenameStatus.Unknown))
        {
            var key = Path.Combine(Path.GetDirectoryName(it.Source)!, it.NewName);
            if (!wanted.TryGetValue(key, out var l)) wanted[key] = l = [];
            l.Add(it);
        }
        foreach (var (_, list) in wanted.Where(w => w.Value.Count > 1 && (only is null || w.Value.Any(only.Contains))))
            foreach (var it in list.Where(i => i.Changes))
                Conflict(it, L.T($"{list.Count} Folgen ergeben denselben Namen", $"{list.Count} episodes end up with the same name"));

        var reachable = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var folders = new FolderFiles();

        // Wie DuplicateCleaner.IsBusy, aber je Ordner nur einmal gelesen: Validate laeuft ueber ganze Bibliotheken auf dem NAS.
        // Execute prueft vor dem Umbenennen noch einmal einzeln.
        var entriesIn = new Dictionary<string, HashSet<string>?>(StringComparer.OrdinalIgnoreCase);
        HashSet<string>? EntriesIn(string dir)
        {
            if (!entriesIn.TryGetValue(dir, out var names))
            {
                try { names = Directory.Exists(dir) ? Directory.EnumerateFileSystemEntries(dir).Select(e => Path.GetFileName(e)).ToHashSet(StringComparer.OrdinalIgnoreCase) : []; }
                catch { names = null; }
                entriesIn[dir] = names;
            }
            return names;
        }
        bool BusyInFolder(string source)
        {
            var dir = Path.GetDirectoryName(source)!;
            if (EntriesIn(dir) is not { } names) return false;
            var stem = Path.GetFileNameWithoutExtension(source);
            foreach (var s in new[] { stem, DuplicateNames.CleanName(source) })
                if (names.Contains(s + ".lock") || names.Contains(s + ".reparatur.lock")) return true;
            return names.Contains(stem + ".part.mkv") && CleanupRun.FreshTemp(Path.Combine(dir, stem + ".part.mkv"))
                   || names.Any(n => n.EndsWith(".gimbo-tmp", StringComparison.OrdinalIgnoreCase) && n.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase)
                                     && CleanupRun.FreshTemp(Path.Combine(dir, n)));
        }

        foreach (var it in items.Where(i => i.CanRename && (only is null || only.Contains(i))))
        {
            ct.ThrowIfCancellationRequested();
            var dir = Path.GetDirectoryName(it.Source)!;
            var newFile = Path.Combine(dir, it.NewName + Path.GetExtension(it.Source));
            // Gefunden wird auch die Quelle selbst, wenn sich der Name nur in der Unicode-Form unterscheidet (macOS-Freigaben).
            if (folders.Named(dir, Path.GetFileName(newFile)) is { } hit && !string.Equals(hit, it.Source, StringComparison.OrdinalIgnoreCase))
            {
                Conflict(it, L.T("Eine Datei mit dem neuen Namen gibt es schon", "A file with the new name already exists"));
                continue;
            }
            if (OtherVideoNamed(it, folders) is { } same)
            {
                Conflict(it, L.T($"Ein anderes Video heißt schon so ({Path.GetFileName(same)}): Ausgabe und Sperre hängen am Namen ohne Endung",
                    $"another video already has this name ({Path.GetFileName(same)}): output and lock depend on the name without extension"));
                continue;
            }
            // Ist der neue Name einer Begleitdatei schon belegt, bricht Execute dort ab: schon hier als Konflikt zeigen.
            if (Companions(it.Source, folders).Select(c => (Old: Path.GetFileName(c), New: it.NewName + SuffixAfter(Path.GetFileName(c), it.OldName)))
                    .FirstOrDefault(c => !string.Equals(c.Old, c.New, StringComparison.OrdinalIgnoreCase)
                                         && folders.Named(dir, c.New) is { } hit && !string.Equals(Path.GetFileName(hit), c.Old, StringComparison.OrdinalIgnoreCase)) is { New: not null } busy)
            {
                Conflict(it, L.T($"Eine Begleitdatei mit dem neuen Namen gibt es schon ({busy.New})", $"a companion file with the new name already exists ({busy.New})"));
                continue;
            }
            if (DistinctStores(it).FirstOrDefault(target => !(reachable.TryGetValue(target.OutputRoot, out var up) ? up : reachable[target.OutputRoot] = TargetReachable(target))) is { } down)
            {
                Conflict(it, TargetUnreachableText(down));
                continue;
            }
            // Auch im Zielordner (Ausgabe und ihre Begleitdateien); Vermerke in der Ablage ersetzt Execute selbst.
            if (Moves(it, folders, marks: false).FirstOrDefault(m => !string.Equals(m.From, m.To, StringComparison.OrdinalIgnoreCase)
                    && folders.Named(Path.GetDirectoryName(m.To)!, Path.GetFileName(m.To)) is { } hit && !string.Equals(hit, m.From, StringComparison.OrdinalIgnoreCase)
                    && !DistinctStores(it).Any(s => DataStore.InStore(s.OutputRoot, m.To))) is { } taken)
            {
                Conflict(it, L.T($"Im Zielordner gibt es den neuen Namen schon ({Path.GetFileName(taken.To)})", $"the new name already exists in the target folder ({Path.GetFileName(taken.To)})"));
                continue;
            }
            if (BusyInFolder(it.Source))
            {
                Conflict(it, SourceBusyText);
                continue;
            }
            // Jedes Ziel derselben Quelle, wie beim Umbenennen: sonst stünde der Eintrag als „bereit“ da und scheiterte erst dort.
            foreach (var lib in DistinctStores(it))
            {
                var paths = new LibraryPaths(lib.InputRoot, lib.OutputRoot, it.Source);
                if (EntriesIn(paths.TargetDir) is not { } inTarget
                    || !inTarget.Contains(Path.GetFileName(paths.Lock)) && !inTarget.Contains(Path.GetFileName(paths.Temp))) continue;
                var owner = FileLock.ReadOwner(paths.Lock);
                Conflict(it, owner.Length > 0 ? L.T($"gerade bei {owner} in Arbeit", $"currently in progress on {owner}") : L.T("wird gerade kodiert", "being encoded right now"));
                break;
            }
        }
    }

    // Arbeitet im Quellordner gerade etwas an der Datei (Reparatur mit <name>.lock / .reparatur.lock, Aufraeumen mit
    // <datei>.gimbo-tmp, eine noch offene Datei)? Die Sperre im Zielordner prueft Validate/Execute gesondert.
    private static bool SourceBusy(string source)
    {
        try { return DuplicateCleaner.IsBusy(source, null, null); }
        catch { return true; }
    }

    private static string SourceBusyText => L.T("wird im Quellordner gerade bearbeitet (Reparatur oder Aufräumen)", "being processed in the source folder right now (repair or cleanup)");

    public sealed record RenameResult(int Renamed, int Files, int Failed, List<string> Errors, string? Journal)
    {
        /// <summary>Ausgeführte Verschiebungen (alt → neu): die Oberfläche zieht damit gewählte Dateien auf ihren neuen Namen nach.</summary>
        public List<(string From, string To)> Moved { get; init; } = [];
    }

    private static string? OtherVideoNamed(RenameItem item, FolderFiles folders)
    {
        if (string.Equals(item.NewName, item.OldName, StringComparison.OrdinalIgnoreCase)) return null;
        var dir = Path.GetDirectoryName(item.Source)!;
        return DuplicateCleaner.VideoExtensions.Select(ext => folders.Named(dir, item.NewName + ext))
            .FirstOrDefault(f => f is not null && !string.Equals(f, item.Source, StringComparison.OrdinalIgnoreCase));
    }

    public static RenameResult Execute(IEnumerable<RenameItem> items, RenameOptions opt,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var list = items.Where(i => i.Selected && i.CanRename).ToList();
        if (list.Count == 0) return new RenameResult(0, 0, 0, [], null);
        var folders = new FolderFiles();
        var journalDir = opt.LocalJournalDir is { Length: > 0 } local ? local : throw new ArgumentException("LocalJournalDir fehlt", nameof(opt));
        Directory.CreateDirectory(journalDir);
        // Sekundengenauer Name plus Kurzkennung und CreateNew: ein zweiter Lauf in derselben Sekunde (oder von einem
        // gleichnamigen PC) ueberschreibt nie das Protokoll eines anderen.
        var journal = Path.Combine(journalDir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{FileLock.ComputerName}_{Guid.NewGuid().ToString("N")[..6]}.jsonl");
        // WriteThrough: jede Zeile liegt auf dem NAS, bevor die Datei umbenannt wird, sonst fehlte sie Rückgängig nach einem Absturz.
        using var w = new StreamWriter(new FileStream(journal, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough), new UTF8Encoding(false)) { AutoFlush = true };
        var lib0 = list.Select(i => i.Library).FirstOrDefault(l => l is not null);
        w.WriteLine(JsonSerializer.Serialize(new JournalHeader(lib0?.InputRoot ?? ResolveFolders(list[0].Source).SeriesDir, lib0?.OutputRoot ?? "", FileLock.ComputerName, DateTime.Now, list.Count)
        {
            Roots = JournalRoots(list),
            Libraries = list.SelectMany(StoresOf).Distinct().ToList(),
        }));

        int renamed = 0, files = 0, failed = 0, done = 0;
        var partly = false;
        var errors = new List<string>();
        var moved = new List<(string From, string To)>();
        // Umbenannte Quellen je Bibliothek: vorgezogene Einträge der Warteschlange ziehen am Ende mit (ein Schreibvorgang je Ziel).
        var queueMoves = new Dictionary<RenameLibrary, List<(string From, string To)>>();
        void FollowQueue()
        {
            foreach (var (qLib, qMoves) in queueMoves)
            {
                try { WorkQueue.Follow(qLib.OutputRoot, qLib.InputRoot, qMoves); }
                catch { }
            }
            queueMoves.Clear();
        }
        foreach (var item in list)
        {
            if (ct.IsCancellationRequested) FollowQueue();
            ct.ThrowIfCancellationRequested();
            var locks = new List<FileLock>();
            try
            {
                // Jedes Ziel derselben Quelle: sonst kodierte das zweite Ziel die Folge unter dem neuen Namen neu, und die alte bliebe als Doppel liegen.
                foreach (var target in DistinctStores(item))
                    if (!TargetReachable(target)) throw new IOException(TargetUnreachableText(target));
                // Vor dem Sperren pruefen: liegt der Zielordner im Quellordner, saehe IsBusy sonst die eigene Sperre.
                if (SourceBusy(item.Source)) throw new IOException(SourceBusyText);
                var locked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var lib in DistinctStores(item))
                {
                    if (!Directory.Exists(lib.OutputRoot)) continue;
                    var paths = new LibraryPaths(lib.InputRoot, lib.OutputRoot, item.Source);
                    // Verschachtelte Profile können in denselben Ordner schreiben: die eigene Sperre ist kein anderer PC.
                    if (!Directory.Exists(paths.TargetDir) || !locked.Add(paths.TargetDir)) continue;
                    var lk = FileLock.TryAcquire(paths.Lock, 24, out var owner, "Umbenennen");
                    if (lk is null) throw new IOException(L.T($"gerade bei {owner} in Arbeit", $"currently in progress on {owner}"));
                    locks.Add(lk);
                    // Erst jetzt neu lesen: eine während der Liste fertig gewordene Ausgabe bliebe sonst unter dem alten Namen.
                    folders.Forget(paths.TargetDir);
                    if (File.Exists(paths.Temp)) throw new IOException(L.T("wird gerade kodiert (.part.mkv vorhanden)", "being encoded right now (.part.mkv exists)"));
                    var newLock = Path.Combine(paths.TargetDir, item.NewName + ".lock");
                    if (!SameName(newLock, paths.Lock))
                    {
                        // Auch den neuen Namen sperren: sonst koennte ein anderer PC zwischen dem Umbenennen von Quelle und Ausgabe
                        // unter dem neuen Namen zu kodieren beginnen.
                        var newLk = FileLock.TryAcquire(newLock, 24, out _, "Umbenennen");
                        if (newLk is null) throw NewNameBusy(newLock);
                        locks.Add(newLk);
                    }
                    var newTemp = Path.Combine(paths.TargetDir, item.NewName + ".part.mkv");
                    if (!SameName(newTemp, paths.Temp) && File.Exists(newTemp))
                        throw new IOException(L.T($"unter dem neuen Namen wird gerade kodiert ({Path.GetFileName(newTemp)})", $"being encoded under the new name right now ({Path.GetFileName(newTemp)})"));
                }
                if (OtherVideoNamed(item, folders) is { } taken)
                    throw new IOException(L.T($"ein anderes Video heißt schon so: {Path.GetFileName(taken)}", $"another video already has this name: {Path.GetFileName(taken)}"));
                var moves = Moves(item, folders);
                if (DistinctStores(item).Select(s => new LibraryPaths(s.InputRoot, s.OutputRoot, item.Source).TargetDir).FirstOrDefault(folders.Unreadable) is { } unreadable)
                    throw new IOException(L.T($"Zielordner gerade nicht lesbar: {unreadable}", $"target folder not readable right now: {unreadable}"));
                // Fiel das Ziel seit der ersten Prüfung weg (auch nur kurz), sähe es wie „keine Ausgabe da“ aus, und nur die Quelle bekäme den neuen Namen.
                foreach (var target in DistinctStores(item))
                {
                    var dir = new LibraryPaths(target.InputRoot, target.OutputRoot, item.Source).TargetDir;
                    if (Directory.Exists(dir) ? !locked.Contains(dir) || !folders.Listed(dir) : !TargetReachable(target)) throw new IOException(TargetUnreachableText(target));
                }
                foreach (var m in moves)
                    if (File.Exists(m.To) && !SameName(m.From, m.To))
                    {
                        // Verwaister Vermerk eines Videos, das es unter dem neuen Namen nicht mehr gibt (oben geprüft): ersetzen statt abbrechen.
                        // Liegt unter dem neuen Namen aber noch dessen Ausgabe, gehört der Vermerk dazu: dann abbrechen.
                        var newSource = Path.Combine(Path.GetDirectoryName(item.Source)!, item.NewName + Path.GetExtension(item.Source));
                        if (DistinctStores(item).FirstOrDefault(s => DataStore.InStore(s.OutputRoot, m.To)) is { } owner
                            && !File.Exists(new LibraryPaths(owner.InputRoot, owner.OutputRoot, newSource).Output))
                        {
                            File.Delete(m.To);
                            DataStore.BackupDelete(owner.OutputRoot, m.To);
                            continue;
                        }
                        throw new IOException(L.T($"existiert schon: {Path.GetFileName(m.To)}", $"already exists: {Path.GetFileName(m.To)}"));
                    }

                var doneMoves = new List<FileMove>();
                try
                {
                    foreach (var m in moves)
                    {
                        // Erst ins Protokoll: endet die App zwischen beidem, überspringt Rückgängig den Eintrag (neuer Name fehlt).
                        w.WriteLine(JsonSerializer.Serialize(m));
                        File.Move(m.From, m.To);
                        folders.Moved(m.From, m.To);
                        doneMoves.Add(m);
                    }
                }
                catch (Exception moveError)
                {
                    var stuck = new List<string>();
                    for (var i = doneMoves.Count - 1; i >= 0; i--)
                    {
                        try { File.Move(doneMoves[i].To, doneMoves[i].From); folders.Moved(doneMoves[i].To, doneMoves[i].From); }
                        catch (Exception ex) { stuck.Add($"{Path.GetFileName(doneMoves[i].To)} ({ex.Message})"); continue; }
                        // Zurückbenannt ist zurückbenannt, auch wenn das Protokoll gerade nicht schreibbar ist: Rückgängig
                        // überspringt den Hin-Eintrag dann (alter Name da, neuer weg).
                        try { w.WriteLine(JsonSerializer.Serialize(new FileMove(doneMoves[i].To, doneMoves[i].From))); }
                        catch { }
                    }
                    if (stuck.Count == 0) throw;
                    partly = true;
                    throw new IOException(L.T($"{moveError.Message}; teilweise umbenannt, bitte Rückgängig: nicht zurückbenannt {string.Join(", ", stuck)}",
                        $"{moveError.Message}; partly renamed, please undo: not renamed back {string.Join(", ", stuck)}"), moveError);
                }
                foreach (var store in StoresOf(item))
                {
                    StoreMoved(store.OutputRoot, doneMoves);
                    if (doneMoves.FirstOrDefault(m => string.Equals(m.From, item.Source, StringComparison.OrdinalIgnoreCase)) is { } srcMove)
                    {
                        if (!queueMoves.TryGetValue(store, out var qm)) queueMoves[store] = qm = [];
                        qm.Add((srcMove.From, srcMove.To));
                    }
                }
                renamed++;
                files += moves.Count;
                moved.AddRange(doneMoves.Select(m => (m.From, m.To)));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                errors.Add($"{item.RelativeSource}: {ex.Message}");
            }
            finally
            {
                for (var i = locks.Count - 1; i >= 0; i--) locks[i].Dispose();
                progress?.Report((++done, list.Count));
            }
        }
        FollowQueue();
        if (renamed == 0 && !partly)
        {
            // Nichts umbenannt: das leere Protokoll stünde sonst als neuester Lauf für Rückgängig bereit.
            w.Dispose();
            try { File.Delete(journal); } catch { }
            return new RenameResult(0, 0, failed, errors, null);
        }
        return new RenameResult(renamed, files, failed, errors, journal) { Moved = moved };
    }

    // Verschobene Vermerke: im gemeinsamen Ordner die lokale Sicherung nachziehen, im lokalen Spiegel als offen vormerken. File.Move behaelt
    // die alte Aenderungszeit, ohne Vormerkung uebernaehme der Abgleich die Datei nicht und loeschte sie beim Angleichen des Spiegels.
    private static void StoreMoved(string outputRoot, IEnumerable<FileMove> moves)
    {
        if (string.IsNullOrWhiteSpace(outputRoot)) return;
        foreach (var m in moves)
        {
            if (!DataStore.InStore(outputRoot, m.To)) continue;
            DataStore.Backup(outputRoot, m.To);
            DataStore.BackupDelete(outputRoot, m.From);
        }
    }

    private static IOException NewNameBusy(string newLock) =>
        new(L.T($"unter dem neuen Namen läuft gerade etwas im Zielordner ({Path.GetFileName(newLock)})", $"something is running under the new name in the target folder ({Path.GetFileName(newLock)})"));

    public sealed record JournalHeader(string InputRoot, string OutputRoot, string Computer, DateTime Time, int Count)
    {
        public string Type { get; init; } = "header";

        // Ordner, unter denen der Lauf umbenannt hat; Rückgängig verschiebt nur dort. Fehlt bei Protokollen älterer Versionen.
        public List<string>? Roots { get; init; }

        // Alle Bibliotheken des Laufs: InputRoot/OutputRoot nennen nur die erste, Rückgängig braucht je Datei die passende.
        // Fehlt bei Protokollen älterer Versionen.
        public List<RenameLibrary>? Libraries { get; init; }
    }

    // Bibliotheken aus dem Protokollkopf; ältere Protokolle kennen nur die erste.
    private static List<RenameLibrary> HeaderLibraries(JournalHeader? h)
    {
        if (h is null) return [];
        if (h.Libraries is { Count: > 0 } libs)
            return libs.Where(l => !string.IsNullOrWhiteSpace(l.InputRoot) && !string.IsNullOrWhiteSpace(l.OutputRoot)).Distinct().ToList();
        return string.IsNullOrWhiteSpace(h.InputRoot) || string.IsNullOrWhiteSpace(h.OutputRoot) ? [] : [new RenameLibrary(h.InputRoot, h.OutputRoot)];
    }

    private static List<string> JournalRoots(IEnumerable<RenameItem> items)
    {
        var roots = new List<string>();
        void Add(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            try { dir = Path.GetFullPath(dir).TrimEnd('\\', '/'); }
            catch { return; }
            if (!roots.Contains(dir, StringComparer.OrdinalIgnoreCase)) roots.Add(dir);
        }
        foreach (var it in items)
        {
            Add(Path.GetDirectoryName(it.Source));
            if (it.Library is not { } lib) continue;
            Add(lib.InputRoot);
            Add(lib.OutputRoot);
            foreach (var store in StoresOf(it))
            {
                Add(store.OutputRoot); // Ausgaben weiterer Ziele werden mit umbenannt; Rückgängig muss sie zurückholen dürfen
                try
                {
                    Add(DataStore.Root(store.OutputRoot));
                    Add(DataStore.LocalRoot(store.OutputRoot));
                }
                catch { }
            }
        }
        return roots;
    }

    // Darf Rückgängig diesen Eintrag ausführen? Nur im selben Ordner und unter den Ordnern aus dem Kopf: ein beschädigtes oder
    // fremd bearbeitetes Protokoll verschiebt so nichts anderswohin.
    private static string? UndoRefused(FileMove m, JournalHeader? h)
    {
        string from, to;
        try
        {
            if (!Path.IsPathFullyQualified(m.From) || !Path.IsPathFullyQualified(m.To)) return L.T("kein vollständiger Pfad", "not a full path");
            from = Path.GetFullPath(m.From);
            to = Path.GetFullPath(m.To);
        }
        catch
        {
            return L.T("ungültiger Pfad", "invalid path");
        }
        if (!string.Equals(Path.GetDirectoryName(from), Path.GetDirectoryName(to), StringComparison.OrdinalIgnoreCase))
            return L.T("Quelle und Ziel liegen in verschiedenen Ordnern", "source and target are in different folders");
        if (h?.Roots is { Count: > 0 } roots && !roots.Any(r => Scanner.IsInside(to, r)))
            return L.T("liegt außerhalb der Ordner dieses Laufs", "lies outside the folders of this run");
        return null;
    }

    public sealed record JournalEntry(string File, DateTime Time, string Computer, int Moves, bool Undone, string Root);

    public static List<JournalEntry> Journals(IEnumerable<string?> journalDirs)
    {
        var result = new List<JournalEntry>();
        foreach (var dir in journalDirs.Where(d => !string.IsNullOrEmpty(d)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // Nur die neuesten: Protokolle sammeln sich über Jahre an, und jedes einzelne läge übers Netz.
            foreach (var f in NewestFirst(SafeEnum(dir!, "*.jsonl")).Take(MaxJournals))
            {
                try
                {
                    // Gestreamt statt ganz geladen: von den Zeilen zählt nur die Anzahl.
                    using var lines = File.ReadLines(f).GetEnumerator();
                    if (!lines.MoveNext()) continue;
                    var h = JsonSerializer.Deserialize<JournalHeader>(lines.Current);
                    if (h is null) continue;
                    var moves = 0;
                    while (lines.MoveNext()) moves++;
                    result.Add(new JournalEntry(f, h.Time, h.Computer, moves, f.EndsWith(".rueckgaengig.jsonl", StringComparison.OrdinalIgnoreCase), h.InputRoot));
                }
                catch { }
            }
        }
        return result.OrderByDescending(j => j.Time).ToList();
    }

    public const int MaxJournals = 200;

    private static IEnumerable<string> NewestFirst(IEnumerable<string> files) =>
        files.Select(f => (File: f, Time: SafeTime(f))).OrderByDescending(x => x.Time).Select(x => x.File);

    private static DateTime SafeTime(string file)
    {
        try { return File.GetLastWriteTimeUtc(file); }
        catch { return DateTime.MinValue; }
    }

    public static int DeleteJournals(IEnumerable<string> files)
    {
        var n = 0;
        foreach (var f in files.Where(f => !string.IsNullOrEmpty(f) && f.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                if (!File.Exists(f)) continue;
                using (var r = new StreamReader(f))
                    if (r.ReadLine() is not { } first || JsonSerializer.Deserialize<JournalHeader>(first) is null) continue;
                File.Delete(f);
                n++;
            }
            catch { }
        }
        return n;
    }

    public static RenameResult Undo(string journalFile, CancellationToken ct = default)
    {
        var lines = File.ReadAllLines(journalFile);
        var header = ReadHeader(lines);
        // Jede Zeile einzeln: eine kaputte Zeile (Absturz, Netz weg) blockiert nicht das ganze Rückgängig; sie bleibt stehen und wird gemeldet.
        var read = new List<FileMove>();
        var kept = new List<(string Line, string Error)>();
        for (var i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            FileMove? m;
            try { m = JsonSerializer.Deserialize<FileMove>(lines[i]); }
            catch (JsonException) { m = null; }
            if (m is null || string.IsNullOrWhiteSpace(m.From) || string.IsNullOrWhiteSpace(m.To))
            {
                kept.Add((lines[i], L.T($"Protokollzeile {i + 1} unlesbar", $"journal line {i + 1} unreadable")));
                continue;
            }
            if (UndoRefused(m, header) is { } why)
            {
                kept.Add((lines[i], L.T($"nicht ausgeführt ({Path.GetFileName(m.To)}): {why}", $"not done ({Path.GetFileName(m.To)}): {why}")));
                continue;
            }
            read.Add(m);
        }
        var libs = HeaderLibraries(header);
        var blocked = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        return UndoMoves(journalFile, lines, WithLateOutputs(WithoutRolledBack(read), libs, blocked), libs, blocked, kept, ct);
    }

    // Je Folge prüfen und sperren: eine belegte Folge bleibt offen, statt das ganze Rückgängig aufzuhalten. Eine verwaiste Sperre
    // (abgestürzte Reparatur) wird übernommen.
    private static string? GroupBusy(List<FileMove> group, List<RenameLibrary> libs, List<FileLock> locks)
    {
        var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in group)
        {
            var dir = Path.GetDirectoryName(m.To) ?? "";
            var stem = Path.GetFileNameWithoutExtension(m.To);
            if (CleanupRun.FreshTemp(Path.Combine(dir, stem + ".part.mkv"))) return Busy(m.To);
            var lockDir = Path.Combine(dir, stem + ".lock");
            if (!Directory.Exists(lockDir) || !held.Add(lockDir)) continue;
            if (FileLock.TryAcquire(lockDir, 24, out _, "Umbenennen") is not { } lk) return Busy(m.To);
            locks.Add(lk);
        }
        foreach (var h in libs)
            if (LockTargets(h, libs, group, locks, held) is { } busy) return busy;
        return null;
    }

    // Nach dem Umbenennen kodiert (anderer PC, späterer Lauf): Ausgabe und Vermerke stehen nicht im Protokoll, gehören aber zur Folge.
    // Sonst hieße die Quelle wieder alt, die Ausgabe neu, und der nächste Lauf kodierte die Folge noch einmal.
    // blocked: Quellen, deren Ziel gerade nicht erreichbar oder lesbar ist. Dort könnte eine Ausgabe liegen, die Folge bleibt offen.
    private static List<FileMove> WithLateOutputs(List<FileMove> moves, List<RenameLibrary> libs, Dictionary<string, string> blocked)
    {
        if (libs.Count == 0) return moves;
        var known = moves.Select(m => m.To).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folders = new FolderFiles();
        var reachable = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        bool Reachable(RenameLibrary l) => reachable.TryGetValue(l.OutputRoot, out var up) ? up : reachable[l.OutputRoot] = TargetReachable(l);
        void Block(FileMove m) => blocked[m.To] = L.T($"Ziel nicht erreichbar, nicht zurückbenannt: {Path.GetFileName(m.To)}", $"target not reachable, not renamed back: {Path.GetFileName(m.To)}");
        var result = new List<FileMove>(moves.Count);
        foreach (var m in moves)
        {
            result.Add(m);
            if (!DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(m.To)) || LibraryFor(m.To, libs) is not { } lib
                || libs.Any(l => !string.IsNullOrWhiteSpace(l.OutputRoot) && Scanner.IsInside(m.To, l.OutputRoot) && !PathText.Same(l.InputRoot, l.OutputRoot))
                || DataStore.InStore(lib.OutputRoot, m.To)) continue;
            var item = new RenameItem
            {
                Source = m.To, RelativeSource = "", Info = new EpisodeInfo(), Library = lib, SameSource = SameSourceAs(lib, libs),
                NewName = Path.GetFileNameWithoutExtension(m.From),
            };
            if (!DistinctStores(item).All(Reachable)) { Block(m); continue; }
            foreach (var late in Moves(item, folders))
                if (known.Add(late.From)) result.Add(new FileMove(late.To, late.From));
            foreach (var s in DistinctStores(item))
            {
                var dir = new LibraryPaths(s.InputRoot, s.OutputRoot, m.To).TargetDir;
                // Fehlt der Ordner, kann das Ziel auch erst während dieser Schleife weggefallen sein: neu prüfen statt der gemerkten Antwort.
                if (folders.Unreadable(dir) || (Directory.Exists(dir) ? !folders.Listed(dir) : !(reachable[s.OutputRoot] = TargetReachable(s)))) Block(m);
            }
        }
        return result;
    }

    private static string Busy(string file) =>
        L.T($"{Path.GetFileName(file)} wird gerade bearbeitet. Bitte später erneut rückgängig machen.", $"{Path.GetFileName(file)} is being processed right now. Please undo again later.");

    private static JournalHeader? ReadHeader(string[] lines)
    {
        try { return lines.Length > 0 ? JsonSerializer.Deserialize<JournalHeader>(lines[0]) : null; }
        catch { return null; }
    }

    // Fuer jede zurueckzubenennende Quelle die Sperren im Zielordner nehmen (aktueller und kuenftiger Name), damit dort niemand
    // zu kodieren beginnt. Der Zielordner ergibt sich aus dem Protokollkopf, nicht aus dem Ordner der Datei.
    private static string? LockTargets(RenameLibrary h, List<RenameLibrary> libs, List<FileMove> moves, List<FileLock> locks, HashSet<string> held)
    {
        bool sameRoots;
        try
        {
            if (!Directory.Exists(h.OutputRoot)) return null;
            sameRoots = string.Equals(Path.GetFullPath(h.InputRoot).TrimEnd('\\', '/'), Path.GetFullPath(h.OutputRoot).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return null;
        }
        foreach (var m in moves)
        {
            if (!DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(m.To))) continue;
            // Jede Quelle gehört zur Bibliothek mit dem genauesten Quellordner (wie beim Umbenennen).
            // Ein umfassendes Profil mit eigenem Ziel hat die Datei auch: dessen Ausgabe ebenso sperren.
            if (LibraryFor(m.To, libs) is not { } moveLib || !PathText.Same(moveLib.InputRoot, h.InputRoot) && !SameSourceAs(moveLib, libs).Contains(h)) continue;
            if (!Scanner.IsInside(m.To, h.InputRoot) || !sameRoots && Scanner.IsInside(m.To, h.OutputRoot) || DataStore.InStore(h.OutputRoot, m.To)) continue;
            var paths = new LibraryPaths(h.InputRoot, h.OutputRoot, m.To);
            if (!Directory.Exists(paths.TargetDir)) continue;
            var backStem = Path.GetFileNameWithoutExtension(m.From);
            foreach (var temp in new[] { paths.Temp, Path.Combine(paths.TargetDir, backStem + ".part.mkv") })
                if (File.Exists(temp)) return Busy(m.To);
            foreach (var lockDir in LockFolders(paths.TargetDir, Path.GetFileNameWithoutExtension(m.To), backStem))
            {
                if (!held.Add(lockDir)) continue;
                var lk = FileLock.TryAcquire(lockDir, 24, out var owner, "Umbenennen");
                if (lk is null)
                    return L.T($"{Path.GetFileName(m.To)} ist gerade bei {owner} in Arbeit. Bitte später erneut rückgängig machen.",
                        $"{Path.GetFileName(m.To)} is in progress on {owner} right now. Please undo again later.");
                locks.Add(lk);
            }
        }
        return null;
    }

    // Unterscheiden sich die Namen nur in der Unicode-Form, ist es auf manchen Servern derselbe Ordner: ein zweites Sperren träfe die eigene Sperre.
    public static string[] LockFolders(string targetDir, string name, string backName)
    {
        var first = Path.Combine(targetDir, name + ".lock");
        return SameName(name, backName) ? [first] : [first, Path.Combine(targetDir, backName + ".lock")];
    }

    private static RenameResult UndoMoves(string journalFile, string[] lines, List<FileMove> moves, List<RenameLibrary> libs,
        Dictionary<string, string> blocked, List<(string Line, string Error)> kept, CancellationToken ct)
    {
        var ok = 0;
        var open = new List<FileMove>();
        var gone = new List<FileMove>();
        var errors = kept.Select(k => k.Error).ToList();
        var back = new List<(string From, string To)>();
        var moved = new List<(string From, string To)>();
        void FollowQueue()
        {
            // Vorgezogene Einträge der Warteschlange zeigen wieder auf den alten Namen (Follow nimmt nur Quellen unter InputRoot).
            if (back.Count == 0) return;
            foreach (var lib in libs)
            {
                try { WorkQueue.Follow(lib.OutputRoot, lib.InputRoot, back); }
                catch { }
            }
            back.Clear();
        }
        // Je Folge zusammen: scheitert ein Video (Ausgabe offen, alter Name belegt), gehen die schon zurückgenommenen Dateien dieser
        // Folge wieder vorwärts. Sonst hätte die Quelle den alten Namen und die Ausgabe den neuen, und der nächste Lauf kodierte neu.
        bool IsVideo(FileMove m) => DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(m.To));
        UndoStep UndoOne(FileMove m)
        {
            var caseOnly = SameName(m.From, m.To);
            if (!File.Exists(m.To))
            {
                if (File.Exists(m.From)) return UndoStep.Skipped;
                // Ziel (zweites NAS, USB-Platte) nicht da: die Folge nicht halb zurücknehmen, sonst hätte die Quelle den alten Namen.
                if (IsVideo(m) && libs.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.OutputRoot) && Scanner.IsInside(m.To, l.OutputRoot)) is { } lib
                    && !Directory.Exists(lib.OutputRoot))
                {
                    errors.Add(L.T($"Ziel nicht erreichbar, nicht zurückbenannt: {Path.GetFileName(m.To)}", $"target not reachable, not renamed back: {Path.GetFileName(m.To)}"));
                    return UndoStep.Failed;
                }
                // Beide fehlen, der Ordner ist aber erreichbar: die Datei ist legitim verschwunden, als erledigt verwerfen, sonst liesse
                // sich der Lauf nie abschliessen. Nur bei nicht erreichbarem Ordner (NAS weg) bleibt der Schritt offen.
                if (FolderReachable(Path.GetDirectoryName(m.To)))
                {
                    // Ein verschwundenes Video (z. B. von Sonarr umbenannt) nicht still übergehen: seine Begleitdateien passten nicht mehr.
                    // Der Schritt bleibt offen, damit sich der Lauf nach dem Zurücknehmen des anderen erneut rückgängig machen lässt.
                    // Eine Ausgabe (nach _Defekt verschoben, gelöscht) kommt nicht wieder: erledigt, sonst würde der Lauf nie fertig.
                    if (IsVideo(m) && !libs.Any(l => !string.IsNullOrWhiteSpace(l.OutputRoot) && Scanner.IsInside(m.To, l.OutputRoot) && !PathText.Same(l.InputRoot, l.OutputRoot)))
                    {
                        errors.Add(L.T($"Video nicht mehr da (anders umbenannt oder gelöscht?), nicht zurückbenannt: {Path.GetFileName(m.To)}",
                                       $"video no longer there (renamed elsewhere or deleted?), not renamed back: {Path.GetFileName(m.To)}"));
                        return UndoStep.Open;
                    }
                    gone.Add(m);
                    return UndoStep.Skipped;
                }
                errors.Add(L.T($"nicht gefunden: {Path.GetFileName(m.To)}", $"not found: {Path.GetFileName(m.To)}"));
                // Quell-NAS weg: die Folge nicht halb zurücknehmen, sonst hieße die Ausgabe schon wieder alt. Fehlt nur die Ausgabe, nicht.
                return IsVideo(m) && !libs.Any(l => !string.IsNullOrWhiteSpace(l.OutputRoot) && Scanner.IsInside(m.To, l.OutputRoot)) ? UndoStep.Failed : UndoStep.Open;
            }
            if (File.Exists(m.From) && !caseOnly)
            {
                errors.Add(L.T($"alter Name belegt: {Path.GetFileName(m.From)}", $"old name taken: {Path.GetFileName(m.From)}"));
                return IsVideo(m) ? UndoStep.Failed : UndoStep.Open;
            }
            try
            {
                File.Move(m.To, m.From);
                ok++;
                foreach (var lib in libs) StoreMoved(lib.OutputRoot, [new FileMove(m.To, m.From)]);
                back.Add((m.To, m.From));
                moved.Add((m.To, m.From));
                return UndoStep.Done;
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(m.To)}: {ex.Message}");
                return IsVideo(m) ? UndoStep.Failed : UndoStep.Open;
            }
        }
        var groups = EpisodeGroups(moves, libs);
        for (var gi = groups.Count - 1; gi >= 0; gi--)
        {
            var g = groups[gi];
            var done = new List<FileMove>();
            // Abbrechen nur zwischen zwei Folgen: mittendrin bliebe eine halb zurückgenommene Folge.
            if (ct.IsCancellationRequested) FollowQueue();
            ct.ThrowIfCancellationRequested();
            var groupLocks = new List<FileLock>();
            try
            {
                // Sperre nicht anlegbar (Ordner schreibgeschützt, NAS kurz weg): diese Folge bleibt offen. Ein Abbruch hier ließe das Protokoll
                // und die Warteschlange für die schon zurückgenommenen Folgen auf dem alten Stand.
                string? why;
                try { why = g.Select(m => blocked.GetValueOrDefault(m.To)).FirstOrDefault(b => b is not null) ?? GroupBusy(g, libs, groupLocks); }
                catch (Exception ex) { why = ex.Message; }
                if (why is not null)
                {
                    errors.Add(why);
                    open.AddRange(g);
                    continue;
                }
                for (var i = g.Count - 1; i >= 0; i--)
                {
                    var step = UndoOne(g[i]);
                    if (step == UndoStep.Done) done.Add(g[i]);
                    else if (step == UndoStep.Open) open.Add(g[i]);
                    else if (step == UndoStep.Failed)
                    {
                        // Der Rest der Folge (davor im Protokoll, also Quelle und ihre Begleitdateien) bleibt beim neuen Namen und offen.
                        open.AddRange(g.Take(i + 1));
                        foreach (var d in done)
                        {
                            try
                            {
                                File.Move(d.From, d.To);
                                ok--;
                                foreach (var lib in libs) StoreMoved(lib.OutputRoot, [d]);
                                back.Remove((d.To, d.From));
                                moved.Remove((d.To, d.From));
                                open.Add(d);
                            }
                            catch (Exception ex)
                            {
                                errors.Add(L.T($"{Path.GetFileName(d.From)}: nicht wieder auf den neuen Namen gebracht ({ex.Message})",
                                               $"{Path.GetFileName(d.From)}: not moved back to the new name ({ex.Message})"));
                            }
                        }
                        break;
                    }
                }
            }
            finally
            {
                foreach (var l in groupLocks) l.Dispose();
            }
        }
        // Begleitdateien eines offen gebliebenen Videos mit offen lassen: sonst nähme das spätere Rückgängig nur das Video zurück.
        var keepWith = gone.Where(c => open.Any(v => DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(v.From))
            && string.Equals(Path.GetDirectoryName(v.From), Path.GetDirectoryName(c.From), StringComparison.OrdinalIgnoreCase)
            && StartsWithName(Path.GetFileName(c.From), Path.GetFileNameWithoutExtension(v.From)))).ToList();
        var openSet = open.Concat(keepWith).ToHashSet();
        open = [.. moves.Where(openSet.Contains)];
        FollowQueue();
        if (open.Count == 0 && kept.Count == 0)
        {
            try { File.Move(journalFile, journalFile.Replace(".jsonl", ".rueckgaengig.jsonl")); }
            catch (Exception ex) { errors.Add(L.T($"Protokoll nicht als erledigt markiert: {ex.Message}", $"journal not marked as done: {ex.Message}")); }
        }
        else
        {
            try
            {
                var temp = journalFile + ".tmp";
                File.WriteAllLines(temp, [lines.Length > 0 ? lines[0] : "{}", .. kept.Select(k => k.Line), .. open.Select(m => JsonSerializer.Serialize(m))], new UTF8Encoding(false));
                File.Move(temp, journalFile, overwrite: true);
            }
            catch (Exception ex) { errors.Add(L.T($"Protokoll nicht aktualisiert: {ex.Message}", $"journal not updated: {ex.Message}")); }
        }
        return new RenameResult(ok, ok, open.Count + kept.Count, errors, journalFile) { Moved = moved };
    }

    /// <summary>Ordner da, oder zumindest ein Elternordner unterhalb von Laufwerk/Freigabe (ein leer gewordener Unterordner darf verschwunden sein)?
    /// Laufwerk oder Freigabe allein zählen nicht: dann ist eher das NAS weg.</summary>
    private static bool FolderReachable(string? dir)
    {
        if (string.IsNullOrEmpty(dir)) return false;
        try
        {
            var full = Path.GetFullPath(dir).TrimEnd('\\', '/');
            var root = (Path.GetPathRoot(full) ?? "").TrimEnd('\\', '/');
            for (var d = full; !string.IsNullOrEmpty(d) && d.Length > root.Length; d = Path.GetDirectoryName(d)?.TrimEnd('\\', '/'))
                if (Directory.Exists(d)) return true;
            return false;
        }
        catch
        {
            return false;
        }
    }

    private enum UndoStep { Done, Skipped, Open, Failed }

    // Protokollzeilen je Folge: Execute schreibt zuerst die Quelle, dann Begleitdateien, Ausgaben und Vermerke unter demselben alten
    // und neuen Namen. Eine neue Folge beginnt bei einem Video außerhalb der Ziele oder wenn die Namen nicht mehr passen.
    private static List<List<FileMove>> EpisodeGroups(List<FileMove> moves, List<RenameLibrary> libs)
    {
        var groups = new List<List<FileMove>>();
        var newNames = new List<string>();
        string oldStem = "", newStem = "";
        foreach (var m in moves)
        {
            var video = DuplicateCleaner.VideoExtensions.Contains(Path.GetExtension(m.From));
            var source = video && !libs.Any(l => !string.IsNullOrWhiteSpace(l.OutputRoot) && Scanner.IsInside(m.From, l.OutputRoot));
            var fits = groups.Count > 0 && StartsWithName(Path.GetFileName(m.From), oldStem) && StartsWithName(Path.GetFileName(m.To), newStem);
            // Verwaiste Begleitdateien („Show.S01E01.de.srt“) stehen am Ende des Protokolls und passen nur über den neuen Namen zur Folge.
            if (!video && !fits && newNames.FindLastIndex(n => string.Equals(Path.GetDirectoryName(n), Path.GetDirectoryName(m.To), StringComparison.OrdinalIgnoreCase)
                    && StartsWithName(Path.GetFileName(m.To), Path.GetFileName(n))) is var gi and >= 0)
            {
                groups[gi].Add(m);
                continue;
            }
            if (source || !fits)
            {
                groups.Add([]);
                oldStem = Path.GetFileNameWithoutExtension(m.From);
                newStem = Path.GetFileNameWithoutExtension(m.To);
                newNames.Add(Path.Combine(Path.GetDirectoryName(m.To) ?? "", newStem));
            }
            groups[^1].Add(m);
        }
        return groups;
    }

    /// <summary>Hin- und Rückeintrag (a→b, später b→a, vom Zurückrollen in Execute) heben sich auf.</summary>
    private static List<FileMove> WithoutRolledBack(IEnumerable<FileMove> entries)
    {
        var kept = new List<FileMove>();
        foreach (var e in entries)
        {
            var j = kept.FindLastIndex(k => string.Equals(k.From, e.To, StringComparison.Ordinal) && string.Equals(k.To, e.From, StringComparison.Ordinal));
            if (j >= 0) kept.RemoveAt(j);
            else kept.Add(e);
        }
        return kept;
    }
}
