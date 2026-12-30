using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Rename;
using FilmKonverter.Core.Util;
using Microsoft.Win32;

namespace FilmKonverter.App.ViewModels;

public sealed partial class RenameRow : ObservableObject
{
    private readonly RenameViewModel _owner;
    private bool _syncing;

    public RenameRow(RenameItem item, RenameViewModel owner)
    {
        Item = item;
        _owner = owner;
        _selected = item.Selected;
        _newName = item.NewName;
    }

    public RenameItem Item { get; }
    public string OldPath => Item.RelativeSource;
    public string Extension => Path.GetExtension(Item.Source);
    public RenameStatus Status => Item.Status;
    public string Notes => string.Join(" · ", Item.Notes);
    public bool CanSelect => Item.CanRename;

    [ObservableProperty] private bool _selected;
    [ObservableProperty] private string _newName;

    // Zaehlen Eingaben des Benutzers mit: Hintergrund-Pruefungen uebernehmen ihr Ergebnis nur in Zeilen, die seitdem nicht bearbeitet wurden.
    public int NameVersion { get; private set; }
    public int SelectVersion { get; private set; }

    public void Touch() => NameVersion++;

    public void TouchSelection(bool off = false)
    {
        SelectVersion++;
        KeepOff = off;
    }

    /// <summary>Mit „Keine“ abgewählt: ein Konflikt, der sich löst, wählt die Zeile nicht wieder aus.</summary>
    public bool KeepOff { get; private set; }

    partial void OnSelectedChanged(bool value)
    {
        if (_syncing) return;
        TouchSelection(!value);
        Item.Selected = value && Item.CanRename;
        _owner.RowChanged();
    }

    partial void OnNewNameChanged(string value)
    {
        if (_syncing) return;
        NameVersion++;
        var clean = RenamePlanner.Sanitize(RenamePlanner.Shorten(value ?? ""));
        if (clean.Length == 0) clean = Item.OldName;
        Item.NewName = clean;
        Item.Edited = true;
        _owner.Revalidate(this);
    }

    // Ergebnis einer Hintergrund-Pruefung (auf 'copy', begonnen bei nameVersion/selectVersion) uebernehmen; false: die Zeile wurde inzwischen umbenannt.
    public bool Apply(RenameItem copy, int nameVersion, int selectVersion)
    {
        if (NameVersion != nameVersion) return false;
        var userSelected = Item.Selected;
        Item.TakeResult(copy);
        if (SelectVersion != selectVersion) Item.Selected = userSelected && Item.CanRename;
        return true;
    }

    public void Refresh()
    {
        _syncing = true;
        NewName = Item.NewName;
        Selected = Item.Selected;
        _syncing = false;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(CanSelect));
    }
}

public sealed partial class RenameFilterOption(string key, string label) : ObservableObject
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    [ObservableProperty] private string _text = label;

    // Zähler für die Filter-Chips; ohne Liste ausgeblendet.
    [ObservableProperty] private string _countText = "";
}

public sealed record JournalItem(string File, string Text, bool Undone);

public sealed record KindOption(RenameKind Kind, string Text);

public sealed record PresetItem(RenamePreset Preset)
{
    public string Display => (Preset.BuiltIn ? "" : "★ ") + Preset.Name + "   ·   " + Preset.Template;
}

public sealed partial class RenameViewModel : ObservableObject
{
    private readonly AppState _app;

    public RenameViewModel(AppState app)
    {
        _app = app;
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => o is RenameRow r && Matches(r);
        foreach (var r in app.Settings.RenameRecent) Recent.Add(r);
        LoadPresets();
    }

    public ObservableCollection<RenameRow> Rows { get; } = [];
    public ICollectionView View { get; }
    public ObservableCollection<JournalItem> Journals { get; } = [];

    public ObservableCollection<string> Sources { get; } = [];
    public ObservableCollection<string> Recent { get; } = [];

    public IReadOnlyList<RenameFilterOption> Filters { get; } =
    [
        new("changes", L.T("Änderungen", "Changes")),
        new("check", L.T("Zu prüfen", "To check")),
        new("conflict", L.T("Konflikte", "Conflicts")),
        new("unknown", L.T("Nicht erkannt", "Not recognised")),
        new("unchanged", L.T("Schon richtig", "Already correct")),
        new("all", L.T("Alle", "All")),
    ];

