using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;
using static EgsLibraryImporter.Core.Tests.TestSupport.SandboxComparison;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// Progress of import, rollback, recovery and cleanup: stages in order, reported before they start (a synchronous
/// observer looks at the disk at that moment), never between a last check and the change it guards (an observer that
/// changes the state at that moment is caught by the check), nothing extra for dry runs and refusals, and a pure
/// observation (a progress that throws, or one that records, changes nothing on disk and nothing in the result).
/// </summary>
public sealed class OperationProgressTests
{
    private const string OldFirstInstallationId = "FEDCBA9876543210FEDCBA9876543210";

    private static readonly ImportStep[] FreshGameSteps =
    [
        ImportStep.WriteMancpnTemp,
        ImportStep.RenameMancpn,
        ImportStep.WriteEgiTemp,
        ImportStep.RenameEgi,
        ImportStep.WriteRevisionTemp,
        ImportStep.ReplaceRevision,
        ImportStep.Verify,
        ImportStep.RecordResult,
    ];

    // ---- Import: order ----

    [Fact]
    public async Task Import_TwoGames_ReportsStagesGamesAndStepsInOrder()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(first, second);
        var reports = new List<ImportProgress>();

        var result = fx.CreateService().Import(plan, new SyncProgress<ImportProgress>(reports.Add));

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(
            new[] { ImportPhase.Checking, ImportPhase.CreatingBackup, ImportPhase.RecyclingTempFiles, ImportPhase.WritingGame, ImportPhase.Finishing, ImportPhase.RotatingBackups },
            Collapse(reports.Select(r => r.Phase)));

        var gameStarts = reports.Where(r => r.Phase == ImportPhase.WritingGame && r.Step is null).ToList();
        Assert.Equal(2, gameStarts.Count);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(i + 1, gameStarts[i].GameNumber);
            Assert.Equal(2, gameStarts[i].GameCount);
            Assert.Equal(plan.Games[i].Directory, gameStarts[i].Directory);
            Assert.Equal(plan.Games[i].Title, gameStarts[i].Title);
            Assert.Null(gameStarts[i].Path);

