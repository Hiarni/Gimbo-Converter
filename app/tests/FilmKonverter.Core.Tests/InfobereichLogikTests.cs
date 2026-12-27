using FilmKonverter.App.Services;

namespace FilmKonverter.Core.Tests;

/// <summary>Logik des Infobereichs (Symbol am Leben halten, Lage von Karte und Hinweis, Restzeit, Benachrichtigungen),
/// ohne Fenster, ohne echtes Symbol und ohne echte Benachrichtigung.</summary>
public class InfobereichLogikTests
{
    private sealed class FakeShell : IShellIconCalls
    {
        public bool Exists;          // Symbol liegt wirklich im Infobereich
        public bool ExplorerUp = true;
        public bool AddTimesOut;     // NIM_ADD meldet Fehler, legt aber trotzdem an
        public readonly List<string> Calls = [];

        public bool Add()
        {
            Calls.Add("add");
            if (!ExplorerUp) return false;
            if (Exists) return false; // doppelt anlegen geht nicht
            Exists = true;
            return !AddTimesOut;
        }

        public bool Modify()
        {
            Calls.Add("modify");
            return ExplorerUp && Exists;
        }

        public bool Delete()
        {
            Calls.Add("delete");
            var had = Exists;
            Exists = false;
            return ExplorerUp && had;
        }

        public void SetVersion() => Calls.Add("version");
    }

    private sealed class Harness
    {
        public readonly FakeShell Shell = new();
        public TimeSpan Now;
        public TimeSpan? Next = TimeSpan.MinValue; // MinValue = nie geplant
        public readonly List<bool> Events = [];
        public readonly List<string> Logs = [];
        public readonly TrayIconKeeper Keeper;

        public Harness()
        {
            Keeper = new TrayIconKeeper(Shell, () => Now, d => Next = d) { Log = Logs.Add };
            Keeper.AddedChanged += Events.Add;
        }

        /// <summary>Zeit bis zum geplanten Versuch vorlaufen lassen und ihn ausführen.</summary>
        public void Tick()
        {
            Assert.True(Next is { } d && d > TimeSpan.Zero, "kein Versuch geplant");
            Now += Next!.Value;
            Keeper.Retry();
        }
    }

    [Fact]
    public void Symbol_wird_angelegt_und_gemeldet()
    {
        var h = new Harness();
        h.Keeper.SetWanted(true);
        Assert.True(h.Keeper.Added);
        Assert.True(h.Shell.Exists);
        Assert.Equal(new[] { true }, h.Events);
        Assert.Contains("version", h.Shell.Calls);
        Assert.Null(h.Next);
    }

    [Fact]
    public void Fehlgeschlagenes_Anlegen_wird_wiederholt_erst_schnell_dann_langsam()
    {
        var h = new Harness();
        h.Shell.ExplorerUp = false;
        h.Keeper.SetWanted(true);
        Assert.True(h.Keeper.Wanted);
        Assert.False(h.Keeper.Added);
        Assert.Empty(h.Events);
        Assert.Equal(TrayIconKeeper.FastRetry, h.Next);
        Assert.Single(h.Logs); // nur einmal ins Protokoll

        // Zwei Minuten lang alle 2 Sekunden …
        while (h.Now < TrayIconKeeper.FastPhase - TrayIconKeeper.FastRetry)
        {
            h.Tick();
            Assert.Equal(TrayIconKeeper.FastRetry, h.Next);
        }
        h.Tick();
        h.Tick();
        // … danach alle 30 Sekunden.
        Assert.Equal(TrayIconKeeper.SlowRetry, h.Next);
        Assert.Single(h.Logs);

        // Explorer ist da: nächster Versuch gelingt, Fenster erfährt es.
        h.Shell.ExplorerUp = true;
        h.Tick();
        Assert.True(h.Keeper.Added);
        Assert.Equal(new[] { true }, h.Events);
        Assert.Null(h.Next);
        Assert.Equal(2, h.Logs.Count);
    }

