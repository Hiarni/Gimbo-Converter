using System.Buffers.Binary;

namespace FilmKonverter.Core.Tests;

internal static class DolbyVisionClip
{
    /// <summary>Trägt in eine MP4 mit HEVC (hvc1, moov am Ende) die Dolby-Vision-Kennung ein (dvvC, Profil 8.1). Das Bild selbst hat keine DV-Daten.</summary>
    public static void Mark(string file)
    {
        var data = File.ReadAllBytes(file).ToList();
        string[] path = ["moov", "trak", "mdia", "minf", "stbl", "stsd", "hvc1", "hvcC"];
        var bytes = data.ToArray();
        var boxes = new List<int>();
        int start = 0, end = bytes.Length;
        foreach (var name in path)
        {
            var at = start;
            while (System.Text.Encoding.ASCII.GetString(bytes, at + 4, 4) != name)
            {
                at += Size(bytes, at);
                if (at >= end) throw new InvalidOperationException(name + " fehlt");
            }
            boxes.Add(at);
            end = at + Size(bytes, at);
            start = at + name switch { "stsd" => 16, "hvc1" => 86, _ => 8 };
        }
        byte[] box = [0, 0, 0, 32, .. "dvvC"u8, 1, 0, 8 << 1, 1 << 3 | 5, 1 << 4, .. new byte[19]];
        foreach (var at in boxes.SkipLast(1)) BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(at), Size(bytes, at) + box.Length);
        File.WriteAllBytes(file, [.. bytes[..end], .. box, .. bytes[end..]]);
    }

    private static int Size(byte[] b, int at) => BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(at));
}
