using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FilmKonverter.Core.Media;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;
using Microsoft.Win32;

namespace FilmKonverter.App.ViewModels;

public sealed partial class EncoderItem(EncoderKind kind, string title) : ObservableObject
{
    public EncoderKind Kind { get; } = kind;
    public string Title { get; } = title;
    public string Name => FfmpegTools.EncoderName(Kind);
    [ObservableProperty] private bool _available;
    [ObservableProperty] private string _testResult = "";
    [ObservableProperty] private bool _testOk;
}

public sealed record FfmpegModeOption(FfmpegMode Mode, string Text);

public sealed record InstallationItem(string Folder, string Version, bool Bundled, bool Active)
{
    public string Title => (Bundled ? L.T("Integriert", "Built-in") : L.T("Installiert", "Installed")) + "  ·  " + Version;
    public string State => Active ? L.T("aktiv", "active") : "";
}

public sealed partial class FfmpegViewModel : ObservableObject
{
    private readonly AppState _app;

    public FfmpegViewModel(AppState app)
    {
        _app = app;
        _folder = app.Settings.FfmpegDir;
    }

    public ObservableCollection<EncoderItem> Encoders { get; } =
    [
        new(EncoderKind.Nvenc, "NVIDIA NVENC"),
        new(EncoderKind.Amf, "AMD AMF"),
        new(EncoderKind.Qsv, "Intel Quick Sync"),
        new(EncoderKind.Cpu, L.T("Prozessor (x265)", "Processor (x265)")),
    ];

    public IReadOnlyList<FfmpegModeOption> Modes { get; } =
    [
        new(FfmpegMode.Auto, L.T("Automatisch: neueste passende Version", "Automatic: newest suitable version")),
        new(FfmpegMode.Bundled, L.T("Immer die integrierte", "Always the built-in one")),
        new(FfmpegMode.Custom, L.T("Eigener Ordner", "Custom folder")),
    ];

    public ObservableCollection<InstallationItem> Installations { get; } = [];

    [ObservableProperty] private string _folder;
    [ObservableProperty] private string _version = L.T("nicht geladen", "not loaded");
    [ObservableProperty] private string _activeText = "";
    [ObservableProperty] private bool _loaded;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;

