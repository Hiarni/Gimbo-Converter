using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;
using Microsoft.Win32;

namespace FilmKonverter.App.ViewModels;

public sealed record TestRowItem(string Clip, string Size, string Ratio, string Full, bool IsReference)
{
    public string Ssim { get; init; } = "";
    public double? SsimValue { get; init; }
    public string File { get; init; } = "";
    public bool CanCompare => !IsReference && File.Length > 0;

    public static string SsimText(double? v) => v switch
    {
        null => "",
        >= 0.985 => v.Value.ToString("0.000", Fmt.De) + L.T(" · kaum zu unterscheiden", " · hardly distinguishable"),
        >= 0.97 => v.Value.ToString("0.000", Fmt.De) + L.T(" · sehr gut", " · very good"),
        >= 0.95 => v.Value.ToString("0.000", Fmt.De) + L.T(" · gut", " · good"),
        _ => v.Value.ToString("0.000", Fmt.De) + L.T(" · sichtbare Verluste", " · visible loss"),
    };
}

// Gezielt ausgewählte Einzeldateien (Nachbessern, Prüflauf): Anzeige „3 Dateien“, Namen und ToolTip mit den Pfaden.
public sealed class FileSelection
{
    public FileSelection(IReadOnlyList<string> files, string? folder = null)
    {
        Files = files;
        Folder = folder;
    }

    // Nur ganze Ordner gewählt: der Prüflauf überspringt dann schon Geprüftes, einzeln gewählte Dateien prüft er immer.
    public bool FromFolders { get; init; }

    /// <summary>Gesetzt, wenn die Dateien aus einem ganzen Ordner stammen (für die Anzeige).</summary>
    public string? Folder { get; }

    public IReadOnlyList<string> Files { get; }

    public bool Any => Files.Count > 0;

    private string FolderName => Folder is null ? "" : Path.GetFileName(PathText.TrimEnd(Folder)) is { Length: > 0 } n ? n : Folder;

    public string Title => Folder is not null
        ? L.T($"Ordner {FolderName}: {Files.Count} Dateien", $"Folder {FolderName}: {Files.Count} files")
        : Files.Count == 1
        ? L.T("1 Datei ausgewählt", "1 file selected")
        : L.T($"{Files.Count} Dateien ausgewählt", $"{Files.Count} files selected");

    // Begrenzt: ein ganzer Ordner ergäbe eine Textzeile mit über einer Million Zeichen, und das Fenster stockte.
    public string Names => string.Join(", ", Files.Take(20).Select(Path.GetFileName)) + (Files.Count > 20 ? ", …" : "");

    public string Tip
    {
        get
        {
            const int max = 15;
            var lines = Files.Take(max).ToList();
            if (Files.Count > max) lines.Add(L.T($"… und {Files.Count - max} weitere", $"… and {Files.Count - max} more"));
            return string.Join("\n", lines);
        }
    }

    public static readonly FileSelection None = new([]);
}

public sealed partial class ToolsViewModel : ObservableObject
{
    private readonly AppState app;

