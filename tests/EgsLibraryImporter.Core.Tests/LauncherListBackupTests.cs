using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>The copy of the new launcher's list kept before the program closes the launcher. Synthetic folders only.</summary>
public sealed class LauncherListBackupTests
{
    private const string Folder = "launcher-close-20261002-120000";

    private static LauncherListBackupResult Save(ImportFixture fx, Action<string>? afterCopy = null) =>
        LauncherListBackup.SaveBeforeClose(fx.Paths, fx.BackupRoot, fx.Time, afterCopy);

    [Fact]
    public void NewLauncher_ListAndPreviousList_AreCopiedAndChecked()
    {
        using var fx = new ImportFixture();
        var list = Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var previous = fx.Paths.Eglv2PreviousInstallationsPath!;
        File.WriteAllBytes(previous, Eglv2TestData.ListBytes());

        var result = Save(fx);

        Assert.True(result.Succeeded);
        Assert.Equal(Path.Combine(fx.BackupRoot, Folder), result.Folder);
        Assert.Equal(2, result.CopiedFiles.Count);
        Assert.Equal(File.ReadAllBytes(list), File.ReadAllBytes(Path.Combine(result.Folder!, "installations.jsonl")));
        Assert.Equal(File.ReadAllBytes(previous), File.ReadAllBytes(Path.Combine(result.Folder!, "installations.jsonl.prev")));
    }

    [Fact]
    public void NewLauncher_OnlyTheList_IsCopied()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);

        var result = Save(fx);

        Assert.True(result.Succeeded);
        Assert.Equal("installations.jsonl", Path.GetFileName(Assert.Single(result.CopiedFiles)));
        Assert.False(File.Exists(Path.Combine(result.Folder!, "installations.jsonl.prev")));
    }

    [Fact]
    public void FolderOfTheSameSecondExists_ANewOneIsMade_NothingIsOverwritten()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var first = Save(fx);
        File.WriteAllText(first.CopiedFiles[0], "kept");

        var second = Save(fx);

        Assert.True(second.Succeeded);
        Assert.Equal(Path.Combine(fx.BackupRoot, Folder + "-2"), second.Folder);
        Assert.Equal("kept", File.ReadAllText(first.CopiedFiles[0]));
    }

    [Fact]
    public void OldLauncher_OrNoListYet_NothingIsCopied()
    {
        using var fx = new ImportFixture();

        Assert.True(Save(fx).Succeeded);
        Assert.Null(Save(fx).Folder);

        fx.Scan.MoveEoshRegistryAway();
        Directory.CreateDirectory(fx.Paths.Eglv2DataDir!);
        var fresh = Save(fx);

        Assert.True(fresh.Succeeded);
        Assert.Null(fresh.Folder);
        Assert.False(Directory.Exists(fx.BackupRoot));
    }

    [Fact]
    public void BackupFolderCannotBeCreated_IsAFailure_NotThrown()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        File.WriteAllText(fx.BackupRoot, "a file where the backup folder should be");

        var result = Save(fx);

        Assert.False(result.Succeeded);
        Assert.Contains("could not be copied", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void CopyThatDoesNotMatch_IsAFailure()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);

        var result = Save(fx, copy => File.WriteAllText(copy, "damaged"));

        Assert.False(result.Succeeded);
        Assert.Contains("does not match the original", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFolder_IsNotAnImportBackup_AndRotationLeavesIt()
    {
        using var fx = new ImportFixture();
        Eglv2ImportTests.UseEglv2WithForeignGame(fx);
        var saved = Save(fx);
        var keepOne = new ImportService(fx.Settings with { BackupsToKeep = 1 }, fx.Services);
        var first = keepOne.Import(await Eglv2ImportTests.PlanAsync(fx, fx.CreateFirstGame()));
        Assert.Equal(ImportOutcome.Completed, first.Outcome);
        fx.Time.Now = fx.Time.Now.AddMinutes(1);

        var second = keepOne.Import(await Eglv2ImportTests.PlanAsync(fx, fx.CreateSecondGame()));

        Assert.Equal(ImportOutcome.Completed, second.Outcome);
        Assert.Equal(second.BackupId, Assert.Single(keepOne.ListBackups()).Id);
        Assert.Contains(Path.Combine(fx.BackupRoot, first.BackupId!), fx.RecycleBin.RecycledPaths);
        Assert.DoesNotContain(saved.Folder, fx.RecycleBin.RecycledPaths);
        Assert.True(File.Exists(saved.CopiedFiles[0]));
    }
}
