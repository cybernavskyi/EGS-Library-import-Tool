using System.Diagnostics;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// The real implementation is exercised only on harmless processes started by the test itself: copies of
/// <c>cmd.exe</c> under unique names running <c>ping</c>. Real Epic processes are never touched.
/// </summary>
public sealed class EpicLauncherTests
{
    [Fact]
    public async Task Fake_ListsAndCloses()
    {
        var fake = new FakeLauncher();
        fake.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 1));

        Assert.Single(fake.GetRegistryProcesses());
        var result = await fake.CloseLauncherAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(LauncherCloseStatus.Closed, result.Status);
        Assert.Empty(fake.GetRegistryProcesses());
        Assert.Equal(1, fake.CloseCalls);
    }

    [Fact]
    public void DefaultNames_AreTheEpicProcesses()
    {
        Assert.Equal("EpicGamesLauncher", EpicLauncher.DefaultLauncherProcessName);
        Assert.Equal("EpicOnlineServicesUserHelper", EpicLauncher.DefaultHelperProcessName);
        Assert.Equal(TimeSpan.FromSeconds(20), EpicLauncher.DefaultCloseTimeout);
    }

    [Fact]
    public void DefaultServiceNames_AreTheKnownEpicHelpers()
    {
        Assert.Equal(
            new[] { "EpicGamesLauncher", "EpicWebHelper", "EpicOnlineServicesUserHelper", "EOSOverlayRenderer-Win64-Shipping", "UnrealCEFSubProcess", "CrashReportClient", "msedgewebview2" },
            EpicLauncher.DefaultServiceProcessNames);
    }

    [Fact]
    public async Task Real_KillsLauncherAndKnownServiceChildren_AndWaitsForHelper()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        var helperName = $"egsli-fake-helper-{tag}";
        var childName = $"egsli-fake-service-{tag}";
        var launcherExe = CopyCmd(temp, launcherName);
        var helperExe = CopyCmd(temp, helperName);
        var childExe = CopyCmd(temp, childName);
        var started = new List<Process>();
        try
        {
            // The fake launcher starts a long-running "service" child (plus ping/conhost of the console).
            started.Add(Start(launcherExe, $"/c \"\"{childExe}\" /c ping -n 120 127.0.0.1 >nul\""));
            started.Add(Start(helperExe, "/c ping -n 3 127.0.0.1 >nul")); // exits by itself after ~2 s
            await WaitUntil(() => Count(childName) == 1, TimeSpan.FromSeconds(10));

            var launcher = new EpicLauncher(launcherName.ToUpperInvariant(), helperName, [launcherName, childName, "PING", "conhost"]);
            var running = launcher.GetRegistryProcesses();
            Assert.Contains(running, p => string.Equals(p.Name, launcherName, StringComparison.OrdinalIgnoreCase));
            Assert.Contains(running, p => string.Equals(p.Name, helperName, StringComparison.OrdinalIgnoreCase));

            var result = await launcher.CloseLauncherAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

            Assert.Equal(LauncherCloseStatus.Closed, result.Status);
            Assert.Empty(result.Remaining);
            Assert.Equal(0, Count(launcherName));
            Assert.Equal(0, Count(helperName));
            await WaitUntil(() => Count(childName) == 0, TimeSpan.FromSeconds(5));
            Assert.Equal(0, Count(childName));
        }
        finally
        {
            KillOwn(started, launcherName, helperName, childName);
        }
    }

    [Fact]
    public async Task Real_LauncherWithForeignChild_NothingIsClosed()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        var helperName = $"egsli-fake-helper-{tag}";
        var gameName = $"egsli-fake-game-{tag}";
        var launcherExe = CopyCmd(temp, launcherName);
        var helperExe = CopyCmd(temp, helperName);
        var gameExe = CopyCmd(temp, gameName);
        var started = new List<Process>();
        try
        {
            started.Add(Start(launcherExe, $"/c \"\"{gameExe}\" /c ping -n 120 127.0.0.1 >nul\""));
            started.Add(Start(helperExe, "/c ping -n 120 127.0.0.1 >nul"));
            await WaitUntil(() => Count(gameName) == 1, TimeSpan.FromSeconds(10));

            // ping and conhost count as known so that only the "game" is foreign.
            var launcher = new EpicLauncher(launcherName, helperName, [launcherName, "PING", "conhost"]);
            var result = await launcher.CloseLauncherAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            Assert.Equal(LauncherCloseStatus.OtherProcessesRunning, result.Status);
            Assert.Contains(result.OtherProcesses, p => string.Equals(p.Name, gameName, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(result.OtherProcesses, p => string.Equals(p.Name, launcherName, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(1, Count(launcherName));
            Assert.Equal(1, Count(gameName));
            Assert.Equal(1, Count(helperName));
        }
        finally
        {
            KillOwn(started, launcherName, helperName, gameName);
        }
    }

    [Fact]
    public async Task Real_TimesOut_WhenHelperKeepsRunning()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        var helperName = $"egsli-fake-helper-{tag}";
        var helperExe = CopyCmd(temp, helperName);
        var started = new List<Process>();
        try
        {
            started.Add(Start(helperExe, "/c ping -n 120 127.0.0.1 >nul"));
            await WaitUntil(() => Count(helperName) == 1, TimeSpan.FromSeconds(10));

            var result = await new EpicLauncher(launcherName, helperName)
                .CloseLauncherAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

            Assert.Equal(LauncherCloseStatus.Timeout, result.Status);
            var remaining = Assert.Single(result.Remaining);
            Assert.Equal(helperName, remaining.Name, ignoreCase: true);
            Assert.Equal(1, Count(helperName)); // the helper is never killed by the implementation
        }
        finally
        {
            KillOwn(started, launcherName, helperName);
        }
    }

    [Fact]
    public async Task Real_NothingRunning_IsClosedImmediately()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcher = new EpicLauncher($"egsli-none-{tag}", $"egsli-none-helper-{tag}");

        Assert.Empty(launcher.GetRegistryProcesses());
        var result = await launcher.CloseLauncherAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.Equal(LauncherCloseStatus.Closed, result.Status);
    }

    /// <summary>
    /// A child of the launcher whose session or name could not be determined cannot be confirmed to be an Epic service
    /// process: it counts as another program and nothing is terminated. The process list is a fake (ids far above
    /// real ones and start times that match no process, so even a regression could not terminate anything).
    /// </summary>
    [Theory]
    [InlineData("unknown-session")]
    [InlineData("unknown-name")]
    [InlineData("known-service")]
    public async Task ChildWithUnknownSessionOrName_CountsAsAnotherProgram(string child)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        int session;
        using (var current = Process.GetCurrentProcess())
        {
            session = current.SessionId;
        }

        var never = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        const int launcherId = 2_147_483_000;
        const int childId = 2_147_483_100;
        var childEntry = child switch
        {
            "unknown-session" => new EpicLauncher.ProcessEntry(childId, launcherId, "EpicWebHelper", -1, never.AddSeconds(1)),
            "unknown-name" => new EpicLauncher.ProcessEntry(childId, launcherId, string.Empty, session, never.AddSeconds(1)),
            _ => new EpicLauncher.ProcessEntry(childId, launcherId, "EpicWebHelper", session, never.AddSeconds(1)),
        };
        var launcher = new EpicLauncher(launcherName, $"egsli-fake-helper-{tag}")
        {
            SnapshotSource = () => [new EpicLauncher.ProcessEntry(launcherId, 4, launcherName, session, never), childEntry],
        };

        var result = await launcher.CloseLauncherAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        if (child == "known-service")
        {
            Assert.Equal(LauncherCloseStatus.Closed, result.Status);
            Assert.Empty(result.OtherProcesses);
        }
        else
        {
            Assert.Equal(LauncherCloseStatus.OtherProcessesRunning, result.Status);
            var other = Assert.Single(result.OtherProcesses);
            Assert.Equal(childId, other.ProcessId);
            Assert.Equal(child == "unknown-name" ? "(unknown)" : "EpicWebHelper", other.Name);
        }
    }

    [Fact]
    public async Task LauncherWithUnknownStartTime_IsNotKilledAndReturnsFailed()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        var helperName = $"egsli-fake-helper-{tag}";
        var launcherExe = CopyCmd(temp, launcherName);
        var started = new List<Process>();
        try
        {
            var process = Start(launcherExe, "/c ping -n 120 127.0.0.1 >nul");
            started.Add(process);
            await WaitUntil(() => Count(launcherName) == 1, TimeSpan.FromSeconds(10));

            int session;
            using (var current = Process.GetCurrentProcess())
            {
                session = current.SessionId;
            }

            var launcher = new EpicLauncher(launcherName, helperName)
            {
                SnapshotSource = () => [new EpicLauncher.ProcessEntry(process.Id, 4, launcherName, session, StartTime: null)],
            };

            var result = await launcher.CloseLauncherAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

            Assert.Equal(LauncherCloseStatus.Failed, result.Status);
            Assert.Contains("start time", result.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Single(result.Remaining);
            Assert.False(process.HasExited);
            Assert.Equal(1, Count(launcherName));
        }
        finally
        {
            KillOwn(started, launcherName, helperName);
        }
    }

    [Fact]
    public async Task TargetWithMismatchedProcessName_IsNotKilled()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        var otherName = $"egsli-fake-other-{tag}";
        var otherExe = CopyCmd(temp, otherName);
        var started = new List<Process>();
        try
        {
            var process = Start(otherExe, "/c ping -n 120 127.0.0.1 >nul");
            started.Add(process);
            await WaitUntil(() => Count(otherName) == 1, TimeSpan.FromSeconds(10));

            int session;
            using (var current = Process.GetCurrentProcess())
            {
                session = current.SessionId;
            }

            var startTime = process.StartTime.ToUniversalTime();
            var launcher = new EpicLauncher(launcherName, $"egsli-fake-helper-{tag}")
            {
                // Snapshot claims this PID belongs to launcherName with the real StartTime, but the live process has otherName.
                SnapshotSource = () => [new EpicLauncher.ProcessEntry(process.Id, 4, launcherName, session, startTime)],
            };

            var result = await launcher.CloseLauncherAsync(TimeSpan.Zero, TestContext.Current.CancellationToken);

            Assert.Equal(LauncherCloseStatus.Closed, result.Status);
            Assert.False(process.HasExited);
            Assert.Equal(1, Count(otherName));
        }
        finally
        {
            KillOwn(started, launcherName, otherName);
        }
    }

    /// <summary>
    /// The new launcher runs its web view as <c>msedgewebview2</c> children (which start their own children). With the
    /// default names they are the launcher's service processes; a web view of another program is not in the tree and
    /// does not count. Fake process list with ids and start times that match no real process.
    /// </summary>
    [Fact]
    public async Task WebViewInTheLauncherTree_IsAServiceProcess_WithTheDefaultNames()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        var session = CurrentSession();
        var never = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        const int launcherId = 2_147_483_000;
        const int otherAppId = 2_147_483_400;
        var launcher = new EpicLauncher(launcherName, $"egsli-fake-helper-{tag}")
        {
            SnapshotSource = () =>
            [
                new EpicLauncher.ProcessEntry(launcherId, 4, launcherName, session, never),
                new EpicLauncher.ProcessEntry(launcherId + 4, launcherId, "msedgewebview2", session, never.AddSeconds(1)),
                new EpicLauncher.ProcessEntry(launcherId + 8, launcherId + 4, "msedgewebview2", session, never.AddSeconds(2)),
                new EpicLauncher.ProcessEntry(otherAppId, 4, "SomeOtherApp", session, never),
                new EpicLauncher.ProcessEntry(otherAppId + 4, otherAppId, "msedgewebview2", session, never.AddSeconds(1)),
            ],
        };

        var result = await launcher.CloseLauncherAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.Equal(LauncherCloseStatus.Closed, result.Status);
        Assert.Empty(result.OtherProcesses);
    }

    [Fact]
    public async Task WebViewAndAGameInTheLauncherTree_OnlyTheGameIsAnotherProgram()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        var session = CurrentSession();
        var never = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        const int launcherId = 2_147_483_000;
        var launcher = new EpicLauncher(launcherName, $"egsli-fake-helper-{tag}")
        {
            SnapshotSource = () =>
            [
                new EpicLauncher.ProcessEntry(launcherId, 4, launcherName, session, never),
                new EpicLauncher.ProcessEntry(launcherId + 4, launcherId, "msedgewebview2", session, never.AddSeconds(1)),
                new EpicLauncher.ProcessEntry(launcherId + 8, launcherId, "SomeGame", session, never.AddSeconds(1)),
            ],
        };

        var result = await launcher.CloseLauncherAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.Equal(LauncherCloseStatus.OtherProcessesRunning, result.Status);
        var other = Assert.Single(result.OtherProcesses);
        Assert.Equal("SomeGame", other.Name);
    }

    /// <summary>
    /// Real processes: two copies of <c>cmd.exe</c> named <c>msedgewebview2.exe</c> in separate folders, one started by
    /// the fake launcher and one by the test. Closing the launcher ends the one in its tree and leaves the other running.
    /// The test tracks its own copies by process id and path; it never acts on processes by the name msedgewebview2.
    /// </summary>
    [Fact]
    public async Task Real_WebViewInTheLauncherTree_IsClosed_WebViewOutsideIsNotTouched()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var launcherName = $"egsli-fake-launcher-{tag}";
        var helperName = $"egsli-fake-helper-{tag}";
        var launcherExe = CopyCmd(temp, launcherName);
        var insideExe = CopyCmdInto(temp.Combine("inside"), "msedgewebview2");
        var outsideExe = CopyCmdInto(temp.Combine("outside"), "msedgewebview2");
        var started = new List<Process>();
        try
        {
            var outside = Start(outsideExe, "/c ping -n 120 127.0.0.1 >nul");
            started.Add(outside);
            var launcherProcess = Start(launcherExe, $"/c \"\"{insideExe}\" /c ping -n 120 127.0.0.1 >nul\"");
            started.Add(launcherProcess);
            Process? inside = null;
            await WaitUntil(() => (inside = FindOwnCopy(insideExe)) is not null, TimeSpan.FromSeconds(10));
            Assert.NotNull(inside);
            started.Add(inside);
            Assert.NotEqual(outside.Id, inside.Id);

            var launcher = new EpicLauncher(launcherName, helperName, [.. EpicLauncher.DefaultServiceProcessNames, "PING", "conhost"]);
            var result = await launcher.CloseLauncherAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

            Assert.Equal(LauncherCloseStatus.Closed, result.Status);
            Assert.Empty(result.OtherProcesses);
            Assert.True(launcherProcess.WaitForExit(5000));
            Assert.True(inside.WaitForExit(5000));
            Assert.False(outside.HasExited);
        }
        finally
        {
            KillOwn(started, launcherName);
        }
    }

    private static int CurrentSession()
    {
        using var current = Process.GetCurrentProcess();
        return current.SessionId;
    }

    private static string CopyCmdInto(string directory, string name)
    {
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, name + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), target);
        return target;
    }

    /// <summary>The running copy started from exactly this file, or null. Processes whose path cannot be read are skipped.</summary>
    private static Process? FindOwnCopy(string exePath)
    {
        Process? found = null;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)))
        {
            string? file = null;
            try
            {
                file = process.MainModule?.FileName;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // Another program's process: its path is not ours to read.
            }

            if (found is null && file is not null && string.Equals(Path.GetFullPath(file), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase))
            {
                found = process;
            }
            else
            {
                process.Dispose();
            }
        }

        return found;
    }

    private static string CopyCmd(TempDirectory temp, string name)
    {
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var target = temp.Combine(name + ".exe");
        File.Copy(cmd, target);
        return target;
    }

    private static Process Start(string exe, string arguments)
    {
        var info = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = false,
        };
        return Process.Start(info)!;
    }

    private static int Count(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var p in processes)
        {
            p.Dispose();
        }

        return processes.Length;
    }

    private static async Task WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition() && stopwatch.Elapsed < timeout)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Kills only the processes this test started (by their unique names).</summary>
    private static void KillOwn(List<Process> started, params string[] names)
    {
        foreach (var process in started)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                }
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }

            process.Dispose();
        }

        foreach (var name in names)
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(5000);
                    }
                    catch (InvalidOperationException)
                    {
                        // Already gone.
                    }
                }
            }
        }
    }
}
