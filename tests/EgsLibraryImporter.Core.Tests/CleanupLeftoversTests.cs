using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

public sealed class CleanupLeftoversTests
{
    private static async Task<(ImportFixture Fx, string BackupId, string OldDir)> ImportReplacementAsync()
    {
        var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.Single(import.Games[0].Leftovers);

        // The import recycled the replaced entry; only what the cleanup recycles matters below.
        Assert.Single(fx.RecycleBin.Recycled);
        fx.RecycleBin.Recycled.Clear();
        return (fx, import.BackupId!, oldDir);
    }

    [Fact]
    public async Task Success_MovesRecordedFolderToRecycleBin()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;

        var result = fx.CreateService().CleanupLeftovers(id);

        Assert.Null(result.RefusalKind);
        var item = Assert.Single(result.Items);
        Assert.Equal(CleanupItemStatus.Recycled, item.Status);
        Assert.Equal(ImportFixture.OldFolderContent.Files, item.FileCount);
        Assert.Equal(ImportFixture.OldFolderContent.Bytes, item.TotalBytes);
        Assert.False(Directory.Exists(oldDir));
        Assert.Equal(oldDir, Assert.Single(fx.RecycleBin.RecycledPaths));
        var cleanup = Assert.Single(ImportJournal.Parse(File.ReadAllBytes(Path.Combine(fx.BackupRoot, id, "journal.json"))).Cleanups);
        Assert.Equal("Recycled", cleanup.Status);
    }

    [Fact]
    public async Task DryRun_OnlyPlans()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;

        var result = fx.CreateService().CleanupLeftovers(id, dryRun: true);

        Assert.Equal(CleanupItemStatus.Planned, Assert.Single(result.Items).Status);
        Assert.True(Directory.Exists(oldDir));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task PathNotInJournal_IsRefused()
    {
        var (fx, id, _) = await ImportReplacementAsync();
        using var owner = fx;
        var arbitrary = Path.Combine(fx.Scan.Root, "games", "First");
        Directory.CreateDirectory(arbitrary);

        var result = fx.CreateService().CleanupLeftovers(id, arbitrary);

        var item = Assert.Single(result.Items);
        Assert.Equal(CleanupItemStatus.Refused, item.Status);
        Assert.Equal(CleanupRefusalKind.NotInJournal, item.RefusalKind);
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.True(Directory.Exists(arbitrary));
    }

    [Theory]
    [InlineData(@"G:\")]
    [InlineData(@"G:\egsli-test-shallow-folder")]
    public async Task ShallowPathFromJournal_IsRefused(string shallow)
    {
        var (fx, id, _) = await ImportReplacementAsync();
        using var owner = fx;
        EditJournal(fx, id, j => j.Games[0].Leftovers[0].Path = shallow);

        var result = fx.CreateService().CleanupLeftovers(id);

        var item = Assert.Single(result.Items);
        Assert.Equal(CleanupItemStatus.Refused, item.Status);
        Assert.Equal(CleanupRefusalKind.TooShallow, item.RefusalKind);
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task FolderEqualToRegisteredInstall_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.Scan.AddEgi("REGREGREGREGREGREGREGREGREGREG01", oldDir, ns: "x", item: "y", app: "z");

        AssertOverlapRefused(fx, id, oldDir);
    }

    [Fact]
    public async Task FolderContainingRegisteredInstall_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.Scan.AddEgi("REGREGREGREGREGREGREGREGREGREG01", Path.Combine(oldDir, "Nested"), ns: "x", item: "y", app: "z");

        AssertOverlapRefused(fx, id, oldDir);
    }

    [Fact]
    public async Task FolderInsideRegisteredInstall_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.Scan.AddEgi("REGREGREGREGREGREGREGREGREGREG01", Path.GetDirectoryName(oldDir)!, ns: "x", item: "y", app: "z");

        AssertOverlapRefused(fx, id, oldDir);
    }

    [Fact]
    public async Task LauncherRunning_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicOnlineServicesUserHelper", 7));

        var result = fx.CreateService().CleanupLeftovers(id);

        Assert.Equal(CleanupRefusalKind.LauncherRunning, Assert.Single(result.Items).RefusalKind);
        Assert.True(Directory.Exists(oldDir));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task MissingFolder_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        Directory.Move(oldDir, oldDir + "-moved");

        var result = fx.CreateService().CleanupLeftovers(id);

        Assert.Equal(CleanupRefusalKind.DoesNotExist, Assert.Single(result.Items).RefusalKind);
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task RecycleFailure_IsReported_FolderStays()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.RecycleBin.FailWhen = _ => true;

        var result = fx.CreateService().CleanupLeftovers(id);

        Assert.Equal(CleanupItemStatus.Failed, Assert.Single(result.Items).Status);
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    public void UnknownBackup_IsRefused()
    {
        using var fx = new ImportFixture();

        Assert.Equal(CleanupRefusalKind.BackupNotFound, fx.CreateService().CleanupLeftovers("20200101-000000").RefusalKind);
        Assert.Equal(CleanupRefusalKind.InvalidBackupId, fx.CreateService().CleanupLeftovers("C:\\Windows").RefusalKind);
    }

    private static void AssertOverlapRefused(ImportFixture fx, string id, string oldDir)
    {
        var result = fx.CreateService().CleanupLeftovers(id);

        var item = Assert.Single(result.Items);
        Assert.Equal(CleanupItemStatus.Refused, item.Status);
        Assert.Equal(CleanupRefusalKind.OverlapsRegisteredInstall, item.RefusalKind);
        Assert.True(Directory.Exists(oldDir));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    private static void EditJournal(ImportFixture fx, string id, Action<ImportJournal> edit)
    {
        var path = Path.Combine(fx.BackupRoot, id, "journal.json");
        var journal = ImportJournal.Parse(File.ReadAllBytes(path));
        edit(journal);
        File.WriteAllBytes(path, journal.ToUtf8());
    }
}
