using FilmKonverter.App.Services;
using FilmKonverter.Core.Jobs;
using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Tests;

/// <summary>Fehlersuche Runde 8: Anzeige des Laufs (Ring, Karte und Menü am Infobereich, Kennzahlen) und Rechtsklick-Aufträge.</summary>
public sealed class Runde8AnzeigeTests
{
    private static ProgressInfo Pi(double fraction, double eta = 100) => new(fraction, 0, 0, 0, 1, 0, 0, 0, eta, 0, false);

    // ---------------- T1: Anteil der Datei je Laufart ----------------

    [Fact]
    public void Komprimieren_zaehlt_nur_das_Kodieren_die_Pruefung_danach_haelt_den_Wert()
    {
        var f = RunProgress.SlotFraction(RunKind.Library, "Encoding", Pi(0.4), 0);
        Assert.Equal(0.4, f, 6);
        f = RunProgress.SlotFraction(RunKind.Library, "Encoding", Pi(1), f);
        // Prüfung nach dem Kodieren beginnt wieder bei 0 %: der Anteil bleibt bei „fertig kodiert“.
        Assert.Equal(1, RunProgress.SlotFraction(RunKind.Library, "Decode", Pi(0.1), f), 6);
        // Probeläufe der Zielqualität zählen nicht.
        Assert.Equal(0, RunProgress.SlotFraction(RunKind.Queue, "Zielqualität CQ 27 · 1/3", Pi(0.7), 0), 6);
        Assert.Equal(0.3, RunProgress.SlotFraction(RunKind.Queue, "Encoding", Pi(0.3), 0), 6);
    }

    [Theory]
    [InlineData(RunKind.Verify, "Decode")]
    [InlineData(RunKind.TouchUp, "Bereinigen")]
    [InlineData(RunKind.TouchUpDryRun, "Cleaning")]
    [InlineData(RunKind.Test, "CQ27")]
    public void Pruefen_Nachbessern_und_Test_stehen_nicht_mehr_auf_null(RunKind kind, string stage)
    {
        Assert.Equal(0.55, RunProgress.SlotFraction(kind, stage, Pi(0.55), 0), 6);
        // Unbestimmter Fortschritt (-1) oder 0 lässt den bisherigen Wert stehen.
        Assert.Equal(0.55, RunProgress.SlotFraction(kind, stage, Pi(-1), 0.55), 6);
        Assert.Equal(0.55, RunProgress.SlotFraction(kind, stage, Pi(0), 0.55), 6);
    }

    [Fact]
    public void Testmodus_zaehlt_ueber_alle_Ausschnitte_statt_je_Ausschnitt_von_vorn()
    {
        // Drei Ausschnitte: der zweite zur Hälfte fertig = halbe Datei.
        Assert.Equal(0.5, RunProgress.ClipFraction(1, 3, 0.5), 6);
        Assert.Equal(0, RunProgress.ClipFraction(0, 3, -1), 6);
        Assert.Equal(1, RunProgress.ClipFraction(2, 3, 1), 6);
        Assert.Equal(-1, RunProgress.ClipFraction(0, 0, 0.5), 6);
        var pi = Pi(0.1) with { FileFraction = RunProgress.ClipFraction(2, 4, 0.1) };
        Assert.Equal(0.525, RunProgress.SlotFraction(RunKind.Test, "CQ30", pi, 0.5), 6);
        // Ohne Angabe bleibt es beim Anteil der Stufe.
        Assert.Equal(-1, Pi(0.2).FileFraction);
    }

    // ---------------- T3: abgebrochen ist nicht erledigt ----------------

    [Fact]
    public void Abgebrochene_Datei_zaehlt_nicht_als_erledigt()
    {
        var t = new RunTally();
        t.Count(new FileEnd(Outcome.Cancelled, "Abgebrochen."));
        Assert.Equal(0, t.Done);
        // Ring und Karte: eine abgebrochene einzelne Datei steht nicht auf 100 %.
        Assert.Equal(0, RunTexts.ListPercent(t.Done, 0, 1));

        t.Count(new FileEnd(Outcome.Encoded, "", 100));
        t.Count(new FileEnd(Outcome.Skipped, ""));
        t.Count(new FileEnd(Outcome.Cancelled, ""));
        Assert.Equal(2, t.Done);
        // Anteile der Kennzahlen ergeben zusammen 100 %.
        Assert.Equal(t.Done, t.New + t.Ok + t.Skipped + t.Other + t.Errors);
        // Zusammenfassungen ändern sich nicht: Abgebrochenes stand dort nie.
        Assert.StartsWith("1 komprimiert · 0 bereits vorhanden · 1 übersprungen · 0 Fehler", RunTexts.SummaryLine(RunKind.Library, t, null));
        Assert.Equal("Angehalten.", RunTexts.FinishStatus(RunKind.Queue, cancelled: true, t, new RunCounters()));
    }

