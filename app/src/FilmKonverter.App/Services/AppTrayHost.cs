using System.ComponentModel;
using System.Text.RegularExpressions;
using FilmKonverter.App.ViewModels;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.Services;

/// <summary>Verbindet Karte und Menü am Infobereich mit dem Programm (Lauf, Einstellungen, Fenster).</summary>
internal sealed class AppTrayHost : ITrayHost
{
    private readonly App _app;
    private readonly AppState _state;
    // Laufzeit des aktuellen Durchlaufs, in der wirklich eine Datei lief (im Dauerbetrieb je Durchlauf neu), für die Restzeit.
    private readonly RunClock _clock = new();

    public AppTrayHost(App app, AppState state)
    {
        _app = app;
        _state = state;
        state.Run.PropertyChanged += OnRunChanged;
    }

    private static TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64);

    private void OnRunChanged(object? sender, PropertyChangedEventArgs e)
    {
        var run = _state.Run;
        switch (e.PropertyName)
        {
            case nameof(RunViewModel.IsRunning):
                if (run.IsRunning) _clock.Restart(Now, !run.Working);
                else _clock.Stop();
                break;
            case nameof(RunViewModel.RunTitle):
                // Neuer Durchlauf (Dauerbetrieb): Zähler beginnen bei null, also auch die Uhr.
                if (run.IsRunning) _clock.Restart(Now, !run.Working);
                break;
            case nameof(RunViewModel.Working):
                // Steht still bei Pause und solange keine Datei läuft (Zeitfenster, NAS, Suche, Warten auf den nächsten Durchlauf).
                _clock.SetPaused(Now, !run.Working);
                break;
        }
    }

    public TrayState State() => Snapshot(_state, _clock.Elapsed(Now));

    /// <summary>Momentaufnahme aus dem Programmzustand (auch für den Screenshot-Modus mit Beispieldaten).</summary>
    /// <param name="elapsed">Laufzeit des Durchlaufs ohne Pausen (für die Restzeit), null wenn unbekannt</param>
    public static TrayState Snapshot(AppState app, TimeSpan? elapsed)
    {
        var run = app.Run;
        var s = app.Settings;
        var busy = run.Slots.Where(x => x.Busy).ToList();
        var phase = TrayState.PhaseOf(run.IsBusy, run.IsRunning, run.IsPaused, busy.Count, busy.Count(x => x.Paused));
        var compress = run.Kind is RunKind.Library or RunKind.Queue;
        // Profil und Ziel des Laufs selbst (nicht aus dem Titel gelesen: ein Profilname mit „ · “ passte dort nicht).
        var runProfile = run.IsBusy ? run.RunProfile : null;
        var profile = runProfile?.Name ?? s.SelectedProfile;
        var target = runProfile?.OutputDir is { Length: > 0 } o ? o : s.FindProfile(s.SelectedProfile)?.OutputDir;
        var other = app.Convert.IsRunning ? L.T("Konvertieren läuft gerade.", "Converting is in progress.")
            : app.Repair.IsRunning ? L.T("Reparieren läuft gerade.", "Repairing is in progress.")
            : "";
        var last = !run.IsBusy && run.RunTitle != L.T("Bereit", "Ready") ? run.RunTitle : "";
        // Ohne Lauf eine Fehlermeldung zeigen (z. B. Start nicht möglich: ffmpeg fehlt, Encoder-Test gescheitert), sonst den Status.
        var status = run.IsBusy ? (busy.Count > 0 ? "" : run.StatusText) : run.ErrorText.Length > 0 ? run.ErrorText : run.StatusText;
        return new TrayState
        {
            Phase = phase,
            Stage = (busy.FirstOrDefault(x => x.HasStage && !x.Paused) ?? busy.FirstOrDefault(x => x.HasStage))?.StageName ?? "",
            AutoPaused = run.AutoPaused,
            Profile = profile,
            ListPercent = run.ListPercent,
            Done = run.Done,
            Total = run.Total,
            // Einzeln angehaltene Dateien ohne eigene Restzeit: sie werden nicht von selbst fertig.
            RemainingSeconds = phase == TrayPhase.Running
                ? TrayEstimate.Remaining(run.Total, run.Done, busy.Select(x => (x.Fraction, x.Paused ? -1 : x.EtaSeconds)).ToList(), elapsed)
                : null,
            Slots = busy.Select(x => new TraySlot(x.CurrentName, x.StagePercent, x.StageIndeterminate || !x.HasStage, x.Speed, x.FpsText, x.Paused ? -1 : x.EtaSeconds, x.Paused)).ToList(),
            Counts = new RunCounts(run.CountNew, run.CountOk, run.CountSkipped, run.CountErrors, run.GainText, compress),
            Status = status,
            LastRun = last,
            Update = ShortUpdate(run.UpdateNotice),
            OtherWork = other,
            CanStart = run.StartCommand.CanExecute(null),
            CanPause = run.PauseCommand.CanExecute(null),
            CanStop = run.StopAfterCurrentCommand.CanExecute(null) && !run.StopRequested,
            CanCancel = run.CancelCommand.CanExecute(null),
            PauseOnUse = s.PauseWhenUserActive,
            AfterRun = s.AfterRun,
            Profiles = s.Profiles.Select(p => p.Name).ToList(),
            CanSwitchProfile = !run.IsBusy,
            HasTarget = !string.IsNullOrWhiteSpace(target),
        }.WithoutOldRun();
    }

    /// <summary>„Neue Version verfügbar: Gimbo 2.6.0 (Einstellungen → …) · ffmpeg 8.1 (…). Installiert …“ → ohne Klammern und Nachsatz.</summary>
    private static string ShortUpdate(string notice)
    {
        if (notice.Length == 0) return "";
        var s = Regex.Replace(notice, @"\s*\([^)]*\)", "");
        var end = s.IndexOf(". ", StringComparison.Ordinal);
        return (end > 0 ? s[..end] : s).TrimEnd('.');
    }

    public string TargetFolder()
    {
        var s = _state.Settings;
        if (_state.Run.IsBusy && _state.Run.RunProfile?.OutputDir is { Length: > 0 } running) return running;
        return s.FindProfile(s.SelectedProfile)?.OutputDir ?? "";
    }

    public void Open() => _app.ShowMainWindow();

    private static void Exec(System.Windows.Input.ICommand cmd)
    {
        if (cmd.CanExecute(null)) cmd.Execute(null);
    }

    public void Start() => Exec(_state.Run.StartCommand);

    // pause: was der Eintrag beim Öffnen des Menüs versprach. Hat Gimbo inzwischen selbst pausiert (Pause bei PC-Nutzung),
    // darf „Pause“ nicht umschalten und fortsetzen.
    public void PauseResume(bool pause)
    {
        var run = _state.Run;
        // Alle laufenden Dateien einzeln angehalten (die Karte zeigt „Pausiert“): „Fortsetzen“ setzt sie fort, statt den Lauf
        // zusätzlich anzuhalten.
        var busy = run.Slots.Where(x => x.Busy).ToList();
        var filesPaused = !run.IsPaused && busy.Count > 0 && busy.All(x => x.Paused);
        if (!pause && filesPaused)
        {
            foreach (var slot in busy)
                if (run.PauseFileCommand.CanExecute(slot)) run.PauseFileCommand.Execute(slot);
            return;
        }
        if (pause == (run.IsPaused || filesPaused)) return;
        Exec(run.PauseCommand);
    }

    public void StopAfterCurrent() => Exec(_state.Run.StopAfterCurrentCommand);

    public void Cancel() => Exec(_state.Run.CancelCommand);

    public void SetPauseOnUse(bool on) => _state.SettingsPage.PauseWhenUserActive = on;

    // Nur die Einstellung; ausgelöst wird die Aktion wie bisher erst am Ende eines Laufs (mit 60 Sekunden zum Abbrechen).
    public void SetAfterRun(AfterRunAction action) => _state.SettingsPage.AfterRun = action;

    public void SelectProfile(string name)
    {
        if (_state.Run.IsBusy) return;
        var p = _state.Profiles.Items.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (p is not null) _state.Profiles.Selected = p;
    }

    public void OpenTargetFolder() => OpenFolder(TargetFolder());

    public static void OpenFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch
        {
        }
    }

    public void OpenLog()
    {
        var dir = _state.Store.LogFolder;
        var f = Path.Combine(dir, $"{DateTime.Now:yyyy-MM-dd}.log");
        try
        {
            if (File.Exists(f)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true });
            else OpenFolder(dir);
        }
        catch
        {
            OpenFolder(dir);
        }
    }

    public void OpenConvert() => (_app.MainWindow as MainWindow)?.ShowPageFromTray(typeof(Pages.ConvertPage));

    public void Exit() => _app.ExitApp();
}