    [Fact]
    public void Zeitueberschreitung_beim_Anlegen_aber_Symbol_da_wird_uebernommen()
    {
        var h = new Harness();
        h.Shell.AddTimesOut = true;
        h.Keeper.SetWanted(true);
        Assert.True(h.Keeper.Added); // per NIM_MODIFY erkannt, kein Geistersymbol neben einem zweiten
        Assert.Equal(new[] { "add", "modify", "version" }, h.Shell.Calls);
        Assert.Null(h.Next);
    }

    [Fact]
    public void Explorer_Neustart_legt_Symbol_neu_an_ohne_Meldung_ans_Fenster()
    {
        var h = new Harness();
        h.Keeper.SetWanted(true);
        h.Events.Clear();
        h.Shell.Exists = false; // Explorer weg und wieder da
        h.Shell.Calls.Clear();
        h.Keeper.TaskbarCreated();
        Assert.Equal("delete", h.Shell.Calls[0]); // Rest vorher entfernen, Ergebnis egal
        Assert.True(h.Shell.Exists);
        Assert.True(h.Keeper.Added);
        Assert.Empty(h.Events); // war da, ist da
    }

    [Fact]
    public void Explorer_Neustart_nach_gescheitertem_ersten_Anlegen_legt_an()
    {
        var h = new Harness();
        h.Shell.ExplorerUp = false;
        h.Keeper.SetWanted(true);
        Assert.False(h.Keeper.Added);
        h.Shell.ExplorerUp = true;
        h.Keeper.TaskbarCreated();
        Assert.True(h.Keeper.Added);
        Assert.Equal(new[] { true }, h.Events);
        Assert.Null(h.Next);
    }

    [Fact]
    public void Explorer_Neustart_ohne_Wunsch_legt_nichts_an()
    {
        var h = new Harness();
        h.Keeper.TaskbarCreated();
        Assert.Empty(h.Shell.Calls);
        Assert.False(h.Shell.Exists);
    }

    [Fact]
    public void Ende_entfernt_Symbol_auch_wenn_Anlegen_scheinbar_scheiterte()
    {
        var h = new Harness();
        h.Shell.ExplorerUp = false;
        h.Keeper.SetWanted(true);
        // Explorer legt das Symbol doch noch an (spät beantwortetes NIM_ADD).
        h.Shell.ExplorerUp = true;
        h.Shell.Exists = true;
        h.Keeper.Dispose();
        Assert.False(h.Shell.Exists);
        Assert.Null(h.Next);
    }

    [Fact]
    public void Ende_ohne_Wunsch_ruft_nichts()
    {
        var h = new Harness();
        h.Keeper.Dispose();
        Assert.Empty(h.Shell.Calls);
    }

    [Fact]
    public void Abschalten_waehrend_neuer_Versuche_beendet_Versuche()
    {
        var h = new Harness();
        h.Shell.ExplorerUp = false;
        h.Keeper.SetWanted(true);
        Assert.NotNull(h.Next);
        h.Keeper.SetWanted(false);
        Assert.Null(h.Next);
        Assert.Contains("delete", h.Shell.Calls);
        h.Shell.Calls.Clear();
        h.Keeper.Retry();
        Assert.Empty(h.Shell.Calls);
    }

    [Fact]
    public void Verschwundenes_Symbol_beim_Auffrischen_wird_gemeldet_und_neu_versucht()
    {
        var h = new Harness();
        h.Keeper.SetWanted(true);
        h.Events.Clear();
        h.Shell.ExplorerUp = false; // Explorer abgestürzt
        h.Shell.Exists = false;
        h.Keeper.Refresh();
        Assert.False(h.Keeper.Added);
        Assert.Equal(new[] { false }, h.Events);
        Assert.Equal(TrayIconKeeper.FastRetry, h.Next);
        h.Shell.ExplorerUp = true;
        h.Keeper.TaskbarCreated();
        Assert.True(h.Keeper.Added);
        Assert.Equal(new[] { false, true }, h.Events);
    }

    private static readonly TrayNative.Rect Screen = TrayNative.Rect.Of(0, 0, 1920, 1080);
    private const int W = 360, H = 200, M = 20, Gap = 10;

    private static TrayNative.Rect Card(TrayNative.Point p) => TrayNative.Rect.Of(p.X + M, p.Y + M, p.X + W - M, p.Y + H - M);

