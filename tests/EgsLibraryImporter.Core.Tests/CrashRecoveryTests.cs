using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// States after a sudden stop (reboot) of an import: the import is stopped by an exception the importer does not handle,
/// then files are zeroed or truncated like unflushed writes. Each state is checked for scan, import, recovery and
/// rollback; the final registry is compared byte by byte.
/// </summary>
public sealed class CrashRecoveryTests
{
    private static string Crash(ImportFixture fx, ImportPlan plan, ImportStep step, bool afterTheChange, Func<string, bool>? only = null)
    {
        var service = fx.CreateService();
        Action<ImportStep, string> crash = (s, path) =>
        {
            if (s == step && (only?.Invoke(path) ?? true))
            {
                throw new SimulatedCrashException();
            }
        };
        if (afterTheChange)
        {
            service.FaultInjectionAfter = crash;
        }
        else
        {
            service.FaultInjection = crash;
        }

        Assert.Throws<SimulatedCrashException>(() => service.Import(plan));
        return Assert.Single(fx.CreateService().FindIncompleteImports()).Id;
    }

    private static void AssertNoTempFiles(ImportFixture fx, string gameDir)
    {
        Assert.Empty(Directory.EnumerateFiles(fx.RegistryDir, "*.egsli-tmp"));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(gameDir, ".egstore"), "*.egsli-tmp"));
    }

    /// <summary>
    /// Crash at every step of a game that replaces an old entry; recovery (or a rollback) returns the registry to the
    /// state before the import. Revision.json: unchanged when only temporary files were left, otherwise current + 1.
    /// </summary>
    [Theory]
    [InlineData(ImportStep.WriteMancpnTemp, false, false, 9)]
    [InlineData(ImportStep.WriteMancpnTemp, true, false, 9)]
    [InlineData(ImportStep.RenameMancpn, false, false, 9)]
    [InlineData(ImportStep.RenameMancpn, true, false, 10)]
    [InlineData(ImportStep.WriteEgiTemp, false, false, 10)]
    [InlineData(ImportStep.WriteEgiTemp, true, false, 10)]
    [InlineData(ImportStep.RecycleReplacedEntry, false, false, 10)]
    [InlineData(ImportStep.RecycleReplacedEntry, true, false, 10)]
    [InlineData(ImportStep.RenameEgi, false, false, 10)]
    [InlineData(ImportStep.RenameEgi, true, false, 10)]
    [InlineData(ImportStep.WriteRevisionTemp, false, false, 10)]
    [InlineData(ImportStep.WriteRevisionTemp, true, false, 10)]
    [InlineData(ImportStep.ReplaceRevision, false, false, 10)]
    [InlineData(ImportStep.ReplaceRevision, true, false, 11)]
    [InlineData(ImportStep.Verify, false, false, 11)]
    [InlineData(ImportStep.Verify, true, false, 11)]
    [InlineData(ImportStep.RecordResult, false, false, 11)]
    [InlineData(ImportStep.WriteEgiTemp, true, true, 10)]
    [InlineData(ImportStep.RenameEgi, false, true, 10)]
    [InlineData(ImportStep.ReplaceRevision, true, true, 11)]
    [InlineData(ImportStep.RecordResult, false, true, 11)]
    public async Task CrashAtStep_RecoveryRestoresTheRegistry(ImportStep step, bool afterTheChange, bool useRollback, long expectedRevision)
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var before = fx.RegistryFiles();
        var dir = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(dir);
        var id = Crash(fx, plan, step, afterTheChange);
        Assert.True(fx.ReadJournal(id).IsIncomplete);

        var dry = useRollback ? fx.CreateService().Rollback(id, dryRun: true) : fx.CreateService().Recover(id, dryRun: true);
        Assert.Equal(RollbackOutcome.DryRun, dry.Outcome);
        Assert.True(fx.ReadJournal(id).IsIncomplete);

        var result = useRollback ? fx.CreateService().Rollback(id) : fx.CreateService().Recover(id);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, expectedRevision), fx.RegistryFiles());
        Assert.True(File.Exists(oldEgi));
        Assert.False(File.Exists(plan.Games[0].MancpnPath));
        AssertNoTempFiles(fx, dir);
        var journal = fx.ReadJournal(id);
        Assert.False(journal.IsIncomplete);
        Assert.Equal(JournalOutcome.Failed, journal.Outcome);
        Assert.Single(useRollback ? journal.Rollbacks : journal.Recoveries);
        Assert.Empty(fx.CreateService().FindIncompleteImports());
        if (result.PreRollbackCopyPath is { } copy)
        {
            Assert.True(Directory.Exists(Path.Combine(copy, "registry")));
        }

        // Nothing is undone twice.
        var again = fx.CreateService().Rollback(id);
        Assert.Equal(RollbackOutcome.Completed, again.Outcome);
        Assert.Null(again.RevisionAfter);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, expectedRevision), fx.RegistryFiles());
        Assert.Equal(RollbackRefusalKind.NotIncomplete, fx.CreateService().Recover(id).Refusal!.Kind);
    }

    [Theory]
    [InlineData("zeros")]
    [InlineData("truncated")]
    public async Task OwnEntryZeroedOrTruncated_IsReportedByScan_AndRemovedByRecovery(string damage)
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var before = fx.RegistryFiles();
        var dir = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(dir);
        var id = Crash(fx, plan, ImportStep.Verify, afterTheChange: true);
        var egi = plan.Games[0].EgiPath;
        var bytes = File.ReadAllBytes(egi);
        File.WriteAllBytes(egi, damage == "zeros" ? new byte[bytes.Length] : bytes[..(bytes.Length / 2)]);

        // Scan: the entry is reported as unreadable and the game is not offered for import.
        var scan = await fx.ScanAsync(dir);
        Assert.Contains(ScanFixture.Guid2 + ".egi", scan.UnreadableRegistryEntries);
        var game = Assert.Single(scan.Games);
        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Contains("recover", game.Reason, StringComparison.Ordinal);

        var result = fx.CreateService().Recover(id);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Contains(result.Games.Single().Actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Done);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 11), fx.RegistryFiles());
        Assert.True(File.Exists(oldEgi));
        Assert.Empty(result.UnreadableRegistryEntries);

        // The game can be imported again.
        Assert.Equal(ImportOutcome.Completed, (await fx.ImportAsync(dir)).Outcome);
    }

    [Fact]
    public async Task ForeignUnreadableEntry_IsReportedEverywhere_AndNeverTouched()
    {
        using var fx = new ImportFixture();
        const string foreignName = "ABCDEFABCDEFABCDEFABCDEFABCDEF77.egi";
        var foreign = Path.Combine(fx.RegistryDir, foreignName);
        File.WriteAllBytes(foreign, new byte[500]);
        var dir = fx.CreateFirstGame();

        var scan = await fx.ScanAsync(dir);
        Assert.Equal(new[] { foreignName }, scan.UnreadableRegistryEntries);
        Assert.Equal(GameStatus.Ready, Assert.Single(scan.Games).Status);

        var import = fx.CreateService().Import(ImportPlanner.Plan(scan.Games, scan.Registry!));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.Equal(new[] { foreignName }, import.UnreadableRegistryEntries);

        var rollback = fx.CreateService().Rollback(import.BackupId!);
        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        Assert.Equal(new[] { foreignName }, rollback.UnreadableRegistryEntries);
        Assert.Equal(new byte[500], File.ReadAllBytes(foreign));
        Assert.DoesNotContain(foreign, fx.RecycleBin.RecycledPaths);

        // A crashed import with a foreign unreadable entry around: recovery leaves it too.
        var plan = await fx.PlanAsync(fx.CreateSecondGame());
        var id = Crash(fx, plan, ImportStep.RenameEgi, afterTheChange: true);
        var recovery = fx.CreateService().Recover(id);
        Assert.Equal(RollbackOutcome.Completed, recovery.Outcome);
        Assert.Equal(new[] { foreignName }, recovery.UnreadableRegistryEntries);
        Assert.Equal(new byte[500], File.ReadAllBytes(foreign));
    }

    [Theory]
    [InlineData("zeros")]
    [InlineData("truncated")]
    public async Task RevisionZeroedOrTruncated_IsRepairedByRecovery(string damage)
    {
        using var fx = new ImportFixture();
        var before = fx.RegistryFiles();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var id = Crash(fx, plan, ImportStep.ReplaceRevision, afterTheChange: true);
        var revision = File.ReadAllBytes(fx.Paths.EoshRevisionFilePath);
        File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, damage == "zeros" ? new byte[revision.Length] : revision[..10]);

        var scan = await fx.ScanAsync(dir);
        Assert.Null(scan.RegistryRevision);
        Assert.Contains(scan.Warnings, w => w.Contains("Registry revision is unavailable", StringComparison.Ordinal));
        Assert.Equal(ImportPlanningErrorKind.RevisionUnavailable, Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scan.Games, scan.Registry!)).Kind);

        var dry = fx.CreateService().Recover(id, dryRun: true);
        Assert.True(dry.RevisionRepaired);

        var result = fx.CreateService().Recover(id);

        // Timestamp of the backup copy; number = max(9 in the copy, 10 in the entry this import wrote) + 1.
        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.True(result.RevisionRepaired);
        Assert.Equal(new EoshRevision(ScanFixture.RevisionTimestamp, 11), result.RevisionAfter);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 11), fx.RegistryFiles());
        Assert.Contains(fx.ReadJournal(id).Recoveries.Single().Actions, a => a.Contains("Revision.json repaired", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("zeros")]
    [InlineData("truncated")]
    public async Task JournalZeroedOrTruncated_IsRefused_AndBlocksImportsUntilDismissed(string damage)
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var id = Crash(fx, plan, ImportStep.Verify, afterTheChange: true);
        var journalBytes = File.ReadAllBytes(fx.JournalPath(id));
        File.WriteAllBytes(fx.JournalPath(id), damage == "zeros" ? new byte[journalBytes.Length] : journalBytes[..(journalBytes.Length / 2)]);
        var registry = fx.RegistryFiles();

        Assert.Empty(fx.CreateService().FindIncompleteImports());
        var listed = Assert.Single(fx.CreateService().ListBackups());
        Assert.NotNull(listed.Error);
        Assert.Equal(RollbackRefusalKind.JournalInvalid, fx.CreateService().Recover(id).Refusal!.Kind);
        Assert.Equal(RollbackRefusalKind.JournalInvalid, fx.CreateService().Rollback(id).Refusal!.Kind);
        Assert.Equal(CleanupRefusalKind.JournalInvalid, fx.CreateService().CleanupLeftovers(id).RefusalKind);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());

        // The written entry is valid: the scan shows the game as registered. The damaged backup may hide an interrupted
        // import: other imports are refused until the user dismisses it, then they run.
        Assert.Equal(GameStatus.AlreadyRegistered, Assert.Single((await fx.ScanAsync(dir)).Games).Status);
        Assert.True(listed.IsPossiblyInterrupted);
        var second = fx.CreateSecondGame();
        var blocked = await fx.ImportAsync(second);
        Assert.Equal(ImportRefusalKind.PossiblyInterruptedImport, blocked.Refusal!.Kind);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.Equal(DismissOutcome.Recycled, fx.CreateService().DismissBackup(id).Outcome);
        Assert.Equal(ImportOutcome.Completed, (await fx.ImportAsync(second)).Outcome);
    }

    [Fact]
    public async Task CrashOnTheSecondGame_RecoveryKeepsTheFirst_RollbackRemovesBoth()
    {
        using var fx = new ImportFixture();
        var before = fx.RegistryFiles();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(first, second);
        var id = Crash(fx, plan, ImportStep.RenameEgi, afterTheChange: true, only: p => p.Contains(ScanFixture.Guid2, StringComparison.Ordinal));

        var recovery = fx.CreateService().Recover(id);

        Assert.Equal(RollbackOutcome.Completed, recovery.Outcome);
        Assert.Contains(recovery.Games, g => g.InstallationId == ScanFixture.Guid1 && g.Actions.Single().Kind == RollbackActionKind.SkipGame);
        var expected = ImportFixture.WithRevision(before, 11);
        expected[ScanFixture.Guid1 + ".egi"] = plan.Games[0].EgiBytes;
        ImportFixture.AssertSameFiles(expected, fx.RegistryFiles());
        Assert.True(File.Exists(Path.Combine(first, ".egstore", ScanFixture.Guid1 + ".mancpn")));
        Assert.False(File.Exists(Path.Combine(second, ".egstore", ScanFixture.Guid2 + ".mancpn")));
        var journal = fx.ReadJournal(id);
        Assert.Equal(JournalGameStatus.Imported, journal.Games[0].Status);
        Assert.Equal(JournalGameStatus.Failed, journal.Games[1].Status);

        var rollback = fx.CreateService().Rollback(id);

        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 12), fx.RegistryFiles());
        Assert.False(File.Exists(Path.Combine(first, ".egstore", ScanFixture.Guid1 + ".mancpn")));
    }

    [Fact]
    public async Task FailedGameWithLeftoverFiles_IsCleanedByRollback()
    {
        using var fx = new ImportFixture();
        var before = fx.RegistryFiles();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.Verify)
            {
                throw new IOException("Injected");
            }
        };
        fx.RecycleBin.FailWhen = path => path.EndsWith(".egi", StringComparison.OrdinalIgnoreCase);
        var import = service.Import(plan);
        Assert.Equal(ImportOutcome.Failed, import.Outcome);
        Assert.NotEmpty(import.Games[0].RollbackProblems);
        Assert.True(File.Exists(plan.Games[0].EgiPath));
        fx.RecycleBin.FailWhen = null;

        var rollback = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        Assert.False(File.Exists(plan.Games[0].EgiPath));
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 10), fx.RegistryFiles());
    }

    [Fact]
    public async Task InterruptedDuringTheBackup_IsRecoveredWithoutTouchingTheRegistry()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var before = fx.RegistryFiles();
        var import = fx.CreateService().Import(plan);
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(import.BackupId!).Outcome);

        // A journal that stopped in the backup phase.
        fx.EditJournal(import.BackupId!, j =>
        {
            j.Outcome = JournalOutcome.BackingUp;
            j.Rollbacks.Clear();
            foreach (var g in j.Games)
            {
                g.Status = JournalGameStatus.Planned;
                g.UndoneAt = null;
            }
        });
        var registry = fx.RegistryFiles();
        Assert.Single(fx.CreateService().FindIncompleteImports());

        var recovery = fx.CreateService().Recover(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, recovery.Outcome);
        Assert.Empty(recovery.Games);
        Assert.Null(recovery.RevisionAfter);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.Equal(JournalOutcome.BackupFailed, fx.ReadJournal(import.BackupId!).Outcome);
        Assert.NotEqual(before["Revision.json"], registry["Revision.json"]);
    }
}
