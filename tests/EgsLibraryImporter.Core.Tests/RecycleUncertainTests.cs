using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// The Recycle Bin reports an uncertain outcome (<see cref="RecycleBinErrorKind.DeletedUnconfirmed"/>,
/// <see cref="RecycleBinErrorKind.Timeout"/>) while a replaced entry is moved: the registry must always hold the old or
/// the new entry of the game (never neither), the result and the journal must say what happened, and a later rollback
/// or recovery must judge by the disk.
/// </summary>
public sealed class RecycleUncertainTests
{
    public static TheoryData<string, string> Cases() => new()
    {
        { "deleted-unconfirmed", "rollback" },
        { "deleted-unconfirmed", "recover" },
        { "timeout-untouched", "rollback" },
        { "timeout-untouched", "recover" },
        { "timeout-gone", "rollback" },
        { "timeout-gone", "recover" },
    };

    /// <summary>Moves a file out of the registry, like a Recycle Bin operation that removed it (or finished late).</summary>
    private static void TakeAway(ImportFixture fx, string path)
    {
        var lost = Path.Combine(fx.Scan.Root, "lost");
        Directory.CreateDirectory(lost);
        File.Move(path, Path.Combine(lost, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(path)));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task UncertainRecycleOfTheReplacedEntry_KeepsAnEntry_ReportsIt_AndUndoRestoresTheRegistry(string behaviour, string undo)
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var dir = fx.CreateSecondGame();
        var newEgi = Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi");
        var before = fx.RegistryFiles();
        var plan = await fx.PlanAsync(dir);
        var triggered = false;
        fx.RecycleBin.ThrowWhen = path =>
        {
            if (triggered || path != oldEgi)
            {
                return null;
            }

            triggered = true;
            if (behaviour != "timeout-untouched")
            {
                TakeAway(fx, path);
            }

            return behaviour == "deleted-unconfirmed"
                ? new RecycleBinException(RecycleBinErrorKind.DeletedUnconfirmed, "Injected: gone without a Recycle Bin item.")
                : new RecycleBinException(RecycleBinErrorKind.Timeout, "Injected: the shell operation timed out.");
        };

        var import = fx.CreateService().Import(plan);

        // Never neither entry: the old one is in place (restored when it was gone), the new one was not written.
        Assert.Equal(ImportOutcome.Failed, import.Outcome);
        var game = Assert.Single(import.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(ImportStep.RecycleReplacedEntry, game.FailedStep);
        Assert.True(File.Exists(oldEgi));
        Assert.False(File.Exists(newEgi));
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());

        // The result says what happened: the error kind as an undo problem, an "uncertain" note, and the restore.
        var kind = behaviour == "deleted-unconfirmed" ? "DeletedUnconfirmed" : "Timeout";
        Assert.Contains(game.RollbackProblems, p => p.Contains(kind, StringComparison.Ordinal) && p.Contains(Path.GetFileName(oldEgi), StringComparison.Ordinal));
        if (behaviour == "timeout-untouched")
        {
            Assert.Contains(game.Warnings, w => w.Contains("may still be moved to the Recycle Bin later", StringComparison.Ordinal));
            Assert.DoesNotContain(game.Warnings, w => w.Contains("restored from the backup", StringComparison.Ordinal));
        }
        else
        {
            Assert.Contains(game.Warnings, w => w.Contains("possibly moved to the Recycle Bin", StringComparison.Ordinal));
            Assert.Contains(game.Warnings, w => w.Contains("restored from the backup", StringComparison.Ordinal));
        }

        // The journal says the same.
        var journalGame = Assert.Single(fx.ReadJournal(import.BackupId!).Games);
        Assert.Equal(JournalGameStatus.Failed, journalGame.Status);
        Assert.Equal(game.RollbackProblems, journalGame.RollbackProblems);
        Assert.Equal(game.Warnings, journalGame.Warnings);

        // A timed-out operation that finishes later removes the old entry after the import.
        var lateCompletion = behaviour == "timeout-untouched";
        if (lateCompletion)
        {
            TakeAway(fx, oldEgi);
        }

        if (undo == "recover")
        {
            // As if the process stopped before the final journal write: the import is interrupted.
            fx.EditJournal(import.BackupId!, j => j.Outcome = JournalOutcome.Applying);
        }

        var result = undo == "recover" ? fx.CreateService().Recover(import.BackupId!) : fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.True(File.Exists(oldEgi));
        Assert.False(File.Exists(newEgi));
        ImportFixture.AssertSameFiles(lateCompletion ? ImportFixture.WithRevision(before, 10) : before, fx.RegistryFiles());
        Assert.NotNull(fx.ReadJournal(import.BackupId!).Games[0].UndoneAt);
        Assert.Empty(fx.CreateService().FindIncompleteImports());
    }

