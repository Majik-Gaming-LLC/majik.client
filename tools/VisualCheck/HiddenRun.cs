using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Majik.Client.VisualCheck;

/// <summary>
/// <c>hidden [--desktop name] -- exe args...</c>: run a rendering process where the person using
/// the machine never sees it. Automated runs never show a window or take focus.
/// <para>The child runs on its own Win32 desktop (<c>CreateDesktop</c>, <c>STARTUPINFO.lpDesktop</c>):
/// its windows are never on the visible desktop, never take its focus, never appear in its taskbar,
/// and the real mouse and keyboard cannot reach them. Godot still renders (the GPU draws into the
/// viewport, which is what screenshots read; goldens match the visible-window run). Standard
/// output and error are the launcher's own (inherited), the exit code is the child's, and the
/// child dies with the launcher (a kill-on-close job). The foreground window of the visible
/// desktop is polled throughout: if it changes, a warning line says so (another program may have
/// changed it; the child cannot).</para>
/// </summary>
internal static class HiddenRun
{
    public const string ForegroundWarning = "[hidden] WARNING: the foreground window changed during the run";

    public static int Run(string[] args)
    {
        var desktop = "majik-automation";
        var i = 0;
        if (args.Length > 1 && args[0] == "--desktop") { desktop = args[1]; i = 2; }
        if (i < args.Length && args[i] == "--") i++;
        if (i >= args.Length)
        {
            Console.Error.WriteLine("usage: hidden [--desktop name] -- exe args...");
            return 2;
        }
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("hidden: Windows only");
            return 2;
        }
        var commandLine = string.Join(' ', args[i..].Select(Quote));

        var desk = CreateDesktop(desktop, IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);
        if (desk == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateDesktop");
        var job = CreateJobObject(IntPtr.Zero, null);
        var limits = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        limits.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;
        SetInformationJobObject(job, 9 /* JobObjectExtendedLimitInformation */, ref limits, Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>());

        var si = new STARTUPINFO
        {
            cb = Marshal.SizeOf<STARTUPINFO>(),
            lpDesktop = desktop,
            dwFlags = StartfUseStdHandles,
            hStdInput = IntPtr.Zero, // no input: nothing can block reading a console it cannot see
            hStdOutput = GetStdHandle(-11),
            hStdError = GetStdHandle(-12),
        };
        var foreground = GetForegroundWindow();
        if (!CreateProcess(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, true, CreateSuspended, IntPtr.Zero,
                Environment.CurrentDirectory, ref si, out var pi))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcess");
        AssignProcessToJobObject(job, pi.hProcess);
        ResumeThread(pi.hThread);

        // The child's windows are on another desktop, so a new foreground window is another
        // program's (named, so a run can tell): never the child's.
        var seen = new HashSet<IntPtr> { foreground };
        while (WaitForSingleObject(pi.hProcess, 100) != 0)
        {
            var now = GetForegroundWindow();
            if (now == IntPtr.Zero || !seen.Add(now)) continue;
            GetWindowThreadProcessId(now, out var owner);
            var name = "?";
            try { name = System.Diagnostics.Process.GetProcessById((int)owner).ProcessName; } catch (ArgumentException) { } catch (InvalidOperationException) { }
            Console.Error.WriteLine($"{ForegroundWarning} (to a window of {name}, pid {owner}; the run's pid is {pi.dwProcessId})");
        }
        GetExitCodeProcess(pi.hProcess, out var code);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return (int)code;
    }

    private static string Quote(string a) =>
        a.Length > 0 && !a.Any(c => c is ' ' or '\t' or '"') ? a : "\"" + a.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private const uint GenericAll = 0x10000000, CreateSuspended = 0x4, JobObjectLimitKillOnJobClose = 0x2000;
    private const int StartfUseStdHandles = 0x100;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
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
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr sa);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string? app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags,
        IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int which);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObject(IntPtr sa, string? name);

    [DllImport("kernel32.dll")]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, int length);

    [DllImport("kernel32.dll")]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll")]
    private static extern uint ResumeThread(IntPtr thread);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint ms);

    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint code);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
