using System.Net;
using System.Text.RegularExpressions;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Rename;

public sealed record EpisodeInfo
{
    public string Series { get; init; } = "";
    public int? Season { get; init; }
    public int? Episode { get; init; }
    public int? EpisodeEnd { get; init; }
    public string PartLetter { get; init; } = "";

    // Teil-Buchstabe stammt aus "Teil N"/"Part N" im Namen (nicht aus einem Buchstaben direkt an der Folge). Gibt es zur
    // Folge keine weiteren Teile, wird daraus wieder Titel: TitleWithPart ist der Titel samt "Teil N".
    public bool PartFromText { get; init; }
    public string TitleWithPart { get; init; } = "";
    public string Title { get; init; } = "";
    public string Year { get; init; } = "";

    public bool YearUncertain { get; init; }
    public string TitleSource { get; init; } = "";
    public bool SeasonFromFolder { get; init; }
    public List<string> Notes { get; init; } = [];

    public bool Movie { get; init; }
    public string Edition { get; init; } = "";
    public int? Part { get; init; }

    public bool Recognized => Movie ? Title.Length > 0 : Season is not null && Episode is not null;
}

public static partial class EpisodeParser
{
    // e2: weitere Folge mit E davor (E02, -E02). d2: nur "-02" ohne E, zählt nur bei Trenner danach und kleinem Abstand (siehe MultiEnd).
    // Teil-Buchstaben a–i (wie "Teil 1" bis "Teil 9", siehe PartAfter) direkt an der ersten oder letzten Folge (S01E01-E02a).
    // Als Verbinder vor dem E zählen auch "&", "+", "und" und "and" ("S01E02 & E03", "S01E01+E02"), "&" und "+" auch ohne E
    // ("S01E01+02", nur die direkt folgende Folge), dazu die Staffel noch einmal (Sonarr: "S01E01-S01E02").
    [GeneratedRegex(@"(?<![A-Za-z0-9])S(?<s>(?:19|20)[0-9]{2}|[0-9]{1,2})[ ._-]?E(?<e>[0-9]{1,4})(?<p>[a-i](?![A-Za-z]))?(?:(?:(?:[ ._-]?[-&+]?[ ._-]?|[ ._](?:und|and)[ ._])(?:S0*\k<s>)?E(?<e2>[0-9]{1,4})(?<p2>[a-i](?![A-Za-z]))?|(?:-|[ ._]?[&+][ ._]?(?=[0-9]{2}))(?<d2>[0-9]{1,4})(?=$|[\s._\-\[\](),+&]))(?![0-9A-DF-Za-df-z]))*(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex SxE();

    // 1x01, 1x01-02, 1x01x02, 1x01-1x02; danach darf alles folgen ("1x01Pilot", "1x01–Titel", "1x01+…"), nur keine weitere
    // Ziffer und kein "m"/"min" als Einheit ("4x100m", "2x45min" sind keine Folgen). "-02" ohne x zählt nur mit Trenner danach (siehe MultiEnd).
    // "-E02" wie in eigenen Namen der Vorlage "{Staffel}x{E}" (1x01-E02). Die Staffel noch einmal wie bei SxE auch mit
    // Leerzeichen, "&", "+", "und" oder "and" davor ("1x16 - 1x17", "1x16 & 1x17", "1x01.1x02"), "&" und "+" auch ohne sie ("1x01+02").
    [GeneratedRegex(@"(?<![A-Za-z0-9])(?<s>[0-9]{1,2})x(?<e>[0-9]{2,3})(?<p>[a-i](?![A-Za-z]))?(?:(?:x|-E|(?:[ ._-]?[-&+]?[ ._-]?|[ ._](?:und|and)[ ._])0*\k<s>x)(?<e2>[0-9]{2,3})(?<p2>[a-i](?![A-Za-z]))?|(?:-|[ ._]?[&+][ ._]?)(?<d2>[0-9]{2,3})(?=$|[\s._\-\[\](),–—'+&!]))*(?![0-9])(?!m(?:in)?\b)", RegexOptions.IgnoreCase)]
    private static partial Regex NxN();

    // "-NN" ohne E zählt nur mit Trenner danach (das prüft das Muster) und bei kleinem Abstand: Sammeldateien wie
    // "S01E01-05" oder "S02E10-14" sind Mehrfachfolgen, "S01E05-24 Stunden" (Abstand 19) bleibt Folge 5 mit Titel.
    private const int MaxDashGap = 10;

    // "E02" nach einem Leerzeichen ("S01E01 - E02") zählt nur als direkt folgende Folge: "S01E01 - E10 Pilot" ist Folge 1
    // mit Titel, keine Sammeldatei der Folgen 1 bis 10.
    private const int MaxSpacedGap = 1;

    private static (int End, int? Last, string Part) MultiEnd(Match m, int first, string part)
    {
        var parts = m.Groups["e2"].Captures.Select(c => (C: c, Dash: false))
            .Concat(m.Groups["d2"].Captures.Select(c => (C: c, Dash: true)))
            .OrderBy(x => x.C.Index);
        int? last = null;
        var prev = first;
        var prevEnd = m.Groups["p"].Success ? m.Groups["p"].Index + m.Groups["p"].Length : m.Groups["e"].Index + m.Groups["e"].Length;
        foreach (var (c, dash) in parts)
        {
            var n = int.Parse(c.Value);
            var listed = dash && m.Value.AsSpan(prevEnd - m.Index, c.Index - prevEnd).ContainsAny('&', '+');
            if (dash && (n <= prev || n - prev > (listed ? 1 : MaxDashGap))) return (prevEnd, last, part);
            if (!dash && Spaced(m, prevEnd, c.Index - 1) && (n <= prev || n - prev > MaxSpacedGap)) return (prevEnd, last, part);
            last = n;
            prev = n;
            prevEnd = c.Index + c.Length;
            var end = prevEnd;
            var p2 = m.Groups["p2"].Captures.FirstOrDefault(x => x.Index == end);
            if (p2 is not null)
            {
                if (part.Length == 0) part = p2.Value.ToLowerInvariant();
                prevEnd += p2.Length;
            }
        }
        return (m.Index + m.Length, last, part);
    }

    // Steht zwischen der vorigen Folge und dem "E" der naechsten ein Leerzeichen?
    private static bool Spaced(Match m, int from, int to)
    {
        if (to <= from) return false;
        var start = from - m.Index;
        var len = to - from;
        return start >= 0 && start + len <= m.Value.Length && m.Value.AsSpan(start, len).ContainsAny(' ', '\t');
    }

    // Kein Hash wie „[E3A1B2C4]“; „Ep03v2“ und „Folge 5a“ bleiben Folgen. Doppelfolgen wie bei SxE („Folge 01-02“, „Ep01-Ep02“, „Folge 01 & 02“);
    // mit Strich nur zweistellig oder ohne Text dahinter: „Folge 5-10 Jahre später“ ist Folge 5.
    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:Folge|Episode|Ep\.?|E)[ ._-]?(?<e>[0-9]{1,3})(?![0-9])(?!(?![vV][0-9])[A-Za-z][0-9A-Za-z])(?<p>[a-i](?![A-Za-z0-9]))?(?:(?:[ ._-]?[-&+][ ._-]?|[ ._](?:und|and)[ ._])(?:Folge|Episode|Ep\.?|E)[ ._-]?(?<e2>[0-9]{1,3})(?![0-9])|(?:(?<=[0-9]{2})-|-(?=[0-9]{1,3}(?:$|\s*[-–—\[(]))|[ ._]?[&+][ ._]?(?=[0-9]{2}))(?<d2>[0-9]{1,3})(?=$|[\s._\-\[\](),+&]))*", RegexOptions.IgnoreCase)]
    private static partial Regex EpOnly();

    // Versionskennung direkt nach der Folge („S01E03v2“, „S01E03.v2“): kein Titel.
    [GeneratedRegex(@"^[ ._-]?[vV][1-9][0-9]?(?![0-9A-Za-z])")]
    private static partial Regex VersionAfter();

    // Sonarr hängt die Qualität ohne Trenner an den Titel („Caught in the Web WEBDL-1080p“).
    [GeneratedRegex(@"^[A-Za-z]+-[0-9]{3,4}[pPiI]$")]
    private static partial Regex SonarrQuality();

    // Ausgeschrieben: "Staffel 1 Folge 3", "Show.Season.2.Episode.5". Abkürzungen ("St.1 Fo.3") bleiben unerkannt.
    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:Staffel|Season)[ ._-]?(?<s>[0-9]{1,2})[ ._-]*(?:Folge|Episode)[ ._-]?(?<e>[0-9]{1,3})(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonEpisodeWords();

    [GeneratedRegex(@"\((?:19|20)[0-9]{2}\)")]
    private static partial Regex ParenYear();

    // Folgen täglicher Sendungen: "Show.2024.05.12", "Show 2024-05-12". Ohne Staffel und Folge nicht umbenennbar, aber kein Film.
    [GeneratedRegex(@"(?<![0-9])(?:19|20)[0-9]{2}[. _-](?:0[1-9]|1[0-2])[. _-](?:0[1-9]|[12][0-9]|3[01])(?![0-9])")]
    private static partial Regex DateEpisode();

    [GeneratedRegex(@"^\(?(?:19|20)[0-9]{2}\)?$")]
    private static partial Regex OnlyYear();

    [GeneratedRegex(@"^[0-9]{1,2}$")]
    private static partial Regex CopyNumber();

    [GeneratedRegex(@"^(?:\([0-9]{1,2}\)|(?:Kopie|Copy)(?:\s*\([0-9]{1,2}\))?)$", RegexOptions.IgnoreCase)]
    private static partial Regex CopyMark();

    [GeneratedRegex(@"[0-9]\.[0-9]")]
    private static partial Regex DecimalDot();

    // Zusätze dahinter sind erlaubt: in Klammern („Season 1 [Bluray]“, „Staffel 2 (2009)“) oder nur Release-Angaben („Season 1 1080p“, siehe OnlyReleaseWords).
    [GeneratedRegex(@"^(?:(?:Staffel|Season|Series|Serie|S)[ ._-]?(?<s>(?:19|20)[0-9]{2}|[0-9]{1,2})|(?<s>[0-9]{1,2})\.[ ._]?(?:Staffel|Season))(?:$|[ ._-]*[\[(].*$|[ ._-]+(?<rest>[^ ._-].*)$)", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonFolder();

    [GeneratedRegex(@"\((?<t>[^()]+)\)")]
    private static partial Regex Parens();

    [GeneratedRegex(@"^[ ._-]*(?:teil|part|pt|cd)[ ._-]?(?<n>[1-9])(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex PartAfter();

    [GeneratedRegex(@"^(?<e>[0-9]{1,3})(?:$|\s*[-.)_]\s*|\s+|(?=[&+][0-9]{2,3}(?:$|\s+[-–—]\s)))(?<t>.*)$")]
    private static partial Regex LeadingNumber();

    // „01 & 02 - Titel“, „01-02 - Titel“: zwei Folgen, wenn danach der Titel abgesetzt ist (siehe MultiEnd).
    [GeneratedRegex(@"^(?<e>[0-9]{1,3})(?:-|\s?[&+]\s?)(?<d2>[0-9]{2,3})(?=$|\s+[-–—]\s)")]
    private static partial Regex LeadingRange();

    [GeneratedRegex(@"^\s*(?:[-–—._]|$)")]
    private static partial Regex EpisodeEnds();

    [GeneratedRegex(@"(?:^|[-–—._]\s*)$")]
    private static partial Regex EpisodeStarts();

    // „2 Broke Girls Folge 3“, „4 Blocks Ep03“: die Zahl vorn gehört zum Seriennamen (Folgen schriebe man „02 Titel“ oder „2 - Titel“).
    [GeneratedRegex(@"^[1-9] +[^\W\d_].*[ ._-](?:Folge|Episode|Ep\.?|E(?=[0-9]{2}))[ ._-]?[0-9]{1,3}(?:v[0-9])?$", RegexOptions.IgnoreCase)]
    private static partial Regex NumberedSeries();

    private static bool OwnEpisodeSegment(string rest) =>
        EpOnly().Match(rest) is { Success: true } ex && EpisodeStarts().IsMatch(rest[..ex.Index].TrimEnd())
        && EpisodeEnds().IsMatch(rest[(ex.Index + ex.Length)..]);

    private static readonly HashSet<string> ReleaseTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "german", "deutsch", "ger", "dl", "ml", "multi", "dubbed", "subbed", "dual", "english", "eng",
        "2160p", "1080p", "1080i", "720p", "576p", "576i", "480p", "4k", "uhd", "hd", "fhd", "sd", "sdtv",
        "hdr", "hdr10", "hdr10plus", "hdr10+", "dv", "dovi", "sdr", "hlg",
        "web", "webrip", "web-dl", "webdl", "web-rip", "webhd", "bluray", "blu-ray", "bdrip", "brrip", "bd", "dvdrip", "dvd", "hdtv", "tvrip", "remux",
        "hdrip", "hdtvrip", "satrip", "dvbrip", "pdtv", "uhdrip", "bdremux", "hddvd", "dvdr", "dvdscr", "hdcam", "hdts", "itunes",
        "x264", "x265", "h264", "h265", "h.264", "h.265", "hevc", "avc", "av1", "xvid", "divx", "10bit", "8bit",
        "aac", "ac3", "eac3", "dd", "dd+", "ddp", "ddp5", "dd5", "dts", "dts-hd", "dtshd", "truehd", "atmos", "flac", "mp3",
        "amzn", "nf", "dsnp", "atvp", "hmax", "hulu", "pcok", "rtl", "ard", "zdf", "joyn", "netflix", "disneyplus", "hdr10p",
        "repack", "proper", "internal", "complete", "extended", "uncut", "remastered", "read.nfo", "subs",
    };

    public static int? SeasonFromFolderName(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        var f = folder.Trim();
        if (f.Equals("Specials", StringComparison.OrdinalIgnoreCase)) return 0;
        var m = SeasonFolder().Match(f);
        return m.Success && OnlyReleaseWords(m.Groups["rest"].Value) ? int.Parse(m.Groups["s"].Value) : null;
    }

    // „1080p“, „Komplett“, „German.DD5.1.x264-GRP“; „3“ („Season 1-3“) und „Der Anfang“ nicht. Eine Ziffer zählt nur hinter einer Angabe („DD5.1“).
    private static bool OnlyReleaseWords(string rest)
    {
        var release = false;
        foreach (var t in rest.Split([' ', '.', '_'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (release && t.Length == 1 && char.IsAsciiDigit(t[0])) continue;
            release = IsReleaseToken(t) || SceneNoise.Contains(t) || t.Equals("komplett", StringComparison.OrdinalIgnoreCase);
            if (!release) return false;
        }
        return true;
    }

    public static EpisodeInfo Parse(string fileNameWithoutExt, string? seasonFolder)
    {
        var name = fileNameWithoutExt;
        var folderSeason = SeasonFromFolderName(seasonFolder);
        int? season = null, ep = null, ep2 = null;
        var part = "";
        var titleStart = -1;
        var partTextStart = -1;
        var fromFolder = false;
        var marker = false;
        var notes = new List<string>();

        var m = SxE().Match(name);
        if (m.Success)
        {
            season = int.Parse(m.Groups["s"].Value);
            ep = int.Parse(m.Groups["e"].Value);
            if (m.Groups["p"].Success) part = m.Groups["p"].Value.ToLowerInvariant();
            (titleStart, ep2, part) = MultiEnd(m, ep.Value, part);
            marker = true;
        }
        else if ((m = NxN().Match(name)).Success)
        {
            season = int.Parse(m.Groups["s"].Value);
            ep = int.Parse(m.Groups["e"].Value);
            if (m.Groups["p"].Success) part = m.Groups["p"].Value.ToLowerInvariant();
            (titleStart, ep2, part) = MultiEnd(m, ep.Value, part);
            marker = true;
            // "10x10 (2018)" ohne Staffelordner: eher ein Filmtitel mit Jahr als Staffel 10, Folge 10.
            if (folderSeason is null && NxNLooksLikeTitle(name, m))
                notes.Add(L.T($"„{m.Value}“ könnte zum Titel gehören (Film?)", $"“{m.Value}” could be part of the title (movie?)"));
        }
        // „S02E02 Teil 1“ wie „1x02 Teil 1“: zwei Teile derselben Folge bekommen a/b statt derselben Nummer.
        if (marker && titleStart >= 0)
        {
            if (VersionAfter().Match(name[titleStart..]) is { Success: true } vm) titleStart += vm.Length;
            if (part.Length == 0 && PartAfter().Match(name[titleStart..]) is { Success: true } pm2)
            {
                part = ((char)('a' + int.Parse(pm2.Groups["n"].Value) - 1)).ToString();
                partTextStart = titleStart;
                titleStart += pm2.Length;
            }
            else if (Regex.IsMatch(name[titleStart..], @"^\.[1-9] ")) titleStart += 2;
        }
        else if ((m = SeasonEpisodeWords().Match(name)).Success)
        {
            season = int.Parse(m.Groups["s"].Value);
            ep = int.Parse(m.Groups["e"].Value);
            titleStart = m.Index + m.Length;
            notes.Add(L.T("Staffel und Folge ausgeschrieben erkannt", "Season and episode recognised from words"));
        }
        // „13 Reasons Why - E01 - Tape 1“: eine eigenständige Folgenangabe dahinter schlägt die Zahl am Anfang,
        // „Mercedes E 300 im Test“ oder „Rückblick auf Folge 1“ nicht.
        else if (folderSeason is not null && (m = LeadingNumber().Match(name)).Success && !LeadingIsNotEpisode(m.Groups["t"].Value)
                 && !OwnEpisodeSegment(m.Groups["t"].Value) && !NumberedSeries().IsMatch(name))
        {
            ep = int.Parse(m.Groups["e"].Value);
            season = folderSeason;
            fromFolder = true;
            titleStart = m.Groups["t"].Index;
            // „1-02 - Titel“ in „Staffel 1“ meint Staffel und Folge, nicht die Folgen 1 und 2.
            if (!(m.Groups["e"].Length == 1 && ep == folderSeason) && LeadingRange().Match(name) is { Success: true } range && MultiEnd(range, ep.Value, part) is { Last: not null } multi)
                (titleStart, ep2, part) = multi;
        }
        else if ((m = EpOnly().Match(name)).Success)
        {
            ep = int.Parse(m.Groups["e"].Value);
            if (m.Groups["p"].Success) part = m.Groups["p"].Value.ToLowerInvariant();
            season = folderSeason;
            fromFolder = folderSeason is not null;
            (titleStart, ep2, part) = MultiEnd(m, ep.Value, part);
            if (VersionAfter().Match(name[titleStart..]) is { Success: true } vm) titleStart += vm.Length;
        }

        string TitleFrom(int start)
        {
            if (start < 0) return "";
            var rest = name[start..];
            var pm = Parens().Match(rest);
            // Mit Leerzeichen hinter der Kennung („S01E01 - A.I“) gehören Punkte eher zum Titel als bei „S01E01.Titel.Name“.
            var spacedSep = start > 0 && name[start - 1] == ' ' || rest.Length > 0 && rest[0] == ' ';
            if (!pm.Success || rest[..pm.Index].Trim(TitleTrim).Length > 0) return CleanTitle(rest, spacedSep).Trim();
            // Eine reine Jahreszahl ("10x10 (2018)") oder Kopiennummer ("S01E05 (1)") in Klammern ist kein Folgentitel.
            var inner = pm.Groups["t"].Value.Trim();
            var after = rest[(pm.Index + pm.Length)..];
            // Folgt noch ein Titel („(Teil 1) - Der Fluch“), bleibt beides; eine Gruppe ohne Leerzeichen („(Pilot)-GRP“) ist keiner.
            var behind = after.Length > 0 && after[0] is ' ' or '.' or '_' ? CleanTitle(after, spacedSep).Trim() : "";
            if (OnlyYear().IsMatch(behind) || CopyMark().IsMatch(behind)) behind = "";
            if (OnlyYear().IsMatch(inner) || CopyNumber().IsMatch(inner)) return behind;
            return CleanTitle(behind.Length > 0 ? rest : inner, spacedSep).Trim();
        }
        var title = TitleFrom(titleStart);
        return new EpisodeInfo
        {
            Notes = notes,
            Season = season,
            Episode = ep,
            EpisodeEnd = ep2 is not null && ep2 > ep ? ep2 : null,
            PartLetter = part,
            PartFromText = partTextStart >= 0,
            TitleWithPart = partTextStart >= 0 ? TitleFrom(partTextStart) : "",
            Title = title,
            TitleSource = title.Length > 0 ? "name" : "",
            SeasonFromFolder = fromFolder,
        };
    }

    private static bool LeadingIsNotEpisode(string rest) =>
        Regex.IsMatch(rest, @"^[pPiIkK](?![A-Za-zÄÖÜäöüß])") || Regex.IsMatch(rest, @"^[dD](?![A-Za-zÄÖÜäöüß])");

    // Trenner vor und nach einem Titel, auch Gedankenstriche ("S01E04 – Titel").
    private static readonly char[] TitleTrim = [' ', '-', '.', '_', '–', '—'];

    public static string CleanTitle(string rest) => CleanTitle(rest, false);

    /// <summary>Text vor der Folgenkennung: ein Sprachwort vor einem weiteren Wort gehört zum Namen („English.Teacher“).</summary>
    public static string CleanSeries(string before) => CleanTitle(before, false, series: true);

    // spacedSep: steht ein Leerzeichen vor dem Titel, bleibt der Punkt auch in einem einzelnen Titelwort („eps1.0_hellofriend“, „A.I“),
    // außer ein Teil ist eine Release-Angabe („Pilot.FRENCH“).
    private static readonly HashSet<string> DottedAbbreviations = new(["mrs", "prof", "sgt", "capt", "rev"], StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> DottedDomains = new(["com", "net", "org"], StringComparer.OrdinalIgnoreCase);

    private static string CleanTitle(string rest, bool spacedSep, bool series = false)
    {
        var s = rest.Trim(TitleTrim);
        if (spacedSep && rest.Trim(' ', '-', '_', '–', '—').StartsWith("...", StringComparison.Ordinal)) s = "..." + s;
        // Mit Leerzeichen ist der Punkt Teil des Titels ("Mr. Smith"); nur an Release-Angaben trennen ("Titel.1080p").
        // „Der.Anfang“, „Die.Reise.zu.den.Sternen“, „Die.2.Chance“ (mindestens zwei reine Wörter ab drei Buchstaben) sind trotzdem
        // mit Punkten geschrieben, „A.I“, „Mr.Robot“, „Mrs.Doubtfire“, „Amazon.com“ und „Netz.2.0.Spiel“ nicht.
        var dottedWords = s.Split('.') is { Length: > 1 } parts && parts.All(c => c.Length > 0 && c.All(x => char.IsLetterOrDigit(x) || x is '-' or '\'' or '’'))
                          && parts.Count(c => c.Length >= 3 && c.All(char.IsLetter)) >= 2 && !DecimalDot().IsMatch(s)
                          && !DottedAbbreviations.Contains(parts[0]) && !DottedDomains.Contains(parts[^1]);
        var spaced = s.Contains(' ') || spacedSep && !dottedWords && !s.Split('.').Any(c => IsReleaseToken(c) || SceneChunk(c));
        var tokens = !spaced ? s.Split(new[] { '.', ' ', '_' }, StringSplitOptions.RemoveEmptyEntries)
            : s.Split(new[] { ' ', '_' }, StringSplitOptions.RemoveEmptyEntries)
                .SelectMany(t => t.Contains('.') && t.Split('.').Any(IsReleaseToken) ? t.Split('.', StringSplitOptions.RemoveEmptyEntries) : [t]).ToArray();
        // „S02E05 - Internal“: ein einzelnes Wort nach einem Trennstrich ist der Titel, keine Release-Angabe.
        if (!series && tokens.Length == 1 && LoneTitles.Contains(tokens[0]) && char.IsUpper(tokens[0][0]) && tokens[0].Skip(1).All(char.IsLower)
            && rest.TrimStart() is ['-' or '–' or '—', ' ', ..]) return tokens[0];
        var kept = new List<string>();
        for (var i = 0; i < tokens.Length; i++)
        {
            var t = tokens[i];
            var bare = t.Trim('-', '[', ']', '(', ')');
            // Ganz in eckigen Klammern steht kein Titelwort, sondern Prüfsumme, Version oder Gruppe („[ABCD1234]“, „[v2]“).
            if (t.Length > 2 && t[0] == '[' && t[^1] == ']')
            {
                if (IsYearOrResolution(bare) || ReleaseTags.Contains(bare)) break;
                continue;
            }
            var core = bare.Contains('-') ? bare[..bare.IndexOf('-')] : bare;
            // Ein normales Wort, das auch Release-Angabe sein kann ("Caught in the Web", "The Complete Story"), schneidet bei
            // Titeln mit Leerzeichen nur ab, wenn eine weitere Angabe folgt ("Titel Web 1080p").
            // Nicht in Klammern („Pilot (German)“). Ein Jahr zählt als Angabe nur vor weiteren Angaben („Titel German 2019 1080p“),
            // sonst gehört es zum Titel („Johnny English (2003)“).
            var next = i + 1 < tokens.Length ? tokens[i + 1].Trim('-', '[', ']', '(', ')') : null;
            var releaseYear = next is not null && YearToken().IsMatch(next) && i + 2 < tokens.Length && IsReleaseToken(tokens[i + 2]);
            // Mit Punkten nur vor einem weiteren Titelwort („The.Complete.Story“) und nie bei Sprachangaben: „German.DD51.DL“ ist Release.
            var dottedTitle = !spaced && next is not null && PlainWord(next) && (!LanguageTags.Contains(bare) || series && !SceneNoise.Contains(next) && !SceneMaybe.Contains(next));
            // „Caught in the Web [WEBDL-1080p][EAC3 5.1]“, „The Dark Web (1080p …)“: die Angaben stehen für sich in Klammern, das Wort davor ist Titel.
            var beforeBracket = spaced && char.IsUpper(t[0]) && EndWords.Contains(bare) && i + 1 < tokens.Length && tokens[i + 1][0] is '[' or '(';
            var sonarrEnd = spaced && next is not null && SonarrQuality().IsMatch(next) && !LanguageTags.Contains(bare) && tokens.Skip(i + 2).All(IsReleaseToken);
            if ((spaced || dottedTitle) && t == bare && (PlainWord(bare) || SpokenTag.Contains(bare) || TagCompound(bare)) && !(next is not null && IsReleaseToken(next) && !sonarrEnd && !beforeBracket) && !releaseYear) { kept.Add(t); continue; }
            if (ReleaseTags.Contains(bare) || ReleaseTags.Contains(core) || IsYearOrResolution(bare)) break;
            // Szene-Kürzel in Großbuchstaben („WS.PDTV“, „UNRATED“); als normales Wort („The.Limited“) bleiben sie Titel.
            // Szene-Schreibweise mit kleinem i zählt mit („FiNAL“, „ANiME“), „Final“ als Wort nicht.
            if (bare.Any(char.IsLetter) && bare.Where(char.IsLower).All(c => c == 'i') && (SceneNoise.Contains(bare) || EditionWords.Contains(bare))) break;
            if (SceneMaybe.Contains(bare) && bare.Where(char.IsLower).All(c => c == 'i')
                && (bare.Contains('i') || next is not null && (IsReleaseToken(next) || SceneChunk(next)))) break;
            // Ein Jahr direkt vor Release-Angaben gehört zum Release, nicht zum Titel ("S01E01.2019.1080p.WEB").
            // Allein oder vor weiteren Wörtern bleibt es Titel ("1984", "2012 Revisited").
            if (YearToken().IsMatch(bare) && i + 1 < tokens.Length && IsReleaseToken(tokens[i + 1])) break;
            var tail = bare.Contains('-') ? bare[(bare.IndexOf('-') + 1)..] : "";
            if (tail.Length > 0 && (ReleaseTags.Contains(tail) || IsYearOrResolution(tail)))
            {
                if (core.Length > 0) kept.Add(core);
                break;
            }
            kept.Add(t);
        }
        var title = string.Join(" ", kept).Trim(' ', '-', '–', '—');
        return title.StartsWith("- ", StringComparison.Ordinal) ? title[2..].Trim() : title;
    }

    /// <summary>Kennung einer Serienfolge im Namen ("S01E01", "1x03"), sonst "". "1x03" zählt nicht mit Jahr in Klammern
    /// ("10x10 (2018)" ist eher ein Film) und nicht als Auflösung ("1920x1080").</summary>
    public static string EpisodeMarker(string name)
    {
        if (SxE().Match(name) is { Success: true } m) return m.Value.Trim(' ', '.', '_', '-');
        if (NxN().Match(name) is { Success: true } n && !NxNLooksLikeTitle(name, n)) return n.Value.Trim(' ', '.', '_', '-');
        if (SeasonEpisodeWords().Match(name) is { Success: true } w) return w.Value.Trim(' ', '.', '_', '-');
        if (DateEpisode().Match(name) is { Success: true } d) return d.Value;
        return "";
    }

    public static bool HasParenYear(string name) => ParenYear().IsMatch(name);

    // "10x10 (2018)": die Kennung steht vorn, danach ein Jahr in Klammern. "Show (2005) - 1x02" bleibt eine Folge.
    private static bool NxNLooksLikeTitle(string name, Match m) =>
        name[..m.Index].Trim(TitleTrim).Length == 0 && ParenYear().IsMatch(name[(m.Index + m.Length)..]);

    /// <summary>Serienname vor der Folgenkennung ("Breaking.Bad.S01E01" → "Breaking Bad"), samt Jahr dahinter
    /// ("Doctor.Who.2005.S01E01" → "Doctor Who", "2005"). Leer, wenn vor der Kennung nichts steht.</summary>
    public static (string Series, string Year) SeriesFromName(string name)
    {
        var m = SxE().Match(name);
        if (!m.Success && !(m = NxN().Match(name)).Success) return ("", "");
        var before = Regex.Replace(name[..m.Index], @"^\s*\[[^\]]*\]\s*", "");
        var s = CleanSeries(before);
        var y = "";
        if (Regex.Match(s, @"^(?<t>.+?)[\s(]+(?<y>(?:19|20)[0-9]{2})\)?$") is { Success: true } ym)
        {
            s = ym.Groups["t"].Value;
            y = ym.Groups["y"].Value;
        }
        return (s.Trim(TitleTrim), y);
    }

    [GeneratedRegex(@"<episodedetails[\s>]", RegexOptions.IgnoreCase)]
    private static partial Regex NfoEpisodeRoot();

    /// <summary>.nfo einer Serienfolge (Kodi: &lt;episodedetails&gt;)?</summary>
    public static bool IsEpisodeNfo(string? file)
    {
        try
        {
            return file is not null && File.Exists(file) && NfoEpisodeRoot().IsMatch(File.ReadAllText(file));
        }
        catch
        {
            return false;
        }
    }

    private static bool IsYearOrResolution(string t) => Regex.IsMatch(t, @"^[0-9]{3,4}[pi]$", RegexOptions.IgnoreCase);

    // Folgt auf ein Editionswort, ist es eine Edition („Extended Cut“), kein Titelwort („The Extended Family“).
    private static readonly HashSet<string> EditionTail = new(StringComparer.OrdinalIgnoreCase) { "cut", "edition", "version", "fassung" };

    private static readonly HashSet<string> CodecTags = new(StringComparer.OrdinalIgnoreCase) { "x264", "x265", "h264", "h265", "av1", "hevc", "avc", "xvid", "divx", "aac", "ac3", "eac3", "dts", "dd", "ddp", "truehd", "atmos", "flac", "remux", "10bit" };
    private static readonly HashSet<string> LanguageTags = new(StringComparer.OrdinalIgnoreCase) { "german", "deutsch", "english", "multi", "dual", "dubbed", "subbed" };

    // Senderkürzel, die in Titeln mit Leerzeichen meist Titelwort sind („Ein Tag bei RTL“).
    private static readonly HashSet<string> SpokenTag = new(StringComparer.OrdinalIgnoreCase) { "rtl", "ard", "zdf", "joyn" };

    // Release-Angaben, die auch als letztes Titelwort vorkommen.
    private static readonly HashSet<string> EndWords = new(StringComparer.OrdinalIgnoreCase) { "web", "complete" };

    // Release-Angaben, die allein nach einem Trennstrich ein Folgentitel sind.
    private static readonly HashSet<string> LoneTitles = new(StringComparer.OrdinalIgnoreCase) { "web", "complete", "internal", "proper" };

    // „DVD-Komplott“, „SD-Karte“: Angabe mit angehängtem Wort, keine Gruppe wie „WEB-DL“ oder „x264-FLUX“.
    private static bool TagCompound(string t)
    {
        var dash = t.IndexOf('-');
        if (dash <= 0) return false;
        var head = t[..dash];
        // „x265-Sparks“, „HEVC-Kira“: Codec mit Gruppe. „MP3-Player“ oder „4K-Fernseher“ bleiben Titelwörter.
        var plain = head.Replace(".", "");
        if (CodecTags.Contains(plain) || IsYearOrResolution(plain) || plain.StartsWith("hdr10", StringComparison.OrdinalIgnoreCase)) return false;
        var tail = t[(dash + 1)..];
        return tail.Length >= 3 && char.IsUpper(tail[0]) && tail.Skip(1).All(char.IsLower) && !ReleaseTags.Contains(tail)
            && !ReleaseTags.Contains(t) && !ReleaseTags.Contains(t.Replace("-", ""));
    }

    // Ein gewöhnliches Wort (nur Buchstaben, nicht in Großbuchstaben wie „HEVC“ oder „WEB“).
    private static bool PlainWord(string t) => t.Length > 0 && t.All(char.IsLetter) && t.Any(char.IsLower);

    private static bool IsReleaseToken(string token)
    {
        var bare = token.Trim('-', '[', ']', '(', ')');
        var core = bare.Contains('-') ? bare[..bare.IndexOf('-')] : bare;
        return ReleaseTags.Contains(bare) || ReleaseTags.Contains(core) || IsYearOrResolution(bare);
    }

    [GeneratedRegex(@"^\(?(?<y>(?:19|20)[0-9]{2})\)?$")]
    private static partial Regex YearToken();

    // Nur CD/Disc zählt als Teil einer aufgeteilten Datei ("- CD1"). "Part 1"/"Teil 1" ist Teil des Filmtitels
    // ("Harry Potter … Part 1") und bleibt im Namen.
    // Dahinter darf die Gruppe stehen („CD1-GRP“).
    [GeneratedRegex(@"^(?:cd|disc|disk)[-]?(?<n>[0-9]{1,2})(?:-[A-Za-z][A-Za-z0-9]*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex PartToken();

    [GeneratedRegex(@"^(?<w>part|pt|teil)\.?(?<n>[0-9]{1,2})$", RegexOptions.IgnoreCase)]
    private static partial Regex PartWord();

    // "Jahr zuerst" (Vorlage "{Jahr} - {Titel} - {Edition}"): "2020 - Wonder Woman 1984".
    [GeneratedRegex(@"^(?<y>(?:19|20)[0-9]{2})\s+-\s+(?<rest>\S.*)$")]
    private static partial Regex YearFirst();

    private static readonly (Regex Rx, string Name)[] Editions =
    [
        (new(@"(?<![a-z])director(?:'|’)?s[ ._-]*cut(?![a-z])", RegexOptions.IgnoreCase), "Director's Cut"),
        (new(@"(?<![a-z])final[ ._-]*cut(?![a-z])", RegexOptions.IgnoreCase), "Final Cut"),
        (new(@"(?<![a-z])ultimate[ ._-]*edition(?![a-z])", RegexOptions.IgnoreCase), "Ultimate Edition"),
        (new(@"(?<![a-z])ultimate[ ._-]*cut(?![a-z])", RegexOptions.IgnoreCase), "Ultimate Cut"),
        (new(@"(?<![a-z])special[ ._-]*edition(?![a-z])", RegexOptions.IgnoreCase), "Special Edition"),
        (new(@"(?<![a-z])collector(?:'|’)?s[ ._-]*edition(?![a-z])", RegexOptions.IgnoreCase), "Collector's Edition"),
        (new(@"(?<![a-z])anniversary[ ._-]*edition(?![a-z])", RegexOptions.IgnoreCase), "Anniversary Edition"),
        (new(@"(?<![a-z])extended(?:[ ._-]*(?:edition|cut|version|fassung))?(?![a-z])", RegexOptions.IgnoreCase), "Extended"),
        // Nicht übersetzen: derselbe Name auf jedem PC, gleich in welcher Sprache die Oberfläche läuft.
        (new(@"(?<![a-z])kinofassung(?![a-z])", RegexOptions.IgnoreCase), "Kinofassung"),
        (new(@"(?<![a-z])theatrical(?:[ ._-]*cut)?(?![a-z])", RegexOptions.IgnoreCase), "Theatrical Cut"),
        (new(@"(?<![a-z])uncut(?![a-z])", RegexOptions.IgnoreCase), "Uncut"),
        (new(@"(?<![a-z])unrated(?![a-z])", RegexOptions.IgnoreCase), "Unrated"),
        (new(@"(?<![a-z])uncensored(?![a-z])", RegexOptions.IgnoreCase), "Uncensored"),
        (new(@"(?<![a-z])remastered(?![a-z])", RegexOptions.IgnoreCase), "Remastered"),
        (new(@"(?<![a-z])imax(?![a-z])", RegexOptions.IgnoreCase), "IMAX"),
    ];

    private static readonly HashSet<string> WeakTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "german", "deutsch", "ger", "english", "eng", "multi", "dual", "dubbed", "subbed", "subs", "complete", "proper", "repack", "internal",
        "hd", "sd", "web", "dd", "nf", "rtl", "ard", "zdf", "joyn", "hulu", "dl", "ml",
    };

    // Weitere Release-Angaben, die nach dem Jahr keine Fassung sind (Sprachen, Szene-Kennzeichen, bekannte Gruppen).
    private static readonly HashSet<string> SceneNoise = new(StringComparer.OrdinalIgnoreCase)
    {
        "limited", "docu", "ws", "fs", "festival", "retail", "readnfo", "read", "nfo", "custom", "ac3d", "dts-hd", "ma", "dtsma", "dtsx",
        "french", "subfrench", "fre", "fra", "vff", "truefrench", "italian", "ita", "spanish", "spa", "esp", "japanese", "jap", "jpn", "korean", "kor",
        "russian", "rus", "polish", "pol", "nordic", "swedish", "danish", "dutch", "englisch", "deu", "multisubs", "multisub", "synced",
        "pdtv", "dsr", "dsrip", "real", "dirfix", "nfofix", "cam", "ts", "tc", "r5", "vostfr", "vost", "hybrid",
        "turkish", "tur", "norwegian", "finnish", "portuguese", "czech", "hungarian", "chinese", "hindi", "tamil", "telugu", "arabic",
        "greek", "hebrew", "latino", "castellano", "ukrainian", "korsub", "hc", "pal", "ntsc",
        "rerip", "repack2", "repack3", "proper2", "proper3",
        "yify", "yts", "rarbg", "ettv", "eztv",
    };

    // Szene-Kennungen, die auch Titelwörter sind („SKY HIGH“, „FINAL.SPACE“): nur in Szene-Schreibweise („FiNAL“) oder vor weiteren Angaben.
    private static readonly HashSet<string> SceneMaybe = new(StringComparer.OrdinalIgnoreCase) { "doku", "ld", "final", "anime", "sky", "magenta" };

    private static bool SceneChunk(string t)
    {
        var b = t.Trim('-', '[', ']', '(', ')');
        return b.Any(char.IsLetter) && b.Where(char.IsLower).All(c => c == 'i') && (SceneNoise.Contains(b) || SceneMaybe.Contains(b) && b.Contains('i'));
    }

    private static readonly HashSet<string> ClearMarkers = new(StringComparer.OrdinalIgnoreCase) { "dl", "ml", "dubbed", "subbed", "multi", "dual" };

    private static readonly HashSet<string> EditionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "director's", "director’s", "directors", "extended", "kinofassung", "theatrical", "uncut", "unrated", "uncensored", "remastered", "imax",
    };

    // Release-Angaben, die vor einem Wort zur Fassung gehören können ("4K Remaster").
    private static readonly HashSet<string> EditionTags = new(StringComparer.OrdinalIgnoreCase) { "4k", "uhd", "hdr" };

    private static string Bare(string t) => t.Trim('-', '[', ']', '(', ')', '{', '}', ',', '–', '—');

    // "Part1" → "Part 1", "pt2" → "Part 2", "Teil1" → "Teil 1".
    private static string PartWordText(string t)
    {
        var m = PartWord().Match(Bare(t));
        if (!m.Success) return t;
        var w = m.Groups["w"].Value;
        return (w.Equals("teil", StringComparison.OrdinalIgnoreCase) ? "Teil" : "Part") + " " + m.Groups["n"].Value;
    }

    private enum TailKind { Sep, Weak, Strong, Edition, Word }

    /// <summary>Fassung aus dem Rest nach dem Jahr: bekannte Fassungen einheitlich ("Directors.Cut" → "Director's Cut"), sonst der Text selbst
    /// ("3D", "Vol. 1"); Release-Angaben, Kennungen, CD-Nummern und das Jahr gehören nicht dazu. Bei Szene-Namen mit Punkten
    /// zählen unbekannte Wörter nur direkt nach dem Jahr (danach folgen Technik und Gruppe).</summary>
    private static string EditionFrom(IEnumerable<string> tail, bool dotted, string year)
    {
        var toks = tail.Where(t =>
        {
            var b = Bare(t);
            if (t.StartsWith('{') || Regex.IsMatch(b, @"^(?:imdb|tmdb|tvdb)", RegexOptions.IgnoreCase)) return false;
            if (PartToken().IsMatch(b)) return false;
            if (t.StartsWith('(') && CopyNumber().IsMatch(b)) return false;
            return !(year.Length > 0 && YearToken().Match(b) is { Success: true } ym && ym.Groups["y"].Value == year);
        }).ToList();
        if (toks.Count == 0) return "";

        var starts = new int[toks.Count];
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < toks.Count; i++)
        {
            starts[i] = sb.Length;
            sb.Append(toks[i]).Append(' ');
        }
        var joined = sb.ToString();
        var found = new List<(int Index, int Length, string Name)>();
        foreach (var (rx, n) in Editions)
            foreach (Match m in rx.Matches(joined))
                if (!found.Any(f => m.Index < f.Index + f.Length && f.Index < m.Index + m.Length)) found.Add((m.Index, m.Length, n));
        bool Covered(int i) => found.Any(f => starts[i] < f.Index + f.Length && f.Index < starts[i] + toks[i].Length);

        var kinds = new TailKind[toks.Count];
        for (var i = 0; i < toks.Count; i++)
        {
            var b = Bare(toks[i]);
            var core = b.Split('-', '.')[0];
            if (Covered(i)) kinds[i] = TailKind.Edition;
            else if (b.Length == 0) kinds[i] = TailKind.Sep;
            else if (WeakTags.Contains(b) || WeakTags.Contains(core) || SceneNoise.Contains(b) || SceneNoise.Contains(core)) kinds[i] = TailKind.Weak;
            else if (ReleaseTags.Contains(b) || ReleaseTags.Contains(core) || IsYearOrResolution(b) || SxE().IsMatch(b)) kinds[i] = TailKind.Strong;
            else kinds[i] = TailKind.Word;
        }
        for (var i = toks.Count - 1; i >= 0; i--)
        {
            var b = Bare(toks[i]);
            if (kinds[i] != TailKind.Word || !SceneMaybe.Contains(b) || b.Any(c => char.IsLower(c) && c != 'i')) continue;
            if (b.Contains('i') || i + 1 < toks.Count && kinds[i + 1] is TailKind.Weak or TailKind.Strong) kinds[i] = TailKind.Weak;
        }
        // Rückwärts, damit auch Ketten wie „4K HDR Remaster“ ganz zur Fassung gehören.
        for (var i = toks.Count - 2; i >= 0; i--)
            if (kinds[i] == TailKind.Strong && kinds[i + 1] == TailKind.Word && EditionTags.Contains(Bare(toks[i]))) kinds[i] = TailKind.Word;

        var kept = new List<int>();
        if (dotted)
        {
            var run = true;
            for (var i = 0; i < toks.Count; i++)
            {
                // Eine Zahl zählt nur hinter einem Wort ("Vol.1"), nicht allein ("Show.2024.05.12", "AC3.5.1").
                if (kinds[i] == TailKind.Word && run && Bare(toks[i]).All(char.IsAsciiDigit) && (kept.Count == 0 || kept[^1] != i - 1 || kinds[i - 1] != TailKind.Word))
                    run = false;
                else if (kinds[i] == TailKind.Edition || kinds[i] == TailKind.Word && run) kept.Add(i);
                else if (kinds[i] is TailKind.Weak or TailKind.Strong) run = false;
            }
        }
        else
        {
            // Unbekannte Wörter nur vor den Qualitätsangaben (wie bei Namen mit Punkten): dahinter stehen Ton, Gruppe und
            // Kennungen („[5.1] [YTS.MX]“), keine Fassung. Erkannte Fassungen gelten überall.
            var strong = Array.FindIndex(kinds, k => k is TailKind.Strong or TailKind.Weak);
            var stop = strong < 0 ? kinds.Length : strong;
            bool Keep(int i) => kinds[i] == TailKind.Edition || i < stop && kinds[i] == TailKind.Word;
            var first = Enumerable.Range(0, kinds.Length).FirstOrDefault(Keep, -1);
            var last = Enumerable.Range(0, kinds.Length).LastOrDefault(Keep, -1);
            if (first >= 0)
                for (var i = first; i <= last; i++)
                    if (Keep(i) || kinds[i] == TailKind.Sep) kept.Add(i);
        }
        if (kept.All(i => kinds[i] == TailKind.Sep)) return "";
        if (kept.All(i => kinds[i] is TailKind.Edition or TailKind.Sep))
            return string.Join(" ", found.Where(f => kept.Any(i => starts[i] < f.Index + f.Length && f.Index < starts[i] + toks[i].Length))
                .OrderBy(f => f.Index).Select(f => f.Name).Distinct());
        var text = string.Join(" ", kept.Select(i => kinds[i] == TailKind.Word ? PartWordText(toks[i]) : toks[i]));
        text = Regex.Replace(text, @"(\s*[-–—]\s*){2,}", " - ");
        return text.Trim(' ', '-', '–', '—', '.', '_', '[', ']', '(', ')', ',');
    }

    // Text nur aus bekannten Fassungen ("Extended", "Unrated Extended")? Dann deren einheitlicher Name, sonst "".
    private static string EditionOnly(string text)
    {
        var e = EditionFrom(text.Split(' ', StringSplitOptions.RemoveEmptyEntries), dotted: false, "");
        var rest = e;
        foreach (var (_, n) in Editions) rest = rest.Replace(n, "", StringComparison.Ordinal);
        return e.Length > 0 && rest.Trim().Length == 0 ? e : "";
    }

    // Plex-Fassung „{edition-Final Cut}“ gilt vor allem anderen; andere Gruppen in {} sind Kennungen („{imdb-tt…}“).
    public static EpisodeInfo ParseMovie(string fileNameWithoutExt)
    {
        var plex = PlexEdition().Match(fileNameWithoutExt);
        var info = ParseMovieName(Regex.Replace(fileNameWithoutExt, @"\s*\{[^}]*\}", "").Trim());
        if (!plex.Success || plex.Groups["e"].Value.Trim() is not { Length: > 0 } e) return info;
        // Wie benannt; nur die Schreibweise der bekannten Fassung („directors cut“ → „Director's Cut“), nie eine andere Fassung.
        static string Letters(string x) => new(x.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());
        return info with { Edition = EditionOnly(e) is { Length: > 0 } known && Letters(known) == Letters(e) ? known : e };
    }

    [GeneratedRegex(@"\{edition-(?<e>[^}]*)\}", RegexOptions.IgnoreCase)]
    private static partial Regex PlexEdition();

    // „WCW.Uncensored.1996“, „The.Extended.Family.2015“: vor dem Jahr Teil des Titels, außer es folgt eine Angabe oder „Cut/Edition“
    // („Film.Extended.German.2010“). Direkt vor dem Jahr gilt das nur für „Uncensored“ („Film.Uncut.2010“ ist die Fassung).
    private static bool EditionWordInTitle(List<string> tokens, int i)
    {
        static bool Year(string t) => YearToken().IsMatch(Bare(t));
        var year = tokens.FindIndex(i + 1, Year);
        if (year < 0 || tokens.Skip(1).Take(i - 1).Any(Year)) return false;
        var between = tokens.Skip(i + 1).Take(year - i - 1).Select(Bare).ToList();
        if (between.Any(EditionTail.Contains)) return false;
        if (between.Count == 0) return Bare(tokens[i]).Equals("uncensored", StringComparison.OrdinalIgnoreCase);
        return PlainWord(between[0]) && !IsReleaseToken(between[0]) && !EditionWords.Contains(between[0]) && !SceneNoise.Contains(between[0]);
    }

    private static EpisodeInfo ParseMovieName(string fileNameWithoutExt)
    {
        var name = fileNameWithoutExt.Trim();
        name = Regex.Replace(name, @"^\[[^\]]*\]\s*", "");
        var dotted = !name.Contains(' ');
        var seps = dotted ? new[] { '.', ' ', '_' } : new[] { ' ', '_' };
        var tokens = name.Split(seps, StringSplitOptions.RemoveEmptyEntries).ToList();
        int strong = tokens.Count, weak = tokens.Count;
        int? part = null;
        for (var i = 0; i < tokens.Count; i++)
        {
            var bare = tokens[i].Trim('-', '[', ']', '(', ')');
            var core = bare.Split('-', '.')[0];
            if (PartToken().Match(bare) is { Success: true } pm) { part ??= int.Parse(pm.Groups["n"].Value); strong = Math.Min(strong, i); continue; }
            if (i == 0) continue;
            // Mit Leerzeichen gehört ein normales Wort vor dem Jahr zum Titel ("The Extended Family (2015)").
            // Außer es ist eine Edition oder Angabe direkt vor „Cut/Edition“ oder dem Jahr („Film Extended Cut (2010)“, „Film Uncut 2010“).
            var nextBare = i + 1 < tokens.Count ? tokens[i + 1].Trim('-', '[', ']', '(', ')') : "";
            var editionHere = (EditionWords.Contains(bare) || ReleaseTags.Contains(bare)) && (EditionTail.Contains(nextBare) || YearToken().IsMatch(nextBare));
            if (!dotted && tokens[i] == bare && PlainWord(bare) && !editionHere
                && tokens.Skip(i + 1).Any(t => YearToken().IsMatch(t.Trim('-', '[', ']', '(', ')')))) continue;
            if (EditionWords.Contains(bare) && PlainWord(bare) && EditionWordInTitle(tokens, i)) continue;
            var isTag = ReleaseTags.Contains(bare) || ReleaseTags.Contains(core);
            var isWeak = isTag && (WeakTags.Contains(bare) || WeakTags.Contains(core));
            if (isWeak) weak = Math.Min(weak, i);
            else if (isTag || IsYearOrResolution(bare) || EditionWords.Contains(bare)) strong = Math.Min(strong, i);
        }
        var maxYear = DateTime.Now.Year + 1;
        bool IsYear(string t, out string y)
        {
            y = "";
            if (YearToken().Match(t.Trim('-')) is not { Success: true } m) return false;
            y = m.Groups["y"].Value;
            return int.Parse(y) <= maxYear;
        }

        var year = "";
        var titleEnd = -1;
        for (var i = strong - 1; i >= 1; i--)
        {
            if (IsYear(tokens[i], out var y)) { year = y; titleEnd = i; break; }
        }
        if (titleEnd > 1)
        {
            var runStart = titleEnd;
            while (runStart > 1 && WeakTags.Contains(tokens[runStart - 1].Trim('-', '[', ']', '(', ')'))) runStart--;
            if (runStart < titleEnd && tokens.Skip(runStart).Take(titleEnd - runStart)
                    .Any(t => ClearMarkers.Contains(t.Trim('-', '[', ']', '(', ')'))))
                titleEnd = runStart;
        }
        if (titleEnd < 0)
        {
            titleEnd = Math.Min(strong, weak);
            for (var i = titleEnd; i < Math.Min(tokens.Count, titleEnd + 4); i++)
                if (IsYear(tokens[i], out var y)) { year = y; break; }
        }
        var lastIsYear = year.Length > 0 && titleEnd == tokens.Count - 1 && !tokens[^1].StartsWith('(');

        // "Jahr zuerst": "2020 - Wonder Woman 1984", "1981 - Das Boot - Director's Cut", "1972 - Film E - CD1". Nur wenn
        // hinten kein sicheres Jahr steht ("2001 - Odyssee im Weltraum (1968)" bleibt beim Jahr 1968).
        if (!dotted && (year.Length == 0 || lastIsYear) && YearFirst().Match(name) is { Success: true } yf
            && int.Parse(yf.Groups["y"].Value) <= maxYear)
        {
            var segs = Regex.Split(yf.Groups["rest"].Value.Trim(), @"\s+-\s+").ToList();
            if (segs.Count > 1 && PartToken().IsMatch(segs[^1].Trim())) segs.RemoveAt(segs.Count - 1);
            var ed = segs.Count > 1 ? EditionOnly(segs[^1]) : "";
            if (ed.Length > 0) segs.RemoveAt(segs.Count - 1);
            var t = string.Join(" - ", segs).Trim(TitleTrim);
            if (t.Length > 0)
                return new EpisodeInfo
                {
                    Movie = true, Title = t, TitleSource = "name", Year = yf.Groups["y"].Value,
                    YearUncertain = true, Edition = ed, Part = part,
                };
        }

        var title = string.Join(" ", tokens.Take(titleEnd).Select(PartWordText)).Trim(' ', '-');
        title = Regex.Replace(title, @"[\s\-–—(\[]+$", "").Trim();
        // Hinter dem Titel trennen eckige Klammern auch ohne Leerzeichen („[Bluray-1080p][DTS 5.1][x264]-GRUPPE“); im Titel bleiben sie.
        var edition = EditionFrom(tokens.Skip(titleEnd).SelectMany(t => dotted ? [t] : t.Split(['[', ']'], StringSplitOptions.RemoveEmptyEntries)), dotted, year);
        return new EpisodeInfo
        {
            Movie = true,
            Title = title,
            TitleSource = title.Length > 0 ? "name" : "",
            Year = year,
            YearUncertain = lastIsYear,
            Edition = edition,
            Part = part,
        };
    }

    [GeneratedRegex(@"<movie[\s>]", RegexOptions.IgnoreCase)]
    private static partial Regex NfoMovieRoot();
    [GeneratedRegex(@"<year>\s*(?<v>[0-9]{4})\s*</year>|<premiered>\s*(?<v>[0-9]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex NfoYear();
    [GeneratedRegex(@"<edition>(?<v>.*?)</edition>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NfoEdition();

    public sealed record MovieNfo(string Title, string Year, string Edition);

    // Ältere .nfo (im Editor als ANSI gespeichert): als UTF-8 gelesen würde „Brücke“ zu „Br�cke“ und so im Dateinamen landen.
    private static string NfoText(string file)
    {
        var text = File.ReadAllText(file);
        return text.Contains('\uFFFD') ? File.ReadAllText(file, Ansi.Value) : text;
    }

    // Windows-1252 (nicht Latin1): sonst würden „–“, „„“ oder „…“ zu unsichtbaren Steuerzeichen im Dateinamen.
    private static readonly Lazy<System.Text.Encoding> Ansi = new(() =>
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        return System.Text.Encoding.GetEncoding(1252);
    });

    public static MovieNfo? ReadMovieNfo(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var text = NfoText(file);
            if (!NfoMovieRoot().IsMatch(text)) return null;
            string Get(Regex rx) => rx.Match(text) is { Success: true } m ? Decode(m.Groups["v"].Value) : "";
            return new MovieNfo(Get(NfoTitle()), Get(NfoYear()), Get(NfoEdition()));
        }
        catch
        {
            return null;
        }
    }

    [GeneratedRegex(@"<title>(?<v>.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NfoTitle();
    [GeneratedRegex(@"<showtitle>(?<v>.*?)</showtitle>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NfoShowTitle();
    [GeneratedRegex(@"<season>\s*(?<v>[0-9]+)\s*</season>", RegexOptions.IgnoreCase)]
    private static partial Regex NfoSeason();
    [GeneratedRegex(@"<episode>\s*(?<v>[0-9]+)\s*</episode>", RegexOptions.IgnoreCase)]
    private static partial Regex NfoEpisode();

    public sealed record NfoData(string Title, string ShowTitle, int? Season, int? Episode, string Year = "", bool Several = false)
    {
        /// <summary>Kein besserer Titel als der im Dateinamen: ein Platzhalter („Episode 5“), oder der Name nennt bei mehreren Folgen (Sonarr: ein Block je Folge) schon einen.</summary>
        public bool TitleIsFallback => Several || Regex.IsMatch(Title, @"^(?:Episode|Folge)\s*[0-9]+$", RegexOptions.IgnoreCase);
    }

    public static NfoData? ReadNfo(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var text = NfoText(file);
            string Get(Regex rx) => rx.Match(text) is { Success: true } m ? Decode(m.Groups["v"].Value) : "";
            int? Num(Regex rx) => rx.Match(text) is { Success: true } m && int.TryParse(m.Groups["v"].Value, out var n) ? n : null;
            var several = NfoEpisodeRoot().Count(text) > 1;
            var title = several ? string.Join(" + ", NfoTitle().Matches(text).Select(m => Decode(m.Groups["v"].Value)).Where(t => t.Length > 0).Distinct()) : Get(NfoTitle());
            return new NfoData(title, Get(NfoShowTitle()), Num(NfoSeason()), Num(NfoEpisode()), Get(NfoYear()), several);
        }
        catch
        {
            return null;
        }
    }

    private static string Decode(string s)
    {
        var t = s.Trim();
        if (t.StartsWith("<![CDATA[", StringComparison.Ordinal) && t.EndsWith("]]>", StringComparison.Ordinal)) t = t[9..^3];
        return WebUtility.HtmlDecode(t).Trim();
    }
}