    [Theory]
    [InlineData("rollback")]
    [InlineData("recover")]
    public async Task FailedGameUndoneWithoutProblems_MissingReplacedEntry_IsRestoredByTheDiskCheck(string undo)
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var dir = fx.CreateSecondGame();
        var before = fx.RegistryFiles();
        var plan = await fx.PlanAsync(dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                throw new IOException("Injected");
            }
        };
        var import = service.Import(plan);
        Assert.Equal(ImportOutcome.Failed, import.Outcome);
        Assert.Empty(import.Games[0].RollbackProblems);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());

        // The old entry disappears afterwards (for example a Recycle Bin operation that completed late).
        TakeAway(fx, oldEgi);
        if (undo == "recover")
        {
            fx.EditJournal(import.BackupId!, j => j.Outcome = JournalOutcome.Applying);
        }

        var dry = undo == "recover" ? fx.CreateService().Recover(import.BackupId!, dryRun: true) : fx.CreateService().Rollback(import.BackupId!, dryRun: true);
        var planned = Assert.Single(Assert.Single(dry.Games).Actions);
        Assert.Equal(RollbackActionKind.RestoreReplacedEntry, planned.Kind);
        Assert.Equal(RollbackActionStatus.Planned, planned.Status);

        var result = undo == "recover" ? fx.CreateService().Recover(import.BackupId!) : fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 10), fx.RegistryFiles());

        // Checked again: nothing is missing now, so nothing is planned.
        var again = fx.CreateService().Rollback(import.BackupId!, dryRun: true);
        Assert.Empty(again.Games);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UncertainRecycleOfAnOldTemporaryFile_IsJudgedByTheDisk(bool gone)
    {
        using var fx = new ImportFixture();
        var temp = Path.Combine(fx.RegistryDir, ScanFixture.Guid3 + ".egi.egsli-tmp");
        File.WriteAllBytes(temp, new byte[10]);
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        fx.RecycleBin.ThrowWhen = path =>
        {
            if (path != temp)
            {
                return null;
            }

            if (gone)
            {
                TakeAway(fx, path);
            }

            return new RecycleBinException(RecycleBinErrorKind.Timeout, "Injected: timed out.");
        };

        var result = fx.CreateService().Import(plan);

        if (gone)
        {
            Assert.Equal(ImportOutcome.Completed, result.Outcome);
            Assert.Contains(result.Warnings, w => w.Contains(temp, StringComparison.Ordinal) && w.Contains("timed out and the object is gone now", StringComparison.Ordinal));
        }
        else
        {
            Assert.Equal(ImportRefusalKind.TempCleanupFailed, result.Refusal!.Kind);
            Assert.Contains("may still be moved to the Recycle Bin later", result.Refusal.Message, StringComparison.Ordinal);
            Assert.True(File.Exists(temp));
            Assert.False(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi")));
        }
    }

    [Fact]
    public async Task UncertainRecycleOfTheNewEntryDuringRollback_IsJudgedByTheDisk()
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var import = await fx.ImportAsync(fx.CreateSecondGame());
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        var newEgi = Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi");
        fx.RecycleBin.ThrowWhen = path =>
        {
            if (path != newEgi)
            {
                return null;
            }

            TakeAway(fx, path);
            return new RecycleBinException(RecycleBinErrorKind.DeletedUnconfirmed, "Injected: gone without a Recycle Bin item.");
        };

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        var entry = result.Games.SelectMany(g => g.Actions).Single(a => a.Kind == RollbackActionKind.RecycleEntry);
        Assert.Equal(RollbackActionStatus.Done, entry.Status);
        Assert.Contains("Not confirmed", entry.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(oldEgi));
        Assert.False(File.Exists(newEgi));
    }

    [Fact]
    public async Task TimeoutOnTheNewEntryDuringRollback_LeftInPlace_IsAFailureWithANote()
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var import = await fx.ImportAsync(fx.CreateSecondGame());
        var newEgi = Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi");
        fx.RecycleBin.ThrowWhen = path => path == newEgi ? new RecycleBinException(RecycleBinErrorKind.Timeout, "Injected: timed out.") : null;

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Failed, result.Outcome);
        var entry = result.Games.SelectMany(g => g.Actions).Single(a => a.Kind == RollbackActionKind.RecycleEntry);
        Assert.Equal(RollbackActionStatus.Failed, entry.Status);
        Assert.Contains("may still be moved to the Recycle Bin later", entry.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(newEgi));
        Assert.False(File.Exists(oldEgi));
        Assert.Null(fx.ReadJournal(import.BackupId!).Games[0].UndoneAt);
    }
}
