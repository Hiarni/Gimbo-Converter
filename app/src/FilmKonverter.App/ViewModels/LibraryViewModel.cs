using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FilmKonverter.App.Controls;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Library;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.ViewModels;

public sealed class GroupRow(GroupSummary g, double maxSaving)
{
    public GroupSummary Data { get; } = g;
    public string Name => Data.Name;
    public string FilesText => Data.Files.ToString("N0", Fmt.De);
    public string SizeText => Fmt.Size(Data.SourceBytes);
    public string OpenText => Data.Open > 0 ? $"{Data.Open:N0} · {Fmt.Size(Data.OpenBytes)}"
        : Data.Skip > 0 && Data.Done == 0 && MainSkipReason is { } why ? L.T("übersprungen: ", "skipped: ") + why
        : "–";

    private string? MainSkipReason => Data.SkipReasons.OrderByDescending(r => r.Value).Select(r => r.Key.TrimEnd('.')).FirstOrDefault();
    public double DonePercent => Data.DonePercent;
    public string DoneTooltip => L.T($"{Data.Done:N0} von {Data.Files:N0} Dateien fertig", $"{Data.Done:N0} of {Data.Files:N0} files done");
    public string DoneText => Data.Files == 0 ? "" : Fmt.Percent(Data.Done / (double)Data.Files, 0);
    public string RateText => Data.AvgMbit > 0 ? Data.AvgMbit.ToString("N1", Fmt.De) + " Mbit/s" : "?";
    public string CodecText => Data.CodecText;
    public string SavingText => Data.EstimatedSaving > 0 ? "~" + Fmt.Size(Data.EstimatedSaving) : "–";
    public double SavingBar => maxSaving > 0 ? Data.EstimatedSaving * 100d / maxSaving : 0;
    public bool CanEncode => Data.Open > 0;
    public string Tooltip => L.T(
        $"{Data.Done} fertig ({Fmt.Size(Data.SavedBytes)} gewonnen), {Data.Open} offen, {Data.Skip} übersprungen" + (Data.InProgress > 0 ? $", {Data.InProgress} in Arbeit" : "") + (Data.Unreadable > 0 ? $", {Data.Unreadable} nicht lesbar" : ""),
        $"{Data.Done} done ({Fmt.Size(Data.SavedBytes)} saved), {Data.Open} open, {Data.Skip} skipped" + (Data.InProgress > 0 ? $", {Data.InProgress} in progress" : "") + (Data.Unreadable > 0 ? $", {Data.Unreadable} not readable" : ""))
        + string.Concat(Data.SkipReasons.OrderByDescending(r => r.Value).Select(r => $"\n{L.T("Übersprungen", "Skipped")} ({r.Value}): {r.Key}"));
}

public sealed record SortOption(string Key, string Text);

public sealed record DuplicateFileRow(string Name, string Folder, string Size, string Details, string Path, string Decision, Brush DecisionColor);

public sealed record DuplicateRow(string Title, string Subtitle, string Note, List<DuplicateFileRow> Files);

public sealed record MissingRow(string Group, string Season, string Have, string Missing);

public sealed record ProblemRow(ProblemItem Item, string KindText, Brush Color, string TimeText, bool CanReset, bool CanEncode)
{
    public string Relative => Item.Relative;
    public string Reason => Item.Reason + (Item.Machine.Length > 0 ? " · " + Item.Machine : "");
}

public sealed partial class LibraryViewModel : ObservableObject
{
    private readonly AppState _app;
    private CancellationTokenSource? _cts;
    private LibraryAnalysis? _analysis;
    private Profile? _analysisProfile;
    private List<DuplicateDecision>? _plan;
    private int _generation;
    private bool _problemsLoaded;

