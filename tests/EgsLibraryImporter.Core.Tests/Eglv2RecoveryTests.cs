using System.Runtime.Versioning;
using System.Security.AccessControl;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// The new launcher (eglv2): crashes and failures at every step, the launcher taking an <c>.item</c> during the import,
/// per-game undo, backup refusals and the branches of the undo. Synthetic folders only.
/// </summary>
public sealed class Eglv2RecoveryTests
{
    private const string OtherId = "ABABABABABABABABABABABABABABABAB";

    private static string ItemPath(ImportFixture fx, string installationId) => Path.Combine(fx.Scan.ManifestsDir(), installationId + ".item");

    private static string MancpnPath(string dir, string installationId) => Path.Combine(dir, ".egstore", installationId + ".mancpn");

    private static void AssertNoTempFiles(ImportFixture fx, params string[] gameDirs)
    {
        if (Directory.Exists(fx.Scan.ManifestsDir()))
        {
            Assert.Empty(Directory.EnumerateFiles(fx.Scan.ManifestsDir(), "*" + DurableFile.TempSuffix));
        }

        foreach (var dir in gameDirs)
        {
            Assert.Empty(Directory.EnumerateFiles(Path.Combine(dir, ".egstore"), "*" + DurableFile.TempSuffix));
        }
    }

    /// <summary>Runs the import and stops it like a dead process at <paramref name="step"/>; returns the backup id.</summary>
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

    // ---------------------------------------------------------------- Recovery after a crash at every step

    /// <summary>
    /// A crash at every step of one game, the launcher not started: recovery leaves no <c>.item</c> of the import and no
    /// temporary file, recycles a <c>.mancpn</c> it created, unlocks imports, and the game can be imported again. (A
    /// crash right after the result of a game was recorded is the two-game case below: that game counts as imported.)
    /// </summary>
    [Theory]
    [InlineData(ImportStep.WriteMancpnTemp, false)]
    [InlineData(ImportStep.WriteMancpnTemp, true)]
    [InlineData(ImportStep.RenameMancpn, false)]
    [InlineData(ImportStep.RenameMancpn, true)]
    [InlineData(ImportStep.WriteEgiTemp, false)]
    [InlineData(ImportStep.WriteEgiTemp, true)]
    [InlineData(ImportStep.RenameEgi, false)]
    [InlineData(ImportStep.RenameEgi, true)]
    [InlineData(ImportStep.Verify, false)]
    [InlineData(ImportStep.Verify, true)]
    [InlineData(ImportStep.RecordResult, false)]
    public async Task CrashAtStep_RecoveryRemovesEverythingOfTheGame_AndItCanBeImportedAgain(ImportStep step, bool afterTheChange)
    {
        using var fx = new ImportFixture();
        var list = Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var listBytes = File.ReadAllBytes(list);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var mancpn = MancpnPath(dir, ScanFixture.Guid1);
        var id = Crash(fx, plan, step, afterTheChange);
        var mancpnWasCreated = File.Exists(mancpn);
        Assert.True(fx.ReadJournal(id).IsIncomplete);

        var dry = fx.CreateService().Recover(id, dryRun: true);
        Assert.Equal(RollbackOutcome.DryRun, dry.Outcome);
        Assert.Empty(fx.RecycleBin.Recycled);

        var result = fx.CreateService().Recover(id);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        AssertNoTempFiles(fx, dir);
        Assert.False(File.Exists(mancpn));
        Assert.Equal(mancpnWasCreated, fx.RecycleBin.RecycledPaths.Contains(mancpn));
        Assert.Equal(listBytes, File.ReadAllBytes(list));
        Assert.Empty(fx.CreateService().FindIncompleteImports());
        var journal = fx.ReadJournal(id);
        Assert.False(journal.IsIncomplete);
        Assert.Single(journal.Recoveries);

        var again = fx.CreateService().Import(await Eglv2ImportTests.PlanAsync(fx, dir));
        Assert.Equal(ImportOutcome.Completed, again.Outcome);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
    }

