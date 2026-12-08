using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// Cleanup of leftover folders (from an import with the old launcher) after the machine moved to the new launcher: a
/// folder is registered when the new launcher's list, or an <c>.item</c> waiting in <c>Manifests</c>, names it.
/// </summary>
public sealed class Eglv2CleanupTests
{
    private const string OtherId = "ABABABABABABABABABABABABABABABAB";

    private static async Task<(ImportFixture Fx, string BackupId, string OldDir)> ImportReplacementThenMoveToEglv2Async(params string[] lines)
    {
        var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.Single(import.Games[0].Leftovers);
        fx.RecycleBin.Recycled.Clear();
        fx.Scan.UseEglv2(lines);
        Assert.Equal(LauncherKind.Eglv2, fx.Paths.DetectLauncher());
        return (fx, import.BackupId!, oldDir);
    }

    private static void AssertRefused(ImportFixture fx, string id, string oldDir, CleanupRefusalKind kind)
    {
        var item = Assert.Single(fx.CreateService().CleanupLeftovers(id).Items);
        Assert.Equal(CleanupItemStatus.Refused, item.Status);
        Assert.Equal(kind, item.RefusalKind);
        Assert.True(Directory.Exists(oldDir));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task FolderNotInTheNewLaunchersList_IsRecycled()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;

        var result = fx.CreateService().CleanupLeftovers(id);

        Assert.Null(result.RefusalKind);
        Assert.Equal(CleanupItemStatus.Recycled, Assert.Single(result.Items).Status);
        Assert.False(Directory.Exists(oldDir));
        Assert.Equal(oldDir, Assert.Single(fx.RecycleBin.RecycledPaths));
    }

    [Fact]
    public async Task FolderListedByTheNewLauncher_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;
        fx.Scan.UseEglv2(Eglv2TestData.Line(OtherId, oldDir, "x", "y", "z"));

        AssertRefused(fx, id, oldDir, CleanupRefusalKind.OverlapsRegisteredInstall);
    }

    [Fact]
    public async Task FolderInsideAFolderListedByTheNewLauncher_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;
        fx.Scan.UseEglv2(Eglv2TestData.Line(OtherId, Path.GetDirectoryName(oldDir)!, "x", "y", "z"));

        AssertRefused(fx, id, oldDir, CleanupRefusalKind.OverlapsRegisteredInstall);
    }

    [Fact]
    public async Task DeletedEntryOfTheFolder_DoesNotBlock()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;
        fx.Scan.UseEglv2(Eglv2TestData.Line(OtherId, oldDir, "x", "y", "z"), Eglv2TestData.Tombstone(OtherId));

        Assert.Equal(CleanupItemStatus.Recycled, Assert.Single(fx.CreateService().CleanupLeftovers(id).Items).Status);
        Assert.False(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task FolderNamedByAWaitingItem_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;
        fx.Scan.WriteItem(OtherId, oldDir, "x", "y", "z");

        AssertRefused(fx, id, oldDir, CleanupRefusalKind.OverlapsRegisteredInstall);
    }

    [Fact]
    public async Task UnreadableList_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;
        File.AppendAllText(fx.Scan.InstallationsPath(), "{broken\n");

        AssertRefused(fx, id, oldDir, CleanupRefusalKind.RegistryUnavailable);
    }

    [Fact]
    public async Task OnlyThePreviousList_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;
        File.Move(fx.Scan.InstallationsPath(), fx.Paths.Eglv2PreviousInstallationsPath!);

        AssertRefused(fx, id, oldDir, CleanupRefusalKind.RegistryUnavailable);
    }

    [Fact]
    public async Task FolderListedByTheNewLauncher_ReasonNamesTheLaunchersList_NotEosh()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;
        fx.Scan.UseEglv2(Eglv2TestData.Line(OtherId, oldDir, "x", "y", "z"));

        var item = Assert.Single(fx.CreateService().CleanupLeftovers(id).Items);

        Assert.Contains("registered in the launcher's list", item.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("EOSH", item.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnreadableWaitingItem_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementThenMoveToEglv2Async();
        using var owner = fx;
        Directory.CreateDirectory(fx.Scan.ManifestsDir());
        File.WriteAllText(Path.Combine(fx.Scan.ManifestsDir(), OtherId + ".item"), "garbage");

        AssertRefused(fx, id, oldDir, CleanupRefusalKind.RegistryUnavailable);
    }
}
