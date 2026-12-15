namespace FilmKonverter.Core.Encoding;

public static class HevcLevel
{
    public sealed record Level(string Name, int Idc);

    // Br: höchste Datenrate im Main Tier in kbit/s.
    private static readonly (Level L, long Ps, long Sr, long Br)[] Table =
    [
        (new("4.1", 123), 2_228_224, 133_693_440, 20_000),
        (new("5.0", 150), 8_912_896, 267_386_880, 25_000),
        (new("5.1", 153), 8_912_896, 534_773_760, 40_000),
        (new("5.2", 156), 8_912_896, 1_069_547_520, 60_000),
        (new("6.1", 183), 35_651_584, 2_139_095_040, 120_000),
        (new("6.2", 186), 35_651_584, 4_278_190_080, 240_000),
    ];

    /// <param name="kbit">Datenrate des Videos, 0: unbekannt (zählt dann nicht).</param>
    public static Level For(int width, int height, double fps, double kbit = 0)
    {
        long ps = (long)Math.Max(1, width) * Math.Max(1, height);
        var f = fps is > 0 and < 1000 ? fps : 30;
        foreach (var (l, maxPs, maxSr, maxBr) in Table)
            if (ps <= maxPs && ps * f <= maxSr && kbit <= maxBr) return l;
        return Table[^1].L;
    }

    public static double FpsFor(Media.StreamInfo video)
    {
        var avg = Util.Fmt.ParseRate(video.AvgFrameRate);
        if (avg > 0) return avg;
        var r = Util.Fmt.ParseRate(video.RFrameRate);
        return r is > 0 and <= 240 ? r : 30;
    }

    public const int HighestTrusted = 153;

    public static Level? FixFor(Media.MediaInfo media)
    {
        if (media.Video is not { CodecName: "hevc" } v || v.Level <= HighestTrusted) return null;
        // Mit Datenrate: ein 1080p60-Clip mit 100 Mbit/s bräuchte mehr als 4.1, ein niedrigeres Label ließe Player ruckeln.
        // Nur eine gemessene Rate: die Schätzung aus der Dateigröße zählte den Ton (TrueHD, DTS-HD) mit.
        var target = For(v.Width, v.Height, FpsFor(v), v.KnownRateKbit ?? 0);
        return v.Level > target.Idc ? target : null;
    }

    public static string Text(int idc) => (idc / 30.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    public static (int W, int H) Fit(int width, int height, int maxW, int maxH)
    {
        if (maxW <= 0 || maxH <= 0 || (width <= maxW && height <= maxH)) return (width, height);
        var s = Math.Min(maxW / (double)width, maxH / (double)height);
        return ((int)Math.Round(width * s / 2) * 2, (int)Math.Round(height * s / 2) * 2);
    }
}
