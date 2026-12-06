namespace FilmKonverter.Core.Util;

public static class PathText
{
    /// <summary>Derselbe Ordner (Schreibweise, Groß/klein und Trenner am Ende egal).</summary>
    public static bool Same(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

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
