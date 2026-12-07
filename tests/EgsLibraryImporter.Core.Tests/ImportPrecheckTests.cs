using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Checks that run right before writing; each refusal must leave everything untouched.</summary>
public sealed class ImportPrecheckTests
{
    [Fact]
    public async Task LauncherRunning_IsRefused_WithProcessList()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var before = fx.RegistryFiles();
        fx.Launcher.Running.Add(new EpicProcessInfo("epicgameslauncher", 4242));
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicOnlineServicesUserHelper", 4343));

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Refused, result.Outcome);
        Assert.Equal(ImportRefusalKind.LauncherRunning, result.Refusal!.Kind);
        Assert.Equal(2, result.Refusal.Processes.Count);
        Assert.Contains(result.Refusal.Processes, p => p.ProcessId == 4242);
        Assert.Equal(GameImportStatus.NotStarted, Assert.Single(result.Games).Status);
        AssertNothingWritten(fx, before, plan);
    }

    [Fact]
    public async Task RevisionChanged_IsRefused()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, new EoshRevision(ScanFixture.RevisionTimestamp, 10).ToRevisionFileBytes());
        var before = fx.RegistryFiles();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.Contains("Revision.json", result.Refusal.Message, StringComparison.Ordinal);
        AssertNothingWritten(fx, before, plan);
    }

    [Fact]
    public async Task EntryAdded_IsRefused()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        fx.Scan.AddEgi("NEWNEWNEWNEWNEWNEWNEWNEWNEWNEW01", Path.Combine(fx.Scan.Root, "x"), ns: "a", item: "b", app: "c");
        var before = fx.RegistryFiles();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.Contains("added", result.Refusal.Message, StringComparison.Ordinal);
        AssertNothingWritten(fx, before, plan);
    }

    [Fact]
    public async Task EntryModified_IsRefused()
    {
        using var fx = new ImportFixture();
        var foreign = fx.AddForeignEntryWithManifestUris();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        File.SetLastWriteTimeUtc(foreign, File.GetLastWriteTimeUtc(foreign).AddSeconds(5));
        var before = fx.RegistryFiles();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.Contains("modified", result.Refusal.Message, StringComparison.Ordinal);
        AssertNothingWritten(fx, before, plan);
    }

    [Fact]
    public async Task ManifestChanged_RejectsTheGame()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var manifest = plan.Games[0].ManifestPath;
        File.SetLastWriteTimeUtc(manifest, File.GetLastWriteTimeUtc(manifest).AddMinutes(1));
        var before = fx.RegistryFiles();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.NothingToImport, result.Outcome);
        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Rejected, game.Status);
        Assert.Equal(ImportRejectionKind.ManifestChanged, game.RejectionKind);
        AssertNothingWritten(fx, before, plan);
    }

    [Fact]
    public async Task ManifestMissing_RejectsTheGame()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        File.Move(plan.Games[0].ManifestPath, plan.Games[0].ManifestPath + ".moved");
        var before = fx.RegistryFiles();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportRejectionKind.ManifestMissing, Assert.Single(result.Games).RejectionKind);
        AssertNothingWritten(fx, before, plan);
    }

    [Fact]
    public async Task TargetNameTakenByAnotherGame_IsBlockedByTheScan()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();

        // Same installation id, but another game in another folder: the file name is taken.
        fx.Scan.AddEgi(ScanFixture.Guid1, Path.Combine(fx.Scan.Root, "elsewhere"), ns: "x", item: "y", app: "z");

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(Scanning.GameStatus.ConflictBlocked, game.Status);
        Assert.Contains(ScanFixture.Guid1 + ".egi", game.Reason, StringComparison.Ordinal);
        Assert.Null(game.Draft);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TargetEntryAppearedAfterTheScan_RejectsTheGame(bool unreadable)
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        Assert.Single(plan.Games);

        // The entry appears after planning; the plan is re-based on the new registry state so that only the per-game check can catch it.
        var occupied = fx.Scan.AddEgi(ScanFixture.Guid1, Path.Combine(fx.Scan.Root, "elsewhere"), ns: "x", item: "y", app: "z");
        if (unreadable)
        {
            File.WriteAllBytes(occupied, new byte[300]);
        }

        plan = plan with { Fingerprint = RegistryFingerprint.Capture(fx.RegistryDir) };
        var before = fx.RegistryFiles();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.NothingToImport, result.Outcome);
        Assert.Equal(unreadable ? ImportRejectionKind.TargetEntryUnreadable : ImportRejectionKind.TargetEntryExists, Assert.Single(result.Games).RejectionKind);
        Assert.True(File.Exists(occupied));
        AssertNothingWritten(fx, before, plan);
        if (unreadable)
        {
            Assert.Equal(new[] { ScanFixture.Guid1 + ".egi" }, result.UnreadableRegistryEntries);
        }
    }

    [Fact]
    public async Task SecondOperation_IsRefusedWhileOneHoldsTheLock()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var first = await fx.ImportAsync(fx.CreateSecondGame());
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var before = fx.RegistryFiles();
        using var holding = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            using var held = OperationLock.TryAcquire(fx.RegistryDir);
            if (held is not null)
            {
                holding.Set();
                release.Wait(TimeSpan.FromSeconds(30));
            }
        });
        holder.Start();
        Assert.True(holding.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        ImportResult result;
        RollbackResult rollback;
        RollbackResult recover;
        CleanupResult cleanup;
        try
        {
            result = fx.CreateService().Import(plan);
            rollback = fx.CreateService().Rollback(first.BackupId!);
            recover = fx.CreateService().Recover(first.BackupId!);
            cleanup = fx.CreateService().CleanupLeftovers(first.BackupId!);
        }
        finally
        {
            release.Set();
            holder.Join();
        }

        Assert.Equal(ImportRefusalKind.OperationInProgress, result.Refusal!.Kind);
        Assert.Equal(RollbackRefusalKind.OperationInProgress, rollback.Refusal!.Kind);
        Assert.Equal(RollbackRefusalKind.OperationInProgress, recover.Refusal!.Kind);
        Assert.Equal(CleanupRefusalKind.OperationInProgress, cleanup.RefusalKind);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.True(Directory.Exists(oldDir));

        // Once released, the import runs.
        Assert.Equal(ImportOutcome.Completed, fx.CreateService().Import(plan).Outcome);
    }

    [Fact]
    public async Task InterruptedImport_BlocksNewImports_UntilRecovered()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var crashing = fx.CreateService();
        crashing.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                throw new SimulatedCrashException();
            }
        };
        var firstPlan = await fx.PlanAsync(first);
        Assert.Throws<SimulatedCrashException>(() => crashing.Import(firstPlan));
        var interrupted = Assert.Single(fx.CreateService().FindIncompleteImports());

        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(second);
        var before = fx.RegistryFiles();
        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportRefusalKind.IncompleteImportPending, result.Refusal!.Kind);
        Assert.Equal(new[] { interrupted.Id }, result.IncompleteBackupIds);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());

        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Recover(interrupted.Id).Outcome);
        Assert.Empty(fx.CreateService().FindIncompleteImports());
        Assert.Equal(ImportOutcome.Completed, fx.CreateService().Import(await fx.PlanAsync(second)).Outcome);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task EgstoreWithoutCreateRight_RejectsOnlyThatGame()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows ACL test.");
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(first, second);
        var egstore = new DirectoryInfo(Path.Combine(first, ".egstore"));
        var deny = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny);
        var security = egstore.GetAccessControl();
        security.AddAccessRule(deny);
        egstore.SetAccessControl(security);
        ImportResult result;
        try
        {
            result = fx.CreateService().Import(plan);
        }
        finally
        {
            var restore = egstore.GetAccessControl();
            restore.RemoveAccessRule(deny);
            egstore.SetAccessControl(restore);
        }

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        var rejected = result.Games.Single(g => g.Directory == first);
        Assert.Equal(GameImportStatus.Rejected, rejected.Status);
        Assert.Equal(ImportRejectionKind.NotWritable, rejected.RejectionKind);
        Assert.Equal(GameImportStatus.Imported, result.Games.Single(g => g.Directory == second).Status);
        Assert.False(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi")));
        Assert.Empty(Directory.EnumerateFiles(egstore.FullName, "*.mancpn"));
    }

    [Fact]
    public async Task EpicProcessStartingBeforeTheSecondGame_StopsTheBatch()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame(), fx.CreateSecondGame());
        var service = fx.CreateService();
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == ImportStep.Verify && fx.Launcher.Running.Count == 0)
            {
                fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 77));
            }
        };

        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        Assert.Equal(GameImportStatus.Imported, result.Games[0].Status);
        Assert.Equal(GameImportStatus.NotStarted, result.Games[1].Status);
        Assert.Contains("Epic process started", result.Games[1].Reason, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")));
        Assert.Equal(10, fx.ReadRevision().Number);
    }

    [Fact]
    public async Task EpicProcessStartingBeforeRevisionReplace_UndoesTheGame()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var before = fx.RegistryFiles();
        var service = fx.CreateService();
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == ImportStep.WriteRevisionTemp)
            {
                fx.Launcher.Running.Add(new EpicProcessInfo("EpicOnlineServicesUserHelper", 78));
            }
        };

        var result = service.Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(ImportStep.ReplaceRevision, game.FailedStep);
        Assert.Empty(game.RollbackProblems);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(dir, ".egstore"), "*.mancpn"));
    }

    [Fact]
    public async Task RegistryChangedByAnotherProgramDuringTheGame_UndoesTheGame()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var service = fx.CreateService();
        string? foreign = null;
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                foreign = fx.Scan.AddEgi("ABCDEFABCDEFABCDEFABCDEFABCDEF12", Path.Combine(fx.Scan.Root, "x"), ns: "a", item: "b", app: "c");
            }
        };

        var result = service.Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Contains("changed during the import", game.Reason, StringComparison.Ordinal);
        Assert.False(File.Exists(plan.Games[0].EgiPath));
        Assert.True(File.Exists(foreign));
        Assert.Equal(9, fx.ReadRevision().Number);
    }

    [Fact]
    public async Task GameFolderIsJunction_IsSkippedByTheScan_AndRejectedByTheImport()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        using var fx = new ImportFixture();
        var real = fx.CreateFirstGame("RealFirst");
        var plan = await fx.PlanAsync(real);
        var junction = Path.Combine(fx.Scan.GamesDir, "LinkedFirst");
        TestJunction.Create(junction, real);

        var scan = await fx.ScanAsync(junction);
        Assert.Empty(scan.Games);
        Assert.Contains(scan.SkippedFolders, s => s.Path == junction && s.Reason.Contains("junction", StringComparison.Ordinal));

        // A plan whose game folder became a junction after the scan is rejected.
        Directory.Move(real, real + "-moved");
        TestJunction.Create(real, real + "-moved");
        var result = fx.CreateService().Import(plan);
        Assert.Equal(ImportRejectionKind.ReparsePoint, Assert.Single(result.Games).RejectionKind);
        Assert.False(File.Exists(plan.Games[0].EgiPath));
    }

    [Fact]
    public async Task ForeignMancpn_RejectsTheGame_AndIsNotOverwritten()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        Assert.True(plan.Games[0].WritesMancpn);
        ScanFixture.WriteMancpn(dir, ScanFixture.Guid1, "other-ns", "other-item", "other-app");
        var foreignBytes = File.ReadAllBytes(plan.Games[0].MancpnPath);
        var before = fx.RegistryFiles();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportRejectionKind.ForeignMancpn, Assert.Single(result.Games).RejectionKind);
        Assert.Equal(foreignBytes, File.ReadAllBytes(plan.Games[0].MancpnPath));
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.False(Directory.Exists(fx.BackupRoot));
    }

    [Fact]
    public async Task LockedMancpnAfterScan_RejectsWithUnreadableMancpn_AndNeverRecycles()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var mancpnPath = plan.Games[0].MancpnPath;
        var foreignBytes = MancpnSerializer.Serialize("other-ns", "other-item", "other-app");
        File.WriteAllBytes(mancpnPath, foreignBytes);
        var before = fx.RegistryFiles();

        ImportResult result;
        using (var locked = new FileStream(mancpnPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = fx.CreateService().Import(plan);
        }

        Assert.Equal(ImportOutcome.NothingToImport, result.Outcome);
        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Rejected, game.Status);
        Assert.Equal(ImportRejectionKind.UnreadableMancpn, game.RejectionKind);
        Assert.Equal(foreignBytes, File.ReadAllBytes(mancpnPath));
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.False(Directory.Exists(fx.BackupRoot));
    }

    [Fact]
    public async Task OneGameRejected_OtherIsImported_WithRenumberedRevision()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(first, second);
        Assert.Equal(11, plan.Games[1].Revision.Number);
        ScanFixture.WriteMancpn(first, ScanFixture.Guid1, "other-ns", "other-item", "other-app");

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(GameImportStatus.Rejected, result.Games.Single(g => g.Directory == first).Status);
        var imported = result.Games.Single(g => g.Directory == second);
        Assert.Equal(GameImportStatus.Imported, imported.Status);
        Assert.Equal(10, imported.RevisionNumber);
        Assert.Equal(10, fx.ReadRevision().Number);
        Assert.Equal("08DEF5F63FDBF9A0000000000000000A", EgiSerializer.ReadFile(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")).Revision);
    }

    [Fact]
    public async Task BackupFolderBlockedByFile_IsRefusedAsNotWritable()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var blocker = Path.Combine(fx.Scan.Root, "blocker");
        File.WriteAllText(blocker, "file");
        var settings = fx.Settings with { BackupRoot = Path.Combine(blocker, "backups") };
        var before = fx.RegistryFiles();

        var result = new ImportService(settings, fx.Services).Import(plan);

        Assert.Equal(ImportRefusalKind.NotWritable, result.Refusal!.Kind);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task RegistryFolderWithoutCreateRight_IsRefusedAsNotWritable()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows ACL test.");
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var before = fx.RegistryFiles();
        var directory = new DirectoryInfo(fx.RegistryDir);
        var user = WindowsIdentity.GetCurrent().User!;
        var deny = new FileSystemAccessRule(user, FileSystemRights.CreateFiles, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny);
        var security = directory.GetAccessControl();
        security.AddAccessRule(deny);
        directory.SetAccessControl(security);
        ImportResult result;
        try
        {
            result = fx.CreateService().Import(plan);
        }
        finally
        {
            var restore = directory.GetAccessControl();
            restore.RemoveAccessRule(deny);
            directory.SetAccessControl(restore);
        }

        Assert.Equal(ImportRefusalKind.NotWritable, result.Refusal!.Kind);
        Assert.Contains(fx.RegistryDir, result.Refusal.Message, StringComparison.OrdinalIgnoreCase);
        AssertNothingWritten(fx, before, plan);
    }

    [Fact]
    public async Task PlanForAnotherRegistry_IsArgumentError()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var other = fx.Settings with { Paths = EpicPaths.FromEpicDataRoot(Path.Combine(fx.Scan.Root, "other-epic")) };

        Assert.Throws<ArgumentException>(() => new ImportService(other, fx.Services).Import(plan));
    }

    /// <summary>
    /// Registry unchanged, no backup folder, nothing recycled, and no <c>.mancpn</c> or temporary file at all in the
    /// games' <c>.egstore</c> (none of these tests creates one beforehand).
    /// </summary>
    internal static void AssertNothingWritten(ImportFixture fx, SortedDictionary<string, byte[]> registryBefore, ImportPlan plan)
    {
        ImportFixture.AssertSameFiles(registryBefore, fx.RegistryFiles());
        Assert.False(Directory.Exists(fx.BackupRoot), "No backup folder may be created.");
        Assert.Empty(fx.RecycleBin.Recycled);
        foreach (var game in plan.Games)
        {
            var egstore = Path.GetDirectoryName(game.MancpnPath)!;
            Assert.Empty(Directory.EnumerateFiles(egstore, "*.mancpn"));
            Assert.Empty(Directory.EnumerateFiles(egstore, "*.egsli-tmp"));
        }
    }
}
