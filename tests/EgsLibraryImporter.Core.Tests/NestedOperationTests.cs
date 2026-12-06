using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;
using static EgsLibraryImporter.Core.Tests.TestSupport.SandboxComparison;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// A writing operation started on the thread that already runs one on the same registry (for example from a
/// synchronous progress handler) is refused as "operation in progress" and changes nothing; the running operation ends
/// as it would without it, and afterwards the same thread can run the next operation.
/// </summary>
public sealed class NestedOperationTests
{
    [Fact]
    public void SameThread_SecondAcquire_IsBusy_OtherRegistryIsIndependent_ReleaseAllowsItAgain()
    {
        using var fx = new ImportFixture();
        var otherRegistry = Path.Combine(fx.Scan.Root, "other-epic", "InstalledItems");

        using (var first = OperationLock.TryAcquire(fx.RegistryDir, out var firstStatus))
        {
            Assert.NotNull(first);
            Assert.Equal(OperationLockStatus.Acquired, firstStatus);

            var opened = new List<string>();
            Assert.Null(OperationLock.TryAcquire(fx.RegistryDir, out var nestedStatus, name =>
            {
                opened.Add(name);
                return new Mutex(false, name);
            }));
            Assert.Equal(OperationLockStatus.Busy, nestedStatus);
            Assert.Empty(opened);

            using var other = OperationLock.TryAcquire(otherRegistry, out var otherStatus);
            Assert.NotNull(other);
            Assert.Equal(OperationLockStatus.Acquired, otherStatus);
        }

        using var again = OperationLock.TryAcquire(fx.RegistryDir, out var againStatus);
        Assert.NotNull(again);
        Assert.Equal(OperationLockStatus.Acquired, againStatus);
    }

    [Fact]
    public async Task NestedOperationsFromAnImportProgress_AreRefused_TheImportEndsAsWithoutThem()
    {
        using var baseline = new ImportFixture();
        using var observed = new ImportFixture();
        var expected = await ImportAsync(baseline, nested: null);
        var nested = new List<string>();

        var actual = await ImportAsync(observed, nested);

        Assert.Equal(
            new[]
            {
                "rollback OperationInProgress",
                "recover OperationInProgress",
                "cleanup OperationInProgress",
                "import OperationInProgress",
                "dismiss OperationInProgress",
            },
            nested);
        Assert.Equal(NormalizedJson(baseline, expected.Result), NormalizedJson(observed, actual.Result));
        AssertSameDisk(baseline, observed);

        // The thread holds no lock any more: the next operation on it runs.
        Assert.Equal(RollbackOutcome.Completed, observed.CreateService().Rollback(actual.Result.BackupId!).Outcome);
    }

    [Fact]
    public async Task NestedImportFromARollbackProgress_IsRefused_TheRollbackCompletes()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        var plan = await fx.PlanAsync(fx.CreateSecondGame());
        var nested = new List<ImportResult>();
        var progress = new SyncProgress<RollbackProgress>(p =>
        {
            if (p.Phase == RollbackPhase.UndoingGame && p.Action is not null && nested.Count == 0)
            {
                nested.Add(fx.CreateService().Import(plan));
            }
        });

        var result = fx.CreateService().Rollback(import.BackupId!, progress: progress);

        Assert.Equal(ImportRefusalKind.OperationInProgress, Assert.Single(nested).Refusal!.Kind);
        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.False(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")));
        Assert.Single(fx.CreateService().ListBackups());

        // The thread holds no lock any more: the next operation on it runs.
        Assert.Equal(ImportOutcome.Completed, fx.CreateService().Import(await fx.PlanAsync(Path.Combine(fx.Scan.GamesDir, "Second"))).Outcome);
    }

    [Fact]
    public async Task NestedRollbackFromACleanupProgress_IsRefused_TheCleanupCompletes()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        var nested = new List<RollbackResult>();
        var progress = new SyncProgress<CleanupProgress>(p =>
        {
            if (p.Phase == CleanupPhase.CheckingFolder)
            {
                nested.Add(fx.CreateService().Rollback(import.BackupId!));
            }
        });

        var result = fx.CreateService().CleanupLeftovers(import.BackupId!, progress: progress);

        Assert.Equal(RollbackRefusalKind.OperationInProgress, Assert.Single(nested).Refusal!.Kind);
        Assert.Equal(CleanupItemStatus.Recycled, Assert.Single(result.Items).Status);
        Assert.False(Directory.Exists(oldDir));
        Assert.Empty(fx.ReadJournal(import.BackupId!).Rollbacks);

        // The thread holds no lock any more: the next operation on it runs.
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(import.BackupId!).Outcome);
    }

    /// <summary>
    /// Imports two games (one replaces an old entry); with <paramref name="nested"/>, the progress handler starts every
    /// other writing operation of this registry while the second game is being written and records their refusals.
    /// </summary>
    private static async Task<(ImportResult Result, ImportPlan Plan)> ImportAsync(ImportFixture fx, List<string>? nested)
    {
        fx.AddReplaceableSecondGameEntry();
        var plan = await fx.PlanAsync(fx.CreateFirstGame(), fx.CreateSecondGame());
        var other = await fx.PlanAsync(fx.CreateThirdGame());
        IProgress<ImportProgress>? progress = null;
        if (nested is not null)
        {
            progress = new SyncProgress<ImportProgress>(p =>
            {
                if (p.GameNumber != 2 || p.Step != ImportStep.WriteEgiTemp)
                {
                    return;
                }

                var id = Assert.Single(fx.CreateService().ListBackups()).Id;
                var service = fx.CreateService();
                nested.Add("rollback " + service.Rollback(id).Refusal?.Kind);
                nested.Add("recover " + service.Recover(id).Refusal?.Kind);
                nested.Add("cleanup " + service.CleanupLeftovers(id).RefusalKind);
                nested.Add("import " + service.Import(other).Refusal?.Kind);
                nested.Add("dismiss " + service.DismissBackup(id).RefusalKind);
            });
        }

        var result = fx.CreateService().Import(plan, progress);
        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        return (result, plan);
    }
}
