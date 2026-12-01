using System.Diagnostics;
using System.Runtime.InteropServices;

// Heißt im Testordner ffmpeg.exe oder ffprobe.exe und führt <name>.sh daneben mit Git Bash aus (Pfad in bash.txt).
// Ein- und Ausgaben erbt das Skript direkt; der Exit-Code wird durchgereicht.
var self = Environment.ProcessPath ?? throw new InvalidOperationException("Pfad der Attrappe unbekannt");
var dir = Path.GetDirectoryName(self)!;
var script = Path.Combine(dir, Path.GetFileNameWithoutExtension(self) + ".sh");
var bash = File.ReadAllText(Path.Combine(dir, "bash.txt")).Trim();

// Git Bash startet Unterprozesse so, dass "Prozessbaum beenden" sie nicht erreicht (sie hielten die Ausgabe offen).
// Darum steckt die Attrappe sich und alles, was sie startet, in einen Job, der mit ihr endet.
KillJob.Join();

var psi = new ProcessStartInfo(bash) { UseShellExecute = false };
psi.ArgumentList.Add(script);
foreach (var a in args) psi.ArgumentList.Add(a);
// Git Bash wandelt sonst Argumente, die wie Unix-Pfade aussehen, in Windows-Pfade um.
psi.Environment["MSYS_NO_PATHCONV"] = "1";
psi.Environment["MSYS2_ARG_CONV_EXCL"] = "*";

using var p = Process.Start(psi) ?? throw new InvalidOperationException("bash startet nicht");
p.WaitForExit();
return p.ExitCode;

internal static class KillJob
{
    private static IntPtr _job;

    public static void Join()
    {
        if (!OperatingSystem.IsWindows()) return;
        _job = CreateJobObjectW(IntPtr.Zero, null);
        if (_job == IntPtr.Zero) return;
        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        var size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            if (SetInformationJobObject(_job, 9, ptr, (uint)size)) // JobObjectExtendedLimitInformation
                AssignProcessToJobObject(_job, Process.GetCurrentProcess().Handle);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
}
