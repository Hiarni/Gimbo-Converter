using FilmKonverter.Core.Media;

namespace FilmKonverter.Core.Tests;

/// <summary>
/// ffmpeg/ffprobe als Bash-Skript um die echten Programme ($REAL). Unter Linux direkt ausführbar,
/// unter Windows über die Attrappe FakeFfmpeg.exe (als ffmpeg.exe/ffprobe.exe kopiert), die das Skript mit Git Bash startet.
/// </summary>
internal static class ScriptFfmpeg
{
    private static readonly Lazy<string?> Bash = new(FindGitBash);

    /// <summary>Grund zum Überspringen, falls die Skripte hier nicht laufen können; sonst null.</summary>
    public static string? Unavailable =>
        !OperatingSystem.IsWindows() ? null
        : Bash.Value is null ? "Git Bash fehlt (für die Skript-Attrappe von ffmpeg unter Windows)"
        : !File.Exists(FakeExe) ? "FakeFfmpeg.exe fehlt im Testordner"
        : null;

    private static string FakeExe => Path.Combine(AppContext.BaseDirectory, "FakeFfmpeg.exe");

    /// <summary>Legt in <paramref name="dir"/> die Skripte an; null als Rumpf = echtes Programm unverändert aufrufen.</summary>
    public static async Task<FfmpegTools> CreateAsync(string dir, FfmpegTools real, string? ffmpegBody = null, string? ffprobeBody = null)
    {
        var reason = Unavailable;
        Skip.If(reason is not null, reason);
        Directory.CreateDirectory(dir);
        foreach (var (name, realPath, body) in new[] { ("ffmpeg", real.FfmpegPath, ffmpegBody), ("ffprobe", real.FfprobePath, ffprobeBody) })
        {
            // Bash verträgt kein CR; die Rümpfe stammen aus Quelltext mit CRLF.
            var bashReal = OperatingSystem.IsWindows() ? realPath.Replace('\\', '/') : realPath;
            var text = ("#!/bin/bash\nREAL='" + bashReal + "'\n" + (body ?? "exec \"$REAL\" \"$@\"") + "\n").Replace("\r\n", "\n");
            if (OperatingSystem.IsWindows())
            {
                File.WriteAllText(Path.Combine(dir, name + ".sh"), text);
                File.Copy(FakeExe, Path.Combine(dir, name + ".exe"));
            }
            else
            {
                var path = Path.Combine(dir, name);
                File.WriteAllText(path, text);
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
        if (OperatingSystem.IsWindows())
        {
            // Der Programmstarter (apphost) sucht seine DLL und Laufzeitangaben unter dem ursprünglichen Namen daneben.
            foreach (var f in new[] { "FakeFfmpeg.dll", "FakeFfmpeg.runtimeconfig.json", "FakeFfmpeg.deps.json" })
                if (File.Exists(Path.Combine(AppContext.BaseDirectory, f))) File.Copy(Path.Combine(AppContext.BaseDirectory, f), Path.Combine(dir, f));
            File.WriteAllText(Path.Combine(dir, "bash.txt"), Bash.Value);
        }
        return await FfmpegTools.TryLoadAsync(dir) ?? throw new InvalidOperationException("Skript-ffmpeg startet nicht");
    }

    // Git für Windows bringt bash mit (bin\bash.exe); System32\bash.exe wäre WSL und kennt die Windows-Pfade nicht.
    private static string? FindGitBash()
    {
        var candidates = new List<string>();
        foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (!File.Exists(Path.Combine(p, "git.exe"))) continue;
                var gitRoot = Path.GetDirectoryName(Path.GetFullPath(p.TrimEnd('\\', '/')));
                if (gitRoot is not null) candidates.Add(Path.Combine(gitRoot, "bin", "bash.exe"));
            }
            catch
            {
            }
        }
        foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles") })
            if (!string.IsNullOrEmpty(pf)) candidates.Add(Path.Combine(pf, "Git", "bin", "bash.exe"));
        return candidates.FirstOrDefault(File.Exists);
    }
}
