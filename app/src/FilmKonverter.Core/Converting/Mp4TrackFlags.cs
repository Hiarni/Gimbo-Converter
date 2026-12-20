using System.Buffers.Binary;

namespace FilmKonverter.Core.Converting;

/// <summary>Setzt in einer fertigen MP4 das enabled-Kennzeichen (tkhd, Bit 0) der Untertitelspuren wie geplant: der mov-Muxer schaltet je Typ
/// die erste Spur ein, wenn keine „default“ ist, und ffmpeg hat dafür keine Option. Geändert wird nur ein Byte je Spur an Ort und Stelle.
/// Untertitel erkennt der Patcher an stsd (tx3g/wvtt/stpp), nicht am Handler: die Kapitel-Spur von ffmpeg ist auch eine Text-Spur.</summary>
public static class Mp4TrackFlags
{
    private static readonly HashSet<string> SubtitleEntries = new(StringComparer.Ordinal) { "tx3g", "wvtt", "stpp" };

    /// <summary>Obergrenze für die moov-Box, die im Speicher gelesen wird (auch lange Filme liegen weit darunter).</summary>
    private const long MaxMoov = 256L * 1024 * 1024;

    private readonly record struct Box(string Type, long Start, long PayloadStart, long End);

    /// <summary>Schaltet die Untertitelspuren aus, deren Eintrag in <paramref name="enabled"/> false ist (Reihenfolge wie in der Datei).
    /// false, wenn die Datei nicht wie erwartet aussieht oder die Zahl der Spuren nicht passt; sie bleibt dann unverändert.</summary>
    public static bool ApplySubtitleEnabled(string file, IReadOnlyList<bool> enabled)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            if (Scan(fs) is not ({ } moovStart, { } data, { } flags) || flags.Count != enabled.Count) return false;
            for (var i = 0; i < flags.Count; i++)
            {
                var pos = flags[i];
                if (enabled[i] || (data[pos] & 1) == 0) continue;
                fs.Position = moovStart + pos;
                fs.WriteByte((byte)(data[pos] & ~1));
            }
            fs.Flush(true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Kennzeichen „enabled“ aller Untertitelspuren in Dateireihenfolge; null, wenn die Datei nicht lesbar ist.</summary>
    public static List<bool>? SubtitleEnabled(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Scan(fs) is (_, { } data, { } flags) ? flags.Select(p => (data[p] & 1) != 0).ToList() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    // Liest moov und liefert die Lage des letzten Flag-Bytes im tkhd jeder Untertitelspur (bezogen auf den moov-Anfang).
    private static (long MoovStart, byte[] Data, List<long> Flags)? Scan(FileStream fs)
    {
        var moov = TopLevel(fs).FirstOrDefault(b => b.Type == "moov");
        if (moov.Type is null || moov.End - moov.Start > MaxMoov) return null;
        var data = new byte[moov.End - moov.Start];
        fs.Position = moov.Start;
        fs.ReadExactly(data);
        var flags = new List<long>();
        foreach (var trak in Children(data, moov.PayloadStart - moov.Start, data.Length).Where(b => b.Type == "trak"))
        {
            var tkhd = Children(data, trak.PayloadStart, trak.End).FirstOrDefault(b => b.Type == "tkhd");
            if (tkhd.Type is null || tkhd.End - tkhd.PayloadStart < 4) return null;
            if (SampleEntry(data, trak) is { } e && SubtitleEntries.Contains(e)) flags.Add(tkhd.PayloadStart + 3);
        }
        return (moov.Start, data, flags);
    }

    // trak → mdia → minf → stbl → stsd: Typ des ersten Eintrags (Version/Flags 4, Anzahl 4, dann Größe 4 und Typ 4).
    private static string? SampleEntry(byte[] data, Box trak)
    {
        var box = trak;
        foreach (var type in new[] { "mdia", "minf", "stbl", "stsd" })
        {
            box = Children(data, box.PayloadStart, box.End).FirstOrDefault(b => b.Type == type);
            if (box.Type is null) return null;
        }
        var p = box.PayloadStart + 8;
        if (p + 8 > box.End) return null;
        return System.Text.Encoding.ASCII.GetString(data, (int)p + 4, 4);
    }

    private static List<Box> TopLevel(FileStream fs)
    {
        var list = new List<Box>();
        var header = new byte[16];
        long pos = 0, len = fs.Length;
        while (pos + 8 <= len)
        {
            fs.Position = pos;
            fs.ReadExactly(header, 0, 8);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            var type = System.Text.Encoding.ASCII.GetString(header, 4, 4);
            var payload = pos + 8;
            if (size == 1)
            {
                if (pos + 16 > len) break;
                fs.ReadExactly(header, 8, 8);
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(8));
                payload = pos + 16;
            }
            else if (size == 0) size = len - pos;
            if (size < payload - pos || pos + size > len) break;
            list.Add(new Box(type, pos, payload, pos + size));
            pos += size;
        }
        return list;
    }

    private static IEnumerable<Box> Children(byte[] data, long start, long end)
    {
        var pos = start;
        while (pos + 8 <= end)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)pos));
            var type = System.Text.Encoding.ASCII.GetString(data, (int)pos + 4, 4);
            var payload = pos + 8;
            if (size == 1)
            {
                if (pos + 16 > end) yield break;
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan((int)pos + 8));
                payload = pos + 16;
            }
            else if (size == 0) size = end - pos;
            if (size < payload - pos || pos + size > end) yield break;
            yield return new Box(type, pos, payload, pos + size);
            pos += size;
        }
    }
}