    public ToolsViewModel(AppState app)
    {
        this.app = app;
        app.Profiles.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(ProfilesViewModel.Selected) or nameof(ProfilesViewModel.Name)) OnPropertyChanged(nameof(ProfileName)); };
        app.Run.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(RunViewModel.IsBusy) || app.Run.IsBusy || _busyNote.Length == 0) return;
            if (Message == _busyNote) Message = "";
            _busyNote = "";
        };
    }

    public ObservableCollection<TestRowItem> TestRows { get; } = [];

    [ObservableProperty] private int _verifyDays;
    [ObservableProperty] private bool _verifyDelete;

    [ObservableProperty] private string _testFile = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TestedText))] private string _testedFile = "";

    public string TestedText => TestedFile.Length == 0 ? "" : L.T($"Ergebnis für: {TestedFile}", $"Result for: {TestedFile}");

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(OpenTestFolderCommand))] private string _testFolder = "";
    [ObservableProperty] private string _message = "";

    public string ProfileName => app.Settings.SelectedProfile;

    private Profile? SelectedProfile => app.Settings.FindProfile(app.Settings.SelectedProfile) ?? app.Settings.Profiles.FirstOrDefault();

    public event Action? NavigateToDashboard;

    private string _busyNote = "";

    private bool RefuseWhileBusy()
    {
        if (!app.Run.IsBusy)
        {
            Message = "";
            return false;
        }
        _busyNote = L.T("Es läuft bereits etwas (siehe Startseite). Bitte starten, sobald es fertig ist.", "Something is already running (see the start page). Please start once it has finished.");
        Message = _busyNote;
        return true;
    }

    [RelayCommand]
    private async Task StartVerifyAsync()
    {
        if (RefuseWhileBusy()) return;
        var files = VerifyFiles.Files;
        NavigateToDashboard?.Invoke();
        await app.Run.StartVerifyAsync(new VerifyOptions { Days = VerifyDays, DeleteBroken = VerifyDelete, Files = files.Count > 0 ? files : null, FromFolder = VerifyFiles.FromFolders });
    }

    // Prüflauf für gezielt ausgewählte Dateien (statt aller Dateien im Ziel der letzten Tage).
    [ObservableProperty] private FileSelection _verifyFiles = FileSelection.None;

    private static string VideoFilter(Profile? p)
    {
        var types = (p?.Extensions is { Count: > 0 } own ? own : [.. Profile.DefaultExtensions]).Append(".mkv")
            .Select(e => "*" + (e.StartsWith('.') ? e : "." + e)).Distinct(StringComparer.OrdinalIgnoreCase);
        return "Videos|" + string.Join(";", types) + L.T("|Alle Dateien|*.*", "|All files|*.*");
    }

    [RelayCommand]
    private void PickVerifyFiles()
    {
        var p = SelectedProfile;
        var dlg = new OpenFileDialog
        {
            Title = L.T("Dateien für den Prüflauf wählen (mehrere mit Strg)", "Choose files for the verification (several with Ctrl)"),
            Filter = VideoFilter(p),
            Multiselect = true,
        };
        if (p is not null && Io.DirExistsQuick(p.OutputDir)) dlg.InitialDirectory = p.OutputDir;
        if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0) VerifyFiles = new FileSelection(dlg.FileNames);
    }

    /// <summary>Alle Videos eines beliebigen Ordners prüfen (auch außerhalb des Zielordners: dann nur melden, nie verschieben).</summary>
    [RelayCommand]
    private async Task PickVerifyFolderAsync()
    {
        var p = SelectedProfile;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Ordner für den Prüflauf wählen (mit Unterordnern)", "Choose a folder to verify (with subfolders)") };
        if (p is not null && Io.DirExistsQuick(p.OutputDir)) dlg.InitialDirectory = p.OutputDir;
        if (dlg.ShowDialog() != true) return;
        var folder = dlg.FolderName;
        var exts = VideoTypes();
        List<string> files;
        try { files = await Task.Run(() => AllVideos(folder, exts)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Message = ex.Message; return; }
        if (files.Count == 0) { Message = L.T($"In {folder} liegen keine Videodateien.", $"There are no video files in {folder}."); return; }
        VerifyFiles = new FileSelection(files, folder) { FromFolders = true };
    }

    [RelayCommand]
    private void ClearVerifyFiles() => VerifyFiles = FileSelection.None;

    private List<string> VideoTypes() => (SelectedProfile?.Extensions is { Count: > 0 } own ? own : [.. Profile.DefaultExtensions]).Append(".mkv").ToList();

    /// <summary>Dateien und Ordner (mit allen Videos darin) als Auswahl.</summary>
    private async Task<FileSelection?> SelectionOfAsync(IReadOnlyList<string> paths)
    {
        var exts = VideoTypes();
        try
        {
            var (files, folder, onlyFolders) = await Task.Run(() => (paths.SelectMany(p => Directory.Exists(p) ? AllVideos(p, exts) : [p])
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList(), paths.Count == 1 && Directory.Exists(paths[0]) ? paths[0] : null, paths.All(Directory.Exists)));
            return new FileSelection(files, folder) { FromFolders = onlyFolders };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = ex.Message;
            return null;
        }
    }

    // Prüfen und Nachbessern betreffen jede Datei: auch die kleinere von „Film.mkv“ und „Film.mp4“, die das Kodieren auslässt.
    private static List<string> AllVideos(string folder, List<string> exts)
    {
        var r = Scanner.Find(folder, new ScanFilter { Extensions = exts });
        return [.. r.Files, .. r.DroppedDuplicates];
    }

    private List<string> _shellPaths = [];
    private string _shellKind = "";
    private DateTime _shellAt;

    /// <summary>Bei großen Auswahlen kommen die Aufträge des Explorers in Schüben kurz hintereinander: die ergänzen sich, statt dass der letzte die Auswahl ersetzt; ein späterer Auftrag fängt neu an.</summary>
    private List<string> CollectShell(string kind, IReadOnlyList<string> paths)
    {
        var now = DateTime.UtcNow;
        if (kind != _shellKind || now - _shellAt > TimeSpan.FromSeconds(10)) _shellPaths = [];
        _shellKind = kind;
        _shellAt = now;
        foreach (var p in paths)
            if (!_shellPaths.Contains(p, StringComparer.OrdinalIgnoreCase)) _shellPaths.Add(p);
        return [.. _shellPaths];
    }

    /// <summary>Aus dem Rechtsklickmenü: Prüflauf für diese Dateien bzw. Ordner vorbereiten (gestartet wird von Hand).</summary>
    public async Task UseForVerifyAsync(IReadOnlyList<string> paths)
    {
        paths = CollectShell("pruefen", paths);
        if (await SelectionOfAsync(paths) is not { } sel) return;
        if (sel.Any) VerifyFiles = sel;
        else Message = L.T("Darin liegen keine Videodateien.", "There are no video files in it.");
    }

    /// <summary>Aus dem Rechtsklickmenü: Nachbessern für diese Dateien bzw. diesen Ordner vorbereiten.</summary>
    public async Task UseForCleanupAsync(IReadOnlyList<string> paths)
    {
        paths = CollectShell("nachbessern", paths);
        var one = paths.Count == 1 ? paths[0] : null;
        if (one is not null && await Task.Run(() => Directory.Exists(one)))
        {
            CleanupFiles = FileSelection.None;
            CleanupFolder = paths[0];
            return;
        }
        if (await SelectionOfAsync(paths) is not { } sel) return;
        if (sel.Any) { CleanupFiles = sel; RulesOffForForeignFiles(); }
        else Message = L.T("Darin liegen keine Videodateien.", "There are no video files in it.");
    }

    public void UseForTest(string file) => TestFile = file;

    [ObservableProperty] private bool _cleanupDryRun = true;

    public string CleanupFolder
    {
        get => app.Settings.CleanupFolder;
        set
        {
            var folder = (value ?? "").Trim();
            if (app.Settings.CleanupFolder == folder) return;
            app.Settings.CleanupFolder = folder;
            if (app.Settings.CleanupApplyRules && !TouchUpInfo.IsProfileTarget(folder, SelectedProfile))
            {
                app.Settings.CleanupApplyRules = false;
                OnPropertyChanged(nameof(CleanupApplyRules));
                Message = L.T("Dieser Ordner gehört nicht zum Zielordner des Profils. Die Ton- und Untertitel-Regeln des Profils sind deshalb erst einmal ausgeschaltet: es wird nur die Abspielbarkeit korrigiert, keine Spur entfällt. Bei Bedarf wieder einschalten.",
                              "This folder is not part of the profile's target folder. The profile's audio and subtitle rules are therefore switched off for now: only playability is corrected, no track is dropped. Switch them on again if needed.");
            }
            app.Save();
            OnPropertyChanged();
        }
    }

    public bool CleanupApplyRules
    {
        get => app.Settings.CleanupApplyRules;
        set { if (app.Settings.CleanupApplyRules == value) return; app.Settings.CleanupApplyRules = value; app.Save(); OnPropertyChanged(); }
    }

    [RelayCommand]
    private void PickCleanupFolder()
    {
        var dlg = new OpenFolderDialog { Title = L.T("Ordner zum Nachbessern wählen (z.B. die Bibliothek des Medienservers)", "Choose the folder to touch up (e.g. the media server library)") };
        if (Io.DirExistsQuick(CleanupFolder, 800)) dlg.InitialDirectory = CleanupFolder;
        if (dlg.ShowDialog() != true) return;
        CleanupFiles = FileSelection.None;
        CleanupFolder = dlg.FolderName;
    }

    // Nachbessern für gezielt ausgewählte MKV-Dateien: hat Vorrang vor dem Ordner, solange etwas ausgewählt ist.
    [ObservableProperty] private FileSelection _cleanupFiles = FileSelection.None;

    [RelayCommand]
    private void PickCleanupFiles()
    {
        var dlg = new OpenFileDialog
        {
            Title = L.T("MKV-Dateien zum Nachbessern wählen (mehrere mit Strg)", "Choose MKV files to touch up (several with Ctrl)"),
            Filter = L.T("MKV-Videos|*.mkv", "MKV videos|*.mkv"),
            Multiselect = true,
        };
        var start = CleanupFolder.Length > 0 ? CleanupFolder : SelectedProfile?.OutputDir ?? "";
        if (start.Length > 0 && Io.DirExistsQuick(start, 800)) dlg.InitialDirectory = start;
        if (dlg.ShowDialog() != true || dlg.FileNames.Length == 0) return;
        CleanupFiles = new FileSelection(dlg.FileNames);
        RulesOffForForeignFiles();
    }

    // Spur-Regeln eines Profils nur für dessen Zieldateien: sonst entfielen Spuren fremder Dateien endgültig.
    private void RulesOffForForeignFiles()
    {
        if (CleanupApplyRules && !TouchUpInfo.AreProfileTarget(CleanupFiles.Files, SelectedProfile))
        {
            app.Settings.CleanupApplyRules = false;
            app.Save();
            OnPropertyChanged(nameof(CleanupApplyRules));
            Message = L.T("Nicht alle ausgewählten Dateien liegen im Zielordner des Profils. Die Ton- und Untertitel-Regeln des Profils sind deshalb erst einmal ausgeschaltet: es wird nur die Abspielbarkeit korrigiert, keine Spur entfällt. Bei Bedarf wieder einschalten.",
                          "Not all selected files are in the profile's target folder. The profile's audio and subtitle rules are therefore switched off for now: only playability is corrected, no track is dropped. Switch them on again if needed.");
        }
    }

    [RelayCommand]
    private void ClearCleanupFiles() => CleanupFiles = FileSelection.None;

    [RelayCommand]
    private async Task StartCleanupAsync()
    {
        if (RefuseWhileBusy()) return;
        var profile = SelectedProfile;
        if (profile is null) { Message = L.T("Kein Profil vorhanden.", "No profile available."); return; }
        var files = CleanupFiles.Files;
        var folder = CleanupFolder;
        if (files.Count == 0 && folder.Length > 0 && !await Io.DirExistsAsync(folder, 8000)) { Message = L.T($"Ordner nicht erreichbar: {folder}", $"Folder not reachable: {folder}"); return; }
        var rules = CleanupApplyRules;
        if (!CleanupDryRun)
        {
            var ok = Dialog.Ask(files.Count > 0 ? TouchUpInfo.ConfirmText(profile, files, rules) : TouchUpInfo.ConfirmText(profile, folder, rules));
            if (!ok) return;
            if (RefuseWhileBusy()) return;
        }
        NavigateToDashboard?.Invoke();
        await app.Run.StartCleanupAsync(new CleanupOptions
        {
            DryRun = CleanupDryRun,
            Folder = files.Count == 0 && folder.Length > 0 ? folder : null,
            Files = files.Count > 0 ? files : null,
            ApplyProfileRules = rules,
        });
    }

    [RelayCommand]
    private void PickTestFile()
    {
        var p = SelectedProfile;
        var types = (p?.Extensions is { Count: > 0 } own ? own : [.. Profile.DefaultExtensions]).Select(e => "*" + (e.StartsWith('.') ? e : "." + e));
        var dlg = new OpenFileDialog
        {
            Title = L.T("Datei für den Testmodus wählen", "Choose a file for the test mode"),
            Filter = "Videos|" + string.Join(";", types) + L.T("|Alle Dateien|*.*", "|All files|*.*"),
        };
        if (p is not null && Io.DirExistsQuick(p.InputDir)) dlg.InitialDirectory = p.InputDir;
        if (dlg.ShowDialog() == true) TestFile = dlg.FileName;
    }

    private static TestRowItem ToItem(TestRow r) => new(
        r.IsReference ? L.T("Quelle", "Source") : r.Clip,
        Fmt.Size(r.SizeBytes),
        r.RatioToSource is double q ? (q * 100).ToString("N0", Fmt.De) + " %" : "?",
        r.ProjectedFullBytes is long f ? Fmt.Size(f) : "?",
        r.IsReference) { Ssim = r.IsReference ? L.T("Original", "original") : TestRowItem.SsimText(r.Ssim), SsimValue = r.IsReference ? null : r.Ssim, File = r.File };

    [RelayCommand]
    private async Task StartTestAsync()
    {
        if (RefuseWhileBusy()) return;
        var file = TestFile.Trim().Trim('"');
        if (file.Length == 0 || !await Io.RunAsync(() => File.Exists(file), false, 4000)) { Message = L.T("Bitte zuerst eine Datei wählen.", "Please choose a file first."); return; }
        // Während der Prüfung oben kann ein geplanter Lauf begonnen haben.
        if (RefuseWhileBusy()) return;
        TestRows.Clear();
        TestedFile = file;
        TestFolder = "";
        Message = L.T("Testmodus läuft, Fortschritt auf der Startseite.", "Test mode is running, progress on the start page.");
        var rows = await app.Run.StartTestAsync(file);
        foreach (var r in rows) TestRows.Add(ToItem(r));
        TestFolder = rows.Count > 0 ? app.Run.LastTestFolder : "";
        Message = rows.Count == 0 ? L.T("Kein Ergebnis - Meldung auf der Startseite prüfen.", "No result - check the message on the start page.") : L.T("Bildqualität und Größe abwägen, mit dem Vergleichs-Knopf Einzelbilder ansehen (oder die Ausschnitte am Fernseher), dann den Wert im Profil eintragen.", "Weigh picture quality against size, look at single frames with the compare button (or the clips on the TV), then enter the value in the profile.");
    }

    [RelayCommand]
    private async Task CompareAsync(TestRowItem? row)
    {
        var source = TestedFile;
        if (row is null || !row.CanCompare || !await Io.ExistsAsync(row.File) || !await Io.ExistsAsync(source)) { Message = L.T("Ausschnitt oder Quelle nicht gefunden.", "Clip or source not found."); return; }
        var tools = await app.EnsureToolsAsync();
        if (tools is null) return;
        var (start, len) = app.Run.LastTestClip;
        var rows = TestRows.Where(r => r.CanCompare && (r == row || File.Exists(r.File))).ToList();
        new CompareWindow(tools, source, rows.Select(r => new CompareClip(r.Clip, r.File, r.Ssim)).ToList(), Math.Max(0, rows.IndexOf(row)), start, len)
            { Owner = System.Windows.Application.Current.MainWindow }.Show();
    }

    private bool CanOpenTestFolder() => TestFolder.Length > 0;

    [RelayCommand(CanExecute = nameof(CanOpenTestFolder))]
    private void OpenTestFolder()
    {
        if (Io.DirExistsQuick(TestFolder))
            Services.AppTrayHost.OpenFolder(TestFolder);
        else
            Message = L.T($"Ordner nicht erreichbar: {TestFolder}", $"Folder not reachable: {TestFolder}");
    }

    public void FillDemo()
    {
        const long mb = 1024 * 1024;
        const double gb = 1024d * mb;
        TestFile = DemoText.T(@"\\NAS\Serien\Serie C\Staffel 7\Serie.C.S07E01.German.DL.1080p.BluRay.x264.mkv");
        VerifyFiles = new FileSelection([DemoText.T(@"\\NAS\Komprimiert\Serie A\Staffel 3\Serie.A.S03E01.German.DL.1080p.BluRay.x264.mkv"),
            DemoText.T(@"\\NAS\Komprimiert\Serie A\Staffel 3\Serie.A.S03E02.German.DL.1080p.BluRay.x264.mkv")]);
        TestedFile = TestFile;
        TestFolder = DemoText.T(@"\\NAS\Komprimiert\_Test\Serie.C.S07E01.German.DL.1080p.BluRay.x264");
        TestRows.Clear();
        TestRows.Add(ToItem(new TestRow("00_Quelle", 98 * mb, 1, (long)(3.41 * gb), true)));
        TestRows.Add(ToItem(new TestRow("CQ25", 79 * mb, 0.81, (long)(2.75 * gb), false) { File = "x", Ssim = 0.9871 }));
        TestRows.Add(ToItem(new TestRow("CQ27", 66 * mb, 0.67, (long)(2.30 * gb), false) { File = "x", Ssim = 0.9812 }));
        TestRows.Add(ToItem(new TestRow("CQ29", 55 * mb, 0.56, (long)(1.92 * gb), false) { File = "x", Ssim = 0.9693 }));
    }
}