    public ObservableCollection<PresetItem> Presets { get; } = [];

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(DeletePresetCommand))] private PresetItem? _selectedPreset;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SavePresetCommand))] private string _presetName = "";
    private bool _syncPreset;

    private void LoadPresets(string? select = null)
    {
        _syncPreset = true;
        Presets.Clear();
        foreach (var p in RenameOptions.BuiltInFor(Kind)) Presets.Add(new PresetItem(p));
        foreach (var p in CustomPresets.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
            Presets.Add(new PresetItem(p with { BuiltIn = false }));
        SelectedPreset = Presets.FirstOrDefault(p => select is not null ? p.Preset.Name == select && !p.Preset.BuiltIn : p.Preset.Template == Template);
        _syncPreset = false;
    }

    partial void OnSelectedPresetChanged(PresetItem? value)
    {
        if (value is null) return;
        PresetName = value.Preset.BuiltIn ? "" : value.Preset.Name;
        if (!_syncPreset) Template = value.Preset.Template;
    }

    private bool CanSavePreset() => PresetName.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSavePreset))]
    private void SavePreset()
    {
        var name = PresetName.Trim();
        if (RenameOptions.BuiltInFor(Kind).Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Message = L.T($"„{name}“ ist eine feste Vorlage. Bitte einen anderen Namen wählen.", $"\"{name}\" is a built-in preset. Please choose another name.");
            return;
        }
        var list = CustomPresets;
        var existing = list.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var preset = new RenamePreset(name, Template);
        if (existing >= 0) list[existing] = preset; else list.Add(preset);
        _app.Save();
        LoadPresets(name);
        Message = existing >= 0 ? L.T($"Vorlage „{name}“ aktualisiert.", $"Preset \"{name}\" updated.") : L.T($"Vorlage „{name}“ gespeichert.", $"Preset \"{name}\" saved.");
    }

    private bool CanDeletePreset() => SelectedPreset is { Preset.BuiltIn: false };

    [RelayCommand(CanExecute = nameof(CanDeletePreset))]
    private void DeletePreset()
    {
        if (SelectedPreset is not { Preset.BuiltIn: false } sel) return;
        CustomPresets.RemoveAll(p => p.Name.Equals(sel.Preset.Name, StringComparison.OrdinalIgnoreCase));
        _app.Save();
        PresetName = "";
        LoadPresets();
        Message = L.T($"Vorlage „{sel.Preset.Name}“ gelöscht.", $"Preset \"{sel.Preset.Name}\" deleted.");
    }

    public string TemplateWarning => RenamePlanner.TemplateProblem(Template, Kind) ?? "";

    public IReadOnlyList<string> Tokens => RenamePlanner.TokensFor(Kind);

    public string TokenHelp => Kind == RenameKind.Movies
        ? L.T("{Titel} · {Jahr} · {Edition} Fassung (Extended, Director’s Cut, Uncut …) · {Teil} bei mehrteiligen Filmen (sonst automatisch „- CD1“). Leere Platzhalter entfallen samt Klammern und Trennzeichen.",
              "{Titel} title · {Jahr} year · {Edition} edition (Extended, Director’s Cut, Uncut …) · {Teil} part of multi-part movies (otherwise automatically \"- CD1\"). Empty placeholders disappear with brackets and separators.")
        : L.T("{S} {E} Staffel/Folge zweistellig · {Staffel} {Folge} ohne führende Null · {Titel} · {Serie} · {Jahr}. Leere Platzhalter entfallen samt Trennzeichen.",
              "{S} {E} season/episode two digits · {Staffel} {Folge} without leading zero · {Titel} title · {Serie} series · {Jahr} year. Empty placeholders disappear with their separators.");

    public IReadOnlyList<KindOption> Kinds { get; } =
    [
        new(RenameKind.Series, L.T("Serien", "Series")),
        new(RenameKind.Movies, L.T("Filme", "Movies")),
    ];

    public RenameKind Kind
    {
        get => _app.Settings.RenameKind;
        set
        {
            if (_app.Settings.RenameKind == value) return;
            _app.Settings.RenameKind = value;
            _app.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(Template));
            OnPropertyChanged(nameof(Example));
            OnPropertyChanged(nameof(TemplateWarning));
            OnPropertyChanged(nameof(Tokens));
            OnPropertyChanged(nameof(TokenHelp));
            OnPropertyChanged(nameof(SourceHint));
            OnPropertyChanged(nameof(FilterLabel));
            PresetName = "";
            LoadPresets();
            Rows.Clear();
            UpdateSummary();
            if (Sources.Count == 0) return;
            if (Working) AnalyzeAgain();
            else _ = AnalyzeAsync();
        }
    }

    private string Items(int n) => Kind == RenameKind.Movies
        ? RunTexts.Count(n, "Film", "Filme", "movie", "movies")
        : RunTexts.Count(n, "Folge", "Folgen", "episode", "episodes");

    private List<RenamePreset> CustomPresets => Kind == RenameKind.Movies ? _app.Settings.RenameMoviePresets : _app.Settings.RenamePresets;

    public string SourceHint => Kind == RenameKind.Movies
        ? L.T("Quelle: Filmordner, einzelne Filme oder ganze Sammlung", "Source: movie folders, single movies or a whole collection")
        : L.T("Quelle: Serie, Staffel, ganze Bibliothek oder einzelne Folgen", "Source: series, season, whole library or single episodes");

    public string FilterLabel => Kind == RenameKind.Movies ? L.T("Nur mit", "Only with") : L.T("Nur Serien mit", "Only series with");

    public bool HasRecent => Recent.Count > 0;

    [RelayCommand]
    private void ClearRecent()
    {
        _app.Settings.RenameRecent.Clear();
        _app.Save();
        Recent.Clear();
        OnPropertyChanged(nameof(HasRecent));
    }

    [ObservableProperty] private string _filter = "changes";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _seriesFilter = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(ExecuteCommand), nameof(UndoCommand), nameof(DeleteJournalCommand), nameof(DeleteAllJournalsCommand))] private bool _isBusy;
    [ObservableProperty] private double _progress;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProgressIndeterminate))] private bool _progressKnown;
    public bool ProgressIndeterminate => !ProgressKnown;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _libraryText = "";

    [ObservableProperty] private bool _schemaExpanded = true;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(UndoCommand), nameof(DeleteJournalCommand))] private JournalItem? _selectedJournal;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ExecuteCommand))] private int _selectedCount;

    partial void OnFilterChanged(string value) => View.Refresh();
    partial void OnSearchChanged(string value) => View.Refresh();

    [RelayCommand]
    private void UseRecent(string? path)
    {
        if (!string.IsNullOrEmpty(path)) AddSources([path]);
    }

    public string SourcesText => Sources.Count == 0
        ? L.T("Noch nichts gewählt: Ordner oder Dateien wählen oder hierher ziehen.", "Nothing chosen yet: pick folders or files, or drag them here.")
        : string.Join("   ·   ", Sources);

    public bool HasSources => Sources.Count > 0;

    public string Template
    {
        get => Kind == RenameKind.Movies ? _app.Settings.RenameMovieTemplate : _app.Settings.RenameTemplate;
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? RenameOptions.DefaultFor(Kind) : value.Trim();
            if (Template == v) return;
            if (Kind == RenameKind.Movies) _app.Settings.RenameMovieTemplate = v; else _app.Settings.RenameTemplate = v;
            _app.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(Example));
            OnPropertyChanged(nameof(TemplateWarning));
            _syncPreset = true;
            SelectedPreset = SelectedPreset?.Preset.Template == v ? SelectedPreset : Presets.FirstOrDefault(p => p.Preset.Template == v);
            _syncPreset = false;
            _ = RerenderAsync();
        }
    }

    public string Example
    {
        get
        {
            var info = Kind == RenameKind.Movies
                ? new EpisodeInfo { Movie = true, Title = L.T("Film B: Teil Eins", "Film B: Part One"), Year = "2001", Edition = "Extended" }
                : new EpisodeInfo { Series = "Serie A", Year = "2008", Season = 2, Episode = 9, Title = L.T("Der Anruf", "The Call") };
            return L.T("Beispiel: ", "Example: ") + RenamePlanner.BuildName(Template, info) + ".mkv";
        }
    }

    public bool UseNfo
    {
        get => _app.Settings.RenameUseNfo;
        set
        {
            if (_app.Settings.RenameUseNfo == value) return;
            _app.Settings.RenameUseNfo = value;
            _app.Save();
            OnPropertyChanged();
            Reanalyze();
        }
    }

    public bool IncludeTarget
    {
        get => _app.Settings.RenameIncludeTarget;
        set
        {
            if (_app.Settings.RenameIncludeTarget == value) return;
            _app.Settings.RenameIncludeTarget = value;
            _app.Save();
            OnPropertyChanged();
            Reanalyze();
        }
    }

    partial void OnSeriesFilterChanged(string value) => Reanalyze();

    // Schalter und Serienfilter wirken schon beim Analysieren: die Liste muss danach neu entstehen, sonst gälte beim Umbenennen der alte Stand.
    private void Reanalyze()
    {
        if (Sources.Count == 0) return;
        if (Working) AnalyzeAgain();
        else _ = AnalyzeAsync();
    }

    private RenameOptions Options() => new()
    {
        Kind = Kind,
        Template = Template,
        UseNfo = UseNfo,
        IncludeTarget = IncludeTarget,
        SeriesFilter = SeriesFilter.Trim(),
        Extensions = _app.Settings.Profiles.SelectMany(p => p.Extensions).Append(".mkv").Append(".mp4").Append(".m2ts").Append(".avi")
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
        Libraries = _app.Settings.Profiles
            .Where(p => !string.IsNullOrWhiteSpace(p.InputDir) && !string.IsNullOrWhiteSpace(p.OutputDir))
            .Select(p => new RenameLibrary(p.InputDir, p.OutputDir)).ToList(),
        LocalJournalDir = LocalJournalDir,
    };

    private string LocalJournalDir => Path.Combine(_app.Store.Folder, "Umbenennungen");

    [RelayCommand]
    private void AddFolder()
    {
        var dlg = new OpenFolderDialog { Title = L.T("Ordner wählen (Serie, Staffel oder ganze Bibliothek)", "Choose a folder (series, season or whole library)"), Multiselect = true };
        var start = Sources.LastOrDefault() ?? _app.Settings.FindProfile(_app.Settings.SelectedProfile)?.InputDir;
        if (start is not null && Io.DirExistsQuick(start)) dlg.InitialDirectory = start;
        if (dlg.ShowDialog() == true) AddSources(dlg.FolderNames);
    }

    [RelayCommand]
    private void AddFiles()
    {
        var dlg = new OpenFileDialog
        {
            Title = Kind == RenameKind.Movies ? L.T("Filme wählen", "Choose movies") : L.T("Folgen wählen", "Choose episodes"),
            Multiselect = true,
            Filter = L.T("Videos|*.mkv;*.mp4;*.m2ts;*.avi;*.ts;*.m4v|Alle Dateien|*.*", "Videos|*.mkv;*.mp4;*.m2ts;*.avi;*.ts;*.m4v|All files|*.*"),
        };
        var start = Sources.LastOrDefault();
        if (start is not null) dlg.InitialDirectory = Io.DirExistsQuick(start, 800) ? start : Path.GetDirectoryName(start);
        if (dlg.ShowDialog() == true) AddSources(dlg.FileNames);
    }

    [RelayCommand]
    private void ClearSources()
    {
        _analyzeCts?.Cancel();
        Sources.Clear();
        ClearPreview();
        SourcesChanged();
    }

    private void ClearPreview()
    {
        Rows.Clear();
        LibraryText = "";
        Message = "";
        UpdateSummary();
        View.Refresh();
    }

    public void AddSources(IEnumerable<string> paths, bool add = false)
    {
        var list = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (list.Count == 0) return;
        if (!add)
        {
            Sources.Clear();
            ClearPreview();
        }
        // Ordner mit Punkt im Namen („Serie.S01.German.1080p-GRP“) erst im Hintergrund prüfen: auf einem langsamen NAS fröre sonst die Oberfläche.
        var maybe = new List<string>();
        foreach (var p in list)
        {
            if (Sources.Contains(p, StringComparer.OrdinalIgnoreCase)) continue;
            Sources.Add(p);
            if (ConvertViewModel.Extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase)) continue;
            if (Path.HasExtension(p)) maybe.Add(p);
            else RememberFolder(p);
        }
        _app.Save();
        ShowRecent();
        if (maybe.Count > 0) _ = RememberFoldersAsync(maybe);
        SourcesChanged();
        if (AnalyzeCommand.CanExecute(null)) AnalyzeCommand.Execute(null);
        else if (Working) AnalyzeAgain();
    }

    private void RememberFolder(string p)
    {
        var r = _app.Settings.RenameRecent;
        r.RemoveAll(x => x.Equals(p, StringComparison.OrdinalIgnoreCase));
        r.Insert(0, p);
        if (r.Count > 10) r.RemoveRange(10, r.Count - 10);
    }

    private void ShowRecent()
    {
        Recent.Clear();
        foreach (var r in _app.Settings.RenameRecent) Recent.Add(r);
        OnPropertyChanged(nameof(HasRecent));
    }

    private async Task RememberFoldersAsync(List<string> paths)
    {
        try
        {
            var dirs = await Task.Run(() => paths.Where(p => Io.DirExistsQuick(p, 800)).ToList());
            if (dirs.Count == 0) return;
            foreach (var d in dirs) RememberFolder(d);
            _app.Save();
            ShowRecent();
        }
        catch
        {
        }
    }

    // Gewählte Dateien heißen nach dem Umbenennen oder Rückgängig anders: Quellen auf den neuen Namen umschreiben, sonst fände die Analyse nichts mehr und die alte Liste bliebe stehen.
    private void FollowSources(IReadOnlyCollection<(string From, string To)> moved)
    {
        if (moved.Count == 0) return;
        var changed = false;
        for (var i = 0; i < Sources.Count; i++)
        {
            var to = moved.LastOrDefault(m => string.Equals(m.From, Sources[i], StringComparison.OrdinalIgnoreCase)).To;
            if (to is null || string.Equals(to, Sources[i], StringComparison.Ordinal)) continue;
            Sources[i] = to;
            changed = true;
        }
        if (changed) SourcesChanged();
    }

    private void SourcesChanged()
    {
        OnPropertyChanged(nameof(SourcesText));
        OnPropertyChanged(nameof(HasSources));
        AnalyzeCommand.NotifyCanExecuteChanged();
    }

    private bool Matches(RenameRow r)
    {
        var ok = Filter switch
        {
            "changes" => r.Item.Changes && r.Status is RenameStatus.Ready or RenameStatus.Check or RenameStatus.Conflict,
            "check" => r.Status == RenameStatus.Check,
            "conflict" => r.Status == RenameStatus.Conflict,
            "unknown" => r.Status == RenameStatus.Unknown,
            "unchanged" => r.Status == RenameStatus.Unchanged,
            _ => true,
        };
        if (!ok) return false;
        var q = Search.Trim();
        return q.Length == 0 || r.OldPath.Contains(q, StringComparison.OrdinalIgnoreCase) || r.NewName.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private bool CanAnalyze() => !Working && Sources.Count > 0;

    private bool _reanalyze;
    private CancellationTokenSource? _analyzeCts;

    // Eine laufende Analyse gilt nicht mehr (andere Quellen oder Schalter): abbrechen, danach neu.
    private void AnalyzeAgain()
    {
        _reanalyze = true;
        _analyzeCts?.Cancel();
    }

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task AnalyzeAsync()
    {
        // Schon vor der (bis zu 15 s langen) Erreichbarkeits-Prüfung belegt, damit keine zweite Analyse parallel startet.
        if (Working) { _reanalyze = true; return; }
        IsBusy = true;
        ProgressKnown = false;
        Message = L.T("Analysiere …", "Analysing …");
        _rerenderPending = false;
        try
        {
            var sources = Sources.ToList();
            var missing = await Io.RunAsync(() => sources.Where(s => !Directory.Exists(s) && !File.Exists(s)).ToList(), sources, 15000);
            if (!Sources.SequenceEqual(sources, StringComparer.OrdinalIgnoreCase)) _reanalyze = true;
            else if (missing.Count == sources.Count) AnalysisFailed(L.T("Nicht erreichbar: ", "Not reachable: ") + string.Join(", ", missing));
            else await AnalyzeReachableAsync(sources, missing);
        }
        catch (Exception ex)
        {
            AnalysisFailed(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
        await FollowUpAsync();
    }

    // Die alte Liste kann mit anderen Schaltern entstanden sein: nicht ausführbar stehen lassen.
    private void AnalysisFailed(string message)
    {
        ClearPreview();
        Message = message;
    }

    private async Task AnalyzeReachableAsync(List<string> sources, List<string> missing)
    {
        var opt = Options();
        using var cts = new CancellationTokenSource();
        _analyzeCts = cts;
        List<RenameItem> items;
        try { items = await Task.Run(() => RenamePlanner.Analyze(sources, opt, cts.Token)); }
        catch (OperationCanceledException)
        {
            _reanalyze = true;
            return;
        }
        finally { _analyzeCts = null; }
        if (!Sources.SequenceEqual(sources, StringComparer.OrdinalIgnoreCase))
        {
            _reanalyze = true;
            return;
        }
        Fill(items);
        if (items.Count > 0) SchemaExpanded = false;
        var inLib = items.Count(i => i.Library is not null);
        LibraryText = !IncludeTarget ? L.T("Nur die gewählten Dateien werden umbenannt (Ziel mitziehen ist aus).", "Only the chosen files are renamed (target sync is off).")
            : inLib == 0 ? L.T("Liegt in keinem Profil-Quellordner: nur die gewählten Dateien werden umbenannt.", "Not inside any profile source folder: only the chosen files are renamed.")
            : inLib == items.Count ? L.T("Liegt im Quellordner eines Profils: komprimierte Dateien und Konverter-Vermerke werden mit umbenannt.", "Inside a profile source folder: compressed files and converter notes are renamed too.")
            : PartlyInLibraryText(inLib, items.Count);
        var notes = new List<string>();
        if (items.Count == 0) notes.Add(L.T("Keine passenden Videodateien gefunden.", "No matching video files found."));
        if (missing.Count > 0) notes.Add(L.T("Nicht erreichbar: ", "Not reachable: ") + string.Join(", ", missing));
        if (opt.OddNames > 0) notes.Add(L.T("Ausgelassen: ", "Left out: ") + Core.Library.Scanner.OddNamesText(opt.OddNames));
        Message = string.Join("\n", notes);
        LoadJournals();
    }

    private string PartlyInLibraryText(int inLib, int all) =>
        L.T($"{inLib:N0} von {Items(all)} {(inLib == 1 ? "liegt" : "liegen")} in einem Profil-Quellordner: dort werden Ziel und Vermerke mit umbenannt.",
            $"{inLib:N0} of {Items(all)} {(inLib == 1 ? "is" : "are")} in a profile source folder: target and notes are renamed there too.");

    private void Fill(IEnumerable<RenameItem> items)
    {
        Rows.Clear();
        foreach (var it in items) Rows.Add(new RenameRow(it, this));
        UpdateSummary();
        View.Refresh();
    }

    private bool _rerenderPending;

    private async Task RerenderAsync()
    {
        if (Working) { _rerenderPending = true; return; }
        _rerenderPending = false;
        if (Rows.Count == 0) return;
        IsBusy = true;
        try
        {
            // Auf Kopien rechnen: die Namensfelder bleiben bedienbar, eine Eingabe waehrenddessen darf nicht ueberschrieben werden.
            var snap = Rows.Select(r => (Row: r, Copy: r.Item.Clone(), Name: r.NameVersion, Sel: r.SelectVersion)).ToList();
            var copies = snap.Select(s => s.Copy).ToList();
            var t = Template;
            await Task.Run(() =>
            {
                RenamePlanner.Render(copies, t);
                RenamePlanner.Validate(copies);
            });
            foreach (var s in snap) s.Row.Apply(s.Copy, s.Name, s.Sel);
            foreach (var r in Rows) r.Refresh();
            UpdateSummary();
            View.Refresh();
        }
        finally
        {
            IsBusy = false;
        }
        await FollowUpAsync();
    }

    // Zeilen, die neu geprüft werden wollen (Wert: danach auswählen). Läuft gerade etwas, wird nur vorgemerkt.
    private readonly Dictionary<RenameRow, bool> _revalidate = [];

    // Prüfen läuft im Hintergrund (Prüfungen können auf einem toten NAS hängen), ohne die Namensfelder zu sperren; andere Aktionen warten so lange.
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(ExecuteCommand), nameof(UndoCommand), nameof(DeleteJournalCommand), nameof(DeleteAllJournalsCommand))] private bool _isValidating;

    private bool Working => IsBusy || IsValidating;

    public void Revalidate(RenameRow row, bool select = true)
    {
        _revalidate[row] = select || (_revalidate.TryGetValue(row, out var s) && s);
        if (!Working) _ = RevalidatePendingAsync();
    }

    private async Task RevalidatePendingAsync()
    {
        while (_revalidate.Count > 0 && !IsBusy)
        {
            var batch = _revalidate.Where(kv => Rows.Contains(kv.Key)).ToList();
            _revalidate.Clear();
            if (batch.Count == 0) break;
            IsValidating = true;
            try
            {
                var rows = batch.Select(b => b.Key).ToHashSet();
                // Auf Kopien rechnen und hier (UI-Thread) uebernehmen: eine Eingabe waehrenddessen wird nicht ueberschrieben, sondern danach erneut geprueft.
                var all = Rows.ToList();
                var snap = all.ToDictionary(r => r, r => (Copy: r.Item.Clone(), Name: r.NameVersion, Sel: r.SelectVersion));
                var items = all.Select(r => snap[r].Copy).ToList();
                // Auch die bisherigen Konflikte neu prüfen: hat die geänderte Zeile vorher mit einer anderen kollidiert, ist die jetzt vielleicht frei.
                var before = all.Where(r => !rows.Contains(r) && r.Status == RenameStatus.Conflict).ToList();
                List<RenameItem> check = [.. rows.Select(r => snap[r].Copy), .. before.Select(r => snap[r].Copy)];
                var t = Template;
                await Task.Run(() =>
                {
                    RenamePlanner.Render(check, t);
                    RenamePlanner.Validate(items, check);
                });
                var applied = all.Where(r => r.Apply(snap[r].Copy, snap[r].Name, snap[r].Sel)).ToHashSet();
                foreach (var (r, select) in batch)
                    if (select && applied.Contains(r) && snap[r].Sel == r.SelectVersion && r.Item.CanRename) r.Item.Selected = true;
                foreach (var r in before.Where(r => !r.KeepOff && applied.Contains(r) && snap[r].Sel == r.SelectVersion && r.Item.CanRename && r.Item.Status == RenameStatus.Ready))
                    r.Item.Selected = true;
                var names = rows.Select(r => r.Item.NewName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var r in Rows.Where(r => rows.Contains(r) || r.Status == RenameStatus.Conflict || before.Contains(r) || names.Contains(r.Item.NewName)))
                    r.Refresh();
                UpdateSummary();
            }
            catch (Exception ex)
            {
                Message = ex.Message;
            }
            finally
            {
                IsValidating = false;
            }
        }
        await FollowUpAsync();
    }

    // Was während einer Aktion vorgemerkt wurde, danach nachholen.
    private async Task FollowUpAsync()
    {
        if (Working) return;
        if (_reanalyze)
        {
            _reanalyze = false;
            if (Sources.Count > 0) await AnalyzeAsync();
            return;
        }
        if (_rerenderPending)
        {
            _rerenderPending = false;
            await RerenderAsync();
            return;
        }
        if (_revalidate.Count > 0) await RevalidatePendingAsync();
    }

    // Vor dem Umbenennen oder Rückgängig: eine laufende Prüfung abwarten. false, wenn danach etwas anderes läuft.
    private async Task<bool> IdleAfterValidationAsync()
    {
        while (IsValidating) await Task.Delay(50);
        return !IsBusy;
    }

    public void RowChanged() => UpdateSummary();

    private void UpdateSummary()
    {
        int Count(RenameStatus s) => Rows.Count(r => r.Status == s);
        SelectedCount = Rows.Count(r => r.Item.Selected && r.CanSelect);
        var changes = Rows.Count(r => r.Item.Changes && r.Status is RenameStatus.Ready or RenameStatus.Check or RenameStatus.Conflict);
        foreach (var f in Filters)
        {
            var n = f.Key switch
            {
                "changes" => changes,
                "check" => Count(RenameStatus.Check),
                "conflict" => Count(RenameStatus.Conflict),
                "unknown" => Count(RenameStatus.Unknown),
                "unchanged" => Count(RenameStatus.Unchanged),
                _ => Rows.Count,
            };
            f.Text = Rows.Count == 0 ? f.Label : $"{f.Label} ({n:N0})";
            f.CountText = Rows.Count == 0 ? "" : n.ToString("N0");
        }
        Summary = Rows.Count == 0 ? "" : SummaryText(Rows.Count, Count(RenameStatus.Ready), Count(RenameStatus.Check), Count(RenameStatus.Conflict), Count(RenameStatus.Unknown), Count(RenameStatus.Unchanged));
        SuggestedKind = RenamePlanner.SuggestedKind(Rows.Select(r => r.Item).ToList(), Kind);
    }

    // Sieht die Mehrheit nach der anderen Art aus (Serienfolgen im Modus Filme, Filme mit Jahr im Modus Serien)?
    [ObservableProperty, NotifyPropertyChangedFor(nameof(KindHint), nameof(KindHintButton), nameof(HasKindHint))] private RenameKind? _suggestedKind;

    public bool HasKindHint => SuggestedKind is not null;

    public string KindHint => SuggestedKind switch
    {
        RenameKind.Series => L.T("Die meisten Dateien sehen nach Serienfolgen aus (S01E01, Staffelordner oder Folgen-.nfo). Im Modus Filme werden sie nicht umbenannt.",
                                 "Most files look like TV episodes (S01E01, season folders or episode .nfo). They are not renamed in the Movies mode."),
        RenameKind.Movies => L.T("Die meisten Dateien sehen nach Filmen aus (Titel mit Jahr, keine Staffel und Folge). Im Modus Serien werden sie nicht erkannt.",
                                 "Most files look like movies (title with year, no season and episode). They are not recognised in the Series mode."),
        _ => "",
    };

    public string KindHintButton => SuggestedKind == RenameKind.Movies ? L.T("Zu Filmen wechseln", "Switch to Movies") : L.T("Zu Serien wechseln", "Switch to Series");

    [RelayCommand]
    private void SwitchKind()
    {
        if (SuggestedKind is { } k && !IsBusy) Kind = k;
    }

    private string SummaryText(int all, int ready, int check, int conflicts, int unknown, int unchanged) => L.T(
        $"{Items(all)} · {ready:N0} sicher · {check:N0} prüfen · {RunTexts.Count(conflicts, "Konflikt", "Konflikte", "conflict", "conflicts")} · {unknown:N0} nicht erkannt · {unchanged:N0} schon richtig",
        $"{Items(all)} · {ready:N0} safe · {check:N0} to check · {RunTexts.Count(conflicts, "Konflikt", "Konflikte", "conflict", "conflicts")} · {unknown:N0} not recognised · {unchanged:N0} already correct");

    [RelayCommand]
    private void SelectSafe()
    {
        foreach (var r in Rows)
        {
            r.TouchSelection();
            r.Item.Selected = r.Status == RenameStatus.Ready && r.Item.Changes;
            r.Refresh();
        }
        UpdateSummary();
    }

    [RelayCommand]
    private void SelectAllVisible()
    {
        foreach (var r in View.Cast<RenameRow>().Where(r => r.CanSelect))
        {
            r.TouchSelection();
            r.Item.Selected = true;
            r.Refresh();
        }
        UpdateSummary();
    }

    [RelayCommand]
    private void SelectNone()
    {
        foreach (var r in Rows)
        {
            r.TouchSelection(off: true);
            r.Item.Selected = false;
            r.Refresh();
        }
        UpdateSummary();
    }

    [RelayCommand]
    private void ResetRow(RenameRow? row)
    {
        if (row is null) return;
        row.Touch();
        row.Item.Edited = false;
        Revalidate(row, select: false);
    }

    [RelayCommand]
    private void OpenRowFolder(RenameRow? row)
    {
        if (row is null) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{row.Item.Source}\"") { UseShellExecute = true }); }
        catch { }
    }

    // Auch während der Prüfung einer Eingabe: der Klick auf den Knopf löst sie selbst aus (Feld verliert den Fokus) und ginge sonst verloren.
    private bool CanExecute() => !IsBusy && SelectedCount > 0;

    [ObservableProperty] private bool _isExecuting;
    private Task? _work;

    public void WaitForWork(TimeSpan wait)
    {
        try { _work?.Wait(wait); } catch { }
    }

    [RelayCommand(CanExecute = nameof(CanExecute))]
    private async Task ExecuteAsync()
    {
        if (!await IdleAfterValidationAsync()) return;
        // Die hier bestaetigte Auswahl (mit ihren Namen) wird umbenannt, nicht was eine noch laufende Pruefung danach auswaehlt.
        var selected = Rows.Where(r => r.Item.Selected && r.CanSelect).Select(r => (r.Item, Name: r.Item.NewName)).ToList();
        if (selected.Count == 0) return;
        var inLib = selected.Any(s => s.Item.Library is not null);
        if (BlockedByRun(selected.SelectMany(s => RenameGuard.Touched(s.Item)))) return;
        var answer = Dialog.Ask(L.T($"{Items(selected.Count)} umbenennen?\n\nBegleitdateien (.nfo, Untertitel, Bilder){(inLib ? ", die komprimierten Dateien im Ziel und die Konverter-Vermerke" : "")} werden mit umbenannt. Ordner bleiben unverändert.\n\nAlles lässt sich unten über „Rückgängig“ zurücknehmen.",
                $"Rename {Items(selected.Count)}?\n\nCompanion files (.nfo, subtitles, images){(inLib ? ", the compressed files in the target and the converter notes" : "")} are renamed too. Folders stay unchanged.\n\nEverything can be reverted below via \"Undo\"."));
        if (!answer) return;
        if (!await IdleAfterValidationAsync()) return;
        // Erst nach dem Warten auf die Prüfung, ohne await bis IsExecuting: sonst könnte in der Wartezeit ein geplanter Lauf in diesen Ordnern starten.
        if (BlockedByRun(selected.SelectMany(s => RenameGuard.Touched(s.Item)))) return;
        // Nach der Pruefung: was inzwischen zum Konflikt wurde oder einen anderen Namen bekam als bestaetigt, bleibt liegen.
        // Umbenannt wird auf Kopien, damit Eingaben waehrenddessen den Lauf nicht veraendern.
        var run = selected.Where(s => s.Item.Selected && s.Item.CanRename && string.Equals(s.Item.NewName, s.Name, StringComparison.Ordinal))
            .Select(s => s.Item.Clone()).ToList();
        var skipped = selected.Count - run.Count;
        IsBusy = true;
        IsExecuting = true;
        ProgressKnown = true;
        Progress = 0;
        Message = L.T("Benenne um …", "Renaming …");
        string msg;
        try
        {
            var opt = Options();
            var prog = new Progress<(int Done, int Total)>(x => Progress = x.Total > 0 ? x.Done * 100d / x.Total : 0);
            // Protokoll im selben Schritt: Abmelden und Setup warten nur auf _work.
            var work = Task.Run(() =>
            {
                var r = RenamePlanner.Execute(run, opt, prog);
                _app.WriteLog($"Umbenennen: {r.Renamed} Folgen, {r.Files} Dateien, {r.Failed} Fehler, {skipped} seit der Bestaetigung geaendert, Protokoll {r.Journal}");
                foreach (var e in r.Errors) _app.WriteLog("Umbenennen FEHLER " + e);
                return r;
            });
            _work = work;
            var res = await work;
            FollowSources(res.Moved);
            msg = res.Failed == 0
                ? L.T($"{Items(res.Renamed)} umbenannt ({RunTexts.Files(res.Files)}).", $"{Items(res.Renamed)} renamed ({RunTexts.Files(res.Files)}).")
                : L.T($"{Items(res.Renamed)} umbenannt, {res.Failed} nicht: ", $"{Items(res.Renamed)} renamed, {res.Failed} not: ") + string.Join(" | ", res.Errors.Take(3));
            if (skipped > 0)
                msg += L.T($" {skipped} nicht umbenannt: seit der Bestätigung geändert oder jetzt im Konflikt.", $" {skipped} not renamed: changed since the confirmation or now in conflict.");
        }
        catch (Exception ex)
        {
            msg = ex.Message;
        }
        finally
        {
            IsBusy = false;
            IsExecuting = false;
            ProgressKnown = false;
        }
        // Sonst bliebe der vorige Lauf für „Rückgängig“ ausgewählt statt dieses.
        SelectedJournal = null;
        var gen = _journalsGen;
        await AnalyzeAsync();
        // Auswahl inzwischen geleert oder nicht erreichbar: die Analyse lädt die Protokolle dann nicht.
        if (gen == _journalsGen) LoadJournals();
        Message = msg;
    }

    private bool BlockedByRun(IEnumerable<string> files)
    {
        if (DeletingDuplicates()) return true;
        var active = _app.Run.ActiveFolders;
        if (active.Count == 0 || RenameGuard.Conflict(files, active) is not { } hit) return false;
        Message = L.T($"Im Ordner {Path.GetDirectoryName(hit)} arbeitet gerade ein Lauf (siehe Startseite). Dort erst umbenennen oder rückgängig machen, wenn er beendet ist. Andere Ordner gehen jederzeit.",
                      $"A job is working in the folder {Path.GetDirectoryName(hit)} right now (see the start page). Rename or undo there once it has finished. Other folders work anytime.");
        return true;
    }

    // Beides zugleich im selben Ordner: verwaiste Zieldateien und Fehlmeldungen.
    private bool DeletingDuplicates()
    {
        if (!_app.Library.IsDeletingDuplicates) return false;
        Message = L.T("Gerade werden doppelte Dateien gelöscht. Bitte danach umbenennen oder rückgängig machen.", "Duplicate files are being deleted. Please rename or undo afterwards.");
        return true;
    }

    public void LoadJournals() => _ = LoadJournalsAsync();

    public async Task LoadJournalsAsync()
    {
        var gen = ++_journalsGen;
        var dirs = _app.Settings.Profiles.Where(p => !string.IsNullOrWhiteSpace(p.OutputDir)).Select(p => Path.Combine(p.OutputDir, RenamePlanner.JournalFolder))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // Jeder Ordner für sich: ein ausgeschaltetes NAS nähme sonst auch die Protokolle dieses PCs und der anderen Ziele mit.
        var targets = dirs.Select(d => Io.RunAsync(() => RenamePlanner.Journals([d]), [], 20000)).ToList();
        var local = await Io.RunAsync(() => RenamePlanner.Journals([LocalJournalDir]), [], 20000);
        if (gen != _journalsGen) return;
        if (targets.Any(t => !t.IsCompleted)) ShowJournals(local);
        var found = local.Concat((await Task.WhenAll(targets)).SelectMany(x => x)).OrderByDescending(j => j.Time).ToList();
        if (gen == _journalsGen) ShowJournals(found);
    }

    private int _journalsGen;

    private void ShowJournals(List<RenamePlanner.JournalEntry> found)
    {
        var selected = SelectedJournal?.File;
        Journals.Clear();
        try
        {
            foreach (var j in found)
            {
                Journals.Add(new JournalItem(j.File, JournalText(j.Time, j.Computer, j.Moves, j.Root, j.Undone), j.Undone));
            }
        }
        catch
        {
        }
        SelectedJournal = Journals.FirstOrDefault(j => j.File == selected && !j.Undone) ?? Journals.FirstOrDefault(j => !j.Undone);
        DeleteAllJournalsCommand.NotifyCanExecuteChanged();
    }

    private bool CanDeleteJournal() => !Working && SelectedJournal is { File.Length: > 0 };
    private bool CanDeleteAllJournals() => !Working && Journals.Any(j => j.File.Length > 0);

    [RelayCommand(CanExecute = nameof(CanDeleteJournal))]
    private async Task DeleteJournalAsync()
    {
        if (SelectedJournal is not { } j) return;
        var answer = Dialog.Ask(L.T($"Diesen Lauf aus der Liste löschen?\n\n{j.Text}\n\nDie Dateien bleiben, wie sie sind. Rückgängig machen lässt er sich danach nicht mehr.",
                $"Delete this run from the list?\n\n{j.Text}\n\nThe files stay as they are. It can no longer be undone afterwards."));
        if (!answer) return;
        var n = await Io.RunAsync(() => RenamePlanner.DeleteJournals([j.File]), 0, 15000);
        Message = n == 1 ? L.T("Lauf aus der Liste gelöscht.", "Run deleted from the list.") : L.T("Konnte nicht gelöscht werden (gesperrt oder nicht erreichbar).", "Could not be deleted (locked or not reachable).");
        await LoadJournalsAsync();
    }

    [RelayCommand(CanExecute = nameof(CanDeleteAllJournals))]
    private async Task DeleteAllJournalsAsync()
    {
        var files = Journals.Where(j => j.File.Length > 0).Select(j => j.File).ToList();
        if (files.Count == 0) return;
        var answer = Dialog.Ask(L.T($"Alle {files.Count} früheren Läufe aus der Liste löschen?\n\nDie Dateien bleiben, wie sie sind. Rückgängig machen lassen sich diese Läufe danach nicht mehr.",
                $"Delete all {files.Count} previous runs from the list?\n\nThe files stay as they are. These runs can no longer be undone afterwards."), DialogKind.Warning);
        if (!answer) return;
        var n = await Io.RunAsync(() => RenamePlanner.DeleteJournals(files), 0, 30000);
        Message = n == files.Count
            ? L.T($"{n} frühere Läufe gelöscht.", $"{n} previous runs deleted.")
            : L.T($"{n} von {files.Count} gelöscht, der Rest ist gesperrt oder nicht erreichbar.", $"{n} of {files.Count} deleted, the rest is locked or not reachable.");
        await LoadJournalsAsync();
    }

    private static string JournalText(DateTime time, string computer, int moves, string root, bool undone) =>
        L.T($"{time:dd.MM.yyyy HH:mm} · {computer} · {RunTexts.Files(moves)} · {root}", $"{time:yyyy-MM-dd HH:mm} · {computer} · {RunTexts.Files(moves)} · {root}")
        + (undone ? L.T(" · rückgängig gemacht", " · undone") : "");

    private bool CanUndo() => !Working && SelectedJournal is { Undone: false };

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task UndoAsync()
    {
        var j = SelectedJournal;
        if (j is null) return;
        List<string>? files = null;
        if (_app.Run.IsBusy)
        {
            files = await Io.RunAsync(() => RenameGuard.JournalFiles(j.File), null, 15000);
            if (files is null)
            {
                Message = L.T("Das Protokoll ist gerade nicht lesbar. Bitte erst nach dem laufenden Lauf rückgängig machen.", "The journal cannot be read right now. Please undo after the running job has finished.");
                return;
            }
            if (BlockedByRun(files)) return;
        }
        var answer = Dialog.Ask(L.T($"Diesen Lauf rückgängig machen?\n\n{j.Text}", $"Undo this run?\n\n{j.Text}"));
        if (!answer) return;
        if (!await IdleAfterValidationAsync()) return;
        // Nach dem Warten auf die Prüfung, wie beim Umbenennen: zwischen dieser Prüfung und IsExecuting darf kein Lauf starten.
        if (_app.Run.IsBusy)
        {
            files ??= await Io.RunAsync(() => RenameGuard.JournalFiles(j.File), null, 15000);
            if (files is null || BlockedByRun(files))
            {
                if (files is null) Message = L.T("Das Protokoll ist gerade nicht lesbar. Bitte erst nach dem laufenden Lauf rückgängig machen.", "The journal cannot be read right now. Please undo after the running job has finished.");
                return;
            }
        }
        if (DeletingDuplicates()) return;
        IsBusy = true;
        IsExecuting = true;
        string msg;
        try
        {
            var work = Task.Run(() =>
            {
                var r = RenamePlanner.Undo(j.File);
                _app.WriteLog($"Umbenennen rueckgaengig: {r.Renamed} Dateien, {r.Failed} uebersprungen ({j.File})");
                foreach (var e in r.Errors) _app.WriteLog("Umbenennen rueckgaengig FEHLER " + e);
                return r;
            });
            _work = work;
            var res = await work;
            FollowSources(res.Moved);
            msg = res.Errors.Count == 0
                ? L.T($"{RunTexts.Files(res.Renamed)} zurückbenannt.", $"{RunTexts.Files(res.Renamed)} renamed back.")
                : L.T($"{RunTexts.Files(res.Renamed)} zurückbenannt, {res.Failed} übersprungen: ", $"{RunTexts.Files(res.Renamed)} renamed back, {res.Failed} skipped: ") + string.Join(" | ", res.Errors.Take(3));
        }
        catch (Exception ex)
        {
            msg = ex.Message;
        }
        finally
        {
            IsBusy = false;
            IsExecuting = false;
        }
        if (Sources.Count > 0) await AnalyzeAsync(); else LoadJournals();
        Message = msg;
    }

    public void FillMovieDemo()
    {
        Sources.Clear();
        Kind = RenameKind.Movies;
        Sources.Add(DemoText.T(@"\\NAS\Filme"));
        SourcesChanged();
        var samples = new (string Rel, string Folder, string NfoTitle, string NfoYear)[]
        {
            (@"Film A (2009)\film.a.2009.german.dl.1080p.bluray.x264-grp.mkv", "Film A (2009)", "", ""),
            (DemoText.T(@"Sammlung\Film.B.Teil.Eins.2001.Extended.German.DL.1080p.mkv"), "", DemoText.T("Film B: Teil Eins"), "2001"),
            (DemoText.T(@"Sammlung\Film.C.1982.Final.Cut.German.DTS.DL.1080p.mkv"), "", "", ""),
            (DemoText.T(@"Sammlung\Film.D.German.DL.1080p.mkv"), "", "", ""),
            (DemoText.T(@"Sammlung\Film.E.1972.German.cd1.mkv"), "", "", ""),
            (DemoText.T(@"Sammlung\film-f-sample.mkv"), "", "", ""),
        };
        var items = new List<RenameItem>();
        foreach (var (rel, folder, nfoTitle, nfoYear) in samples)
        {
            var info = EpisodeParser.ParseMovie(Path.GetFileNameWithoutExtension(rel));
            if (folder.Length > 0) { var f = EpisodeParser.ParseMovie(folder); info = info with { Title = f.Title, Year = f.Year }; }
            if (nfoTitle.Length > 0) info = info with { Title = nfoTitle, Year = nfoYear, TitleSource = "nfo" };
            if (rel.Contains("sample")) info = info with { Title = "" };
            var it = new RenameItem { Source = DemoText.T(@"\\NAS\Filme\") + rel, RelativeSource = rel, Info = info, Library = new RenameLibrary(DemoText.T(@"\\NAS\Filme"), DemoText.T(@"\\NAS\Komprimiert-Filme")) };
            if (!info.Recognized) it.AnalysisNotes.Add(L.T("Sample oder Trailer: wird nicht umbenannt", "Sample or trailer: not renamed"));
            else if (info.Year.Length == 0) it.AnalysisNotes.Add(L.T("kein Jahr gefunden", "no year found"));
            items.Add(it);
        }
        RenamePlanner.Render(items, Template, initial: true);
        SchemaExpanded = false;
        Filter = "all";
        Fill(items);
        LibraryText = "";
        Journals.Clear();
        Journals.Add(new JournalItem("", JournalText(new DateTime(2026, 11, 9, 20, 15, 0), "PC-1", 312, DemoText.T(@"\\NAS\Filme"), false), false));
        SelectedJournal = Journals[0];
    }

    public void FillDemo()
    {
        Sources.Clear();
        Kind = RenameKind.Series;
        if (!_app.Settings.RenamePresets.Any(p => p.Name == L.T("Meine Vorlage", "My preset")))
            _app.Settings.RenamePresets.Add(new RenamePreset(L.T("Meine Vorlage", "My preset"), "S{S}E{E} · {Titel}"));
        LoadPresets();
        Sources.Add(DemoText.T(@"\\NAS\Serien\Serie A"));
        Sources.Add(DemoText.T(@"\\NAS\Serien\Serie D\Staffel 1"));
        Sources.Add(DemoText.T(@"D:\Downloads\Serie C.S08E12.German.DL.1080p.BluRay.x264.mkv"));
        SourcesChanged();
        var samples = new (string Rel, string Folder, string Series, string NfoTitle, bool Lib)[]
        {
            (DemoText.T(@"Serie A\Staffel 2\Serie.A.S02E09.Der.Anruf.German.DL.AC3.5.1.1080p.Bluray.x264-iND.mkv"), DemoText.T("Staffel 2"), DemoText.T("Serie A"), "", true),
            (DemoText.T(@"Serie A\Staffel 4\Folge 10 (Heimkehr).mkv"), DemoText.T("Staffel 4"), DemoText.T("Serie A"), "", true),
            (DemoText.T(@"Serie A\Staffel 4\Serie.A.S04E11.German.DL.1080p.mkv"), DemoText.T("Staffel 4"), DemoText.T("Serie A"), DemoText.T("Neue Wege"), true),
            (DemoText.T(@"Serie C\Serie C.S08E12.German.DL.1080p.BluRay.x264.mkv"), "", DemoText.T("Serie C"), DemoText.T("Das Ende"), false),
            (DemoText.T(@"Serie D\Staffel 1\Serie.D.S01E04.German.DL.720p.mkv"), DemoText.T("Staffel 1"), DemoText.T("Serie D"), "", true),
            (DemoText.T(@"Serie D\Staffel 1\S01E05 - Der Fremde.mkv"), DemoText.T("Staffel 1"), DemoText.T("Serie D"), DemoText.T("Der Fremde"), true),
            (DemoText.T(@"Serie D\Staffel 1\Making-of.mkv"), DemoText.T("Staffel 1"), DemoText.T("Serie D"), "", true),
        };
        var items = new List<RenameItem>();
        foreach (var (rel, folder, series, nfo, lib) in samples)
        {
            var info = EpisodeParser.Parse(Path.GetFileNameWithoutExtension(rel), folder.Length > 0 ? folder : null) with { Series = series };
            if (nfo.Length > 0) info = info with { Title = nfo, TitleSource = "nfo" };
            var it = new RenameItem { Source = DemoText.T(@"\\NAS\Serien\") + rel, RelativeSource = rel, Info = info, Library = lib ? new RenameLibrary(DemoText.T(@"\\NAS\Serien"), DemoText.T(@"\\NAS\Komprimiert")) : null };
            if (info.Season is null || info.Episode is null) it.AnalysisNotes.Add(L.T("Staffel/Folge nicht erkennbar", "Season/episode not recognised"));
            else
            {
                if (info.SeasonFromFolder) it.AnalysisNotes.Add(L.T("Staffel aus dem Ordnernamen", "Season taken from the folder name"));
                if (info.Title.Length == 0) it.AnalysisNotes.Add(L.T("kein Folgentitel gefunden", "no episode title found"));
            }
            items.Add(it);
        }
        RenamePlanner.Render(items, Template, initial: true);
        SchemaExpanded = false;
        Filter = "all";
        Fill(items);
        LibraryText = PartlyInLibraryText(6, 7);
        Journals.Clear();
        Journals.Add(new JournalItem("", JournalText(new DateTime(2026, 11, 11, 15, 30, 0), "PC-2", 1284, DemoText.T(@"\\NAS\Serien"), false), false));
        SelectedJournal = Journals[0];
    }
}
