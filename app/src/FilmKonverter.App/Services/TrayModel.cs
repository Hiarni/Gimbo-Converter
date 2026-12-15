using FilmKonverter.Core.Rename;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.Services;

public enum TrayPhase
{
    Ready,
    Starting,
    Running,
    Waiting,
    Paused,
}

/// <summary>Eine laufende Datei für Karte und Menü. Paused: einzeln angehalten (die anderen laufen weiter).</summary>
public sealed record TraySlot(string File, double Percent, bool Indeterminate, double Speed, string Fps, double EtaSeconds, bool Paused = false)
{
    public string PercentText => Indeterminate ? "" : Math.Floor(Math.Clamp(Percent, 0, 100)).ToString("0", L.Culture) + "\u00A0%";

    /// <summary>„3,9× · 141 fps · noch 00:07:37“, einzeln angehalten nur „angehalten“ (Tempo und Restzeit von vorher stimmen nicht mehr).</summary>
    public string Detail
    {
        get
        {
            if (Paused) return L.T("angehalten", "on hold");
            var parts = new List<string>();
            if (Speed > 0) parts.Add(Speed.ToString("N1", L.Culture) + "×");
            if (Fps.Length > 0) parts.Add(Fps);
            if (EtaSeconds > 0 && EtaSeconds <= 359999) parts.Add(L.T("noch ", "") + Fmt.Time(EtaSeconds) + L.T("", " left"));
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>Zähler eines Laufs für Karte, Hinweis und Hinweisbild.</summary>
public sealed record RunCounts(int Compressed, int Ok, int Skipped, int Errors, string Gain, bool Compress = true)
{
    public bool Any => Compressed + Ok + Skipped + Errors > 0;
    public bool HasGain => Gain.Length > 0 && Gain != "0 MB";
}

/// <summary>Momentaufnahme des Programms für Karte und Menü am Infobereich. Reine Daten, damit Karte, Menü und
/// Screenshot-Modus ohne laufenden Lauf (und ohne echte Einstellungen) gezeigt werden können.</summary>
public sealed record TrayState
{
    public TrayPhase Phase { get; init; }
    public string Stage { get; init; } = "";
    public bool AutoPaused { get; init; }
    public string Profile { get; init; } = "";
    public double ListPercent { get; init; }
    public int Done { get; init; }
    public int Total { get; init; }
    public double? RemainingSeconds { get; init; }
    public IReadOnlyList<TraySlot> Slots { get; init; } = [];

    /// <summary>Zähler des laufenden oder letzten Laufs. Compress: Komprimieren (sonst z. B. Prüflauf, dann ohne „komprimiert“).</summary>
    public RunCounts Counts { get; init; } = new(0, 0, 0, 0, "");

    public string Status { get; init; } = "";
    public string LastRun { get; init; } = "";
    public string Update { get; init; } = "";
    public string OtherWork { get; init; } = "";

    // Menü
    public bool CanStart { get; init; }
    public bool CanPause { get; init; }
    public bool CanStop { get; init; }
    public bool CanCancel { get; init; }
    public bool PauseOnUse { get; init; }
    public AfterRunAction AfterRun { get; init; }
    public IReadOnlyList<string> Profiles { get; init; } = [];
    public bool CanSwitchProfile { get; init; }
    public bool HasTarget { get; init; }

    public bool Active => Phase is not TrayPhase.Ready;

    /// <summary>Phase aus dem Zustand des Laufs. Sind alle laufenden Dateien einzeln angehalten, steht der Lauf genauso wie bei
    /// „Pause“ (früher zeigte die Karte dann „Kodieren“ mit der alten Restzeit).</summary>
    /// <param name="busy">Lauf startet oder läuft</param>
    /// <param name="files">laufende Dateien</param>
    /// <param name="held">davon einzeln angehalten</param>
    public static TrayPhase PhaseOf(bool busy, bool running, bool paused, int files, int held) =>
        !busy ? TrayPhase.Ready
        : !running ? TrayPhase.Starting
        : paused || (files > 0 && held >= files) ? TrayPhase.Paused
        : files == 0 ? TrayPhase.Waiting
        : TrayPhase.Running;

    /// <summary>In der Startphase (Encoder-Test, Abgleich) gehören Zähler, Prozent und Dateien noch zum vorigen Lauf:
    /// nicht zeigen, sonst stünde dort z. B. „120 von 120 Dateien · 100 %“, obwohl der neue Lauf noch gar nicht begonnen hat.</summary>
    public TrayState WithoutOldRun() => Phase != TrayPhase.Starting ? this : this with
    {
        Done = 0,
        Total = 0,
        ListPercent = 0,
        RemainingSeconds = null,
        Slots = [],
        Counts = new RunCounts(0, 0, 0, 0, "", Counts.Compress),
        LastRun = "",
    };

    /// <summary>Kopf-Abzeichen: „Kodieren · NVIDIA“, „Pausiert“, „Bereit“.</summary>
    public string PhaseText => Phase switch
    {
        TrayPhase.Paused => AutoPaused ? L.T("Pausiert · PC in Benutzung", "Paused · PC in use") : L.T("Pausiert", "Paused"),
        TrayPhase.Starting => L.T("Startet", "Starting"),
        TrayPhase.Waiting => L.T("Wartet", "Waiting"),
        TrayPhase.Running => (Stage.Length > 0 ? Stage : L.T("Läuft", "Running")) + (Profile.Length > 0 ? " · " + Profile : ""),
        _ => L.T("Bereit", "Ready"),
    };

    public string FilesText
    {
        get
        {
            if (Phase == TrayPhase.Starting) return L.T("Lauf wird vorbereitet …", "Preparing the run …");
            var files = L.T($"{N(Done)} von {N(Total)} {(Total == 1 ? "Datei" : "Dateien")}", $"{N(Done)} of {N(Total)} {(Total == 1 ? "file" : "files")}");
            if (Total <= 0) files = L.T($"{N(Done)} erledigt", $"{N(Done)} done");
            var busy = Slots.Count;
            return busy > 1 ? files + " · " + L.T($"{busy} gleichzeitig", $"{busy} at once") : files;
        }
    }

    public string RemainingText(DateTime now)
    {
        if (RemainingSeconds is not { } left || left <= 0 || double.IsNaN(left) || Phase == TrayPhase.Paused) return "";
        // Riesige Werte (Schätzung ganz am Anfang) ließen AddSeconds werfen: auf 99 Tage begrenzen.
        left = Math.Min(left, TrayEstimate.MaxSeconds);
        var end = now.AddSeconds(left);
        // Ab einer Woche wäre der Wochentag mehrdeutig, ab 100 Stunden kann Fmt.Time nichts mehr zeigen.
        var at = end.Date == now.Date ? end.ToString("HH:mm", L.Culture)
            : left < 6 * 86400 ? end.ToString("ddd HH:mm", L.Culture)
            : end.ToString(L.German ? "dd.MM." : "d MMM", L.Culture);
        var span = left > 359999 ? L.T($"{left / 86400:0} Tage", $"{left / 86400:0} days") : Fmt.Time(left);
        return L.T($"noch ca. {span} · fertig gegen {at}", $"about {span} left · done around {at}");
    }

    public string MenuStatus => Phase switch
    {
        TrayPhase.Ready => L.T("Bereit", "Ready") + (Profile.Length > 0 ? " · " + Profile : ""),
        TrayPhase.Paused => L.T($"Pausiert · {N(Done)} / {N(Total)}", $"Paused · {N(Done)} / {N(Total)}"),
        TrayPhase.Starting => L.T("Startet …", "Starting …"),
        TrayPhase.Waiting => L.T($"Wartet · {N(Done)} / {N(Total)}", $"Waiting · {N(Done)} / {N(Total)}"),
        _ => (Stage.Length > 0 ? Stage : L.T("Läuft", "Running")) + $" · {N(Done)} / {N(Total)}",
    };

    private static string N(int n) => n.ToString("N0", Fmt.De);
}

/// <summary>Was Karte und Menü am Infobereich vom Programm brauchen. Das Programm liefert echte Daten,
/// der Screenshot-Modus Beispieldaten.</summary>
public interface ITrayHost
{
    TrayState State();
    void Open();
    void Start();
    void PauseResume(bool pause);
    void StopAfterCurrent();
    void Cancel();
    void SetPauseOnUse(bool on);
    void SetAfterRun(AfterRunAction action);
    void SelectProfile(string name);
    void OpenTargetFolder();
    void OpenLog();
    void OpenConvert();
    void Exit();
}

/// <summary>Lesbarer Kurzname einer Videodatei für Karte und Hinweise:
/// „dexter.wiedererwachen.s02e04.german.dl.1080p.web.h264.mkv“ → „Dexter Wiedererwachen S02E04“.</summary>
public static class FileTitle
{
    public static string Pretty(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var file = Path.GetFileName(path.TrimEnd('\\', '/'));
        var name = Path.GetFileNameWithoutExtension(file);
        try
        {
            var marker = EpisodeParser.EpisodeMarker(name);
            if (marker.Length > 0)
            {
                var at = name.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                var series = at > 0 ? Case(EpisodeParser.CleanTitle(name[..at])) : "";
                var folder = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
                if (series.Length == 0) series = SeriesFromFolders(path);
                var info = EpisodeParser.Parse(name, folder);
                var code = info.Season is { } s && info.Episode is { } e
                    ? $"S{s:00}E{e:00}" + (info.EpisodeEnd is { } e2 ? $"-E{e2:00}" : "")
                    : marker.ToUpperInvariant();
                var text = series.Length > 0 ? series + " " + code : code;
                var title = Case(info.Title);
                return title.Length > 0 ? text + " · " + title : text;
            }
            var clean = Case(EpisodeParser.CleanTitle(name));
            if (clean.Length > 0) return clean;
        }
        catch
        {
        }
        return file;
    }

    private static string SeriesFromFolders(string path)
    {
        var dir = Path.GetDirectoryName(path);
        while (!string.IsNullOrEmpty(dir))
        {
            var part = Path.GetFileName(dir);
            if (part.Length == 0) break;
            if (EpisodeParser.SeasonFromFolderName(part) is null) return Case(EpisodeParser.CleanTitle(part));
            dir = Path.GetDirectoryName(dir);
        }
        return "";
    }

    /// <summary>Kleingeschriebene Wörter groß beginnen, alles andere (z. B. „CSI“, „iPhone“) so lassen.</summary>
    private static string Case(string s)
    {
        var words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
        {
            var w = words[i];
            if (w.Length > 0 && w.All(c => !char.IsLetter(c) || char.IsLower(c)) && char.IsLetter(w[0]))
                words[i] = char.ToUpper(w[0], Fmt.De) + w[1..];
        }
        return string.Join(" ", words);
    }
}
