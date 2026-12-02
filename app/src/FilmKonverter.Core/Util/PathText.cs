namespace FilmKonverter.Core.Util;

public static class PathText
{
    // Trenner am Ende weg, aber nie vom Wurzelordner: TrimEnd('\\') machte aus "M:\" "M:", und "M:" ist laufwerksrelativ
    // (der aktuelle Ordner auf M:), Path.Combine("M:", "Serie") ergaebe "M:Serie". "\\nas\freigabe\" wird "\\nas\freigabe".
    public static string TrimEnd(string path)
    {
        if (string.IsNullOrEmpty(path)) return path;
        var p = path;
        while (true)
        {
            var t = Path.TrimEndingDirectorySeparator(p);
            if (t.Length == p.Length) return p;
            p = t;
        }
    }
}
