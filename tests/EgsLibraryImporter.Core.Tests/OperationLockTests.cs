using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// The operation lock is a <c>Global\</c> mutex only: when it cannot be opened (access denied, an object of another
/// session), every writing operation is refused with a typed reason; there is no fallback to a session-local mutex.
/// </summary>
public sealed class OperationLockTests
{
    public static TheoryData<string> Failures() => new() { "access-denied", "cannot-open" };

    private static Func<string, Mutex> Denying(List<string> requested, string failure) => name =>
    {
        requested.Add(name);
        throw failure == "access-denied"
            ? new UnauthorizedAccessException("Injected: access to the mutex is denied.")
            : new WaitHandleCannotBeOpenedException("Injected: the mutex cannot be opened.");
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void TryAcquire_Unavailable_NoLocalFallback(string failure)
    {
        using var fx = new ImportFixture();
        var requested = new List<string>();

        var held = OperationLock.TryAcquire(fx.RegistryDir, out var status, Denying(requested, failure));

        Assert.Null(held);
        Assert.Equal(OperationLockStatus.Unavailable, status);
        var name = Assert.Single(requested);
        Assert.StartsWith(@"Global\", name, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task EveryWritingOperation_IsRefusedWithLockUnavailable_NothingIsWritten(string failure)
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var first = await fx.ImportAsync(fx.CreateSecondGame());
        Assert.Equal(ImportOutcome.Completed, first.Outcome);
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var dismissable = Path.Combine(fx.BackupRoot, "20261001-090000");
        var registry = fx.RegistryFiles();
        var journal = File.ReadAllBytes(fx.JournalPath(first.BackupId!));
        fx.RecycleBin.Recycled.Clear();
        var requested = new List<string>();
        ImportService Locked()
        {
            var service = fx.CreateService();
            service.MutexFactory = Denying(requested, failure);
            return service;
        }

        var import = Locked().Import(plan);
        var rollback = Locked().Rollback(first.BackupId!);
        var recover = Locked().Recover(first.BackupId!);
        var cleanup = Locked().CleanupLeftovers(first.BackupId!);
        Directory.CreateDirectory(Path.Combine(dismissable, "registry"));
        var dismiss = Locked().DismissBackup("20261001-090000");

        Assert.Equal(ImportRefusalKind.LockUnavailable, import.Refusal!.Kind);
        Assert.Contains("another Windows session", import.Refusal.Message, StringComparison.Ordinal);
        Assert.Equal(RollbackRefusalKind.LockUnavailable, rollback.Refusal!.Kind);
        Assert.Equal(RollbackRefusalKind.LockUnavailable, recover.Refusal!.Kind);
        Assert.Equal(CleanupRefusalKind.LockUnavailable, cleanup.RefusalKind);
        Assert.Equal(DismissRefusalKind.LockUnavailable, dismiss.RefusalKind);
        Assert.Equal(5, requested.Count);
        Assert.All(requested, n => Assert.StartsWith(@"Global\", n, StringComparison.Ordinal));
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.Equal(journal, File.ReadAllBytes(fx.JournalPath(first.BackupId!)));
        Assert.True(Directory.Exists(oldDir));
        Assert.True(Directory.Exists(dismissable));
        Assert.Empty(fx.RecycleBin.Recycled);
    }
}
