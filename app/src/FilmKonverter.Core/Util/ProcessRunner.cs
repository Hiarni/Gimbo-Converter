using System.Diagnostics;

namespace FilmKonverter.Core.Util;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

public static class ProcessRunner
{
    // priority: wie bei FfmpegRun, damit lange Prüfläufe (Bilder zählen) den PC nicht stärker belasten als das Kodieren selbst.
    public static async Task<ProcessResult> RunAsync(string exe, IEnumerable<string> args,
        TimeSpan? timeout = null, CancellationToken ct = default, ProcessPriorityClass? priority = null)
    {
        var psi = CreateStartInfo(exe, args);
        using var proc = new Process { StartInfo = psi };
        proc.Start();
        Native.KillWithApp(proc);
        if (priority is { } prio) Native.SetPriority(proc, prio);
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout is not null) cts.CancelAfter(timeout.Value);
        try
        {
            await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(proc);
            if (!ct.IsCancellationRequested) throw new TimeoutException(L.T($"{Path.GetFileName(exe)} hat nicht rechtzeitig geantwortet.", $"{Path.GetFileName(exe)} did not respond in time."));
            throw;
        }
        return new ProcessResult(proc.ExitCode, await outTask.ConfigureAwait(false), await errTask.ConfigureAwait(false));
    }

    public static ProcessStartInfo CreateStartInfo(string exe, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return psi;
    }

    public static void TryKill(Process proc)
    {
        try
        {
            if (!proc.HasExited) proc.Kill(entireProcessTree: true);
        }
        catch
        {
        }
    }
}
