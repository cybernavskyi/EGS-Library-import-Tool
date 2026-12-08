using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>
/// Real <see cref="IEpicLauncher"/> based on the process list. Process names are parameters so the
/// implementation can be tested on harmless processes of the test itself.
/// </summary>
public sealed class EpicLauncher : IEpicLauncher
{
    public const string DefaultLauncherProcessName = "EpicGamesLauncher";
    public const string DefaultHelperProcessName = "EpicOnlineServicesUserHelper";

    /// <summary>
    /// Known helper processes of the launcher that may be terminated together with it. They count only inside a
    /// launcher's process tree: <c>msedgewebview2</c> (the new launcher's web view) of any other program is never touched.
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultServiceProcessNames =
    [
        "EpicGamesLauncher",
        "EpicWebHelper",
        "EpicOnlineServicesUserHelper",
        "EOSOverlayRenderer-Win64-Shipping",
        "UnrealCEFSubProcess",
        "CrashReportClient",
        "msedgewebview2",
    ];

    public static readonly TimeSpan DefaultCloseTimeout = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    private readonly string _launcherName;
    private readonly string _helperName;
    private readonly HashSet<string> _serviceNames;

    /// <param name="serviceProcessNames">
    /// Process names (without <c>.exe</c>) that may be terminated when they run in the launcher's process tree;
    /// default <see cref="DefaultServiceProcessNames"/>. Any other process in the tree (for example a game) makes
    /// <see cref="CloseLauncherAsync"/> terminate nothing.
    /// </param>
    public EpicLauncher(
        string launcherProcessName = DefaultLauncherProcessName,
        string helperProcessName = DefaultHelperProcessName,
        IEnumerable<string>? serviceProcessNames = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(launcherProcessName);
        ArgumentException.ThrowIfNullOrWhiteSpace(helperProcessName);
        _launcherName = launcherProcessName;
        _helperName = helperProcessName;
        _serviceNames = new HashSet<string>(serviceProcessNames ?? DefaultServiceProcessNames, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<EpicProcessInfo> GetRegistryProcesses()
    {
        var result = new List<EpicProcessInfo>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                string name;
                try
                {
                    name = process.ProcessName;
                }
                catch (InvalidOperationException)
                {
                    continue; // exited meanwhile
                }

                if (string.Equals(name, _launcherName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, _helperName, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(new EpicProcessInfo(name, process.Id));
                }
            }
        }

        return result.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.ProcessId).ToList();
    }

    /// <summary>
    /// Terminates the launcher processes of the current Windows session and the known service processes in their
    /// process trees (one by one, not the whole tree). If any other process runs in a launcher tree (probably a game),
    /// nothing is terminated and <see cref="LauncherCloseStatus.OtherProcessesRunning"/> lists those processes.
    /// Then waits until neither the launcher nor the EOS user helper runs, up to <paramref name="timeout"/>.
    /// </summary>
    public async Task<LauncherCloseResult> CloseLauncherAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var limit = timeout ?? DefaultCloseTimeout;
        if (limit < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must not be negative.");
        }

        if (!OperatingSystem.IsWindows())
        {
            return new LauncherCloseResult(LauncherCloseStatus.Failed, GetRegistryProcesses(), "Windows only.");
        }

        IReadOnlyList<ProcessEntry> snapshot;
        try
        {
            snapshot = SnapshotSource is { } source ? source() : ProcessSnapshot.Take();
        }
        catch (Win32Exception ex)
        {
            return new LauncherCloseResult(LauncherCloseStatus.Failed, GetRegistryProcesses(), "The process list cannot be read: " + ex.Message);
        }

        int session;
        using (var current = Process.GetCurrentProcess())
        {
            session = current.SessionId;
        }