    // ---------------- T4: Restzeit ohne Wartezeiten ----------------

    [Fact]
    public void Uhr_steht_solange_keine_Datei_laeuft()
    {
        // So wie AppTrayHost sie führt: läuft nur in der Phase „Läuft“.
        var c = new RunClock();
        var t = TimeSpan.Zero;
        void Phase(TrayPhase p) => c.SetPaused(t, p != TrayPhase.Running);

        c.Restart(t, paused: true); // Lauf beginnt mit der Suche, noch keine Datei
        t += TimeSpan.FromMinutes(2);
        Phase(TrayPhase.Running);
        t += TimeSpan.FromMinutes(30);
        Phase(TrayPhase.Waiting); // Zeitfenster zu: 10 Stunden warten
        t += TimeSpan.FromHours(10);
        Phase(TrayPhase.Running);
        t += TimeSpan.FromMinutes(5);
        Assert.Equal(TimeSpan.FromMinutes(35), c.Elapsed(t));

        // 3,5 von 10 Dateien in 35 Minuten Arbeit → noch 65 Minuten (mit den 10 Stunden Warten wären es über 20 Stunden).
        Assert.Equal(65 * 60, TrayEstimate.Remaining(10, 3, [(0.5, 100)], c.Elapsed(t))!.Value, 3);
    }

    // ---------------- T6, T7, T8: Phase, Menüzeile, Startphase ----------------

    [Fact]
    public void Menue_zeigt_Wartet_statt_Laeuft()
    {
        var s = new TrayState { Phase = TrayPhase.Waiting, Done = 120, Total = 120 };
        Assert.Equal("Wartet · 120 / 120", s.MenuStatus);
        Assert.Equal("Wartet", s.PhaseText);
    }

    [Fact]
    public void Startphase_zeigt_keine_Zahlen_des_vorigen_Laufs()
    {
        var old = new TrayState
        {
            Phase = TrayPhase.Starting, Profile = "Neu", Done = 120, Total = 120, ListPercent = 100, RemainingSeconds = 50,
            Counts = new RunCounts(57, 3, 2, 1, "83,71 GB"), Slots = [new TraySlot("a.mkv", 50, false, 1, "", 10)],
        };
        var s = old.WithoutOldRun();
        Assert.Equal((0, 0, 0d), (s.Done, s.Total, s.ListPercent));
        Assert.Null(s.RemainingSeconds);
        Assert.Empty(s.Slots);
        Assert.False(s.Counts.Any);
        Assert.False(s.Counts.HasGain);
        Assert.Equal("Neu", s.Profile);
        Assert.Equal("Lauf wird vorbereitet …", s.FilesText);
        Assert.Equal("Startet …", s.MenuStatus);
        // Im Lauf bleibt alles stehen.
        var running = old with { Phase = TrayPhase.Running };
        Assert.Same(running, running.WithoutOldRun());
    }

    [Fact]
    public void Alle_Dateien_einzeln_angehalten_ist_wie_Pause()
    {
        Assert.Equal(TrayPhase.Ready, TrayState.PhaseOf(false, false, false, 0, 0));
        Assert.Equal(TrayPhase.Starting, TrayState.PhaseOf(true, false, false, 0, 0));
        Assert.Equal(TrayPhase.Waiting, TrayState.PhaseOf(true, true, false, 0, 0));
        Assert.Equal(TrayPhase.Running, TrayState.PhaseOf(true, true, false, 2, 1));
        Assert.Equal(TrayPhase.Paused, TrayState.PhaseOf(true, true, false, 2, 2));
        Assert.Equal(TrayPhase.Paused, TrayState.PhaseOf(true, true, true, 2, 0));
    }

    [Fact]
    public void Einzeln_angehaltene_Datei_ohne_Restzeit()
    {
        var held = new TraySlot("a.mkv", 40, false, 3.9, "141 fps", -1, Paused: true);
        Assert.Equal("angehalten", held.Detail);
        Assert.Equal("40\u00A0%", held.PercentText);
        Assert.Contains("noch", new TraySlot("b.mkv", 40, false, 3.9, "141 fps", 457).Detail);
        // Nur noch zwei Dateien offen, eine davon angehalten (Restzeit -1): keine Restzeit für den ganzen Lauf,
        // die angehaltene wird nicht von selbst fertig.
        Assert.Null(TrayEstimate.Remaining(5, 3, [(0.4, -1), (0.7, 120)], TimeSpan.FromMinutes(40)));
        Assert.Equal(300, TrayEstimate.Remaining(5, 3, [(0.4, 300), (0.7, 120)], TimeSpan.FromMinutes(40))!.Value, 3);
    }

