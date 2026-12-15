using System.Text.Json;
using FilmKonverter.Core.Library;

namespace FilmKonverter.Core.Jobs;

public enum PeerState
{
    Idle,
    Running,
    Paused,
    Waiting,
}

public sealed class PeerFile
{
    public string Name { get; set; } = "";
    public double Percent { get; set; }
    public double Speed { get; set; }
    public double EtaSeconds { get; set; } = -1;
    public string Stage { get; set; } = "";
}

public sealed class PeerStatus
{
    public string Machine { get; set; } = "";
    // Kennung der Installation: Windows kürzt Rechnernamen auf 15 Zeichen, zwei PCs können also gleich heißen. Leer bei älteren Versionen.
    public string Id { get; set; } = "";
    public DateTime UpdatedUtc { get; set; }
    public PeerState State { get; set; }
    public string Profile { get; set; } = "";
    public string Note { get; set; } = "";
    public int Done { get; set; }
    public int Total { get; set; }
    public int Encoded { get; set; }
    public int Errors { get; set; }
    public long GainBytes { get; set; }
    public string Version { get; set; } = "";

    // ffmpeg-Version dieses PCs. Fehlt bei älteren Versionen des Programms: leer, wird dann nicht verglichen.
    public string Ffmpeg { get; set; } = "";
    public List<PeerFile> Files { get; set; } = [];

    public bool IsFresh(DateTime nowUtc) => nowUtc - UpdatedUtc < StatusBoard.FreshFor;

    public bool IsActive(DateTime nowUtc) => IsFresh(nowUtc) && State != PeerState.Idle;

    public bool IsWorthShowing(DateTime nowUtc) => IsActive(nowUtc) || nowUtc - UpdatedUtc < StatusBoard.ShowAfterFor;
}

public static class StatusBoard
{
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(2);

    public static readonly TimeSpan ShowAfterFor = TimeSpan.FromHours(1);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder(string outputRoot) => DataStore.Status(outputRoot);

    public static string FileFor(string outputRoot, string machine, string id = "") =>
        Path.Combine(Folder(outputRoot), Safe(machine) + (id.Length > 0 ? "-" + Safe(id[..Math.Min(6, id.Length)]) : "") + ".json");