    [Fact]
    public void Feste_Taskleiste_unten_wie_bisher_am_Arbeitsbereich()
    {
        var work = TrayNative.Rect.Of(0, 0, 1920, 1032);
        var icon = TrayNative.Rect.Of(1700, 1040, 1724, 1064);
        var bar = new TrayNative.Taskbar(TrayNative.Rect.Of(0, 1032, 1920, 1080), TrayNative.Edge.Bottom, false);
        var p = TrayPlacement.Place(Screen, work, bar, icon, TrayNative.Point.Of(1712, 1052), false, W, H, M, Gap);
        Assert.Equal(1032 - Gap, Card(p).Bottom);
        Assert.Equal(1712, (Card(p).Left + Card(p).Right) / 2);
        // Ohne Angaben von Windows (null) dasselbe.
        Assert.Equal(p, TrayPlacement.Place(Screen, work, null, icon, TrayNative.Point.Of(1712, 1052), false, W, H, M, Gap));
    }

    public static TheoryData<TrayNative.Edge> Edges => new() { TrayNative.Edge.Bottom, TrayNative.Edge.Top, TrayNative.Edge.Left, TrayNative.Edge.Right };

    [Theory]
    [MemberData(nameof(Edges))]
    public void Ausgeblendete_Taskleiste_Karte_deckt_weder_Symbol_noch_Taskleiste(TrayNative.Edge edge)
    {
        const int t = 48;
        var barRect = edge switch
        {
            TrayNative.Edge.Top => TrayNative.Rect.Of(0, 0, 1920, t),
            TrayNative.Edge.Left => TrayNative.Rect.Of(0, 0, t, 1080),
            TrayNative.Edge.Right => TrayNative.Rect.Of(1920 - t, 0, 1920, 1080),
            _ => TrayNative.Rect.Of(0, 1080 - t, 1920, 1080),
        };
        var icon = edge switch
        {
            TrayNative.Edge.Top => TrayNative.Rect.Of(1700, 12, 1724, 36),
            TrayNative.Edge.Left => TrayNative.Rect.Of(12, 900, 36, 924),
            TrayNative.Edge.Right => TrayNative.Rect.Of(1920 - 36, 900, 1920 - 12, 924),
            _ => TrayNative.Rect.Of(1700, 1080 - 36, 1724, 1080 - 12),
        };
        var center = TrayNative.Point.Of((icon.Left + icon.Right) / 2, (icon.Top + icon.Bottom) / 2);
        var bar = new TrayNative.Taskbar(barRect, edge, true);
        foreach (var anchor in new TrayNative.Rect?[] { icon, null })
        foreach (var corner in new[] { false, true })
        {
            // Automatisch ausgeblendet: Arbeitsbereich = ganzer Bildschirm.
            var card = Card(TrayPlacement.Place(Screen, Screen, bar, anchor, center, corner, W, H, M, Gap));
            Assert.False(card.Intersects(barRect), $"{edge} {anchor is null} {corner}: Karte über der Taskleiste");
            Assert.False(card.Intersects(icon), $"{edge}: Karte über dem Symbol");
            Assert.True(card.Left >= 0 && card.Top >= 0 && card.Right <= 1920 && card.Bottom <= 1080, $"{edge}: außerhalb");
            switch (edge)
            {
                case TrayNative.Edge.Top: Assert.Equal(t + Gap, card.Top); break;
                case TrayNative.Edge.Left: Assert.Equal(t + Gap, card.Left); break;
                case TrayNative.Edge.Right: Assert.Equal(1920 - t - Gap, card.Right); break;
                default: Assert.Equal(1080 - t - Gap, card.Bottom); break;
            }
        }
    }

    [Fact]
    public void Ausgeblendete_Taskleiste_ohne_Angabe_von_Windows_richtet_sich_nach_dem_Symbol()
    {
        // Windows meldet nichts (z. B. Taskleiste auf anderem Bildschirm): Seite nach dem Symbol, Kante am Symbol.
        var icon = TrayNative.Rect.Of(1700, 1050, 1724, 1074);
        var card = Card(TrayPlacement.Place(Screen, Screen, null, icon, TrayNative.Point.Of(1712, 1062), false, W, H, M, Gap));
        Assert.Equal(1050 - Gap, card.Bottom);
        Assert.False(card.Intersects(icon));
    }

