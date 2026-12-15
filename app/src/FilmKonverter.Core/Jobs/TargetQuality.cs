using FilmKonverter.Core.Settings;
using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Jobs;

public enum TargetQualityOutcome
{
    // Ein Wert im Suchbereich erreicht das Ziel (Offset kann 0 sein).
    Found,
    // Selbst der Profilwert erreicht das Ziel nicht: Profilwert.
    NotReached,
    // Eine Probe ist gescheitert oder nicht messbar: Profilwert.
    Failed,
}

public sealed record TargetQualityStep(int Offset, double Ssim);

public sealed record TargetQualityResult(TargetQualityOutcome Outcome, int Offset, double? Ssim, IReadOnlyList<TargetQualityStep> Steps)
{
    public int Probes => Steps.Count;

    // Grund, wenn eine Probe mit einem Fehler abbrach (sonst null): erscheint in der Anzeige statt eines stillen Abbruchs.
    public string? Reason { get; init; }
}

public sealed record ProbeClip(double Start, double Length);

public static class TargetQuality
{
    public const double ClipSeconds = 10;

    public const int MaxProbes = 4;

    // Sucht den größten Offset in [0, range], bei dem measure(offset) ≥ target bleibt (größerer Offset = sparsamer, SSIM fällt).
    // Halbierung über range + 2 Möglichkeiten (0 … range und "keiner"): bei range 8 reichen 4 Proben für ein exaktes Ergebnis.
    // measure liefert null, wenn eine Probe scheitert: dann Failed (der Aufrufer nimmt den Profilwert).
    public static async Task<TargetQualityResult> SearchAsync(int range, double target, Func<int, CancellationToken, Task<double?>> measure,
        int maxProbes = MaxProbes, CancellationToken ct = default)
    {
        range = Math.Max(0, range);
        var steps = new List<TargetQualityStep>();
        var lo = -1;
        double? loSsim = null;
        var hi = range + 1;
        while (hi - lo > 1 && steps.Count < Math.Max(1, maxProbes))
        {
            ct.ThrowIfCancellationRequested();
            var mid = lo + (hi - lo) / 2;
            if (mid < 0) mid = 0;
            double? v;
            string? reason = null;
            try { v = await measure(mid, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException) { v = null; reason = ex.Message; }
            // Scheitert eine spätere Probe, gilt der schon gemessene gute Wert (sicherer als der Profilwert).
            if (v is not double s || double.IsNaN(s))
                return lo >= 0 ? new TargetQualityResult(TargetQualityOutcome.Found, lo, loSsim, steps)
                               : new TargetQualityResult(TargetQualityOutcome.Failed, 0, null, steps) { Reason = reason };
            steps.Add(new TargetQualityStep(mid, s));
            if (s >= target) { lo = mid; loSsim = s; }
            else hi = mid;
        }
        if (lo >= 0) return new TargetQualityResult(TargetQualityOutcome.Found, lo, loSsim, steps);
        // Nicht bis zum Profilwert gekommen (Probenzahl erschöpft) oder der Profilwert selbst verfehlt das Ziel.
        var atZero = steps.FirstOrDefault(s => s.Offset == 0);
        return atZero is not null
            ? new TargetQualityResult(TargetQualityOutcome.NotReached, 0, atZero.Ssim, steps)
            : new TargetQualityResult(TargetQualityOutcome.NotReached, 0, null, steps);
    }

    // Bis zu drei Ausschnitte, gleichmäßig über die Datei verteilt (bei 1/4, 2/4, 3/4); kurze Dateien bekommen weniger und kürzere.
    public static List<ProbeClip> Clips(double duration, double clipSeconds = ClipSeconds)
    {
        var list = new List<ProbeClip>();
        if (duration < 4) return list;
        var n = duration >= 90 ? 3 : duration >= 40 ? 2 : 1;
        var len = Math.Min(clipSeconds, Math.Max(3, duration / (2 * n)));
        for (var i = 0; i < n; i++)
        {
            var start = Math.Max(0, duration * (i + 1) / (n + 1) - len / 2);
            if (start + len > duration) start = Math.Max(0, duration - len);
            list.Add(new ProbeClip(Math.Round(start, 3), len));
        }
        return list;
    }

    public static string Text(Profile chosen, TargetQualityResult r, double target, double seconds)
    {
        var t = target.ToString("0.000", Fmt.De);
        var took = L.T($" · {r.Probes} Proben, {Fmt.Time(seconds)}", $" · {r.Probes} probes, {Fmt.Time(seconds)}");
        return r.Outcome switch
        {
            TargetQualityOutcome.Found => L.T($"{chosen.QualityValueText} gewählt (SSIM {r.Ssim!.Value.ToString("0.000", Fmt.De)} ≥ {t})", $"{chosen.QualityValueText} chosen (SSIM {r.Ssim!.Value.ToString("0.000", Fmt.De)} ≥ {t})") + took,
            TargetQualityOutcome.NotReached when r.Ssim is double s => L.T($"Ziel {t} schon beim Profilwert verfehlt (SSIM {s.ToString("0.000", Fmt.De)}), bleibt bei {chosen.QualityValueText}", $"Target {t} already missed at the profile value (SSIM {s.ToString("0.000", Fmt.De)}), stays at {chosen.QualityValueText}") + took,
            TargetQualityOutcome.NotReached => L.T($"Ziel {t} nicht erreicht, bleibt bei {chosen.QualityValueText}", $"Target {t} not reached, stays at {chosen.QualityValueText}") + took,
            _ when r.Reason is { Length: > 0 } why => L.T($"Suche nicht möglich ({why}), bleibt bei {chosen.QualityValueText}", $"Search not possible ({why}), stays at {chosen.QualityValueText}"),
            _ => L.T($"Suche nicht möglich, bleibt bei {chosen.QualityValueText}", $"Search not possible, stays at {chosen.QualityValueText}"),
        };
    }
}