    private static string Safe(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray());
    }

    public static bool Write(string outputRoot, PeerStatus status)
    {
        if (string.IsNullOrWhiteSpace(outputRoot)) return false;
        try
        {
            Directory.CreateDirectory(Folder(outputRoot));
            if (status.Machine == FileLock.ComputerName) status.Id = FileLock.MachineId;
            var file = FileFor(outputRoot, status.Machine, status.Id);
            var tmp = file + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            try
            {
                File.WriteAllText(tmp, JsonSerializer.Serialize(status, Json));
                File.Move(tmp, file, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
            // Danach (beim Beenden bleibt wenig Zeit, der eigene Status geht vor): nach dem Umbenennen des Rechners oder dem
            // Update auf Dateinamen mit Kennung läge sonst die alte Datei weiter da und erschiene eine Stunde lang als weiterer PC.
            if (status.Id.Length > 0)
                foreach (var old in Directory.EnumerateFiles(Folder(outputRoot), "*.json"))
                    if (!old.Equals(file, StringComparison.OrdinalIgnoreCase) && IsOwnOld(old, status.Machine)) { try { File.Delete(old); } catch { } }
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Eigene ältere Datei: gleiche Kennung (alter Rechnername) oder ohne Kennung unter dem eigenen Namen (ältere Version).
    private static bool IsOwnOld(string file, string machine)
    {
        try
        {
            var s = JsonSerializer.Deserialize<PeerStatus>(File.ReadAllText(file), Json);
            if (s is null) return false;
            // Nur veraltete: ein geklonter PC (gleiche Kennung) oder ein gleichnamiger mit älterer Version (ohne Kennung) schreibt
            // laufend, ein umbenannter oder aktualisierter nicht mehr.
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) <= FreshFor) return false;
            return string.IsNullOrEmpty(s.Id) ? s.Machine.Equals(machine, StringComparison.OrdinalIgnoreCase) : s.Id == FileLock.MachineId;
        }
        catch
        {
            return false;
        }
    }

    public static List<PeerStatus> ReadOthers(string outputRoot, string ownMachine)
    {
        var list = new List<PeerStatus>();
        try
        {
            var dir = Folder(outputRoot);
            if (!Directory.Exists(dir)) return list;
            foreach (var f in Directory.EnumerateFiles(dir, "*.json"))
            {
                try
                {
                    var s = JsonSerializer.Deserialize<PeerStatus>(File.ReadAllText(f), Json);
                    if (s is null || string.IsNullOrEmpty(s.Machine)) continue;
                    s.Id ??= "";
                    // Eigener Status nur bei gleichem Namen und gleicher Kennung: geklonte PCs teilen die Kennung, nicht den Namen (wie FileLock.SamePc).
                    if ((s.Id.Length == 0 || s.Id == FileLock.MachineId) && s.Machine.Equals(ownMachine, StringComparison.OrdinalIgnoreCase)) continue;
                    // UpdatedUtc stammt von der Uhr des schreibenden PCs; die Dateizeit des NAS, auf die eigene Uhr umgerechnet, nicht.
                    try { s.UpdatedUtc = File.GetLastWriteTimeUtc(f) - Scanner.ClockSkew(dir); } catch { }
                    // Fremde Datei (andere Version, von Hand bearbeitet): null würde die Anzeige bei jedem Einlesen abstürzen lassen.
                    s.Profile ??= "";
                    s.Note ??= "";
                    s.Version ??= "";
                    s.Ffmpeg ??= "";
                    s.Files = (s.Files ?? []).Where(x => x is not null).ToList();
                    foreach (var pf in s.Files) { pf.Name ??= ""; pf.Stage ??= ""; }
                    list.Add(s);
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
        return list.OrderByDescending(s => s.UpdatedUtc).ToList();
    }

    // Kurzform für Hinweise: "7.1" statt "7.1-full_build-www.gyan.dev"; Entwicklerstände ("N-…") als "Entwicklerstand".
    public static string ShortFfmpeg(string version)
    {
        if (version.StartsWith("N-", StringComparison.Ordinal)) return Util.L.T("Entwicklerstand", "development build");
        return Media.FfmpegLocator.ParseVersion(version) is { } v ? $"{v.Major}.{v.Minor}" : version;
    }

    // Aktive andere PCs, deren ffmpeg eine andere Hauptversion hat als dieser. Ohne Angabe (ältere Versionen): ignoriert.
    public static List<PeerStatus> FfmpegMismatches(IEnumerable<PeerStatus> others, string ownFfmpeg, DateTime nowUtc)
    {
        var own = Media.FfmpegTools.MajorOf(ownFfmpeg);
        if (own <= 0) return [];
        return others.Where(p => p.IsActive(nowUtc) && !string.IsNullOrWhiteSpace(p.Ffmpeg)
                                 && Media.FfmpegTools.MajorOf(p.Ffmpeg) is var m && m > 0 && m != own).ToList();
    }

    public static string FfmpegNotice(IReadOnlyList<PeerStatus> mismatches, string ownFfmpeg)
    {
        if (mismatches.Count == 0) return "";
        var own = ShortFfmpeg(ownFfmpeg);
        var who = string.Join(", ", mismatches.Select(p => Util.L.T($"{p.Machine} nutzt ffmpeg {ShortFfmpeg(p.Ffmpeg)}", $"{p.Machine} uses ffmpeg {ShortFfmpeg(p.Ffmpeg)}")));
        return Util.L.T($"{who}, dieser PC {own} – Ergebnisse können sich unterscheiden (HDR-Angaben, Dolby Vision). Empfehlung: integriertes ffmpeg auf allen PCs.",
                        $"{who}, this PC {own} – results may differ (HDR metadata, Dolby Vision). Recommendation: bundled ffmpeg on all PCs.");
    }
}