    // ---------------- S8: Rechtsklick-Aufträge ----------------

    private static readonly (string, string)[] Roots =
    [
        (@"C:\Medien\Quelle", @"D:\Ziel"),
        (@"\\SERVER\Downloads", @"\\SERVER\Downloads\Komprimiert"),
    ];

    // Nachgebildetes Nachsehen über eine Markierungsdatei: Z:\ ist \\SERVER\Downloads.
    private static string? FakeRelative(string path, string folder)
    {
        static string Unc(string p) => p.StartsWith(@"Z:\", StringComparison.OrdinalIgnoreCase) ? @"\\SERVER\Downloads\" + p[3..] : p;
        var a = Unc(path).TrimEnd('\\');
        var b = folder.TrimEnd('\\');
        if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) return "";
        return a.StartsWith(b + @"\", StringComparison.OrdinalIgnoreCase) ? a[(b.Length + 1)..] : null;
    }

    private static string? NoOutput(string input, string output) => null;

    private static string? OutputByText(string input, string output) =>
        Library.Scanner.IsInside(output, input) ? output : null;

    [Fact]
    public void Profil_auch_bei_anderer_Schreibweise_gefunden()
    {
        var calls = new List<string>();
        string? Rel(string p, string f)
        {
            if (f == @"\\SERVER\Downloads") calls.Add(p);
            return FakeRelative(p, f);
        }

        var m = QueueSelection.Match([@"Z:\Film.mkv", @"Z:\Serien\A\S01E01.mkv", @"Z:\Serien\A\S01E02.mkv"], Roots, Rel, NoOutput);
        Assert.NotNull(m);
        Assert.Equal(1, m.Index);
        // In der Schreibweise des Profils, sonst ließe die Warteschlange die Einträge aus.
        Assert.Equal([@"\\SERVER\Downloads\Film.mkv", @"\\SERVER\Downloads\Serien\A\S01E01.mkv", @"\\SERVER\Downloads\Serien\A\S01E02.mkv"], m.Sources);
        // Je Ordner nur einmal nachgesehen (jedes Nachsehen legt eine Markierungsdatei an).
        Assert.Equal([@"Z:\", @"Z:\Serien\A"], calls);

        // Der Quellordner selbst.
        Assert.Equal([@"\\SERVER\Downloads"], QueueSelection.Match([@"Z:\"], Roots, FakeRelative, NoOutput)!.Sources);
    }

    [Fact]
    public void Gleiche_Schreibweise_ohne_Nachsehen_und_gewaehltes_Profil_zuerst()
    {
        var m = QueueSelection.Match([@"C:\Medien\Quelle\Film.mkv"], Roots, (_, _) => throw new InvalidOperationException("nicht nötig"), NoOutput);
        Assert.Equal(0, m!.Index);
        Assert.Equal([@"C:\Medien\Quelle\Film.mkv"], m.Sources);
        // Nicht in einem Quellordner: kein Profil (dann über Konvertieren).
        Assert.Null(QueueSelection.Match([@"E:\Anderswo\Film.mkv"], Roots, FakeRelative, NoOutput));
        // Teils drin, teils nicht: kein Profil.
        Assert.Null(QueueSelection.Match([@"Z:\Film.mkv", @"E:\Anderswo\Film.mkv"], Roots, FakeRelative, NoOutput));
    }

    [Fact]
    public void Was_im_Zielordner_liegt_wird_gleich_abgelehnt()
    {
        var m = QueueSelection.Match([@"\\SERVER\Downloads\Komprimiert\Film.mkv", @"\\SERVER\Downloads\Neu.mkv"], Roots, FakeRelative, OutputByText);
        Assert.Equal(1, m!.Index);
        Assert.Equal([@"\\SERVER\Downloads\Neu.mkv"], m.Sources);
        Assert.Equal([@"\\SERVER\Downloads\Komprimiert\Film.mkv"], m.InOutput);
        // Auch in anderer Schreibweise ausgewählt.
        var z = QueueSelection.Match([@"Z:\Komprimiert"], Roots, FakeRelative, OutputByText);
        Assert.Empty(z!.Sources);
        Assert.Single(z.InOutput);
    }
}