    [Fact]
    public void Taskleiste_eines_anderen_Bildschirms_zaehlt_nicht()
    {
        var other = new TrayNative.Taskbar(TrayNative.Rect.Of(-1920, 0, -1872, 1080), TrayNative.Edge.Left, true);
        var work = TrayNative.Rect.Of(0, 0, 1920, 1032);
        var p = TrayPlacement.Place(Screen, work, other, null, TrayNative.Point.Of(1919, 1031), true, W, H, M, Gap);
        Assert.Equal(1032 - Gap, Card(p).Bottom);
        Assert.Equal(1920 - Gap, Card(p).Right);
    }

    [Fact]
    public void Anker_mitten_auf_dem_Bildschirm_wird_nicht_beachtet()
    {
        var work = TrayNative.Rect.Of(0, 0, 1920, 1032);
        var odd = TrayNative.Rect.Of(900, 100, 924, 124); // zu weit oben, Karte passte nicht darüber
        var p = TrayPlacement.Place(Screen, work, null, odd, TrayNative.Point.Of(912, 1000), false, W, H, M, Gap);
        Assert.Equal(1032 - Gap, Card(p).Bottom);
    }

    [Fact]
    public void Laufzeit_ohne_Pausen_und_je_Durchlauf()
    {
        var c = new RunClock();
        var t = TimeSpan.Zero;
        Assert.Null(c.Elapsed(t));
        c.Restart(t, paused: false);
        t += TimeSpan.FromMinutes(10);
        c.SetPaused(t, true);
        t += TimeSpan.FromHours(3); // Pause zählt nicht
        Assert.Equal(TimeSpan.FromMinutes(10), c.Elapsed(t));
        c.SetPaused(t, false);
        t += TimeSpan.FromMinutes(5);
        Assert.Equal(TimeSpan.FromMinutes(15), c.Elapsed(t));
        // Dauerbetrieb: neuer Durchlauf beginnt bei null.
        c.Restart(t, paused: false);
        t += TimeSpan.FromMinutes(1);
        Assert.Equal(TimeSpan.FromMinutes(1), c.Elapsed(t));
        // Durchlauf beginnt pausiert (z. B. automatisch pausiert): steht bis zum Weiterlaufen.
        c.Restart(t, paused: true);
        t += TimeSpan.FromMinutes(7);
        Assert.Equal(TimeSpan.Zero, c.Elapsed(t));
        c.Stop();
        Assert.Null(c.Elapsed(t));
    }

    [Fact]
    public void Restzeit_aus_Tempo_und_begrenzt()
    {
        var one = new List<(double, double)> { (0.5, 100) };
        // Zu früh: keine Zahl.
        Assert.Null(TrayEstimate.Remaining(10, 3, one, TimeSpan.FromMinutes(4)));
        Assert.Null(TrayEstimate.Remaining(10, 2, one, TimeSpan.FromMinutes(30)));
        // 3,5 von 10 in 35 Minuten → 6,5 übrig → 65 Minuten.
        Assert.Equal(65 * 60, TrayEstimate.Remaining(10, 3, one, TimeSpan.FromMinutes(35))!.Value, 3);
        // Nur noch die laufende Datei: deren eigene Restzeit.
        Assert.Equal(100, TrayEstimate.Remaining(4, 3, one, null));
        // Unsinnig große Werte werden begrenzt.
        Assert.Equal(TrayEstimate.MaxSeconds, TrayEstimate.Remaining(1_000_000_000, 3, [(0.0000001, -1)], TimeSpan.FromMinutes(5)));
        Assert.Equal(TrayEstimate.MaxSeconds, TrayEstimate.Remaining(4, 3, [(0.1, 1e300)], null));
    }