            var number = i + 1;
            var game = plan.Games[i];
            var steps = reports.Where(r => r.Phase == ImportPhase.WritingGame && r.GameNumber == number && r.Step is not null).ToList();
            Assert.Equal(FreshGameSteps, steps.Select(s => s.Step!.Value));
            Assert.All(steps, s =>
            {
                Assert.Equal(2, s.GameCount);
                Assert.Equal(game.Directory, s.Directory);
            });
            Assert.Equal(game.EgiPath, steps.Single(s => s.Step == ImportStep.Verify).Path);
            Assert.Equal(fx.JournalPath(result.BackupId!), steps.Single(s => s.Step == ImportStep.RecordResult).Path);
            Assert.Equal(fx.Paths.EoshRevisionFilePath, steps.Single(s => s.Step == ImportStep.ReplaceRevision).Path);
        }

        // Game 1 is announced before its steps, and all of game 1 comes before game 2.
        Assert.True(reports.IndexOf(gameStarts[0]) < reports.FindIndex(r => r.GameNumber == 1 && r.Step is not null));
        Assert.True(reports.FindLastIndex(r => r.GameNumber == 1) < reports.IndexOf(gameStarts[1]));
        Assert.All(
            reports.Where(r => r.Phase is not (ImportPhase.WritingGame or ImportPhase.UndoingGame)),
            r => Assert.Equal(0, r.GameNumber));
    }

    [Fact]
    public async Task Import_ReplacedEntry_ReportsTheRecycleStepWithItsFile()
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var plan = await fx.PlanAsync(fx.CreateSecondGame());
        var reports = new List<ImportProgress>();

        var result = fx.CreateService().Import(plan, new SyncProgress<ImportProgress>(reports.Add));

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        var recycle = Assert.Single(reports, r => r.Step == ImportStep.RecycleReplacedEntry);
        Assert.Equal(oldEgi, recycle.Path);
        Assert.Equal(1, recycle.GameNumber);
        Assert.True(
            reports.IndexOf(recycle) < reports.FindIndex(r => r.Step == ImportStep.RenameEgi),
            "The Recycle Bin step is reported before the rename that follows it.");
    }

    [Fact]
    public async Task Import_SecondGameFails_GamesNotStartedAreNotReported_ResultAsWithoutProgress()
    {
        using var baseline = new ImportFixture();
        using var observed = new ImportFixture();
        var reports = new List<ImportProgress>();

        var expected = await ImportWithFailingSecondGameAsync(baseline, null);
        var actual = await ImportWithFailingSecondGameAsync(observed, new SyncProgress<ImportProgress>(reports.Add));

        Assert.Equal(ImportOutcome.Failed, actual.Outcome);
        Assert.Equal(
            new[] { GameImportStatus.Imported, GameImportStatus.Failed, GameImportStatus.NotStarted },
            actual.Games.Select(g => g.Status));
        Assert.Equal(NormalizedJson(baseline, expected), NormalizedJson(observed, actual));
        AssertSameDisk(baseline, observed);

        Assert.Equal(
            new[] { ImportPhase.Checking, ImportPhase.CreatingBackup, ImportPhase.RecyclingTempFiles, ImportPhase.WritingGame, ImportPhase.UndoingGame, ImportPhase.Finishing },
            Collapse(reports.Select(r => r.Phase)));
        Assert.Equal(new[] { 1, 2 }, reports.Where(r => r.Phase == ImportPhase.WritingGame && r.Step is null).Select(r => r.GameNumber));
        Assert.All(reports.Where(r => r.GameNumber > 0), r => Assert.Equal(3, r.GameCount));
        Assert.DoesNotContain(reports, r => r.GameNumber == 3);
        var undo = Assert.Single(reports, r => r.Phase == ImportPhase.UndoingGame);
        Assert.Equal(2, undo.GameNumber);
        Assert.Equal(ImportStep.WriteEgiTemp, reports.Last(r => r.GameNumber == 2 && r.Step is not null).Step);
    }

    [Fact]
    public async Task Import_LauncherStartsBeforeTheSecondGame_ItGetsOnlyItsFirstReport()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame(), fx.CreateSecondGame());
        var reports = new List<ImportProgress>();
        var progress = new SyncProgress<ImportProgress>(p =>
        {
            reports.Add(p);
            if (p.Phase == ImportPhase.WritingGame && p.GameNumber == 2 && p.Step is null)
            {
                fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 1));
            }
        });

        var result = fx.CreateService().Import(plan, progress);

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        Assert.Equal(new[] { GameImportStatus.Imported, GameImportStatus.NotStarted }, result.Games.Select(g => g.Status));
        var second = Assert.Single(reports, r => r.GameNumber == 2);
        Assert.Equal(ImportPhase.WritingGame, second.Phase);
        Assert.Null(second.Step);
        Assert.DoesNotContain(reports, r => r.Phase == ImportPhase.UndoingGame);
        Assert.Equal(
            new[] { ImportPhase.Checking, ImportPhase.CreatingBackup, ImportPhase.RecyclingTempFiles, ImportPhase.WritingGame, ImportPhase.Finishing },
            Collapse(reports.Select(r => r.Phase)));
    }

    // ---- Import: refusals ----

    [Fact]
    public async Task Import_LauncherRunning_ReportsOnlyTheChecks()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 1));
        var reports = new List<ImportProgress>();

        var result = fx.CreateService().Import(plan, new SyncProgress<ImportProgress>(reports.Add));

        Assert.Equal(ImportRefusalKind.LauncherRunning, result.Refusal!.Kind);
        Assert.Equal(new[] { ImportPhase.Checking }, reports.Select(r => r.Phase));
    }

    [Fact]
    public async Task Import_RegistryChangedSinceTheScan_ReportsOnlyTheChecks()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        fx.Scan.AddEgi("EEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE5", Path.Combine(fx.Scan.Root, "elsewhere"), ns: "ns-x", item: "item-x", app: "app-x");
        var reports = new List<ImportProgress>();

        var result = fx.CreateService().Import(plan, new SyncProgress<ImportProgress>(reports.Add));

        Assert.Equal(ImportRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.Equal(new[] { ImportPhase.Checking }, reports.Select(r => r.Phase));
    }

    [Fact]
    public async Task Import_NothingToImport_ReportsOnlyTheChecks()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        File.SetLastWriteTimeUtc(plan.Games[0].ManifestPath, plan.Games[0].ManifestLastWriteTimeUtc.AddMinutes(1));
        var reports = new List<ImportProgress>();

        var result = fx.CreateService().Import(plan, new SyncProgress<ImportProgress>(reports.Add));

        Assert.Equal(ImportOutcome.NothingToImport, result.Outcome);
        Assert.Equal(new[] { ImportPhase.Checking }, reports.Select(r => r.Phase));
    }

    [Fact]
    public async Task Import_BackupFailed_ReportsTheChecksAndTheBackup()
    {
        using var fx = new ImportFixture();
        var foreign = fx.AddForeignEntryWithManifestUris();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var reports = new List<ImportProgress>();

        ImportResult result;
        using (new FileStream(foreign, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = fx.CreateService().Import(plan, new SyncProgress<ImportProgress>(reports.Add));
        }

        Assert.Equal(ImportRefusalKind.BackupFailed, result.Refusal!.Kind);
        Assert.Equal(new[] { ImportPhase.Checking, ImportPhase.CreatingBackup }, reports.Select(r => r.Phase));
    }

    [Fact]
    public async Task Import_TempCleanupFailed_ReportsUpToTheTemporaryFiles()
    {
        using var fx = new ImportFixture();
        var temp = Path.Combine(fx.RegistryDir, ScanFixture.Guid3 + ".egi.egsli-tmp");
        File.WriteAllBytes(temp, new byte[10]);
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        fx.RecycleBin.ThrowWhen = path => path == temp ? new RecycleBinException(RecycleBinErrorKind.Timeout, "Injected: timed out.") : null;
        var reports = new List<ImportProgress>();

        var result = fx.CreateService().Import(plan, new SyncProgress<ImportProgress>(reports.Add));

        Assert.Equal(ImportRefusalKind.TempCleanupFailed, result.Refusal!.Kind);
        Assert.Equal(new[] { ImportPhase.Checking, ImportPhase.CreatingBackup, ImportPhase.RecyclingTempFiles }, reports.Select(r => r.Phase));
    }

    [Fact]
    public async Task Import_JournalWriteFailed_ReportsUpToTheTemporaryFiles()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        string? journal = null;
        fx.RecycleBin.ThrowWhen = _ =>
        {
            // The first Recycle Bin call is the stale temporary file below: lock the journal right then.
            journal ??= Directory.EnumerateFiles(fx.BackupRoot, "journal.json", SearchOption.AllDirectories).Single();
            File.SetAttributes(journal, FileAttributes.ReadOnly);
            return null;
        };
        File.WriteAllBytes(Path.Combine(fx.RegistryDir, "stale.egi.egsli-tmp"), [1]);
        var reports = new List<ImportProgress>();

        ImportResult result;
        try
        {
            result = fx.CreateService().Import(plan, new SyncProgress<ImportProgress>(reports.Add));
        }
        finally
        {
            if (journal is not null)
            {
                File.SetAttributes(journal, FileAttributes.Normal);
            }
        }

        Assert.Equal(ImportRefusalKind.JournalWriteFailed, result.Refusal!.Kind);
        Assert.Equal(new[] { ImportPhase.Checking, ImportPhase.CreatingBackup, ImportPhase.RecyclingTempFiles }, reports.Select(r => r.Phase));
    }

    // ---- Import: reported before the stage, before the last check ----

    [Fact]
    public async Task Import_StateAtTheReports_IsBeforeTheStage()
    {
        using var fx = new ImportFixture();
        const string oldBackup = "20200101-000000";
        fx.WriteFinishedBackup(oldBackup);
        var oldBackupDir = Path.Combine(fx.BackupRoot, oldBackup);
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var seen = new List<string>();
        var progress = new SyncProgress<ImportProgress>(p =>
        {
            switch (p.Phase)
            {
                case ImportPhase.CreatingBackup:
                    seen.Add("backup folders: " + string.Join(",", Directory.GetDirectories(fx.BackupRoot).Select(Path.GetFileName)));
                    break;
                case ImportPhase.RotatingBackups:
                    seen.Add("old backup there: " + Directory.Exists(oldBackupDir));
                    break;
            }
        });

        var result = new ImportService(fx.Settings with { BackupsToKeep = 1 }, fx.Services).Import(plan, progress);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(new[] { "backup folders: " + oldBackup, "old backup there: True" }, seen);
        Assert.False(Directory.Exists(oldBackupDir));
        Assert.Contains(oldBackupDir, fx.RecycleBin.RecycledPaths);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("foreign-entry")]
    public async Task Import_ChangeAtTheRevisionStepReport_IsCaughtByTheLastCheck(string change)
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var foreignRevision = new EoshRevision(ScanFixture.RevisionTimestamp, 50).ToRevisionFileBytes();
        var foreignEgi = Path.Combine(fx.RegistryDir, "EEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE5.egi");
        var progress = new SyncProgress<ImportProgress>(p =>
        {
            if (p.Step == ImportStep.ReplaceRevision)
            {
                if (change == "revision")
                {
                    File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, foreignRevision);
                }
                else
                {
                    fx.Scan.AddEgi("EEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE5", Path.Combine(fx.Scan.Root, "elsewhere"), ns: "ns-x", item: "item-x", app: "app-x");
                }
            }
        });

        var result = fx.CreateService().Import(plan, progress);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(ImportStep.ReplaceRevision, game.FailedStep);
        Assert.Empty(game.RollbackProblems);
        Assert.False(File.Exists(plan.Games[0].EgiPath));
        Assert.False(File.Exists(plan.Games[0].MancpnPath));
        Assert.Empty(Directory.EnumerateFiles(fx.RegistryDir, "*.egsli-tmp"));
        if (change == "revision")
        {
            Assert.Contains("Revision.json changed", game.Reason, StringComparison.Ordinal);
            Assert.Equal(foreignRevision, File.ReadAllBytes(fx.Paths.EoshRevisionFilePath));
        }
        else
        {
            Assert.Contains("registry changed", game.Reason, StringComparison.Ordinal);
            Assert.True(File.Exists(foreignEgi));
            Assert.Equal(ScanFixture.RevisionNumber, fx.ReadRevision().Number);
        }
    }

    // ---- Rollback and recovery: order ----

    [Fact]
    public async Task Rollback_ReportsStagesGamesAndActions_DryRunOnlyTheChecks()
    {
        using var fx = new ImportFixture();
        fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame(), fx.CreateSecondGame()));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);

        var dryReports = new List<RollbackProgress>();
        var dry = fx.CreateService().Rollback(import.BackupId!, dryRun: true, progress: new SyncProgress<RollbackProgress>(dryReports.Add));
        Assert.Equal(RollbackOutcome.DryRun, dry.Outcome);
        Assert.Equal(new[] { RollbackPhase.Checking }, dryReports.Select(r => r.Phase));

        var reports = new List<RollbackProgress>();
        var result = fx.CreateService().Rollback(import.BackupId!, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(
            new[] { RollbackPhase.Checking, RollbackPhase.CopyingRegistry, RollbackPhase.UndoingGame, RollbackPhase.UpdatingRevision, RollbackPhase.Finishing },
            Collapse(reports.Select(r => r.Phase)));
        AssertGameReports(reports, result);
        Assert.Contains(reports, r => r.Action == RollbackActionKind.RestoreReplacedEntry);
    }

    [Fact]
    public async Task Rollback_LauncherRunning_ReportsOnlyTheChecks()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 1));
        var reports = new List<RollbackProgress>();

        var result = fx.CreateService().Rollback(import.BackupId!, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(RollbackRefusalKind.LauncherRunning, result.Refusal!.Kind);
        Assert.Equal(new[] { RollbackPhase.Checking }, reports.Select(r => r.Phase));
    }

    [Fact]
    public async Task Rollback_NothingToUndo_ReportsTheChecksAndTheJournalOnly()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(import.BackupId!).Outcome);
        var reports = new List<RollbackProgress>();

        var result = fx.CreateService().Rollback(import.BackupId!, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Null(result.RevisionAfter);
        Assert.Equal(new[] { RollbackPhase.Checking, RollbackPhase.Finishing }, reports.Select(r => r.Phase));
    }

    [Fact]
    public async Task Rollback_ActionFails_ItIsReported_TheSkippedActionAfterItIsNot()
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var import = fx.CreateService().Import(plan);
        fx.RecycleBin.FailWhen = path => path == plan.Games[0].EgiPath;
        var reports = new List<RollbackProgress>();

        var result = fx.CreateService().Rollback(import.BackupId!, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(RollbackOutcome.Failed, result.Outcome);
        var actions = Assert.Single(result.Games).Actions;
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Failed);
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Skipped);
        Assert.Equal(
            new[] { RollbackActionKind.RecycleEntry },
            reports.Where(r => r.Action is not null).Select(r => r.Action!.Value));
        Assert.Equal(
            new[] { RollbackPhase.Checking, RollbackPhase.CopyingRegistry, RollbackPhase.UndoingGame, RollbackPhase.Finishing },
            Collapse(reports.Select(r => r.Phase)));
        AssertGameReports(reports, result);
    }

    [Fact]
    public async Task Recover_ReportsStagesGamesAndActions_DryRunOnlyTheChecks()
    {
        using var fx = new ImportFixture();
        fx.AddReplaceableSecondGameEntry();
        var id = CrashDuringImport(fx, await fx.PlanAsync(fx.CreateSecondGame()), ImportStep.RenameEgi);

        var dryReports = new List<RollbackProgress>();
        var dry = fx.CreateService().Recover(id, dryRun: true, progress: new SyncProgress<RollbackProgress>(dryReports.Add));
        Assert.Equal(RollbackOutcome.DryRun, dry.Outcome);
        Assert.Equal(new[] { RollbackPhase.Checking }, dryReports.Select(r => r.Phase));

        var reports = new List<RollbackProgress>();
        var result = fx.CreateService().Recover(id, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.True(result.IsRecovery);
        Assert.Equal(
            new[] { RollbackPhase.Checking, RollbackPhase.CopyingRegistry, RollbackPhase.UndoingGame, RollbackPhase.UpdatingRevision, RollbackPhase.Finishing },
            Collapse(reports.Select(r => r.Phase)));
        AssertGameReports(reports, result);
    }

    [Fact]
    public async Task Recover_KeptGame_IsNotReported_GamesAreCountedAmongThoseWithActions()
    {
        using var fx = new ImportFixture();
        fx.AddReplaceableSecondGameEntry();
        var second = fx.CreateSecondGame();
        var id = CrashDuringImport(fx, await fx.PlanAsync(fx.CreateFirstGame(), second), ImportStep.RecycleReplacedEntry);
        var reports = new List<RollbackProgress>();

        var result = fx.CreateService().Recover(id, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(2, result.Games.Count);
        Assert.Contains(result.Games, g => g.Actions.All(a => a.Kind == RollbackActionKind.SkipGame));
        var games = reports.Where(r => r.Phase == RollbackPhase.UndoingGame).ToList();
        Assert.NotEmpty(games);
        Assert.All(games, r =>
        {
            Assert.Equal(1, r.GameNumber);
            Assert.Equal(1, r.GameCount);
            Assert.Equal(second, r.Directory);
        });
        Assert.Single(games, r => r.Action is null);
    }

    [Fact]
    public async Task Recover_ImportNotInterrupted_ReportsOnlyTheChecks()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        var reports = new List<RollbackProgress>();

        var result = fx.CreateService().Recover(import.BackupId!, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(RollbackRefusalKind.NotIncomplete, result.Refusal!.Kind);
        Assert.Equal(new[] { RollbackPhase.Checking }, reports.Select(r => r.Phase));
    }

    // ---- Rollback: refusals after the copy ----

    [Fact]
    public async Task Rollback_SnapshotFailed_ReportsTheChecksAndTheCopy()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        var reports = new List<RollbackProgress>();
        FileStream? held = null;
        var progress = new SyncProgress<RollbackProgress>(p =>
        {
            reports.Add(p);
            if (p.Phase == RollbackPhase.CopyingRegistry)
            {
                held = new FileStream(fx.Paths.EoshRevisionFilePath, FileMode.Open, FileAccess.Read, FileShare.None);
            }
        });

        RollbackResult result;
        try
        {
            result = fx.CreateService().Rollback(import.BackupId!, progress: progress);
        }
        finally
        {
            held?.Dispose();
        }

        Assert.Equal(RollbackRefusalKind.SnapshotFailed, result.Refusal!.Kind);
        Assert.Equal(new[] { RollbackPhase.Checking, RollbackPhase.CopyingRegistry }, reports.Select(r => r.Phase));
        Assert.True(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi")));
    }

    [Theory]
    [InlineData("launcher")]
    [InlineData("registry")]
    public async Task Rollback_RefusedByTheLastChecks_AfterTheFirstWorkReport(string change)
    {
        using var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var import = fx.CreateService().Import(plan);
        var registry = fx.RegistryFiles();
        fx.RecycleBin.Recycled.Clear();
        var service = fx.CreateService();
        service.BeforeUndoApply = _ =>
        {
            if (change == "launcher")
            {
                fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 5));
            }
            else
            {
                fx.Scan.AddEgi("ABCDEFABCDEFABCDEFABCDEFABCDEF55", Path.Combine(fx.Scan.Root, "x"), ns: "a", item: "b", app: "c");
            }
        };
        var reports = new List<RollbackProgress>();

        var result = service.Rollback(import.BackupId!, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(change == "launcher" ? RollbackRefusalKind.LauncherRunning : RollbackRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.Equal(
            new[] { RollbackPhase.Checking, RollbackPhase.CopyingRegistry, RollbackPhase.UndoingGame, RollbackPhase.UndoingGame },
            reports.Select(r => r.Phase));
        Assert.Null(reports[2].Action);
        Assert.Equal(RollbackActionKind.RecycleEntry, reports[3].Action);
        Assert.Equal(plan.Games[0].EgiPath, reports[3].Path);
        Assert.Empty(fx.RecycleBin.Recycled);
        if (change == "launcher")
        {
            ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        }
    }

    // ---- Rollback: reported before the stage, before the last checks ----

    [Fact]
    public async Task Rollback_StateAtTheReports_IsBeforeTheStage()
    {
        using var fx = new ImportFixture();
        fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        var seen = new List<string>();
        var progress = new SyncProgress<RollbackProgress>(p =>
        {
            switch (p.Phase)
            {
                case RollbackPhase.CopyingRegistry:
                    seen.Add("pre-change copies: " + Directory.GetDirectories(import.BackupPath!, "pre-*").Length);
                    break;
                case RollbackPhase.UndoingGame when p.Action is { } action:
                    seen.Add($"{action} target exists: {File.Exists(p.Path)}");
                    break;
                case RollbackPhase.UpdatingRevision:
                    seen.Add("revision: " + fx.ReadRevision().Number);
                    break;
            }
        });

        var result = fx.CreateService().Rollback(import.BackupId!, progress: progress);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(
            new[]
            {
                "pre-change copies: 0",
                "RecycleEntry target exists: True",
                "RecycleMancpn target exists: True",
                "RestoreReplacedEntry target exists: False",
                "revision: 10",
            },
            seen);
        Assert.Equal(11, fx.ReadRevision().Number);
    }

    [Fact]
    public async Task Rollback_LauncherStartsAtTheFirstGameReport_IsRefused_NothingChanged()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        var registry = fx.RegistryFiles();
        fx.RecycleBin.Recycled.Clear();
        var progress = new SyncProgress<RollbackProgress>(p =>
        {
            if (p.Phase == RollbackPhase.UndoingGame && p.Action is null)
            {
                fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 3));
            }
        });

        var result = fx.CreateService().Rollback(import.BackupId!, progress: progress);

        Assert.Equal(RollbackRefusalKind.LauncherRunning, result.Refusal!.Kind);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.Empty(fx.ReadJournal(import.BackupId!).Rollbacks);
    }

    [Fact]
    public async Task Rollback_OnlyRevisionRepair_LauncherStartsAtTheRevisionReport_IsRefused_NothingChanged()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(import.BackupId!).Outcome);
        var zeros = new byte[File.ReadAllBytes(fx.Paths.EoshRevisionFilePath).Length];
        File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, zeros);
        var reports = new List<RollbackProgress>();
        var progress = new SyncProgress<RollbackProgress>(p =>
        {
            reports.Add(p);
            if (p.Phase == RollbackPhase.UpdatingRevision)
            {
                fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 3));
            }
        });

        var result = fx.CreateService().Rollback(import.BackupId!, progress: progress);

        Assert.Equal(RollbackRefusalKind.LauncherRunning, result.Refusal!.Kind);
        Assert.Equal(new[] { RollbackPhase.Checking, RollbackPhase.CopyingRegistry, RollbackPhase.UpdatingRevision }, reports.Select(r => r.Phase));
        Assert.Equal(zeros, File.ReadAllBytes(fx.Paths.EoshRevisionFilePath));
        Assert.Single(fx.ReadJournal(import.BackupId!).Rollbacks);
    }

    [Fact]
    public async Task Rollback_OnlyRevisionRepair_ReportsTheRevisionOnce()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(import.BackupId!).Outcome);
        File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, new byte[File.ReadAllBytes(fx.Paths.EoshRevisionFilePath).Length]);
        var reports = new List<RollbackProgress>();

        var result = fx.CreateService().Rollback(import.BackupId!, progress: new SyncProgress<RollbackProgress>(reports.Add));

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.True(result.RevisionRepaired);
        Assert.Equal(
            new[] { RollbackPhase.Checking, RollbackPhase.CopyingRegistry, RollbackPhase.UpdatingRevision, RollbackPhase.Finishing },
            reports.Select(r => r.Phase));
    }

    // ---- Cleanup ----

    [Fact]
    public async Task Cleanup_ReportsCheckAndMove_DryRunOnlyTheCheck()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));

        var dryReports = new List<CleanupProgress>();
        var dry = fx.CreateService().CleanupLeftovers(import.BackupId!, dryRun: true, progress: new SyncProgress<CleanupProgress>(dryReports.Add));
        Assert.Equal(CleanupItemStatus.Planned, Assert.Single(dry.Items).Status);
        Assert.Equal(
            new[]
            {
                new CleanupProgress(CleanupPhase.Checking),
                new CleanupProgress(CleanupPhase.CheckingFolder) { FolderNumber = 1, FolderCount = 1, Path = oldDir },
            },
            dryReports);

        fx.RecycleBin.Recycled.Clear();
        var seen = new List<string>();
        var reports = new List<CleanupProgress>();
        var result = fx.CreateService().CleanupLeftovers(import.BackupId!, progress: new SyncProgress<CleanupProgress>(p =>
        {
            reports.Add(p);
            if (p.Phase == CleanupPhase.MovingFolderToRecycleBin)
            {
                seen.Add($"folder exists: {Directory.Exists(p.Path)}, recycled: {fx.RecycleBin.Recycled.Count}");
            }
        }));

        Assert.Equal(CleanupItemStatus.Recycled, Assert.Single(result.Items).Status);
        Assert.Equal(
            new[]
            {
                new CleanupProgress(CleanupPhase.Checking),
                new CleanupProgress(CleanupPhase.CheckingFolder) { FolderNumber = 1, FolderCount = 1, Path = oldDir },
                new CleanupProgress(CleanupPhase.MovingFolderToRecycleBin) { FolderNumber = 1, FolderCount = 1, Path = oldDir },
            },
            reports);
        Assert.Equal(new[] { "folder exists: True, recycled: 0" }, seen);
    }

    [Fact]
    public async Task Cleanup_RefusedFolder_IsCheckedButNotMoved()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 1));
        var reports = new List<CleanupProgress>();

        var result = fx.CreateService().CleanupLeftovers(import.BackupId!, progress: new SyncProgress<CleanupProgress>(reports.Add));

        Assert.Equal(CleanupRefusalKind.LauncherRunning, Assert.Single(result.Items).RefusalKind);
        Assert.Equal(new[] { CleanupPhase.Checking, CleanupPhase.CheckingFolder }, reports.Select(r => r.Phase));
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    public void Cleanup_UnknownBackup_ReportsOnlyTheChecks()
    {
        using var fx = new ImportFixture();
        var reports = new List<CleanupProgress>();

        var result = fx.CreateService().CleanupLeftovers("20200101-000000", progress: new SyncProgress<CleanupProgress>(reports.Add));

        Assert.Equal(CleanupRefusalKind.BackupNotFound, result.RefusalKind);
        Assert.Equal(new[] { CleanupPhase.Checking }, reports.Select(r => r.Phase));
    }

    [Fact]
    public async Task Cleanup_JunctionAtTheMoveReport_IsCaughtByTheLastPathCheck()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        fx.RecycleBin.Recycled.Clear();
        var progress = new SyncProgress<CleanupProgress>(p =>
        {
            if (p.Phase == CleanupPhase.MovingFolderToRecycleBin)
            {
                Directory.Move(oldDir, oldDir + "-real");
                TestJunction.Create(oldDir, oldDir + "-real");
            }
        });

        var result = fx.CreateService().CleanupLeftovers(import.BackupId!, progress: progress);

        var item = Assert.Single(result.Items);
        Assert.Equal(CleanupItemStatus.Refused, item.Status);
        Assert.Equal(CleanupRefusalKind.ChangedBeforeMove, item.RefusalKind);
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.True(Directory.Exists(oldDir + "-real"));
    }

    [Fact]
    public async Task Cleanup_TwoFolders_NumberedWithTheSameStatusesAsWithoutProgress()
    {
        using var baseline = new ImportFixture();
        using var observed = new ImportFixture();
        var reports = new List<CleanupProgress>();

        var expected = await CleanupTwoFoldersAsync(baseline, null);
        var actual = await CleanupTwoFoldersAsync(observed, new SyncProgress<CleanupProgress>(reports.Add));

        Assert.Equal(
            new (CleanupItemStatus, CleanupRefusalKind?)[] { (CleanupItemStatus.Refused, CleanupRefusalKind.ChangedBeforeMove), (CleanupItemStatus.Failed, null) },
            actual.Items.Select(i => (i.Status, i.RefusalKind)));
        Assert.Equal(NormalizedJson(baseline, expected), NormalizedJson(observed, actual));
        AssertSameDisk(baseline, observed);
        Assert.Equal(
            new[]
            {
                (CleanupPhase.Checking, 0, 0),
                (CleanupPhase.CheckingFolder, 1, 2),
                (CleanupPhase.MovingFolderToRecycleBin, 1, 2),
                (CleanupPhase.CheckingFolder, 2, 2),
                (CleanupPhase.MovingFolderToRecycleBin, 2, 2),
            },
            reports.Select(r => (r.Phase, r.FolderNumber, r.FolderCount)));
        Assert.Equal(actual.Items.Select(i => i.Path), reports.Where(r => r.Phase == CleanupPhase.MovingFolderToRecycleBin).Select(r => r.Path!));
    }

    // ---- Progress only observes ----

    /// <summary>
    /// The same scenario runs in two identical sandboxes, once without progress and once with a progress that records
    /// or throws on every call: the result and every file of the sandbox (registry, backups with journal and copies,
    /// game folders, Recycle Bin) are the same, and the operation lock is free afterwards.
    /// </summary>
    [Theory]
    [InlineData("import", false)]
    [InlineData("import", true)]
    [InlineData("import-fails", false)]
    [InlineData("import-fails", true)]
    [InlineData("rollback", false)]
    [InlineData("rollback", true)]
    [InlineData("rollback-fails", false)]
    [InlineData("rollback-fails", true)]
    [InlineData("recover", false)]
    [InlineData("recover", true)]
    [InlineData("cleanup", false)]
    [InlineData("cleanup", true)]
    public async Task Progress_RecordingOrThrowing_ChangesNothing(string operation, bool throwing)
    {
        using var baseline = new ImportFixture();
        using var observed = new ImportFixture();
        var calls = 0;

        SyncProgress<T> Observer<T>() => new(_ =>
        {
            calls++;
            if (throwing)
            {
                throw new InvalidOperationException("Injected progress failure");
            }
        });

        var expected = await RunScenarioAsync(baseline, operation, null, null, null);
        var actual = await RunScenarioAsync(observed, operation, Observer<ImportProgress>(), Observer<RollbackProgress>(), Observer<CleanupProgress>());

        Assert.True(calls >= 3, $"The progress was called {calls} times.");
        Assert.Equal(NormalizedJson(baseline, expected.Result), NormalizedJson(observed, actual.Result));
        AssertSameDisk(baseline, observed);

        // The lock was released: another thread can take it, and the operation runs again instead of being refused as busy.
        Assert.True(OnOtherThread(() =>
        {
            using var held = OperationLock.TryAcquire(observed.RegistryDir);
            return held is not null;
        }));
        var again = OnOtherThread(() => RepeatOperation(observed, operation, actual.BackupId, actual.Plan));
        Assert.NotEqual("OperationInProgress", again);
        Assert.NotEqual("LockUnavailable", again);
    }

    // ---- Helpers ----

    private static async Task<(object Result, string BackupId, ImportPlan Plan)> RunScenarioAsync(
        ImportFixture fx,
        string operation,
        IProgress<ImportProgress>? importProgress,
        IProgress<RollbackProgress>? rollbackProgress,
        IProgress<CleanupProgress>? cleanupProgress)
    {
        // A new game, and a game that replaces an old entry whose folder stays as a leftover.
        fx.AddReplaceableSecondGameEntry();
        var plan = await fx.PlanAsync(fx.CreateFirstGame(), fx.CreateSecondGame());
        switch (operation)
        {
            case "import":
            {
                var result = fx.CreateService().Import(plan, importProgress);
                Assert.Equal(ImportOutcome.Completed, result.Outcome);
                Assert.Single(result.Games[1].Leftovers);
                return (result, result.BackupId!, plan);
            }

            case "import-fails":
            {
                var service = fx.CreateService();
                service.FaultInjection = (step, path) =>
                {
                    if (step == ImportStep.WriteEgiTemp && path.Contains(ScanFixture.Guid2, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new IOException("Injected write failure");
                    }
                };
                var result = service.Import(plan, importProgress);
                Assert.Equal(ImportOutcome.Failed, result.Outcome);
                return (result, result.BackupId!, plan);
            }

            case "rollback":
            {
                var import = fx.CreateService().Import(plan);
                var result = fx.CreateService().Rollback(import.BackupId!, progress: rollbackProgress);
                Assert.Equal(RollbackOutcome.Completed, result.Outcome);
                return (result, import.BackupId!, plan);
            }

            case "rollback-fails":
            {
                var import = fx.CreateService().Import(plan);
                fx.RecycleBin.FailWhen = path => path == plan.Games[0].EgiPath;
                var result = fx.CreateService().Rollback(import.BackupId!, progress: rollbackProgress);
                Assert.Equal(RollbackOutcome.Failed, result.Outcome);
                return (result, import.BackupId!, plan);
            }

            case "recover":
            {
                var id = CrashDuringImport(fx, plan, ImportStep.RecycleReplacedEntry);
                var result = fx.CreateService().Recover(id, progress: rollbackProgress);
                Assert.Equal(RollbackOutcome.Completed, result.Outcome);
                return (result, id, plan);
            }

            case "cleanup":
            {
                var import = fx.CreateService().Import(plan);
                var result = fx.CreateService().CleanupLeftovers(import.BackupId!, progress: cleanupProgress);
                Assert.Equal(CleanupItemStatus.Recycled, Assert.Single(result.Items).Status);
                return (result, import.BackupId!, plan);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    /// <summary>
    /// Runs the operation once more (without progress) and returns its refusal kind, or "none". Each of these
    /// refusals comes only after the lock was taken.
    /// </summary>
    private static string RepeatOperation(ImportFixture fx, string operation, string backupId, ImportPlan plan)
    {
        var service = fx.CreateService();
        return operation switch
        {
            // The registry differs from the plan now: refused as changed.
            "import" or "import-fails" => service.Import(plan).Refusal?.Kind.ToString() ?? "none",
            "rollback" or "rollback-fails" => service.Rollback(backupId).Refusal?.Kind.ToString() ?? "none",

            // The journal says the import is finished now: refused as not interrupted.
            "recover" => service.Recover(backupId).Refusal?.Kind.ToString() ?? "none",
            "cleanup" => service.CleanupLeftovers(backupId).RefusalKind?.ToString() ?? "none",
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };
    }

    private static async Task<ImportResult> ImportWithFailingSecondGameAsync(ImportFixture fx, IProgress<ImportProgress>? progress)
    {
        var plan = await fx.PlanAsync(fx.CreateFirstGame(), fx.CreateSecondGame(), fx.CreateThirdGame());
        var service = fx.CreateService();
        service.FaultInjection = (step, path) =>
        {
            if (step == ImportStep.WriteEgiTemp && path.Contains(ScanFixture.Guid2, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("Injected write failure");
            }
        };

        return service.Import(plan, progress);
    }

    /// <summary>
    /// Both games replace an old entry whose folder stays; the first folder disappears right before its move (refused as
    /// changed), the Recycle Bin fails on the second.
    /// </summary>
    private static async Task<CleanupResult> CleanupTwoFoldersAsync(ImportFixture fx, IProgress<CleanupProgress>? progress)
    {
        var firstOld = Path.Combine(fx.Scan.Root, "old-install", "First");
        Directory.CreateDirectory(Path.Combine(firstOld, ".egstore"));
        File.WriteAllBytes(Path.Combine(firstOld, "partial.bin"), new byte[7]);
        File.WriteAllBytes(
            Path.Combine(firstOld, ".egstore", OldFirstInstallationId + ".mancpn"),
            MancpnSerializer.Serialize(ScanFixture.Ns, ScanFixture.Item, ScanFixture.App));
        fx.Scan.AddEgi(OldFirstInstallationId, firstOld, EgiStates.Incomplete);
        var (_, secondOld) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame(), fx.CreateSecondGame()));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.All(import.Games, g => Assert.Single(g.Leftovers));

        var service = fx.CreateService();
        service.BeforeCleanupMove = path =>
        {
            if (path == firstOld)
            {
                Directory.Move(firstOld, firstOld + "-moved");
            }
        };
        fx.RecycleBin.FailWhen = path => path == secondOld;
        return service.CleanupLeftovers(import.BackupId!, progress: progress);
    }

    /// <summary>Stops the import as if the process died after <paramref name="step"/>; returns the interrupted backup.</summary>
    private static string CrashDuringImport(ImportFixture fx, ImportPlan plan, ImportStep step)
    {
        var service = fx.CreateService();
        service.FaultInjectionAfter = (s, _) =>
        {
            if (s == step)
            {
                throw new SimulatedCrashException();
            }
        };

        Assert.Throws<SimulatedCrashException>(() => service.Import(plan));
        return Assert.Single(fx.CreateService().FindIncompleteImports()).Id;
    }

    /// <summary>
    /// One report per game of the result that has actions carried out, in order and numbered among those games, each
    /// followed by one report per action that was carried out.
    /// </summary>
    private static void AssertGameReports(List<RollbackProgress> reports, RollbackResult result)
    {
        var working = result.Games
            .Where(g => g.Actions.Any(a => a.Status is RollbackActionStatus.Done or RollbackActionStatus.Failed))
            .ToList();
        var games = reports.Where(r => r.Phase == RollbackPhase.UndoingGame && r.Action is null).ToList();
        Assert.Equal(working.Count, games.Count);
        for (var i = 0; i < games.Count; i++)
        {
            var number = i + 1;
            Assert.Equal(number, games[i].GameNumber);
            Assert.Equal(working.Count, games[i].GameCount);
            Assert.Equal(working[i].Directory, games[i].Directory);
            Assert.Equal(working[i].Title, games[i].Title);
            Assert.Equal(working[i].InstallationId, games[i].InstallationId);

            var actions = reports
                .Where(r => r.GameNumber == number && r.Action is not null)
                .Select(r => r.Action!.Value + " " + r.Path)
                .ToList();
            var carriedOut = working[i].Actions
                .Where(a => a.Status is RollbackActionStatus.Done or RollbackActionStatus.Failed)
                .Select(a => a.Kind + " " + a.Path)
                .ToList();
            Assert.Equal(carriedOut, actions);
            Assert.True(reports.IndexOf(games[i]) < reports.FindIndex(r => r.GameNumber == number && r.Action is not null));
        }
    }

    private static List<T> Collapse<T>(IEnumerable<T> items)
    {
        var list = new List<T>();
        foreach (var item in items)
        {
            if (list.Count == 0 || !EqualityComparer<T>.Default.Equals(list[^1], item))
            {
                list.Add(item);
            }
        }

        return list;
    }

    private static T OnOtherThread<T>(Func<T> func)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = func();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("The call on the other thread failed.", error);
        }

        return result;
    }
}
