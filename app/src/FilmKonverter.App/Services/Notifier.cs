using System.Runtime.InteropServices;
using System.Windows.Threading;
using FilmKonverter.Core.Util;

namespace FilmKonverter.App.Services;

public enum NoticeKind
{
    Info,
    Done,
    Warning,
    Error,
    Update,
}

/// <summary>Ein Hinweis an den Nutzer. Folder: Zielordner für den Knopf „Zielordner“.</summary>
public sealed record Notice(NoticeKind Kind, string Title, string Text)
{
    public RunCounts? Counts { get; init; }
    public string Folder { get; init; } = "";
    public bool CanInstallUpdate { get; init; }
    public string Version { get; init; } = "";
    public DateTime Time { get; init; } = DateTime.Now;

    /// <summary>Gleicher Schlüssel ersetzt den älteren Hinweis; leer: eigene Karte.</summary>
    public string ReplaceKey { get; init; } = "";

    /// <summary>Sofort zeigen, auch bei Vollbild: die Warnung vor dem Standby käme sonst erst nach dem Aufwachen.</summary>
    public bool Urgent { get; init; }

    public const string ReplaceFile = "file", ReplaceUpdate = "update", ReplaceFfmpeg = "ffmpeg";

    /// <summary>ffmpeg-Update: der Hinweis fragt selbst, „Installieren“ ist die Zustimmung.</summary>
    public bool AsksForFfmpeg => ReplaceKey == ReplaceFfmpeg;

    public static Notice Ffmpeg(string version, string installed) =>
        new(NoticeKind.Update, L.T($"ffmpeg {version} verfügbar", $"ffmpeg {version} available"),
            (installed.Length > 0 ? L.T($"Installiert ist {installed}. ", $"Installed is {installed}. ") : "") + L.T("Jetzt laden und einsetzen?", "Download and use it now?")) { ReplaceKey = ReplaceFfmpeg, Version = version };

    public static Notice From(string title, string text, bool warning)
    {
        var prefix = App.Title + " – ";
        var t = title.StartsWith(prefix, StringComparison.Ordinal) ? title[prefix.Length..] : title;
        if (t.Length > 0) t = char.ToUpper(t[0], L.Culture) + t[1..];
        var update = L.T("Neue Version verfügbar: ", "New version available: ");
        if (text.StartsWith(update, StringComparison.Ordinal))
            return new Notice(NoticeKind.Update, update.TrimEnd(' ', ':'), text[update.Length..]) { ReplaceKey = ReplaceUpdate };
        if (!warning) return new Notice(NoticeKind.Info, t, text);
        var error = title.Contains(L.T("Fehler", "error"), StringComparison.OrdinalIgnoreCase);
        return new Notice(error ? NoticeKind.Error : NoticeKind.Warning, t, text);
    }
}

/// <summary>Hinweise als eigene Karten unten rechts, höchstens drei übereinander; Knöpfe und Klicks kommen als Aktion zurück.</summary>
public sealed class Notifier : IDisposable
{
    public const string ActionOpen = "open", ActionFolder = "folder", ActionUpdate = "update", ActionInstall = "install",
        ActionFfmpeg = "ffmpeg", ActionFfmpegLater = "ffmpeg-later", ActionFfmpegView = "ffmpeg-view";

    private readonly Action<string, string> _activated;
    private readonly Dispatcher _dispatcher;
    private readonly List<NoticeWindow> _open = [];
    private readonly List<Notice> _waiting = [];
    private readonly DispatcherTimer _retry;
    private bool _disposed;

    public Notifier(Action<string, string> activated)
    {
        _activated = activated;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _retry = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, (_, _) => ShowWaiting(), _dispatcher);
        _retry.Stop();
    }

    public void Show(Notice n)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(() => Show(n));
            return;
        }
        if (_disposed || App.ScreenshotFolder is not null) return;
        // Vollbild (Film, Spiel, Präsentation): erst danach zeigen, in der Reihenfolge, in der sie kamen.
        NoticeRules.Make(_waiting, w => w.ReplaceKey, n.ReplaceKey).ForEach(w => _waiting.Remove(w));
        _waiting.Add(n);
        _retry.Start();
        ShowWaiting();
    }

    private void ShowWaiting()
    {
        if (_disposed) { _retry.Stop(); return; }
        var full = FullScreen();
        var due = _waiting.Where(w => !NoticeRules.Hold(full, w.Urgent)).ToList();
        due.ForEach(w => _waiting.Remove(w));
        if (_waiting.Count == 0) _retry.Stop();
        foreach (var n in due) ShowWindow(n);
    }

    /// <summary>Knöpfe eines Hinweises (Beschriftung, Aktion). Der letzte ist der Hauptknopf.</summary>
    public static List<(string Label, string Action)> Buttons(Notice n)
    {
        var list = new List<(string, string)>();
        switch (n.Kind)
        {
            case NoticeKind.Update when n.AsksForFfmpeg:
                list.Add((L.T("Später", "Later"), ActionFfmpegLater));
                list.Add((L.T("Installieren", "Install"), ActionFfmpeg));
                break;
            case NoticeKind.Update:
                list.Add((L.T("Ansehen", "View"), ActionUpdate));
                if (n.CanInstallUpdate) list.Add((L.T("Aktualisieren", "Update now"), ActionInstall));
                break;
            case NoticeKind.Done or NoticeKind.Warning or NoticeKind.Error:
                if (n.Folder.Length > 0) list.Add((L.T("Zielordner", "Target folder"), ActionFolder));
                list.Add((L.T("Öffnen", "Open"), ActionOpen));
                break;
        }
        return list;
    }

    private void ShowWindow(Notice n)
    {
        try
        {
            foreach (var old in NoticeRules.Make(_open, w => w.Notice.ReplaceKey, n.ReplaceKey)) old.Close();
            NoticeWindow? w = null;
            w = new NoticeWindow(n, action => { w!.Close(); _activated(action, n.AsksForFfmpeg ? n.Version : n.Folder); });
            w.Closed += (_, _) => { _open.Remove(w); Stack(); };
            w.SizeChanged += (_, _) => Stack();
            _open.Add(w);
            w.ShowInCorner();
            Stack();
        }
        catch (Exception ex)
        {
            Log("Hinweis konnte nicht gezeigt werden: " + ex.Message);
        }
    }

    // Die älteste Karte liegt unten, jede neue darüber.
    private void Stack()
    {
        double up = 0;
        var shown = _open.Where(w => w.IsVisible).ToList();
        if (NoticeRules.TooMany([.. shown.Select(w => w.CardHeight)], System.Windows.SystemParameters.WorkArea.Height - 24, 10) > 0)
        {
            // Closed ordnet neu. Nicht direkt: Stack läuft auch aus dem Layout heraus.
            _dispatcher.BeginInvoke(shown[0].Close);
        }
        foreach (var w in shown)
        {
            w.StackOffset = up;
            up += w.CardHeight + 10;
        }
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    private static bool FullScreen()
    {
        try { return SHQueryUserNotificationState(out var state) == 0 && state is (2 or 3 or 4); }
        catch { return false; }
    }

    /// <summary>Protokoll (das Programm setzt AppState.WriteLog).</summary>
    public Action<string>? LogSink { get; set; }

    private void Log(string text)
    {
        try { LogSink?.Invoke(text); } catch { }
    }

    public void Dispose()
    {
        _disposed = true;
        _retry.Stop();
        foreach (var w in _open.ToList()) w.Close();
    }
}