    [Theory]
    [InlineData(1e12)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.MaxValue)]
    public void Restzeit_Text_wirft_bei_riesigen_Werten_nicht(double seconds)
    {
        var s = new TrayState { Phase = TrayPhase.Running, RemainingSeconds = seconds };
        var text = s.RemainingText(new DateTime(2026, 12, 2, 12, 0, 0));
        Assert.False(string.IsNullOrEmpty(text));
        Assert.DoesNotContain("--:--", text);
    }

    [Fact]
    public void Sofort_erledigte_Dateien_kuerzen_die_Restzeit_nicht_unter_die_laufende_Datei()
    {
        // 990 von 1000 in 5 Minuten als vorhanden abgehakt, eine Kodierung braucht noch 28 Minuten.
        Assert.Equal(28 * 60, TrayEstimate.Remaining(1000, 990, [(0.07, 28 * 60)], TimeSpan.FromMinutes(5))!.Value, 3);
    }

    [Theory]
    [InlineData(TrayNative.Edge.Top, 1)]
    [InlineData(TrayNative.Edge.Bottom, -1)]
    public void Gestapelte_Hinweise_wachsen_von_der_Taskleiste_weg(TrayNative.Edge edge, int sign)
    {
        var work = Screen;
        if (edge == TrayNative.Edge.Top) work.Top += 48; else work.Bottom -= 48;
        TrayNative.Point At(int stack) => TrayPlacement.Place(Screen, work, null, null, TrayNative.Point.Of(Screen.Right - 1, Screen.Bottom - 1), true, W, H, M, Gap, stack);
        Assert.Equal(At(0).Y + sign * 100, At(100).Y);
        Assert.Equal(At(0).X, At(100).X);
    }

    [Fact]
    public void Hinweise_ersetzen_ihresgleichen_und_bleiben_bei_drei()
    {
        static string Key(string x) => x.Split(':')[0];
        Assert.Empty(NoticeRules.Make(["a:1", "b:1"], Key, "c"));
        Assert.Equal(["file:1"], NoticeRules.Make(["file:1", "b:1", "c:1"], Key, "file"));
        Assert.Equal(["a:1"], NoticeRules.Make(["a:1", "b:1", "c:1"], Key, "d"));
        // Ohne Schlüssel ersetzt nichts, nur die älteste weicht.
        Assert.Equal([":1"], NoticeRules.Make([":1", ":2", ":3"], Key, ""));
    }

    [Fact]
    public void Dringender_Hinweis_wartet_nicht_auf_das_Ende_des_Vollbilds_und_der_Stapel_bleibt_im_Bild()
    {
        Assert.True(NoticeRules.Hold(fullScreen: true, urgent: false));
        Assert.False(NoticeRules.Hold(fullScreen: true, urgent: true));
        Assert.False(NoticeRules.Hold(fullScreen: false, urgent: false));

        Assert.Equal(1, NoticeRules.TooMany([246, 246, 246], 672, 10));
        Assert.Equal(0, NoticeRules.TooMany([246, 246, 246], 1032, 10));
        Assert.Equal(0, NoticeRules.TooMany([900], 672, 10));
        Assert.Equal(0, NoticeRules.TooMany([], 672, 10));
    }

    [Fact]
    public void Linksklick_zeigt_und_schliesst_die_Karte()
    {
        var c = new TrayClicks();
        Assert.Equal(TrayClicks.Action.ShowCard, c.LeftUp(cardOpen: false, menuOpen: false));
        Assert.Equal(TrayClicks.Action.HideCard, c.LeftUp(cardOpen: true, menuOpen: false));
    }

    [Fact]
    public void Linksklick_bei_offenem_Menue_zeigt_keine_Karte() =>
        Assert.Equal(TrayClicks.Action.None, new TrayClicks().LeftUp(cardOpen: false, menuOpen: true));

    [Fact]
    public void Doppelklick_oeffnet_das_Fenster_und_das_zweite_Loslassen_oeffnet_die_Karte_nicht_wieder()
    {
        var c = new TrayClicks();
        // Windows: Loslassen, Doppelklick, Loslassen
        Assert.Equal(TrayClicks.Action.ShowCard, c.LeftUp(false, false));
        Assert.Equal(TrayClicks.Action.Open, c.DoubleClick());
        Assert.Equal(TrayClicks.Action.None, c.LeftUp(false, false));
        // danach wieder normal
        Assert.Equal(TrayClicks.Action.ShowCard, c.LeftUp(false, false));
    }
}
