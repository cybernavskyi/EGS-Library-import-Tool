using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

public sealed class RollbackTests
{
    [Fact]
    public async Task AfterOneGame_RemovesEntryAndMancpn_RevisionIsCurrentPlusOne()
    {
        using var fx = new ImportFixture();
        var foreign = fx.AddForeignEntryWithManifestUris();
        var foreignBytes = File.ReadAllBytes(foreign);
        var dir = fx.CreateFirstGame();
        var namesBefore = fx.RegistryFiles().Keys.ToList();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi");
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn");

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Null(result.Refusal);
        var game = Assert.Single(result.Games);
        Assert.Contains(game.Actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Done && a.Path == egi);
        Assert.Contains(game.Actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Done && a.Path == mancpn);
        Assert.False(File.Exists(egi));
        Assert.False(File.Exists(mancpn));
        Assert.Contains(egi, fx.RecycleBin.RecycledPaths);
        Assert.Equal(namesBefore, fx.RegistryFiles().Keys);
        Assert.Equal(10, result.RevisionBefore!.Value.Number);
        Assert.Equal(11, result.RevisionAfter!.Value.Number);
        Assert.Equal(new EoshRevision(ScanFixture.RevisionTimestamp, 11), fx.ReadRevision());
        Assert.Equal(foreignBytes, File.ReadAllBytes(foreign));

        var journal = ImportApplyTests.ReadJournal(import);
        var rollback = Assert.Single(journal.Rollbacks);
        Assert.Equal("Completed", rollback.Outcome);
        Assert.Equal(11, rollback.RevisionAfter!.Number);
        Assert.Equal(1, Assert.Single(fx.CreateService().ListBackups()).RollbackCount);
    }

    [Fact]
    public async Task AfterTwoGames_RemovesBoth()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var namesBefore = fx.RegistryFiles().Keys.ToList();
        var import = fx.CreateService().Import(await fx.PlanAsync(first, second));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(2, result.Games.Count);
        Assert.Equal(namesBefore, fx.RegistryFiles().Keys);
        Assert.Equal(12, fx.ReadRevision().Number);
        Assert.False(File.Exists(Path.Combine(first, ".egstore", ScanFixture.Guid1 + ".mancpn")));
        Assert.False(File.Exists(Path.Combine(second, ".egstore", ScanFixture.Guid2 + ".mancpn")));
    }

    [Fact]
    public async Task AfterReplacement_RestoresOldEntryFromBackup()
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var registryBefore = fx.RegistryFiles();
        var dir = fx.CreateSecondGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));
        Assert.False(File.Exists(oldEgi));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Contains(result.Games[0].Actions, a => a.Kind == RollbackActionKind.RestoreReplacedEntry && a.Status == RollbackActionStatus.Done);
        var expected = new SortedDictionary<string, byte[]>(registryBefore, StringComparer.OrdinalIgnoreCase)
        {
            ["Revision.json"] = new EoshRevision(ScanFixture.RevisionTimestamp, 11).ToRevisionFileBytes(),
        };
        ImportFixture.AssertSameFiles(expected, fx.RegistryFiles());
    }

    [Fact]
    public async Task EntryChangedByThirdParty_SameInstallationId_IsStillRemoved()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi");
        var changed = EgiSerializer.ReadFile(egi) with { State = EgiStates.Incomplete, Revision = "08DEF5F63FDBF9A00000000000000020" };
        File.WriteAllBytes(egi, EgiSerializer.Serialize(changed));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.False(File.Exists(egi));
        Assert.Contains(result.Games[0].Actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Done);
    }

    [Fact]
    public async Task EntryAlreadyRemoved_IsSkipped_MancpnStillRemoved()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi");
        File.Move(egi, Path.Combine(fx.Scan.Root, "moved-away.egi"));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        var actions = result.Games[0].Actions;
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Skipped && a.Reason!.Contains("no longer exists", StringComparison.Ordinal));
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Done);
        Assert.Equal(11, fx.ReadRevision().Number);
    }

    [Fact]
    public async Task OtherEntryOfTheSameGameAppeared_OldEntryIsNotRestored()
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var dir = fx.CreateSecondGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));

        // EGS installed the same game again elsewhere.
        var reinstall = fx.Scan.AddEgi("REINSTALLREINSTALLREINSTALL00001", Path.Combine(fx.Scan.Root, "reinstall"), EgiStates.Installed, "ns-two", "item-two", "app-two");

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Contains(result.Games[0].Actions, a => a.Kind == RollbackActionKind.RestoreReplacedEntry && a.Status == RollbackActionStatus.Skipped);
        Assert.False(File.Exists(oldEgi));
        Assert.True(File.Exists(reinstall));
        Assert.False(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")));
    }

    [Fact]
    public async Task RevisionChangedByEgsMeanwhile_RollbackUsesCurrentPlusOne()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));
        File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, new EoshRevision(ScanFixture.RevisionTimestamp, 50).ToRevisionFileBytes());

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(50, result.RevisionBefore!.Value.Number);
        Assert.Equal(51, fx.ReadRevision().Number);
    }

    [Fact]
    public async Task DryRun_ChangesNothing()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));
        var registry = fx.RegistryFiles();

        var result = fx.CreateService().Rollback(import.BackupId!, dryRun: true);

        Assert.Equal(RollbackOutcome.DryRun, result.Outcome);
        Assert.All(result.Games[0].Actions, a => Assert.Equal(RollbackActionStatus.Planned, a.Status));
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.True(File.Exists(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn")));
        Assert.Empty(ImportApplyTests.ReadJournal(import).Rollbacks);
    }

    [Fact]
    public async Task LauncherRunning_IsRefused()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        var registry = fx.RegistryFiles();
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 1));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Refused, result.Outcome);
        Assert.Equal(RollbackRefusalKind.LauncherRunning, result.Refusal!.Kind);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
    }

    [Fact]
    public async Task CorruptBackup_IsRefused()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        File.WriteAllText(Path.Combine(import.BackupPath!, "registry", "Revision.json"), "{\"timestamp\":0,\"number\":0}");
        var registry = fx.RegistryFiles();

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.BackupCorrupt, result.Refusal!.Kind);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
    }

    [Theory]
    [InlineData("..\\..\\x", RollbackRefusalKind.InvalidBackupId)]
    [InlineData("20200101-000000", RollbackRefusalKind.BackupNotFound)]
    public void BadBackupId_IsRefused(string id, RollbackRefusalKind kind)
    {
        using var fx = new ImportFixture();

        var result = fx.CreateService().Rollback(id);

        Assert.Equal(kind, result.Refusal!.Kind);
    }

    [Fact]
    public async Task BackupOfAnotherRegistry_IsRefused()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        var other = fx.Settings with { Paths = EpicPaths.FromEpicDataRoot(Path.Combine(fx.Scan.Root, "other-epic")) };

        var result = new ImportService(other, fx.Services).Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.RegistryMismatch, result.Refusal!.Kind);
    }

    [Fact]
    public async Task SecondRollback_ChangesNothingMore()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        fx.CreateService().Rollback(import.BackupId!);
        var registry = fx.RegistryFiles();

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Null(result.RevisionAfter);
        Assert.All(result.Games[0].Actions, a => Assert.Equal(RollbackActionStatus.Skipped, a.Status));
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
    }
}