        var launchers = snapshot
            .Where(p => p.SessionId == session && string.Equals(p.Name, _launcherName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Process trees of the launchers. A child counts only when it started after its parent (PID reuse). A child
        // whose session could not be determined is part of the tree too (and counts as another program below).
        var descendants = new List<ProcessEntry>();
        var seen = new HashSet<int>(launchers.Select(l => l.Id));
        var queue = new Queue<ProcessEntry>(launchers);
        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            foreach (var child in snapshot.Where(p => p.ParentId == parent.Id && p.Id != parent.Id && (p.SessionId == session || p.SessionId < 0)))
            {
                var startedAfterParent = child.StartTime is null || parent.StartTime is null || child.StartTime >= parent.StartTime;
                if (!startedAfterParent || !seen.Add(child.Id))
                {
                    continue;
                }

                descendants.Add(child);
                queue.Enqueue(child);
            }
        }

        // Unknown session or name: it cannot be confirmed to be an Epic service process, so it counts as another program.
        var others = descendants
            .Where(d => d.SessionId < 0 || string.IsNullOrWhiteSpace(d.Name) || !_serviceNames.Contains(d.Name))
            .ToList();
        if (others.Count > 0)
        {
            return new LauncherCloseResult(
                LauncherCloseStatus.OtherProcessesRunning,
                GetRegistryProcesses(),
                "Other programs run from Epic Games Launcher (probably a game); nothing was closed. Close them first.")
            {
                OtherProcesses = others.Select(o => new EpicProcessInfo(string.IsNullOrWhiteSpace(o.Name) ? "(unknown)" : o.Name, o.Id)).ToList(),
            };
        }

        // Only processes whose start time was verified are terminated, each on its own.
        var denied = new List<string>();
        var errors = new List<string>();
        var targets = new List<ProcessEntry>();
        foreach (var launcher in launchers)
        {
            if (launcher.StartTime is null)
            {
                errors.Add($"{launcher.Name} (pid {launcher.Id}): start time could not be verified; process was not terminated.");
            }
            else
            {
                targets.Add(launcher);
            }
        }

        targets.AddRange(descendants.Where(d => d.StartTime is not null));
        foreach (var target in targets)
        {
            try
            {
                using var process = Process.GetProcessById(target.Id);
                if (target.StartTime is not { } started
                    || !string.Equals(process.ProcessName, target.Name, StringComparison.OrdinalIgnoreCase)
                    || process.StartTime.ToUniversalTime() != started)
                {
                    continue; // another process got this id meanwhile
                }

                process.Kill(entireProcessTree: false);
            }
            catch (ArgumentException)
            {
                // Exited meanwhile.
            }
            catch (InvalidOperationException)
            {
                // Exited meanwhile.
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
            {
                denied.Add($"{target.Name} (pid {target.Id}): {ex.Message}");
            }
            catch (Win32Exception ex)
            {
                errors.Add($"{target.Name} (pid {target.Id}): {ex.Message}");
            }
            catch (NotSupportedException ex)
            {
                errors.Add($"{target.Name} (pid {target.Id}): {ex.Message}");
            }
        }

        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            var remaining = GetRegistryProcesses();
            if (remaining.Count == 0)
            {
                return new LauncherCloseResult(LauncherCloseStatus.Closed, []);
            }

            var elapsed = stopwatch.Elapsed;
            if (elapsed >= limit)
            {
                if (denied.Count > 0)
                {
                    return new LauncherCloseResult(LauncherCloseStatus.AccessDenied, remaining, string.Join("; ", denied));
                }

                if (errors.Count > 0)
                {
                    return new LauncherCloseResult(LauncherCloseStatus.Failed, remaining, string.Join("; ", errors));
                }

                return new LauncherCloseResult(LauncherCloseStatus.Timeout, remaining);
            }

            var wait = limit - elapsed;
            await Task.Delay(wait < PollInterval ? wait : PollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Test seam: replaces the process list used by <see cref="CloseLauncherAsync"/> (default: a Toolhelp snapshot).</summary>
    internal Func<IReadOnlyList<ProcessEntry>>? SnapshotSource { get; set; }

    /// <summary>One process: session id -1 when it cannot be determined, start time (UTC) null when unknown.</summary>
    internal sealed record ProcessEntry(int Id, int ParentId, string Name, int SessionId, DateTime? StartTime);

    /// <summary>Process list with parent ids (Toolhelp snapshot), session ids and start times (UTC, null when unknown).</summary>
    private static class ProcessSnapshot
    {
        private const uint TH32CS_SNAPPROCESS = 0x2;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        public static List<ProcessEntry> Take()
        {
            using var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (snapshot.IsInvalid)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            var result = new List<ProcessEntry>();
            var entry = new ProcessEntry32 { dwSize = (uint)Marshal.SizeOf<ProcessEntry32>() };
            if (!Process32First(snapshot, ref entry))
            {
                return result;
            }

            do
            {
                var id = (int)entry.th32ProcessID;
                var name = entry.szExeFile ?? string.Empty;
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    name = name[..^4];
                }

                var session = ProcessIdToSessionId(entry.th32ProcessID, out var sessionId) ? (int)sessionId : -1;
                result.Add(new ProcessEntry(id, (int)entry.th32ParentProcessID, name, session, StartTimeOf(entry.th32ProcessID)));
            }
            while (Process32Next(snapshot, ref entry));

            return result;
        }

        private static DateTime? StartTimeOf(uint processId)
        {
            var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
            if (handle == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return GetProcessTimes(handle, out var creation, out _, out _, out _)
                    ? DateTime.FromFileTimeUtc(creation)
                    : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeSnapshotHandle CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Process32First(SafeSnapshotHandle hSnapshot, ref ProcessEntry32 lppe);

        [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Process32Next(SafeSnapshotHandle hSnapshot, ref ProcessEntry32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ProcessIdToSessionId(uint dwProcessId, out uint pSessionId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetProcessTimes(IntPtr hProcess, out long lpCreationTime, out long lpExitTime, out long lpKernelTime, out long lpUserTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        private sealed class SafeSnapshotHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            public SafeSnapshotHandle()
                : base(true)
            {
            }

            protected override bool ReleaseHandle() => CloseHandle(handle);
        }
    }
}