    [Fact]
    public async Task CrashInTheSecondGame_RecoveryKeepsTheFirst_AndRemovesTheSecond()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, first, second);
        var id = Crash(fx, plan, ImportStep.RenameEgi, afterTheChange: true, only: p => p.Contains(ScanFixture.Guid2, StringComparison.Ordinal));
        var firstItem = File.ReadAllBytes(ItemPath(fx, ScanFixture.Guid1));
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid2)));

        var result = fx.CreateService().Recover(id);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Contains(result.Games.Single(g => g.Directory == first).Actions, a => a.Kind == RollbackActionKind.SkipGame);
        Assert.Equal(firstItem, File.ReadAllBytes(ItemPath(fx, ScanFixture.Guid1)));
        Assert.True(File.Exists(MancpnPath(first, ScanFixture.Guid1)));
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid2)));
        Assert.False(File.Exists(MancpnPath(second, ScanFixture.Guid2)));
        Assert.Equal(
            new[] { ItemPath(fx, ScanFixture.Guid2), MancpnPath(second, ScanFixture.Guid2) }.Order(StringComparer.Ordinal),
            fx.RecycleBin.RecycledPaths.Order(StringComparer.Ordinal));
        AssertNoTempFiles(fx, first, second);
        Assert.Empty(fx.CreateService().FindIncompleteImports());

        // The second game is offered again; the first waits for the launcher.
        var scan = await fx.ScanAsync(first, second);
        Assert.Equal(GameStatus.PendingLauncherImport, scan.Games.Single(g => g.Directory == first).Status);
        Assert.Equal(ImportOutcome.Completed, fx.CreateService().Import(await Eglv2ImportTests.PlanAsync(fx, second)).Outcome);
    }

    // ---------------------------------------------------------------- Handled failures

    [Theory]
    [InlineData(ImportStep.WriteEgiTemp, false)]
    [InlineData(ImportStep.WriteEgiTemp, true)]
    [InlineData(ImportStep.RenameEgi, false)]
    [InlineData(ImportStep.RenameEgi, true)]
    [InlineData(ImportStep.Verify, false)]
    [InlineData(ImportStep.Verify, true)]
    public async Task AccessDeniedAtStep_TheGameIsUndone_ItemAndMancpnRemoved(ImportStep step, bool afterTheChange)
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var service = fx.CreateService();
        Action<ImportStep, string> fail = (s, _) =>
        {
            if (s == step)
            {
                throw new UnauthorizedAccessException("Injected: access denied");
            }
        };
        if (afterTheChange)
        {
            service.FaultInjectionAfter = fail;
        }
        else
        {
            service.FaultInjection = fail;
        }

        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(step, game.FailedStep);
        Assert.Empty(game.RollbackProblems);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        AssertNoTempFiles(fx, dir);
        if (step != ImportStep.WriteEgiTemp || afterTheChange)
        {
            Assert.Contains(fx.RecycleBin.RecycledPaths, p => p.StartsWith(ItemPath(fx, ScanFixture.Guid1), StringComparison.Ordinal));
        }

        Assert.Empty(fx.CreateService().FindIncompleteImports());
        Assert.Equal(ImportOutcome.Completed, fx.CreateService().Import(await Eglv2ImportTests.PlanAsync(fx, dir)).Outcome);
    }

    [Theory]
    [InlineData("process")]
    [InlineData("list")]
    public async Task ChangeAfterTheFirstGame_TheRemainingGamesAreNotStarted(string change)
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, first, second);
        var service = fx.CreateService();
        service.FaultInjectionAfter = (step, path) =>
        {
            if (step == ImportStep.Verify && path.Contains(ScanFixture.Guid1, StringComparison.Ordinal))
            {
                if (change == "process")
                {
                    fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 4242));
                }
                else
                {
                    File.AppendAllText(fx.Scan.InstallationsPath(), Eglv2TestData.Line(OtherId, Path.Combine(fx.Scan.Root, "other"), "x", "y", "z") + "\n");
                }
            }
        };

        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        Assert.Equal(GameImportStatus.Imported, result.Games.Single(g => g.Directory == first).Status);
        var notStarted = result.Games.Single(g => g.Directory == second);
        Assert.Equal(GameImportStatus.NotStarted, notStarted.Status);
        Assert.Contains(change == "process" ? "Epic process started" : "installations list has changed", notStarted.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid2)));
        Assert.False(File.Exists(MancpnPath(second, ScanFixture.Guid2)));
        var journal = fx.ReadJournal(result.BackupId!);
        Assert.Equal(JournalGameStatus.NotStarted, journal.Games.Single(g => g.InstallationId == ScanFixture.Guid2).Status);
        Assert.False(journal.IsIncomplete);
    }

    // ---------------------------------------------------------------- The launcher takes the .item during the import

    [Fact]
    public async Task LauncherTakesTheItemRightAfterTheRename_TheGameIsKeptAsImported_MancpnUntouched()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.Verify)
            {
                Eglv2ImportTests.LauncherTakes(fx, ScanFixture.Guid1, dir);
            }
        };

        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Imported, game.Status);
        Assert.Contains(game.Warnings, w => w.Contains("right after it was written", StringComparison.Ordinal));
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
        var journalGame = Assert.Single(fx.ReadJournal(result.BackupId!).Games);
        Assert.Equal(JournalGameStatus.Imported, journalGame.Status);
        Assert.Contains(journalGame.Warnings, w => w.Contains("right after it was written", StringComparison.Ordinal));

        // The launcher has it: a rollback refuses honestly.
        Assert.Equal(RollbackRefusalKind.AlreadyInLauncher, fx.CreateService().Rollback(result.BackupId!).Refusal!.Kind);
    }

    [Fact]
    public async Task LauncherTakesTheItem_ThenTheImportFails_TheGameIsKept_NotUndone()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RecordResult)
            {
                Eglv2ImportTests.LauncherTakes(fx, ScanFixture.Guid1, dir);
                throw new IOException("Injected: disk error");
            }
        };

        var result = service.Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Imported, game.Status);
        Assert.Contains(game.Warnings, w => w.Contains("Injected: disk error", StringComparison.Ordinal));
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
        var journalGame = Assert.Single(fx.ReadJournal(result.BackupId!).Games);
        Assert.Equal(JournalGameStatus.Imported, journalGame.Status);
        Assert.Empty(fx.CreateService().FindIncompleteImports());
    }

    [Fact]
    public async Task ItemGoneAtVerify_ButNotInTheList_TheGameIsUndone()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.Verify)
            {
                File.Move(ItemPath(fx, ScanFixture.Guid1), Path.Combine(fx.Scan.Root, "moved.item"));
            }
        };

        var result = service.Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(ImportStep.Verify, game.FailedStep);
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
    }

    /// <summary>
    /// The launcher takes the <c>.item</c> at Verify, and its list cannot be read then (only <c>.prev</c> is on disk):
    /// whether it has the game is unknown, so nothing is undone and the <c>.mancpn</c> stays. A later rollback decides by
    /// the list once it can be read: a listed game is kept; an unlisted one gets its <c>.mancpn</c> moved to the Recycle Bin.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ItemGoneAtVerify_AndTheListCannotBeRead_NothingIsUndone_TheRollbackDecidesLater(bool launcherListsTheGame)
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var list = fx.Scan.InstallationsPath();
        var previous = fx.Paths.Eglv2PreviousInstallationsPath!;
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.Verify)
            {
                if (launcherListsTheGame)
                {
                    Eglv2ImportTests.LauncherTakes(fx, ScanFixture.Guid1, dir);
                }
                else
                {
                    File.Move(ItemPath(fx, ScanFixture.Guid1), Path.Combine(fx.Scan.Root, "moved.item"));
                }

                File.Move(list, previous); // the launcher is rewriting its list
            }
        };

        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(ImportStep.Verify, game.FailedStep);
        Assert.Contains("unknown whether the launcher imported this game", game.Reason, StringComparison.Ordinal);
        Assert.Contains("installations.jsonl.prev", game.Reason, StringComparison.Ordinal);
        Assert.Contains(game.RollbackProblems, p => p.Contains("Nothing of this game was undone", StringComparison.Ordinal));
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
        var journalGame = Assert.Single(fx.ReadJournal(result.BackupId!).Games);
        Assert.Equal(JournalGameStatus.Failed, journalGame.Status);
        Assert.NotEmpty(journalGame.RollbackProblems);
        Assert.Null(journalGame.UndoneAt);

        // While the list still cannot be read, a rollback is refused and changes nothing.
        Assert.Equal(RollbackRefusalKind.RegistryUnavailable, fx.CreateService().Rollback(result.BackupId!).Refusal!.Kind);
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));

        // The launcher finished writing its list: the rollback decides by it.
        File.Move(previous, list);
        var rollback = fx.CreateService().Rollback(result.BackupId!);
        if (launcherListsTheGame)
        {
            Assert.Equal(RollbackRefusalKind.AlreadyInLauncher, rollback.Refusal!.Kind);
            Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
            Assert.Empty(fx.RecycleBin.Recycled);
        }
        else
        {
            Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
            Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
            Assert.Equal(MancpnPath(dir, ScanFixture.Guid1), Assert.Single(fx.RecycleBin.RecycledPaths));
        }
    }

    // ---------------------------------------------------------------- Backup refusals

    [Fact]
    public async Task ListChangesBeforeItIsCopied_TheBackupIsRefused_NothingWritten()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var time = new HookedTime(fx.Time.Now);
        var service = new ImportService(fx.Settings, fx.Services with { Time = time });

        // The first clock reading of the import is the backup's timestamp: the list is read already, not copied yet.
        time.OnFirstRead = () => File.AppendAllText(fx.Scan.InstallationsPath(), Eglv2TestData.Line(OtherId, Path.Combine(fx.Scan.Root, "other"), "x", "y", "z") + "\n");
        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Refused, result.Outcome);
        Assert.Equal(ImportRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.Contains("installations list changed during the backup", result.Refusal!.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Equal(JournalOutcome.BackupFailed, fx.ReadJournal(result.BackupId!).Outcome);
    }

    [Fact]
    public async Task ListChangesAfterItWasCopied_TheBackupIsRefused_NothingWritten()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var service = fx.CreateService();
        service.AfterInstallationsCopy = _ =>
            File.AppendAllText(fx.Scan.InstallationsPath(), Eglv2TestData.Line(OtherId, Path.Combine(fx.Scan.Root, "other"), "x", "y", "z") + "\n");

        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Refused, result.Outcome);
        Assert.Equal(ImportRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.Contains("state changed during the backup", result.Refusal!.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.Equal(JournalOutcome.BackupFailed, fx.ReadJournal(result.BackupId!).Outcome);
    }

    [Fact]
    public async Task CopyOfTheListDoesNotMatch_TheBackupIsRefused_NothingWritten()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        var service = fx.CreateService();
        service.AfterInstallationsCopy = copy => File.WriteAllText(copy, "damaged");

        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Refused, result.Outcome);
        Assert.Equal(ImportRefusalKind.BackupFailed, result.Refusal!.Kind);
        Assert.Contains("does not match the original", result.Refusal!.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Equal(JournalOutcome.BackupFailed, fx.ReadJournal(result.BackupId!).Outcome);
    }

    // ---------------------------------------------------------------- Undo branches

    private static async Task<(ImportFixture Fx, string BackupId, string Dir)> ImportFirstAsync()
    {
        var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await Eglv2ImportTests.PlanAsync(fx, dir));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        return (fx, import.BackupId!, dir);
    }

    [Fact]
    public async Task Undo_JournalOfAnotherLauncherFolder_IsRefused()
    {
        var (fx, id, _) = await ImportFirstAsync();
        using var owner = fx;
        var otherManifests = Path.Combine(fx.Scan.Root, "elsewhere", "Manifests");
        var service = new ImportService(fx.Settings with { Paths = fx.Paths with { LauncherManifestsDir = otherManifests } }, fx.Services);

        var result = service.Rollback(id);

        Assert.Equal(RollbackRefusalKind.RegistryMismatch, result.Refusal!.Kind);
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Recovery_OfACompletedImport_IsRefused()
    {
        var (fx, id, _) = await ImportFirstAsync();
        using var owner = fx;

        var result = fx.CreateService().Recover(id);

        Assert.Equal(RollbackRefusalKind.NotIncomplete, result.Refusal!.Kind);
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Rollback_ItemThatCannotBeOpened_IsLeftInPlace_AndTheMancpnIsKept()
    {
        var (fx, id, dir) = await ImportFirstAsync();
        using var owner = fx;
        RollbackResult result;
        using (new FileStream(ItemPath(fx, ScanFixture.Guid1), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = fx.CreateService().Rollback(id);
        }

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        var actions = Assert.Single(result.Games).Actions;
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Skipped && a.Reason!.Contains("cannot be opened", StringComparison.Ordinal));
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Skipped);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Rollback_ItemNotRecycled_TheMancpnIsSkipped()
    {
        var (fx, id, dir) = await ImportFirstAsync();
        using var owner = fx;
        var item = ItemPath(fx, ScanFixture.Guid1);
        fx.RecycleBin.FailWhen = p => p == item;

        var result = fx.CreateService().Rollback(id);

        Assert.Equal(RollbackOutcome.Failed, result.Outcome);
        var actions = Assert.Single(result.Games).Actions;
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Failed);
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Skipped && a.Reason!.Contains("removing the launcher file failed", StringComparison.Ordinal));
        Assert.True(File.Exists(item));
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Null(Assert.Single(fx.ReadJournal(id).Games).UndoneAt);
    }

    [Theory]
    [InlineData("process")]
    [InlineData("list")]
    [InlineData("item")]
    public async Task Rollback_ChangeRightBeforeTheFirstChange_IsRefused_NothingChanged(string change)
    {
        var (fx, id, dir) = await ImportFirstAsync();
        using var owner = fx;
        var service = fx.CreateService();
        service.BeforeUndoApply = _ =>
        {
            switch (change)
            {
                case "process":
                    fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 4242));
                    break;
                case "list":
                    File.AppendAllText(fx.Scan.InstallationsPath(), Eglv2TestData.Line(OtherId, Path.Combine(fx.Scan.Root, "other"), "x", "y", "z") + "\n");
                    break;
                default:
                    fx.Scan.WriteItem(OtherId, Path.Combine(fx.Scan.Root, "other"), "x", "y", "z");
                    break;
            }
        };

        var result = service.Rollback(id);

        Assert.Equal(RollbackOutcome.Refused, result.Outcome);
        Assert.Equal(change == "process" ? RollbackRefusalKind.LauncherRunning : RollbackRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.Empty(fx.ReadJournal(id).Rollbacks);
    }

    [Theory]
    [InlineData("list")]
    [InlineData("item")]
    public async Task Rollback_FolderStillNamedByTheLauncher_KeepsTheMancpn_RecyclesTheItem(string namedBy)
    {
        var (fx, id, dir) = await ImportFirstAsync();
        using var owner = fx;
        if (namedBy == "list")
        {
            File.AppendAllText(fx.Scan.InstallationsPath(), Eglv2TestData.Line(OtherId, dir, "x", "y", "z") + "\n");
        }
        else
        {
            fx.Scan.WriteItem(OtherId, dir, "x", "y", "z");
        }

        var result = fx.CreateService().Rollback(id);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        var actions = Assert.Single(result.Games).Actions;
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Done);
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Skipped);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Equal(ItemPath(fx, ScanFixture.Guid1), Assert.Single(fx.RecycleBin.RecycledPaths));
    }

    // ---------------------------------------------------------------- Launcher state that cannot be read

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task ManifestsFolderThatCannotBeListed_GameIsLauncherListUnavailable_AndPlanningIsRefused()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        Directory.CreateDirectory(fx.Scan.ManifestsDir());
        ScanResult scan;
        using (new DenyAccess(fx.Scan.ManifestsDir(), FileSystemRights.ListDirectory))
        {
            scan = await fx.ScanAsync(dir);
        }

        Assert.Equal(LauncherKind.Eglv2, scan.Launcher);
        Assert.Equal(GameStatus.LauncherListUnavailable, Assert.Single(scan.Games).Status);
        Assert.Contains("Manifests folder cannot be listed", Assert.Single(scan.Games).Reason, StringComparison.Ordinal);
        Assert.Equal(ImportPlanningErrorKind.RegistryUnavailable, Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scan.Games, scan)).Kind);
    }

    [Fact]
    public void Fingerprint_SeesARemovedAndAModifiedItem()
    {
        using var fx = new ImportFixture();
        fx.Scan.UseEglv2();
        var path = fx.Scan.WriteItem(OtherId, Path.Combine(fx.Scan.Root, "other"), "x", "y", "z");
        var before = Eglv2Fingerprint.Capture(fx.Paths);

        File.AppendAllText(path, " ");
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(1));
        Assert.Equal($"The .item file {OtherId}.item was modified.", before.DescribeDifference(Eglv2Fingerprint.Capture(fx.Paths)));

        File.Move(path, Path.Combine(fx.Scan.Root, "moved.item"));
        Assert.Equal($"The .item file {OtherId}.item was removed from the Manifests folder.", before.DescribeDifference(Eglv2Fingerprint.Capture(fx.Paths)));

        // The caller's own files are not compared.
        Assert.Null(before.DescribeDifference(Eglv2Fingerprint.Capture(fx.Paths), [OtherId + ".item"]));
    }

    // ---------------------------------------------------------------- Unreadable .mancpn

    [Fact]
    public async Task UnreadableMancpn_IsReplaced_AndAnUndoLeavesItInTheRecycleBin()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var mancpn = MancpnPath(dir, ScanFixture.Guid1);
        File.WriteAllText(mancpn, "{broken");
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        Assert.True(Assert.Single(plan.Games).RecyclesUnreadableMancpn);

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Contains(Assert.Single(result.Games).Warnings, w => w.Contains("unreadable", StringComparison.Ordinal));
        Assert.Equal(mancpn, Assert.Single(fx.RecycleBin.RecycledPaths));
        Assert.True(File.Exists(mancpn));
        Assert.NotEqual("{broken", File.ReadAllText(mancpn));
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));

        // The undo removes what the import wrote (the .item and our .mancpn); the old unreadable one stays in the Recycle Bin.
        var rollback = fx.CreateService().Rollback(result.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        var actions = Assert.Single(rollback.Games).Actions;
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Done);
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Done);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(mancpn));
        Assert.Equal(new[] { mancpn, ItemPath(fx, ScanFixture.Guid1), mancpn }, fx.RecycleBin.RecycledPaths, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("{broken", File.ReadAllText(fx.RecycleBin.Recycled[0].HeldAt));
        Assert.NotEqual("{broken", File.ReadAllText(fx.RecycleBin.Recycled[2].HeldAt));
    }

    // ---------------------------------------------------------------- An EOSH import interrupted before the move to the new launcher

    /// <summary>
    /// Current behaviour, pinned: an import for EOSH that was interrupted before the machine moved to the new launcher is
    /// neither offered for recovery nor blocks imports for the new launcher (its journal names the EOSH folder).
    /// </summary>
    [Fact]
    public async Task InterruptedEoshImport_AfterTheMoveToTheNewLauncher_IsNotOffered_AndDoesNotBlock()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var eoshPlan = await fx.PlanAsync(dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                throw new SimulatedCrashException();
            }
        };
        Assert.Throws<SimulatedCrashException>(() => service.Import(eoshPlan));
        Assert.Single(fx.CreateService().FindIncompleteImports());

        Eglv2ImportTests.UseEglv2WithForeignGame(fx);

        Assert.Empty(fx.CreateService().FindIncompleteImports());
        var import = fx.CreateService().Import(await Eglv2ImportTests.PlanAsync(fx, dir));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
    }

    // ---------------------------------------------------------------- A new launcher folder without a list yet

    [Fact]
    public async Task FreshLauncherFolderWithoutAList_ImportsWithoutAListCopy_AndTheRollbackWorks()
    {
        using var fx = new ImportFixture();
        fx.Scan.MoveEoshRegistryAway();
        Directory.CreateDirectory(fx.Paths.Eglv2DataDir!);
        var dir = fx.CreateFirstGame();

        var scan = await fx.ScanAsync(dir);
        Assert.Equal(LauncherKind.Eglv2, scan.Launcher);
        Assert.Equal(GameStatus.Ready, Assert.Single(scan.Games).Status);

        var import = fx.CreateService().Import(ImportPlanner.Plan(scan.Games, scan));

        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(fx.Scan.InstallationsPath()));
        Assert.Empty(fx.ReadJournal(import.BackupId!).BackupFiles);

        var rollback = fx.CreateService().Rollback(import.BackupId!);
        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
    }

    [Fact]
    public async Task FreshLauncherFolder_ListAppearsAfterTheScan_TheImportIsRefused()
    {
        using var fx = new ImportFixture();
        fx.Scan.MoveEoshRegistryAway();
        Directory.CreateDirectory(fx.Paths.Eglv2DataDir!);
        var dir = fx.CreateFirstGame();
        var plan = await Eglv2ImportTests.PlanAsync(fx, dir);
        fx.Scan.UseEglv2();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Refused, result.Outcome);
        Assert.Equal(ImportRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
    }

    [Fact]
    public async Task OnlyThePreviousList_BlocksScanImportAndRollback()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await Eglv2ImportTests.PlanAsync(fx, dir));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        var second = fx.CreateSecondGame();
        File.Move(fx.Scan.InstallationsPath(), fx.Paths.Eglv2PreviousInstallationsPath!);

        var scan = await fx.ScanAsync(second);
        Assert.Equal(LauncherKind.Eglv2, scan.Launcher);
        Assert.Equal(GameStatus.LauncherListUnavailable, Assert.Single(scan.Games).Status);
        Assert.Equal(ImportPlanningErrorKind.RegistryUnavailable, Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scan.Games, scan)).Kind);

        var rollback = fx.CreateService().Rollback(import.BackupId!);
        Assert.Equal(RollbackRefusalKind.RegistryUnavailable, rollback.Refusal!.Kind);
        Assert.Contains("installations.jsonl.prev", rollback.Refusal.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    /// <summary>A clock that runs an action on its first reading.</summary>
    private sealed class HookedTime(DateTimeOffset now) : TimeProvider
    {
        public Action? OnFirstRead { get; set; }

        public override DateTimeOffset GetUtcNow()
        {
            var action = OnFirstRead;
            OnFirstRead = null;
            action?.Invoke();
            return now;
        }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