    public LibraryViewModel(AppState app)
    {
        _app = app;
        _shownProfile = app.Profiles.Selected;
        _shownKey = KeyOf(_shownProfile);
        app.Profiles.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProfilesViewModel.Selected)) OnProfileChanged();
        };
        // Legenden tragen Farben des Designs; beim Wechsel neu füllen.
        Tones.Changed += () => { if (_analysis is { } a) FillShares(a); };
    }

    // Die Profilseite meldet Selected auch beim Speichern und Auffrischen: verworfen wird die Analyse nur bei anderem Profil oder geändertem Namen oder Ordner.
    private Profile? _shownProfile;
    private (string Name, string InputDir, string OutputDir)? _shownKey;

    private static (string Name, string InputDir, string OutputDir)? KeyOf(Profile? p) => p is null ? null : (p.Name, p.InputDir, p.OutputDir);

    public event Action? NavigateToDashboard;
    public event Action? NavigateToConvert;

    /// <summary>Frei gewählte Quelle statt des Quellordners des Profils (leer: Quellordner); ein Ordner außerhalb wird ohne Ziel gelesen, „kodieren“ geht dann über Konvertieren.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProfileText), nameof(HasCustomSource))] private string _customSource = "";

    public bool HasCustomSource => CustomSource.Trim().Length > 0;

    private bool _analysisOutside;
    private string _analysisSource = "";
    private bool _analysisPartial;

    [RelayCommand]
    private async Task PickSourceAsync()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Ordner für die Analyse wählen", "Choose a folder to analyse") };
        if (HasCustomSource && await Io.DirExistsAsync(CustomSource.Trim(), 1500)) dlg.InitialDirectory = CustomSource.Trim();
        else if (Profile is { InputDir.Length: > 0 } pr && await Io.DirExistsAsync(pr.InputDir, 1500)) dlg.InitialDirectory = pr.InputDir;
        if (dlg.ShowDialog() == true) CustomSource = dlg.FolderName;
    }

    [RelayCommand]
    private void ClearSource() => CustomSource = "";

    // Nur eine Analyse des ganzen Quellordners sagt, was im Profil noch offen ist (Statistik-Karte).
    public long? LastOpenBytes => _analysisPartial || _analysisOutside ? null : _analysis?.OpenBytes;
    // Zeit und offene Dateien dieser Analyse: die Statistik zieht ab, was davon seither erledigt wurde, auch von anderen PCs mit eigenem Profil.
    // Root: Zielordner des Profils. Ein zweites Profil auf derselben Quelle (AV1 fürs Archiv) erledigt dessen Dateien nicht.
    public (DateTime At, string Root, HashSet<string> Open, bool MarkList)? LastOpenFrom => LastOpenBytes is null || _analysis is null ? null
        : (_analysis.Created, (_analysisProfile ?? Profile)?.OutputDir ?? "", _analysis.Files.Where(f => f.State == AnalysisState.Open).Select(f => f.Relative).ToHashSet(StringComparer.OrdinalIgnoreCase),
            (_analysisProfile ?? Profile)?.UseMarkList ?? true);

    public ObservableCollection<GroupRow> Groups { get; } = [];
    public ObservableCollection<ChartSlice> CodecSlices { get; } = [];
    public ObservableCollection<LegendRow> CodecLegend { get; } = [];
    public ObservableCollection<ChartSlice> ResolutionSlices { get; } = [];
    public ObservableCollection<LegendRow> ResolutionLegend { get; } = [];
    public ObservableCollection<DuplicateRow> Duplicates { get; } = [];
    public ObservableCollection<MissingRow> Missing { get; } = [];
    public ObservableCollection<ProblemRow> Problems { get; } = [];
    private List<ProblemRow> _allProblems = [];

    [ObservableProperty] private string _duplicatesHeader = L.T("Doppelte", "Duplicates");
    [ObservableProperty] private string _missingHeader = L.T("Fehlende Folgen", "Missing episodes");
    [ObservableProperty] private string _problemsHeader = L.T("Probleme", "Problems");
    [ObservableProperty] private string _duplicatesSummary = L.T("Erst analysieren.", "Analyse first.");
    [ObservableProperty] private string _missingSummary = L.T("Erst analysieren.", "Analyse first.");
    [ObservableProperty] private string _problemsSummary = "";
    [ObservableProperty] private string _problemsEmptyTitle = L.T("Keine Probleme", "No problems");
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RefreshProblemsCommand))] private bool _problemsBusy;
    [ObservableProperty] private string _problemFilter = "all";
    partial void OnProblemFilterChanged(string value) => FillProblems();

    public IReadOnlyList<SortOption> ProblemFilters { get; } =
    [
        new("all", L.T("Alle", "All")),
        new(nameof(ProblemKind.SkipList), L.T("Ausnahmeliste (nicht klein genug)", "Skip list (not small enough)")),
        new(nameof(ProblemKind.Error), L.T("Fehler", "Errors")),
        new(nameof(ProblemKind.Quality), L.T("Qualität auffällig", "Quality flagged")),
        new(nameof(ProblemKind.Broken), L.T("Beschädigt aussortiert", "Moved aside as damaged")),
    ];

    public IReadOnlyList<SortOption> Sorts { get; } =
    [
        new("saving", L.T("Größtes Sparpotenzial", "Largest saving")),
        new("rate", L.T("Höchste Datenrate", "Highest bitrate")),
        new("size", L.T("Größte zuerst", "Largest first")),
        new("open", L.T("Meiste offene Dateien", "Most open files")),
        new("name", L.T("Name", "Name")),
    ];

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(CancelCommand), nameof(EncodeAllCommand), nameof(CheckDuplicatesCommand), nameof(DeleteDuplicatesCommand))]
    private bool _isBusy;

    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _progressIndeterminate;
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _hasResult;

    [ObservableProperty] private string _totalText = "–";
    [ObservableProperty] private string _totalDetail = "";
    [ObservableProperty] private string _doneText = "–";
    [ObservableProperty] private string _doneDetail = "";
    [ObservableProperty] private string _openText = "–";
    [ObservableProperty] private string _openDetail = "";
    [ObservableProperty] private string _savingText = "–";
    [ObservableProperty] private string _savingDetail = "";
    [ObservableProperty] private string _footer = "";
    [ObservableProperty] private double _doneShare = double.NaN;
    [ObservableProperty] private double _openShare = double.NaN;
    [ObservableProperty] private double _savingShare = double.NaN;
    [ObservableProperty] private string _codecCenter = "";
    [ObservableProperty] private string _resolutionCenter = "";

    [ObservableProperty] private string _sort = "saving";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _onlyOpen;

    partial void OnSortChanged(string value) => FillGroups();
    partial void OnSearchChanged(string value) => FillGroups();
    partial void OnOnlyOpenChanged(bool value) => FillGroups();

    private Profile? Profile => _app.Profiles.Selected is { } s ? _app.Settings.FindProfile(s.Name) : _app.Settings.FindProfile(_app.Settings.SelectedProfile) ?? _app.Settings.Profiles.FirstOrDefault();

    public string ProfileText
    {
        get
        {
            if (Profile is not { } p) return "";
            var src = CustomSource.Trim();
            if (src.Length == 0) return L.T($"Profil {p.Name}: {p.InputDir} → {p.OutputDir}", $"Profile {p.Name}: {p.InputDir} → {p.OutputDir}");
            // Nach der Analyse gilt, womit sie gelesen hat (auch bei anders geschriebenem Pfad).
            if (_analysis is not null && _analysisProfile is { } used && src == _analysisSource && !_analysisOutside)
                return L.T($"Nur {src} (im Quellordner von {used.Name}, Abgleich mit {used.OutputDir})", $"Only {src} (inside the source folder of {used.Name}, compared with {used.OutputDir})");
            if (!Scanner.IsInside(src, p.InputDir)) p = _app.Settings.Profiles.FirstOrDefault(x => Scanner.IsInside(src, x.InputDir)) ?? p;
            return Scanner.IsInside(src, p.InputDir)
                ? L.T($"Nur {src} (im Quellordner von {p.Name}, Abgleich mit {p.OutputDir})", $"Only {src} (inside the source folder of {p.Name}, compared with {p.OutputDir})")
                : L.T($"Eigener Ordner {src}: liegt in keinem Profil, wird ohne Ziel gelesen; „kodieren“ übergibt an Konvertieren. Regeln von {p.Name}.",
                      $"Own folder {src}: not in any profile, read without a target; “encode” hands over to Convert. Rules of {p.Name}.");
        }
    }

    private bool CanAnalyze() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task AnalyzeAsync()
    {
        OnPropertyChanged(nameof(ProfileText));
        Message = "";
        var gen = _generation;
        var p = Profile?.Clone();
        if (p is null) { Message = L.T("Kein Profil vorhanden.", "No profile available."); return; }
        string? scanRoot = null;
        var outside = false;
        var src = CustomSource.Trim();
        if (src.Length > 0)
        {
            if (!await Io.DirExistsAsync(src, 8000)) { Message = L.T($"Ordner nicht erreichbar: {src}", $"Folder not reachable: {src}"); return; }
            // Der Quellordner des Profils selbst ist keine Teilanalyse (sonst fehlten Platzvorschau und Prognose).
            if (Scanner.IsInside(src, p.InputDir)) scanRoot = PathText.Same(src, p.InputDir) ? null : src;
            // Derselbe Ordner anders geschrieben (M:\Filme\Neu gegen \\nas\filme\Neu): in der Schreibweise des Profils lesen, sonst gälte er als fremder Ordner ohne Ziel.
            else if (await Io.RunAsync(() => Scanner.RelativeInside(src, p.InputDir), null, 15000) is { } rel)
                scanRoot = rel.Length == 0 ? null : Path.Combine(p.InputDir, rel);
            else if (await _app.Run.ProfileForAsync([src]) is { } owner && owner.Name != p.Name)
            {
                // Gehört zu einem anderen Profil: mit dessen Ziel lesen, sonst gälte Fertiges als offen und beim Löschen bliebe die Zielfassung liegen.
                p = owner.Clone();
                var inOwner = Scanner.IsInside(src, p.InputDir) ? Path.GetRelativePath(p.InputDir, src) : await Io.RunAsync(() => Scanner.RelativeInside(src, p.InputDir), null, 15000);
                if (inOwner is null) { Message = L.T($"Ordner nicht erreichbar: {src}", $"Folder not reachable: {src}"); return; }
                scanRoot = inOwner is "" or "." ? null : Path.Combine(p.InputDir, inOwner);
            }
            else
            {
                // Außerhalb des Profils: ohne Ziel lesen (kein Abgleich, keine Vermerke, keine Ablage verknüpfen).
                p.InputDir = src;
                p.OutputDir = "";
                outside = true;
            }
        }
        if (!await Io.DirExistsAsync(p.InputDir, 8000)) { Message = L.T($"Quellordner nicht erreichbar: {p.InputDir}", $"Source folder not reachable: {p.InputDir}"); return; }
        var tools = await _app.EnsureToolsAsync();
        if (tools is null) { Message = L.T("ffmpeg nicht gefunden.", "ffmpeg not found."); return; }
        await _app.LoadProbeCacheAsync();
        var cache = ProbeCache.Shared ?? new ProbeCache(_app.Store.ProbeCacheFile);
        ProbeCache.Shared ??= cache;

        if (gen != _generation || IsBusy) return;
        var cts = _cts = new CancellationTokenSource();
        IsBusy = true;
        ProgressIndeterminate = true;
        ProgressText = L.T("Durchsuche den Quellordner …", "Scanning the source folder …");
        var progress = new Progress<AnalyzeProgress>(pr =>
        {
            ProgressIndeterminate = pr.Total == 0;
            Progress = pr.Total > 0 ? pr.Done * 100d / pr.Total : 0;
            ProgressText = L.T($"Analysiere {pr.Done:N0} / {pr.Total:N0} …", $"Analysing {pr.Done:N0} / {pr.Total:N0} …") + (pr.Current.Length > 0 ? "  " + pr.Current : "");
        });
        try
        {
            var parallel = (scanRoot ?? p.InputDir).StartsWith(@"\\", StringComparison.Ordinal) ? 4 : 8;
            var analysis = await LibraryAnalyzer.AnalyzeAsync(p, tools, cache, progress, cts.Token, parallel, scanRoot);
            if (gen != _generation) return;
            _analysis = analysis;
            _analysisProfile = p;
            _analysisOutside = outside;
            _analysisSource = src;
            OnPropertyChanged(nameof(ProfileText));
            // Nur ein Unterordner analysiert: „Alles Offene kodieren“ darf dann nicht die ganze Bibliothek starten.
            _analysisPartial = scanRoot is not null && !string.Equals(Path.GetFullPath(scanRoot).TrimEnd('\\', '/'), Path.GetFullPath(p.InputDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            _plan = null;
            Show(_analysis);
            // Platzvorschau des Profils nur aus einer Analyse des ganzen Quellordners.
            if (scanRoot is not null || outside) return;
            _app.SaveSnapshot(AnalysisSnapshot.From(p.Name, p.OutputDir, analysis));
            _app.Run.CheckSpace();
            var outDir = p.OutputDir;
            var free = await Io.RunAsync(() => Native.FreeBytes(outDir), -1L);
            var verdict = SpaceForecast.Evaluate(AnalysisSnapshot.From(p.Name, p.OutputDir, analysis), free, Math.Max(0, p.MinFreeSpaceGb) * 1024L * 1024L * 1024L, []);
            if (verdict.Warn && gen == _generation) Message = verdict.Text;
        }
        catch (OperationCanceledException)
        {
            if (gen == _generation) Message = L.T("Analyse abgebrochen. Bereits gelesene Dateien sind gespeichert, der nächste Versuch geht schneller.", "Analysis cancelled. Files read so far are saved, the next attempt is faster.");
            await Task.Run(cache.Save);
        }
        catch (Exception ex)
        {
            if (gen == _generation) Message = ex.Message;
            await Task.Run(cache.Save);
        }
        finally
        {
            EndBusy();
        }
    }

    private void EndBusy()
    {
        IsBusy = false;
        ProgressText = "";
        _cts?.Dispose();
        _cts = null;
    }

    private bool CanCancel() => IsBusy && _cts is not null;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cts?.Cancel();

    private void OnProfileChanged()
    {
        OnPropertyChanged(nameof(ProfileText));
        if (App.ScreenshotFolder is not null) return;
        if (_app.Profiles.Selected is not { } selected) return;
        var key = KeyOf(selected);
        if (ReferenceEquals(selected, _shownProfile) && key == _shownKey) return;
        _shownProfile = selected;
        _shownKey = key;
        var had = _analysis is not null;
        _generation++;
        _cts?.Cancel();
        _analysis = null;
        _analysisProfile = null;
        _plan = null;
        HasResult = false;
        TotalText = DoneText = OpenText = SavingText = "–";
        TotalDetail = DoneDetail = OpenDetail = SavingDetail = Footer = "";
        DoneShare = OpenShare = SavingShare = double.NaN;
        CodecSlices.Clear();
        CodecLegend.Clear();
        ResolutionSlices.Clear();
        ResolutionLegend.Clear();
        Groups.Clear();
        Duplicates.Clear();
        Missing.Clear();
        DuplicatesHeader = L.T("Doppelte", "Duplicates");
        MissingHeader = L.T("Fehlende Folgen", "Missing episodes");
        DuplicatesSummary = MissingSummary = L.T("Erst analysieren.", "Analyse first.");
        Message = had ? L.T("Anderes Profil gewählt: die Analyse galt für das vorige Profil. Bitte neu analysieren.", "Another profile selected: the analysis was for the previous profile. Please analyse again.") : "";
        EncodeAllCommand.NotifyCanExecuteChanged();
        CheckDuplicatesCommand.NotifyCanExecuteChanged();
        DeleteDuplicatesCommand.NotifyCanExecuteChanged();
        _allProblems = [];
        FillProblems();
        if (_problemsLoaded && RefreshProblemsCommand.CanExecute(null)) _ = RefreshProblemsAsync();
    }

    private void Show(LibraryAnalysis a)
    {
        HasResult = true;
        var files = a.Files.Count;
        TotalText = Fmt.Size(a.SourceBytes);
        TotalDetail = L.T($"{files:N0} Dateien · {a.DurationSeconds / 3600:N0} Stunden · {a.Groups.Count:N0} Serien/Filme", $"{files:N0} files · {a.DurationSeconds / 3600:N0} hours · {a.Groups.Count:N0} series/movies");
        var done = a.Count(AnalysisState.Done);
        DoneText = Fmt.Size(a.SavedBytes);
        DoneDetail = L.T($"{done:N0} von {files:N0} Dateien fertig ({(files > 0 ? done * 100d / files : 0):N0} %)", $"{done:N0} of {files:N0} files done ({(files > 0 ? done * 100d / files : 0):N0} %)");
        var open = a.Count(AnalysisState.Open);
        OpenText = Fmt.Size(a.OpenBytes);
        var skip = a.Count(AnalysisState.Skip);
        OpenDetail = L.T($"{open:N0} Dateien offen · {skip:N0} werden übersprungen", $"{open:N0} files open · {skip:N0} will be skipped");
        SavingText = "~" + Fmt.Size(a.EstimatedSaving);
        SavingDetail = a.CalibrationSamples >= 5
            ? L.T($"geschätzt, gelernt aus {a.CalibrationSamples:N0} fertigen Dateien", $"estimated, learned from {a.CalibrationSamples:N0} finished files")
            : L.T("grob geschätzt (wird genauer, sobald Dateien fertig sind)", "rough estimate (gets better once files are finished)");

        var total = Math.Max(1, a.SourceBytes);
        DoneShare = files > 0 ? done * 100d / files : double.NaN;
        OpenShare = a.OpenBytes * 100d / total;
        SavingShare = a.OpenBytes > 0 ? Math.Min(100, a.EstimatedSaving * 100d / a.OpenBytes) : double.NaN;
        FillShares(a);

        var unreadable = a.Count(AnalysisState.Unreadable);
        var busy = a.Count(AnalysisState.InProgress);
        ShowDuplicatesAndMissing(a);
        Footer = L.T($"Analysiert in {Fmt.Time(a.Took.TotalSeconds)}, {a.FromCache:N0} aus dem Zwischenspeicher", $"Analysed in {Fmt.Time(a.Took.TotalSeconds)}, {a.FromCache:N0} from the cache")
                 + (busy > 0 ? L.T($" · {busy} gerade in Arbeit", $" · {busy} in progress") : "")
                 + (unreadable > 0 ? L.T($" · {unreadable} nicht lesbar", $" · {unreadable} not readable") : "")
                 + L.T(". Schätzung = typische HEVC-Datenrate für die Ausgabeauflösung plus Ton.", ". Estimate = typical HEVC bitrate for the output resolution plus audio.");
        FillGroups();
    }

    /// <summary>Codec- und Auflösungsverteilung als Ring mit Legende (je höchstens sechs Einträge, der Rest als „Andere“).</summary>
    private void FillShares(LibraryAnalysis a)
    {
        var total = Math.Max(1, a.SourceBytes);
        void Fill(ObservableCollection<ChartSlice> slices, ObservableCollection<LegendRow> legend, IEnumerable<(string Name, int Files, long Bytes)> rows, int colorOffset)
        {
            slices.Clear();
            legend.Clear();
            var list = rows.OrderByDescending(r => r.Bytes).ToList();
            if (list.Count > 6)
                list = [.. list.Take(5), (L.T("Andere", "Other"), list.Skip(5).Sum(r => r.Files), list.Skip(5).Sum(r => r.Bytes))];
            for (var i = 0; i < list.Count; i++)
            {
                var (name, n, bytes) = list[i];
                var share = Fmt.Percent(bytes / (double)total, 0);
                var tip = L.T($"{name}: {n:N0} Dateien · {Fmt.Size(bytes)} ({share} der Bibliothek)", $"{name}: {n:N0} files · {Fmt.Size(bytes)} ({share} of the library)");
                slices.Add(new ChartSlice(name, bytes, i + colorOffset, tip));
                legend.Add(new LegendRow(name, Fmt.Size(bytes), share, Tones.SeriesAt(i + colorOffset), tip));
            }
        }
        Fill(CodecSlices, CodecLegend, a.CodecShare.Select(c => (c.Codec, c.Files, c.Bytes)), 0);
        Fill(ResolutionSlices, ResolutionLegend, a.ResolutionShare.Select(r => (r.Name, r.Files, r.Bytes)), 1);
        CodecCenter = a.CodecShare.Count.ToString("N0", Fmt.De);
        ResolutionCenter = a.ResolutionShare.Count.ToString("N0", Fmt.De);
    }

    private static string FilesText(int n) => n == 1 ? L.T("1 Datei", "1 file") : L.T($"{n:N0} Dateien", $"{n:N0} files");

    // Textfarben des aktuellen Designs (im hellen Design dunklere Töne, siehe ThemeColors).
    private static (string Text, Brush Color) DecisionText(DuplicateDecision? d) => d switch
    {
        null => ("", SecondaryText),
        { WillDelete: true } => (L.T("Wird gelöscht: ", "Will be deleted: ") + d.Why, Palette.TextErr),
        { IsKept: true } => (L.T("Wird behalten: ", "Will be kept: ") + d.Reason, Palette.TextOk),
        { Gone: true } => (L.T("Die Datei gibt es nicht mehr.", "The file no longer exists."), SecondaryText),
        _ => (L.T("Bleibt: ", "Stays: ") + d.Reason, Palette.TextWarn),
    };

    private static Brush SecondaryText => Controls.ThemeBrushes.TextSecondary;

    private void ShowDuplicatesAndMissing(LibraryAnalysis a)
    {
        var decisions = new Dictionary<(string, string, string), DuplicateDecision>();
        foreach (var d in _plan ?? [])
            if (d.Set is not null) decisions[(d.Set.Group, d.Set.Label, d.File)] = d;
        Duplicates.Clear();
        foreach (var d in a.Duplicates)
        {
            var title = d.Group == d.Label ? d.Label : $"{d.Group} · {d.Label}";
            var folders = d.Files.Select(f => Path.GetDirectoryName(f.Path) ?? "").Distinct(StringComparer.OrdinalIgnoreCase).Count();
            Duplicates.Add(new DuplicateRow(title,
                L.T($"{d.Files.Count} Fassungen · {Fmt.Size(d.Bytes)}", $"{d.Files.Count} versions · {Fmt.Size(d.Bytes)}"),
                folders > 1 ? L.T("Liegt in mehreren Ordnern. Verglichen und gelöscht wird nur innerhalb eines Ordners.", "Spread over several folders. Files are only compared and deleted within one folder.") : "",
                d.Files.Select(f =>
                {
                    var (text, color) = DecisionText(decisions.GetValueOrDefault((d.Group, d.Label, f.Path)));
                    var folder = Path.GetDirectoryName(f.Relative) ?? "";
                    return new DuplicateFileRow(Path.GetFileName(f.Path),
                        L.T("Ordner: ", "Folder: ") + (folder.Length > 0 ? folder : L.T("(direkt im Quellordner)", "(directly in the source folder)")),
                        Fmt.Size(f.SourceBytes),
                        $"{f.Codec} · {f.ResolutionText}" + (f.DurationSeconds > 0 ? " · " + Fmt.Time(f.DurationSeconds) : "") + (f.State == AnalysisState.Done ? L.T(" · komprimiert", " · compressed") : "")
                        + (f.Reason.Length > 0 && f.State == AnalysisState.Skip ? " · " + f.Reason : ""), f.Path, text, color);
                }).ToList()));
        }
        DuplicatesHeader = L.T($"Doppelte ({a.Duplicates.Count})", $"Duplicates ({a.Duplicates.Count})");
        DuplicatesSummary = DuplicatesText(a);
        CheckDuplicatesCommand.NotifyCanExecuteChanged();
        DeleteDuplicatesCommand.NotifyCanExecuteChanged();

        Missing.Clear();
        foreach (var m in a.Missing)
            Missing.Add(new MissingRow(m.Group, L.T($"Staffel {m.Season}", $"Season {m.Season}"),
                L.T($"{m.Have} von {m.Max}", $"{m.Have} of {m.Max}"), m.MissingText));
        var count = a.Missing.Sum(m => m.Missing.Count);
        MissingHeader = L.T($"Fehlende Folgen ({count})", $"Missing episodes ({count})");
        MissingSummary = a.Missing.Count == 0
            ? L.T("Keine Lücken gefunden.", "No gaps found.")
            : L.T($"{(count == 1 ? "1 Folge fehlt" : $"{count} Folgen fehlen")} in {(a.Missing.Count == 1 ? "1 Staffel" : $"{a.Missing.Count} Staffeln")} (zwischen Folge 1 und der höchsten vorhandenen). Specials und Staffeln mit sehr vielen Lücken werden nicht gezählt.",
                  $"{(count == 1 ? "1 episode is" : $"{count} episodes are")} missing in {(a.Missing.Count == 1 ? "1 season" : $"{a.Missing.Count} seasons")} (between episode 1 and the highest one present). Specials and seasons with very many gaps are not counted.");
    }

    private bool CanRefreshProblems() => !ProblemsBusy;

    [RelayCommand(CanExecute = nameof(CanRefreshProblems))]
    public async Task RefreshProblemsAsync()
    {
        var p = Profile?.Clone();
        if (p is null) return;
        _problemsLoaded = true;
        var gen = _generation;
        ProblemsBusy = true;
        try
        {
            var items = await Task.Run(() => ProblemFinder.Find(p, StatsLog.ReadAll([p.OutputDir])));
            // Profil gewechselt: nicht füllen, aber auch nicht aussteigen, sonst entfiele das Neuladen unten.
            if (gen == _generation)
            {
                _allProblems = items.Select(ToRow).ToList();
                FillProblems();
            }
        }
        catch (Exception ex)
        {
            if (gen == _generation) ProblemsSummary = ex.Message;
        }
        finally
        {
            ProblemsBusy = false;
        }
        if (gen != _generation) await RefreshProblemsAsync();
    }

    private static string When(DateTime? t) => t?.ToString(L.German ? "dd.MM.yy HH:mm" : "g", L.Culture) ?? "";

    private static ProblemRow ToRow(ProblemItem i) => i.Kind switch
    {
        ProblemKind.SkipList => new ProblemRow(i, L.T("AUSNAHME", "SKIP LIST"), ThemeColors.Warn, When(i.Time), true, i.SourcePath is not null),
        ProblemKind.Error => new ProblemRow(i, L.T("FEHLER", "ERROR"), ThemeColors.Err, When(i.Time), i.MarkFile is not null, i.SourcePath is not null),
        ProblemKind.Quality => new ProblemRow(i, L.T("QUALITÄT", "QUALITY"), ThemeColors.Purple, When(i.Time), false, false),
        _ => new ProblemRow(i, L.T("DEFEKT", "DAMAGED"), ThemeColors.Neutral, When(i.Time), false, i.SourcePath is not null),
    };

    private void FillProblems()
    {
        Problems.Clear();
        foreach (var r in _allProblems.Where(r => ProblemFilter == "all" || r.Item.Kind.ToString() == ProblemFilter)) Problems.Add(r);
        ProblemsHeader = L.T($"Probleme ({_allProblems.Count})", $"Problems ({_allProblems.Count})");
        // Leer nur wegen des Filters: nicht „Keine Probleme“ melden, die übrigen Arten stehen in der Zeile darunter.
        ProblemsEmptyTitle = _allProblems.Count == 0 ? L.T("Keine Probleme", "No problems") : L.T("Keine Einträge für diesen Filter", "No entries for this filter");
        int C(ProblemKind k) => _allProblems.Count(r => r.Item.Kind == k);
        ProblemsSummary = _allProblems.Count == 0
            ? L.T("Keine Probleme. Ausnahmeliste, Fehler, Qualitäts-Ausreißer und aussortierte Dateien würden hier stehen.", "No problems. Skip list, errors, quality outliers and files moved aside would show up here.")
            : L.T($"{C(ProblemKind.SkipList)} auf der Ausnahmeliste · {C(ProblemKind.Error)} Fehler · {C(ProblemKind.Quality)} Qualität auffällig · {C(ProblemKind.Broken)} beschädigt aussortiert",
                  $"{C(ProblemKind.SkipList)} on the skip list · {C(ProblemKind.Error)} errors · {C(ProblemKind.Quality)} quality flagged · {C(ProblemKind.Broken)} moved aside as damaged");
    }

    [RelayCommand]
    private async Task ResetProblemAsync(ProblemRow? row)
    {
        if (row is not null && await ResetRowAsync(row) == false) Message = NotResetText(1);
    }

    // true: entfernt, false: gescheitert, null: zu langsam (läuft im Hintergrund weiter, gemeldet).
    private async Task<bool?> ResetRowAsync(ProblemRow row)
    {
        var work = Task.Run(() => ProblemFinder.Reset(row.Item));
        if (await Task.WhenAny(work, Task.Delay(10000)) != work) { SlowReset(work); return null; }
        bool ok;
        try { ok = await work; } catch { ok = false; }
        if (!ok) return false;
        _allProblems.Remove(row);
        FillProblems();
        return true;
    }

    // Zeitüberschreitung: das Entfernen läuft im Hintergrund weiter; melden und erst danach neu laden, sonst stünden die Einträge wieder da.
    private async void SlowReset(Task work)
    {
        Message = L.T("Das NAS antwortet langsam: das Entfernen läuft noch. Danach wird die Problemliste neu geladen.",
                      "The NAS is slow to respond: removal is still running. The problems list is reloaded afterwards.");
        try { await work; } catch { }
        try { if (RefreshProblemsCommand.CanExecute(null)) await RefreshProblemsAsync(); } catch { }
    }

    [RelayCommand]
    private async Task ResetAllSkipListAsync()
    {
        var rows = _allProblems.Where(r => r.Item.Kind == ProblemKind.SkipList && (ProblemFilter == "all" || ProblemFilter == nameof(ProblemKind.SkipList))).ToList();
        if (rows.Count == 0) return;
        var ok = Dialog.Ask(L.T($"{rows.Count} Einträge von der Ausnahmeliste nehmen? Der nächste Lauf versucht diese Dateien erneut. Sinnvoll nach einer Änderung von Qualität oder Grenze.",
                $"Remove {rows.Count} entries from the skip list? The next run tries these files again. Useful after changing quality or limit."));
        if (!ok) return;
        var work = Task.Run(() => rows.Where(r => ProblemFinder.Reset(r.Item)).ToList());
        if (await Task.WhenAny(work, Task.Delay(120000)) != work) { SlowReset(work); return; }
        List<ProblemRow> done;
        try { done = await work; } catch { done = []; }
        foreach (var r in done) _allProblems.Remove(r);
        FillProblems();
        if (done.Count < rows.Count) Message = NotResetText(rows.Count - done.Count);
    }

    private static string NotResetText(int count) => L.T($"{count} Einträge ließen sich nicht entfernen (schreibgeschützt oder kein Zugriff).", $"{count} entries could not be removed (read-only or no access).");

    [RelayCommand]
    private async Task EncodeProblemAsync(ProblemRow? row)
    {
        if (row?.Item.SourcePath is not { } src) return;
        if (row.Item.Kind == ProblemKind.SkipList)
        {
            // Ließ sich der Vermerk nicht entfernen (NAS kurz weg), übersprünge der Lauf die Datei gleich wieder.
            var removed = await ResetRowAsync(row);
            if (removed is null) return; // zu langsam: SlowReset hat es gemeldet
            if (removed == false)
            {
                Message = L.T("Der Eintrag auf der Ausnahmeliste ließ sich nicht entfernen (Netzwerk?). Bitte gleich noch einmal versuchen.",
                              "The skip list entry could not be removed (network?). Please try again in a moment.");
                return;
            }
        }
        var run = _app.Run.StartSelectionAsync([src]);
        NavigateToDashboard?.Invoke();
        await run;
    }

    [RelayCommand]
    private void OpenProblem(ProblemRow? row)
    {
        if (row is null) return;
        var path = row.Item.SourcePath ?? row.Item.MarkFile;
        if (path is not null) ShowInExplorer(path);
    }

    [RelayCommand]
    private void OpenDuplicate(DuplicateFileRow? row)
    {
        if (row is not null) ShowInExplorer(row.Path);
    }

    private static void ShowInExplorer(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", Io.DirExistsQuick(path, 800) ? $"\"{path}\"" : $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch
        {
        }
    }

    private void FillGroups()
    {
        Groups.Clear();
        if (_analysis is null) return;
        IEnumerable<GroupSummary> g = _analysis.Groups;
        if (Search.Trim().Length > 0) g = g.Where(x => x.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));
        if (OnlyOpen) g = g.Where(x => x.Open > 0);
        g = Sort switch
        {
            "rate" => g.OrderByDescending(x => x.AvgMbit),
            "size" => g.OrderByDescending(x => x.SourceBytes),
            "open" => g.OrderByDescending(x => x.Open).ThenByDescending(x => x.OpenBytes),
            "name" => g.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => g.OrderByDescending(x => x.EstimatedSaving).ThenByDescending(x => x.OpenBytes),
        };
        var list = g.ToList();
        var max = list.Count == 0 ? 0 : list.Max(x => x.EstimatedSaving);
        foreach (var x in list) Groups.Add(new GroupRow(x, max));
    }

    [RelayCommand]
    private async Task EncodeGroupAsync(GroupRow? row)
    {
        if (row is null) return;
        if (_analysisOutside && _analysis is { } analysis)
        {
            // Wie „Alles Offene kodieren“: außerhalb jedes Profils geht kein Bibliothekslauf, die offenen Dateien gehen an Konvertieren.
            var path = row.Data.SourcePath;
            var open = analysis.Files.Where(f => f.State == AnalysisState.Open && (PathText.Same(f.Path, path) || Scanner.IsInside(f.Path, path)))
                .OrderByDescending(f => f.EstimatedSaving).Select(f => f.Path).ToList();
            if (open.Count == 0) { Message = L.T("Nichts offen.", "Nothing open."); return; }
            var adding = _app.Convert.AddSourcesAsync(open);
            NavigateToConvert?.Invoke();
            await adding;
            return;
        }
        var run = _app.Run.StartSelectionAsync([row.Data.SourcePath], prefer: _analysisProfile?.Name);
        NavigateToDashboard?.Invoke();
        await run;
    }

    private bool CanEncodeAll() => !IsBusy && _analysis is not null;

    private string DuplicatesText(LibraryAnalysis a)
    {
        var n = a.Duplicates.Count;
        if (n == 0) return L.T("Keine doppelten Folgen oder Filme gefunden.", "No duplicate episodes or movies found.");
        var found = n == 1
            ? L.T("1 Folge bzw. Film liegt mehrfach vor.", "1 episode or movie exists more than once.")
            : L.T($"{n:N0} Folgen bzw. Filme liegen mehrfach vor.", $"{n:N0} episodes or movies exist more than once.");
        if (_plan is null)
            return found + " " + L.T(
                "Schritt 1 „Prüfen“ vergleicht die Dateien, die im selben Ordner liegen (Laufzeit, Auflösung, Ton, Sprachen und das Bild selbst), und schreibt zu jeder Datei, was mit ihr passieren würde. Dabei wird nichts gelöscht. Schritt 2 „Löschen …“ löscht nach einer Rückfrage nur, was überflüssig ist: einen kurzen Ausschnitt (Sample) neben dem Original, eine unvollständige Kopie oder die größere von zwei gleichwertigen Fassungen.",
                "Step 1 “Check” compares the files that are in the same folder (duration, resolution, audio, languages and the picture itself) and notes for every file what would happen to it. Nothing is deleted yet. Step 2 “Delete …” deletes, after asking, only what is superfluous: a short excerpt (sample) next to its original, an incomplete copy or the larger of two equivalent versions.");
        var del = PlannedDeletes();
        return del.Count == 0
            ? found + " " + L.T("Geprüft: nichts zu löschen. Bei jeder Datei steht, warum sie bleibt.", "Checked: nothing to delete. Every file shows why it stays.")
            : found + " " + L.T(
                $"Geprüft: {FilesText(del.Count)} ({Fmt.Size(del.Sum(d => d.Bytes))}) {(del.Count == 1 ? "ist" : "sind")} überflüssig, alle anderen bleiben. Bei jeder Datei steht, was mit ihr passiert und warum. Gelöscht ist noch nichts: dafür Schritt 2 „Löschen …“.",
                $"Checked: {FilesText(del.Count)} ({Fmt.Size(del.Sum(d => d.Bytes))}) {(del.Count == 1 ? "is" : "are")} superfluous, all others stay. Every file shows what happens to it and why. Nothing has been deleted yet: that is step 2 “Delete …”.");
    }

    private List<DuplicateDecision> PlannedDeletes() => (_plan ?? []).Where(d => d.WillDelete).DistinctBy(d => d.File, StringComparer.OrdinalIgnoreCase).ToList();

    private bool CanCheckDuplicates() => !IsBusy && _analysis is { Duplicates.Count: > 0 };

    private bool CanDeleteDuplicates() => !IsBusy && _analysis is not null && (_plan?.Any(d => d.WillDelete) ?? false);

    [RelayCommand(CanExecute = nameof(CanCheckDuplicates))]
    private async Task CheckDuplicatesAsync()
    {
        if (_analysis is not { } a || _analysisProfile is not { } p) return;
        Message = "";
        if (_app.Run.IsBusy) { Message = L.T("Bitte erst nach dem laufenden Lauf bereinigen.", "Please clean up after the running job has finished."); return; }
        var tools = await _app.EnsureToolsAsync();
        if (tools is null) { Message = L.T("ffmpeg nicht gefunden.", "ffmpeg not found."); return; }
        if (IsBusy || !ReferenceEquals(a, _analysis)) return;
        var gen = _generation;
        var cts = _cts = new CancellationTokenSource();
        IsBusy = true;
        ProgressIndeterminate = false;
        Progress = 0;
        ProgressText = L.T("Prüfe die doppelten Dateien …", "Checking the duplicate files …");
        var progress = new Progress<AnalyzeProgress>(pr =>
        {
            if (!ReferenceEquals(_cts, cts) || pr.Current.Length == 0) return;
            Progress = pr.Total > 0 ? pr.Done * 100d / pr.Total : 0;
            ProgressText = L.T($"Prüfe Gruppe {pr.Done + 1:N0} von {pr.Total:N0}: {pr.Current}", $"Checking group {pr.Done + 1:N0} of {pr.Total:N0}: {pr.Current}");
        });
        try
        {
            var sets = a.Duplicates.ToList();
            var fresh = TimeSpan.FromMinutes(Math.Max(0, p.SkipNewerThanMinutes));
            var plan = await Task.Run(() => DuplicateCleaner.PlanAsync(sets, tools, cts.Token, p.InputDir, p.OutputDir, progress, fresh));
            if (gen != _generation) return;
            _plan = plan;
            ShowDuplicatesAndMissing(a);
        }
        catch (OperationCanceledException)
        {
            if (gen == _generation) Message = L.T("Prüfung abgebrochen. Es wurde nichts gelöscht.", "Check cancelled. Nothing was deleted.");
        }
        catch (Exception ex)
        {
            if (gen == _generation) Message = ex.Message;
        }
        finally
        {
            EndBusy();
        }
    }

    // Ein geplanter Lauf wartet so lange: er kodierte sonst Dateien, die gerade gelöscht werden.
    public bool IsDeletingDuplicates { get; private set; }
    private Task? _deleteWork;

    public void WaitForDelete(TimeSpan wait)
    {
        try { _deleteWork?.Wait(wait); } catch { }
    }

    [RelayCommand(CanExecute = nameof(CanDeleteDuplicates))]
    private async Task DeleteDuplicatesAsync()
    {
        if (_analysis is not { } a || _analysisProfile is not { } p || _plan is not { } plan) return;
        Message = "";
        var del = PlannedDeletes();
        if (del.Count == 0) return;
        const string runBusy = "Bitte erst nach dem laufenden Lauf bereinigen.";
        if (_app.Run.IsBusy) { Message = L.T(runBusy, "Please clean up after the running job has finished."); return; }

        var bytes = del.Sum(d => d.Bytes);
        var folders = del.GroupBy(d => Path.GetDirectoryName(Path.GetRelativePath(a.InputDir, d.File)) ?? "", StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        var folderLines = string.Join("\n", folders.Take(8).Select(g => $"– {(g.Key.Length > 0 ? g.Key : L.T("(direkt im Quellordner)", "(directly in the source folder)"))}: {FilesText(g.Count())}"))
            + (folders.Count == 9 ? "\n" + L.T("… und 1 weiterer Ordner", "… and 1 more folder")
                : folders.Count > 9 ? "\n" + L.T($"… und {folders.Count - 8:N0} weitere Ordner", $"… and {folders.Count - 8:N0} more folders") : "");
        var withTarget = !string.IsNullOrWhiteSpace(p.OutputDir);
        var ok = Dialog.Ask(L.T($"{FilesText(del.Count)} endgültig löschen ({Fmt.Size(bytes)})?\n\n"
                + "Das lässt sich nicht rückgängig machen: die Dateien kommen nicht in den Papierkorb.\n\n"
                + "Gelöscht wird nur, was die Prüfung als überflüssig erkannt hat: ein kurzer Ausschnitt (Sample) neben dem Original, eine unvollständige Kopie oder die größere von zwei gleichwertigen Fassungen. Jede betroffene Datei steht mit Ordner und Grund in der Liste („Wird gelöscht: …“).\n\n"
                + "Betroffene Ordner:\n" + folderLines
                + (withTarget ? "\n\nHat eine gelöschte Datei schon eine komprimierte Fassung im Zielordner, wird diese mitgelöscht. Die behaltene Datei und ihre komprimierte Fassung bleiben unberührt. Hat sie noch keine, entsteht sie erst beim nächsten Lauf, außer das Profil überspringt sie." : ""),
                $"Delete {FilesText(del.Count)} permanently ({Fmt.Size(bytes)})?\n\n"
                + "This cannot be undone: the files do not go to the recycle bin.\n\n"
                + "Only what the check found superfluous is deleted: a short excerpt (sample) next to its original, an incomplete copy or the larger of two equivalent versions. Every affected file is shown with its folder and the reason in the list (“Will be deleted: …”).\n\n"
                + "Affected folders:\n" + folderLines
                + (withTarget ? "\n\nIf a deleted file already has a compressed version in the target folder, that one is deleted too. The kept file and its compressed version stay untouched. If it has none yet, the next run creates it, unless the profile skips the file." : "")), DialogKind.Warning, defaultNo: true, yes: L.T("Löschen", "Delete"), no: L.T("Abbrechen", "Cancel"));
        if (!ok) return;
        if (_app.Run.IsBusy) { Message = L.T(runBusy, "Please clean up after the running job has finished."); return; }
        if (_app.Rename.IsExecuting) { Message = L.T("Gerade wird umbenannt. Bitte danach bereinigen.", "Renaming is in progress. Please clean up afterwards."); return; }
        if (IsBusy || !ReferenceEquals(a, _analysis) || !ReferenceEquals(plan, _plan)) return;

        var gen = _generation;
        IsBusy = true;
        IsDeletingDuplicates = true;
        ProgressIndeterminate = true;
        ProgressText = L.T($"Lösche {FilesText(del.Count)} …", $"Deleting {FilesText(del.Count)} …");
        try
        {
            // Protokoll im selben Task: beim Abmelden wartet die App nur auf diesen, nicht auf die Fortsetzung im UI-Thread.
            var work = Task.Run(() =>
            {
                var r = DuplicateCleaner.Execute(del, p.InputDir, p.OutputDir, p.Extensions);
                foreach (var d in r.Deleted) _app.WriteLog($"Doppelte: geloescht {d.File} ({Fmt.Size(d.Bytes)}; {d.Why}); behalten {d.Keep}");
                foreach (var o in r.Outputs) _app.WriteLog($"Doppelte: komprimierte Fassung geloescht {o}");
                foreach (var o in r.Sidecars) _app.WriteLog($"Doppelte: Beidatei im Zielordner geloescht {o}");
                foreach (var e in r.Errors) _app.WriteLog("Doppelte: NICHT geloescht " + e);
                return r;
            });
            _deleteWork = work;
            var res = await work;
            var text = (res.Deleted.Count == 0
                           ? L.T("Nichts gelöscht.", "Nothing deleted.")
                           : L.T($"{FilesText(res.Deleted.Count)} gelöscht, {Fmt.Size(res.Bytes)} frei.", $"{FilesText(res.Deleted.Count)} deleted, {Fmt.Size(res.Bytes)} freed."))
                       + (res.Outputs.Count > 0 ? " " + L.T($"Im Zielordner mitgelöscht: {FilesText(res.Outputs.Count + res.Sidecars.Count)}.", $"Also deleted in the target folder: {FilesText(res.Outputs.Count + res.Sidecars.Count)}.") : "")
                       + (res.Errors.Count > 0 ? " " + L.T("Nicht gelöscht: ", "Not deleted: ") + string.Join(" | ", res.Errors.Take(3)) + (res.Errors.Count > 3 ? " …" : "") : "")
                       + (res.Deleted.Count > 0 ? " " + L.T("Für genaue Zahlen in der Übersicht neu analysieren.", "Analyse again for exact numbers in the overview.") : "");
            if (gen != _generation) { Message = text; return; }
            var gone = new HashSet<string>(res.Deleted.Select(d => d.File), StringComparer.OrdinalIgnoreCase);
            var failed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (d, why) in res.Failed) failed[d.File] = why;
            _plan = plan.Where(d => !gone.Contains(d.File))
                .Select(d => d.WillDelete && failed.TryGetValue(d.File, out var why) ? d with { Reason = why } : d).ToList();
            _analysis = DuplicateCleaner.WithoutDeleted(a, res.Deleted);
            Show(_analysis);
            // Die Platzwarnung rechnete Gelöschtes sonst bis zur nächsten Analyse als offen.
            if (!_analysisPartial && !_analysisOutside && res.Deleted.Count > 0 && _app.Snapshots.TryGetValue(p.Name, out var old))
            {
                var snap = AnalysisSnapshot.From(p.Name, p.OutputDir, _analysis);
                snap.CreatedUtc = old.CreatedUtc;
                _app.SaveSnapshot(snap);
                _app.Run.CheckSpace();
            }
            Message = text;
        }
        catch (Exception ex)
        {
            Message = ex.Message;
        }
        finally
        {
            IsDeletingDuplicates = false;
            EndBusy();
        }
    }

    [RelayCommand(CanExecute = nameof(CanEncodeAll))]
    private async Task EncodeAllAsync()
    {
        if (_analysis is null) return;
        var sources = _analysis.Groups.Where(g => g.Open > 0).OrderByDescending(g => g.EstimatedSaving).Select(g => g.SourcePath).ToList();
        if (sources.Count == 0) { Message = L.T("Nichts offen.", "Nothing open."); return; }
        if (_analysisOutside)
        {
            // Liegt in keinem Profil: kein Bibliothekslauf möglich, also über Konvertieren (eigenes Ziel wählbar).
            var adding = _app.Convert.AddSourcesAsync(_analysis.Files.Where(f => f.State == AnalysisState.Open).OrderByDescending(f => f.EstimatedSaving).Select(f => f.Path));
            NavigateToConvert?.Invoke();
            await adding;
            return;
        }
        var run = _app.Run.StartSelectionAsync(sources, fullRun: !_analysisPartial, prefer: _analysisProfile?.Name);
        NavigateToDashboard?.Invoke();
        await run;
    }

    [RelayCommand]
    private void OpenGroupFolder(GroupRow? row)
    {
        if (row is not null) ShowInExplorer(row.Data.SourcePath);
    }

    public void FillDemo()
    {
        var rnd = new Random(7);
        var files = new List<AnalyzedFile>();
        void Add(string group, int n, string codec, int height, double mbit, int doneN, double ratio)
        {
            for (var i = 0; i < n; i++)
            {
                var dur = 2700 + rnd.Next(-300, 600);
                var bytes = (long)(mbit * 1e6 / 8 * dur * (0.85 + rnd.NextDouble() * 0.3));
                var done = i < doneN;
                files.Add(new AnalyzedFile(DemoText.T($@"\\NAS\Serien\{group}\Staffel 1\x{i}.mkv"), DemoText.T($@"{group}\Staffel 1\x{i}.mkv"), group, bytes, dur, codec, height,
                    done ? AnalysisState.Done : codec == "HEVC" && i % 3 != 0 ? AnalysisState.Skip : AnalysisState.Open,
                    done ? (long)(bytes * ratio) : 0, (long)(bytes * ratio), ""));
            }
        }
        Add(DemoText.T("Serie A"), 62, "H.264", 1080, 11.5, 14, 0.27);
        Add(DemoText.T("Serie B"), 73, "H.264", 1080, 9.8, 0, 0.31);
        Add(DemoText.T("Serie C"), 10, "HEVC", 2160, 14.2, 2, 0.24);
        Add(DemoText.T("Serie D"), 121, "H.264", 720, 4.1, 40, 0.42);
        Add(DemoText.T("Serie E"), 188, "H.264", 720, 2.9, 0, 0.55);
        Add(DemoText.T("Serie F"), 46, "MPEG-2", 576, 6.2, 0, 0.21);
        Add(DemoText.T("Serie G"), 26, "HEVC", 2160, 9.3, 0, 0.45);
        Add(DemoText.T("Serie H"), 92, "H.264", 1080, 7.4, 92, 0.38);

        const long gb = 1024L * 1024 * 1024;
        AnalyzedFile Twin(string rel, double sizeGb, double seconds, string codec, int height) =>
            new(DemoText.T(@"\\NAS\Serien\") + rel, rel, rel.Split('\\')[0], (long)(sizeGb * gb), seconds, codec, height, AnalysisState.Skip, 0, 0, "");
        DuplicateSet serieD = new(DemoText.T("Serie D"), "S02E07",
        [
            Twin(DemoText.T(@"Serie D\Staffel 2\Serie D - S02E07 - Neuer Anfang.mkv"), 1.31, 2601, "HEVC", 1080),
            Twin(DemoText.T(@"Serie D\Staffel 2\Serie.D.S02E07.German.DL.1080p.BluRay.x264.mkv"), 4.62, 2601, "H.264", 1080),
        ]);
        DuplicateSet filmF = new("Film F (1995)", "Film F (1995)",
        [
            Twin(@"Film F (1995)\Film F (1995).mkv", 6.12, 10221, "HEVC", 1080),
            Twin(@"Film F (1995)\Film.F.1995.German.DL.1080p.BluRay.x264.mkv", 17.84, 10221, "H.264", 1080),
        ]);
        DuplicateSet serieE = new(DemoText.T("Serie E"), "S02E13",
        [
            Twin(DemoText.T(@"Serie E\Staffel 2\Serie.E.S02E13.German.1080p.WEB.h264.mkv"), 1.92, 1301, "H.264", 1080),
            Twin(DemoText.T(@"Serie E\Staffel 2\Serie.E.S02E13.German.720p.HDTV.x264.mkv"), 0.74, 1301, "H.264", 720),
        ]);
        var smallest = L.T("die kleinste vollständige Fassung", "the smallest complete version");
        var larger = L.T("größer, sonst gleichwertig (Laufzeit, Auflösung, Ton, Sprachen, Untertitel und Bild verglichen)", "larger, otherwise equivalent (duration, resolution, audio, languages, subtitles and picture compared)");
        DuplicateDecision Kept(DuplicateSet set, int i) => new(set.Files[i].Path, set.Files[i].Path, set.Files[i].SourceBytes, smallest) { IsKept = true, Set = set };
        DuplicateDecision Gone(DuplicateSet set, int i, int keep) => new(set.Files[i].Path, set.Files[keep].Path, set.Files[i].SourceBytes, null) { Why = larger, Set = set };
        _plan =
        [
            Kept(serieD, 0), Gone(serieD, 1, 0), Kept(filmF, 0), Gone(filmF, 1, 0), Kept(serieE, 1),
            new(serieE.Files[0].Path, serieE.Files[1].Path, serieE.Files[0].SourceBytes, L.T("andere Auflösung (1920x1080 statt 1280x720): zwei Fassungen", "different resolution (1920x1080 instead of 1280x720): two versions")) { Set = serieE },
        ];
        _analysis = new LibraryAnalysis
        {
            InputDir = DemoText.T(@"\\NAS\Serien"),
            Files = files,
            Groups = LibraryAnalyzer.Summarize(DemoText.T(@"\\NAS\Serien"), files),
            Calibration = 0.92,
            CalibrationSamples = 148,
            Took = TimeSpan.FromSeconds(41),
            FromCache = 512,
            Duplicates = [filmF, serieD, serieE],
            Missing = [new(DemoText.T("Serie F"), 3, 8, 10, [7, 8]), new(DemoText.T("Serie E"), 2, 20, 22, [13])],
        };
        Show(_analysis);
        _allProblems =
        [
            ToRow(new ProblemItem(ProblemKind.Error, DemoText.T(@"Serie D\Staffel 1\Serie.D.S01E04.German.DL.720p.mkv"), L.T("Prüfung: Datei ist beschädigt (Fehler beim Dekodieren).", "Check: file is damaged (decoding errors)."), DateTime.Now.AddHours(-3), "x", null, "PC-2")),
            ToRow(new ProblemItem(ProblemKind.Quality, DemoText.T(@"Serie G\Staffel 1\Serie.G.S01E03.mkv"), "SSIM 0,941", DateTime.Now.AddDays(-1), null, null, "PC-1")),
            ToRow(new ProblemItem(ProblemKind.SkipList, DemoText.T(@"Serie E\Staffel 2\Serie.E.S02E03.mkv"), L.T("Früh abgebrochen: wäre nicht klein genug geworden", "Aborted early: would not have become small enough"), DateTime.Now.AddDays(-2), "x", "x", "PC-1")),
            ToRow(new ProblemItem(ProblemKind.SkipList, DemoText.T(@"Serie E\Staffel 2\Serie.E.S02E04.mkv"), L.T("Neue Datei war nicht kleiner als die Quelle", "New file was not smaller than the source"), DateTime.Now.AddDays(-2), "x", "x", "PC-2")),
        ];
        FillProblems();
    }
}