    public FfmpegMode Mode
    {
        get => _app.Settings.FfmpegMode;
        set
        {
            if (_app.Settings.FfmpegMode == value) return;
            _choice++;
            _app.Settings.FfmpegMode = value;
            _app.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsCustom));
            OnPropertyChanged(nameof(ModeHint));
            if (value != FfmpegMode.Custom || Io.DirExistsQuick(Folder)) _ = ReloadAsync();
        }
    }

    public bool IsCustom => Mode == FfmpegMode.Custom;

    public string ModeHint => Mode switch
    {
        FfmpegMode.Auto => L.T("Vergleicht die integrierte mit installierten Versionen und nimmt die neueste, die den Encoder des Profils kennt. Bei gleicher Version die integrierte.",
                               "Compares the built-in version with installed ones and takes the newest that has the profile's encoder. With equal versions, the built-in one."),
        FfmpegMode.Bundled => L.T("Unabhängig davon, was sonst auf dem PC installiert ist.", "Regardless of what else is installed on the PC."),
        _ => L.T("Der unten gewählte Ordner. Klappt das nicht, wird automatisch gewählt.", "The folder chosen below. If that fails, the choice is automatic."),
    };

    public void Refresh()
    {
        var t = _app.Tools;
        Loaded = t is not null;
        Version = t is null ? L.T("nicht geladen", "not loaded") : t.Version;
        ActiveText = t is null ? L.T("Kein ffmpeg gefunden.", "No ffmpeg found.")
            : (_app.ToolsAreBundled ? L.T("Integriertes ffmpeg", "Built-in ffmpeg") : L.T("Installiertes ffmpeg", "Installed ffmpeg")) + "  ·  " + t.Folder;
        if (Mode != FfmpegMode.Custom && t is not null && !_app.ToolsAreBundled) Folder = t.Folder;
        foreach (var e in Encoders) e.Available = t?.HasEncoder(e.Kind) ?? false;
        Installations.Clear();
        foreach (var c in _app.Candidates.OrderByDescending(c => c.ParsedVersion ?? new Version(0, 0)).ThenByDescending(c => c.Bundled))
            Installations.Add(new InstallationItem(c.Tools.Folder, c.Tools.Version, c.Bundled,
                t is not null && string.Equals(c.Tools.Folder, t.Folder, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task ReloadAsync()
    {
        Busy = true;
        try
        {
            var t = await _app.EnsureToolsAsync(reload: true);
            Message = t is null ? L.T("Kein ffmpeg gefunden.", "No ffmpeg found.") : L.T($"ffmpeg {t.Version} aktiv.", $"ffmpeg {t.Version} active.");
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    private Task SearchAsync() => ReloadAsync();

    // Eingetragen oder gewählt werden darf auch ffmpeg.exe selbst: dann gilt ihr Ordner (ffprobe.exe muss daneben liegen).
    public static string FolderOf(string path)
    {
        var p = (path ?? "").Trim().Trim('"');
        return p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(p) is { Length: > 0 } dir ? dir : p;
    }

    // Zählt jede Wahl (Modus, Laden): ein langsames Laden von einem schlafenden NAS darf eine spätere Wahl nicht überschreiben.
    private int _choice;

    [RelayCommand]
    private async Task LoadAsync()
    {
        Folder = FolderOf(Folder);
        var folder = Folder;
        var mine = ++_choice;
        // Abseits der Oberfläche: ein schlafendes NAS ließe das Fenster sonst minutenlang hängen.
        var loaded = await Task.Run(() => FfmpegTools.TryLoadAsync(folder));
        if (mine != _choice) return;
        if (loaded is null)
        {
            var (hasFfmpeg, hasProbe) = await Task.Run(() => (File.Exists(Path.Combine(folder, "ffmpeg.exe")), File.Exists(Path.Combine(folder, "ffprobe.exe"))));
            var old = hasFfmpeg && hasProbe && await Task.Run(() => FfmpegTools.VersionOfAsync(folder)) is { } v && FfmpegTools.TooOld(v) ? v : null;
            var text = old is not null
                ? L.T($"Dieses ffmpeg ist zu alt (Version {old}). Gebraucht wird mindestens 4.4.", $"This ffmpeg is too old (version {old}). At least 4.4 is needed.")
                : hasFfmpeg && !hasProbe
                ? L.T($"Neben ffmpeg.exe fehlt ffprobe.exe (im Ordner {folder}). Beide gehören zusammen, z.B. aus demselben ZIP-Paket.",
                      $"ffprobe.exe is missing next to ffmpeg.exe (in the folder {folder}). Both belong together, e.g. from the same ZIP package.")
                : hasFfmpeg && hasProbe
                    ? L.T("ffmpeg.exe und ffprobe.exe liegen in diesem Ordner, ließen sich aber nicht starten. Ist es eine Windows-Version (64 Bit)?",
                          "ffmpeg.exe and ffprobe.exe are in this folder but could not be started. Is it a Windows build (64 bit)?")
                    : L.T("In diesem Ordner wurden ffmpeg und ffprobe nicht gefunden.", "ffmpeg and ffprobe were not found in this folder.");
            if (mine == _choice) Message = text;
            return;
        }
        // Übernommen wird der geprüfte Ordner, auch wenn das Feld inzwischen etwas anderes zeigt (getippt oder von Refresh gesetzt).
        Folder = folder;
        _app.Settings.FfmpegDir = folder;
        _app.Settings.FfmpegMode = FfmpegMode.Custom;
        _app.Save();
        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(IsCustom));
        OnPropertyChanged(nameof(ModeHint));
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        var dlg = new OpenFolderDialog { Title = L.T("Ordner mit ffmpeg.exe und ffprobe.exe wählen", "Choose the folder with ffmpeg.exe and ffprobe.exe") };
        if (Io.DirExistsQuick(Folder)) dlg.InitialDirectory = Folder;
        if (dlg.ShowDialog() != true) return;
        Folder = dlg.FolderName;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task BrowseFileAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = L.T("ffmpeg.exe wählen (ffprobe.exe muss im selben Ordner liegen)", "Choose ffmpeg.exe (ffprobe.exe must be in the same folder)"),
            Filter = "ffmpeg.exe|ffmpeg.exe" + L.T("|Programme (*.exe)|*.exe", "|Programs (*.exe)|*.exe"),
        };
        var start = FolderOf(Folder);
        if (start.Length > 0 && Io.DirExistsQuick(start)) dlg.InitialDirectory = start;
        if (dlg.ShowDialog() != true) return;
        if (!Path.GetFileName(dlg.FileName).Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
        {
            Message = L.T($"Bitte ffmpeg.exe wählen (gewählt: {Path.GetFileName(dlg.FileName)}).", $"Please choose ffmpeg.exe (chosen: {Path.GetFileName(dlg.FileName)}).");
            return;
        }
        Folder = dlg.FileName;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task UseInstallationAsync(InstallationItem? item)
    {
        if (item is null) return;
        if (item.Bundled)
        {
            Mode = FfmpegMode.Bundled;
            return;
        }
        Folder = item.Folder;
        await LoadAsync();
    }

    private FfmpegRelease? _offer;
    private bool _checkedThisSession;

    [ObservableProperty] private string _updateText = L.T("Noch nicht gesucht.", "Not checked yet.");
    [ObservableProperty] private bool _updateAvailable;

    /// <summary>Frage auf der Startseite; leer, wenn gerade nicht zu fragen ist.</summary>
    [ObservableProperty] private string _offerText = "";

    private string? _installed;
    [ObservableProperty] private bool _updating;
    [ObservableProperty] private double _updateProgress;

    [ObservableProperty] private string _bundledVersionText = "";

    public bool CanRollback => !string.IsNullOrWhiteSpace(_app.Settings.FfmpegUpdateDir) && !Updating;

    partial void OnUpdatingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanRollback));
        RefreshOffer();
    }

    partial void OnUpdateAvailableChanged(bool value) => RefreshOffer();

    public async Task CheckOnOpenAsync()
    {
        if (_checkedThisSession || App.ScreenshotFolder is not null) return;
        _checkedThisSession = true;
        await CheckUpdateAsync();
    }

    private async Task<FfmpegTools?> BundledToolsAsync()
    {
        var folder = await _app.EnsureBundledAsync();
        var t = folder is null ? null : await FfmpegTools.TryLoadAsync(folder);
        BundledVersionText = t is null ? "" : (string.IsNullOrWhiteSpace(_app.Settings.FfmpegUpdateDir)
            ? L.T($"Integriert: {t.Version}", $"Built-in: {t.Version}")
            : L.T($"Integriert (aktualisiert): {t.Version}", $"Built-in (updated): {t.Version}"));
        return t;
    }

    private static string DescribeOffer(FfmpegRelease offer, string? current) =>
        FfmpegUpdate.IsUpgradeToFull(offer, current) && FfmpegLocator.ParseVersion(current) is { } c && offer.Parsed == c
            ? L.T($"Update auf den vollen Build {offer.Version} verfügbar (AV1 über den Prozessor, HDR → SDR auf der Grafikkarte). Vor dem Umstellen wird geprüft, ob er alles kann, was Gimbo braucht.",
                  $"Update to the full build {offer.Version} available (AV1 on the processor, HDR → SDR on the graphics card). Before switching, it is checked that it can do everything Gimbo needs.")
            : L.T($"Neue Version {offer.Version} verfügbar. Vor dem Umstellen wird geprüft, ob sie alles kann, was Gimbo braucht.",
                  $"New version {offer.Version} available. Before switching, it is checked that it can do everything Gimbo needs.");

    /// <summary>Gefundenes Update, nach dem gefragt werden soll, samt installierter Version.</summary>
    public (string Version, string Installed)? Offer => _offer is { } o && UpdateAvailable && !Updating && _agreed != o.Version
        && FfmpegUpdate.ShouldAsk(o, _app.Settings.FfmpegRolledBack, _app.Settings.FfmpegSkipped, _app.Settings.FfmpegLaterUntilUtc, DateTime.UtcNow)
        ? (o.Version, _installed ?? "") : null;

    /// <summary>Den Hinweis auf der Startseite auf den jetzigen Stand bringen.</summary>
    public void RefreshOffer() => OfferText = Offer is { } o
        ? L.T($"ffmpeg {o.Version} ist verfügbar", $"ffmpeg {o.Version} is available") + (o.Installed.Length > 0 ? L.T($", installiert ist {o.Installed}.", $", installed is {o.Installed}.") : ".")
        : "";

    private static string Short(string? version) => FfmpegLocator.ParseVersion(version)?.ToString() ?? version ?? "";

    /// <summary>Die letzte stille Suche kam nicht durch.</summary>
    public bool QuietCheckFailed { get; private set; }

    public async Task CheckQuietAsync()
    {
        if (Updating) return;
        QuietCheckFailed = false;
        try
        {
            var current = await BundledToolsAsync();
            using var http = FfmpegUpdate.CreateClient();
            var offer = await FfmpegUpdate.CheckAsync(http);
            if (offer is null || !FfmpegUpdate.IsNewer(offer, current?.Version)) return;
            _offer = offer;
            _installed = Short(current?.Version);
            UpdateAvailable = true;
            RefreshOffer();
            UpdateText = _describeText = DescribeOffer(offer, current?.Version);
        }
        catch (Exception ex)
        {
            QuietCheckFailed = true;
            _app.WriteLog("ffmpeg-Update: taegliche Suche fehlgeschlagen: " + ex.Message);
        }
    }

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        if (Updating) return;
        // Ohne Netz sagt die Suche nichts über die schon gefundene Version: das Angebot bleibt.
        var known = UpdateAvailable ? _offer : null;
        var knownText = known is null ? "" : " " + _describeText;
        UpdateAvailable = false;
        UpdateText = L.T("Suche …", "Checking …");
        try
        {
            var current = await BundledToolsAsync();
            using var http = FfmpegUpdate.CreateClient();
            _offer = await FfmpegUpdate.CheckAsync(http);
            if (_offer is null) { UpdateText = L.T("Die Update-Quelle bietet gerade kein passendes ffmpeg-Paket an.", "The update source currently offers no suitable ffmpeg package."); return; }
            _installed = Short(current?.Version);
            UpdateAvailable = FfmpegUpdate.IsNewer(_offer, current?.Version);
            UpdateText = UpdateAvailable
                ? _describeText = DescribeOffer(_offer, current?.Version)
                : L.T($"Aktuell (neueste stabile Version: {_offer.Version}).", $"Up to date (newest stable version: {_offer.Version}).");
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            UpdateText = L.T("Update-Quelle nicht erreichbar (keine Internetverbindung?).", "Update source not reachable (no internet connection?).") + knownText;
            UpdateAvailable = known is not null;
            _app.WriteLog("ffmpeg-Update: Suche fehlgeschlagen: " + ex.Message);
        }
        catch (Exception ex)
        {
            // Breit fangen (z. B. JsonException bei kaputter Antwort, IO-Fehler), sonst bliebe "Suche …" stehen und die globale Fehlerbox erschiene.
            UpdateAvailable = known is not null;
            UpdateText = L.T("Update-Suche fehlgeschlagen: ", "Update check failed: ") + ex.Message + knownText;
            _app.WriteLog("ffmpeg-Update: Suche fehlgeschlagen: " + ex.Message);
        }
    }

    private string _describeText = "";

    /// <summary>Vor jedem ffmpeg-Update fragen: überspringen, später oder installieren.</summary>
    [RelayCommand]
    private void AskUpdate()
    {
        if (_offer is not { } offer || Updating) return;
        var installed = _installed is { Length: > 0 } v ? L.T($"Installiert ist {v}. ", $"Installed is {v}. ") : "";
        var choice = Dialog.Choose(L.T($"ffmpeg {offer.Version} installieren?\n\n{installed}Geladen wird der volle Windows-Build von Gyan Doshi über GitHub. Die Prüfsumme wird kontrolliert, die bisherige Version bleibt als Rückweg erhalten.",
                $"Install ffmpeg {offer.Version}?\n\n{installed}The full Windows build by Gyan Doshi is downloaded via GitHub. The checksum is verified and the previous version is kept as a way back."),
            DialogKind.Question, cancel: 1, L.T("Diese Version überspringen", "Skip this version"), L.T("Später", "Later"), L.T("Installieren", "Install"));
        if (choice == 2) Approve(offer.Version);
        else if (choice == 0) Skip(offer);
        else Later();
    }

    private void Skip(FfmpegRelease offer)
    {
        _agreed = null;
        _app.Settings.FfmpegSkipped = offer.Version;
        _app.Save();
        _app.WriteLog($"ffmpeg-Update: {offer.Version} übersprungen");
        RefreshOffer();
    }

    [RelayCommand]
    private void Later()
    {
        _agreed = null;
        _app.Settings.FfmpegLaterUntilUtc = DateTime.UtcNow + FfmpegUpdate.LaterFor;
        _app.Save();
        RefreshOffer();
    }

    // Version, der zugestimmt wurde: installiert wird sofort oder, wenn gerade gearbeitet wird, sobald nichts mehr läuft. Eine andere Version wird neu erfragt.
    private string? _agreed;

    public async void Approve(string version)
    {
        if (_offer is not { } offer || !UpdateAvailable || Updating) return;
        if (offer.Version != version) { AskUpdate(); return; }
        _agreed = version;
        RefreshOffer();
        try
        {
            if (!await InstallAgreedAsync())
                Tell(UpdateText = L.T($"ffmpeg {offer.Version} wird installiert, sobald nichts mehr bearbeitet wird.", $"ffmpeg {offer.Version} is installed as soon as nothing is being processed."), Controls.UiTone.Info);
        }
        catch (Exception ex)
        {
            _app.WriteLog("ffmpeg-Update fehlgeschlagen: " + ex.Message);
        }
    }

    private static void Tell(string text, Controls.UiTone tone) => (System.Windows.Application.Current?.MainWindow as MainWindow)?.ShowMessage(text, tone);

    /// <summary>Spielt das Update ein, dem zugestimmt wurde; im Dauerbetrieb auch zwischen zwei Durchläufen, der Lauf arbeitet mit dem bisherigen ffmpeg weiter. false: gerade nicht möglich, die Zustimmung bleibt.</summary>
    public async Task<bool> InstallAgreedAsync()
    {
        if (_offer is not { } offer || _agreed != offer.Version || !UpdateAvailable || Updating || !_app.MayAutoUpdate(agreed: true)) return false;
        _app.WriteLog($"ffmpeg-Update: auf {offer.Version}, zugestimmt");
        if (!await InstallCoreAsync()) return false;
        _agreed = null;
        RefreshOffer();
        Tell(UpdateAvailable ? UpdateText : L.T($"ffmpeg {offer.Version} ist aktiv.", $"ffmpeg {offer.Version} is active."), UpdateAvailable ? Controls.UiTone.Warn : Controls.UiTone.Ok);
        return true;
    }

    private bool Blocked() => !_app.MayAutoUpdate(ignoreUpdateBusy: true, agreed: true);

    private CancellationTokenSource? _updateCts;

    // Beim Beenden: nur das Laden abbrechen, das Umstellen danach dauert Sekunden und bleibt ganz.
    public void CancelUpdate() => _updateCts?.Cancel();

    /// <summary>false: Es wird gerade gearbeitet, später noch einmal.</summary>
    private async Task<bool> InstallCoreAsync()
    {
        if (_offer is null || Updating || Blocked()) return false;
        Updating = true;
        UpdateProgress = 0;
        var loading = L.T($"Lade ffmpeg {_offer.Version} von {_offer.Source} …", $"Downloading ffmpeg {_offer.Version} from {_offer.Source} …");
        UpdateText = loading;
        using var cts = new CancellationTokenSource();
        _updateCts = cts;
        try
        {
            var reference = await BundledToolsAsync();
            using var http = FfmpegUpdate.CreateClient();
            var progress = new Progress<double>(p => UpdateProgress = p * 100);
            var detail = new Progress<string>(d => UpdateText = loading + " " + d);
            var folder = await FfmpegUpdate.InstallAsync(http, _offer, AppState.FfmpegUpdateRoot, reference, progress, cts.Token, detail);
            _updateCts = null;
            if (Blocked())
            {
                try { Directory.Delete(folder, recursive: true); } catch { }
                UpdateText = L.T("Inzwischen wurde ein Vorgang gestartet, installiert wird danach.", "A task was started in the meantime, installing afterwards.");
                return false;
            }
            // Erst prüfen, dann umstellen: das Umstellen räumt die vorletzte Fassung weg, die für „Zurück“ bleiben soll.
            if (await FfmpegTools.TryLoadAsync(folder) is null)
            {
                try { Directory.Delete(folder, recursive: true); } catch { }
                UpdateText = L.T($"Die neue Version {_offer.Version} ließ sich nicht starten, die bisherige läuft weiter.",
                                 $"The new version {_offer.Version} could not be started, the previous one keeps running.");
                _app.WriteLog($"ffmpeg-Update: {_offer.Version} nicht ladbar, bisherige Fassung bleibt");
                return true;
            }
            var oldUpdate = _app.Settings.FfmpegUpdateDir;
            await _app.SwitchBundledAsync(folder, oldUpdate);
            // 4: Lässt sich die neue Fassung nicht laden (Virenscanner hält sie), fiele Gimbo still auf die integrierte zurück.
            if (!string.Equals(_app.BundledFolder, folder, StringComparison.OrdinalIgnoreCase))
            {
                await _app.SwitchBundledAsync(oldUpdate, "");
                await BundledToolsAsync();
                UpdateText = L.T($"Die neue Version {_offer.Version} ließ sich nicht starten, die bisherige läuft weiter.",
                                 $"The new version {_offer.Version} could not be started, the previous one keeps running.");
                _app.WriteLog($"ffmpeg-Update: {_offer.Version} nicht ladbar, bisherige Fassung bleibt");
                Refresh();
                return true;
            }
            _app.WriteLog($"ffmpeg-Update: integriertes ffmpeg ist jetzt {_offer.Version} ({folder})");
            UpdateAvailable = false;
            await BundledToolsAsync();
            UpdateText = L.T($"Aktualisiert auf {_offer.Version}. Die bisherige Version bleibt für „Zurück zur vorherigen“.",
                             $"Updated to {_offer.Version}. The previous version is kept for “Back to previous”.");
            Refresh();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            UpdateText = L.T("Update abgebrochen.", "Update cancelled.");
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            UpdateText = ex is InvalidOperationException ? ex.Message : L.T("Update fehlgeschlagen: ", "Update failed: ") + ex.Message;
            _app.WriteLog("ffmpeg-Update fehlgeschlagen: " + ex.Message);
        }
        finally
        {
            _updateCts = null;
            Updating = false;
            OnPropertyChanged(nameof(CanRollback));
        }
        return true;
    }

    [RelayCommand]
    private async Task RollbackAsync()
    {
        if (!CanRollback) return;
        if (_app.WorkInProgress)
        {
            UpdateText = L.T("Gerade wird gearbeitet. Bitte danach zurückstellen.", "Work is in progress. Please switch back afterwards.");
            return;
        }
        Updating = true;
        try
        {
            var leaving = (await BundledToolsAsync())?.Version;
            await _app.SwitchBundledAsync(_app.Settings.FfmpegPreviousDir, "");
            _app.Settings.FfmpegRolledBack = leaving ?? "";
            _app.Save();
            var t = await BundledToolsAsync();
            _app.WriteLog($"ffmpeg-Update: zurueck zur vorherigen Version {t?.Version}");
            UpdateText = L.T($"Zurück auf {t?.Version}.", $"Back to {t?.Version}.");
            _offer = null;
            _agreed = null;
            UpdateAvailable = false;
            Refresh();
        }
        finally
        {
            Updating = false;
            OnPropertyChanged(nameof(CanRollback));
        }
    }

    [RelayCommand]
    private async Task TestAsync(EncoderItem item)
    {
        var t = _app.Tools ?? await _app.EnsureToolsAsync();
        if (t is null) { item.TestResult = L.T("ffmpeg nicht geladen", "ffmpeg not loaded"); return; }
        item.TestResult = L.T("teste ...", "testing ...");
        var (ok, msg) = await t.TestEncoderAsync(item.Kind);
        item.TestOk = ok;
        item.TestResult = ok ? L.T("funktioniert auf diesem PC", "works on this PC") : msg;
    }
}
