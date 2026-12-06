using System.Runtime.Versioning;
using System.Security.AccessControl;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Every check of the leftover cleanup, one by one; the folder must stay in place whenever a check fails.</summary>
public sealed class CleanupSafetyTests
{
    private static async Task<(ImportFixture Fx, string BackupId, string OldDir)> ImportReplacementAsync()
    {
        var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = await fx.ImportAsync(fx.CreateSecondGame());
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        fx.RecycleBin.Recycled.Clear();
        return (fx, import.BackupId!, oldDir);
    }

    private static CleanupItem Refused(ImportFixture fx, string backupId, CleanupRefusalKind kind)
    {
        var result = fx.CreateService().CleanupLeftovers(backupId);
        Assert.Null(result.RefusalKind);
        var item = Assert.Single(result.Items);
        Assert.Equal(CleanupItemStatus.Refused, item.Status);
        Assert.Equal(kind, item.RefusalKind);
        Assert.Empty(fx.RecycleBin.Recycled);
        return item;
    }

    [Fact]
    public async Task PlantedEntryPointingAtAUserFolder_IsNeverRecycled()
    {
        using var fx = new ImportFixture();
        var documents = Path.Combine(fx.Scan.Root, "Users", "Me", "Documents");
        Directory.CreateDirectory(documents);
        File.WriteAllText(Path.Combine(documents, "thesis.docx"), "precious");
        fx.Scan.AddEgi("ABCDEFABCDEFABCDEFABCDEFABCDEF01", documents, EgiStates.Incomplete, "ns-two", "item-two", "app-two");
        var import = await fx.ImportAsync(fx.CreateSecondGame());
        Assert.Equal(documents, Assert.Single(import.Games[0].Leftovers).Path);
        fx.RecycleBin.Recycled.Clear();

        var item = Refused(fx, import.BackupId!, CleanupRefusalKind.NotConfirmedInstallation);

        Assert.Contains("Cannot confirm this folder is the old installation of this game", item.Reason, StringComparison.Ordinal);
        Assert.Equal("precious", File.ReadAllText(Path.Combine(documents, "thesis.docx")));
    }

    [Fact]
    public async Task UserFolderWithAnotherGamesEgstore_IsNeverRecycled()
    {
        using var fx = new ImportFixture();
        var folder = Path.Combine(fx.Scan.Root, "OtherGame");
        Directory.CreateDirectory(Path.Combine(folder, ".egstore", "Pending"));
        File.WriteAllBytes(Path.Combine(folder, ".egstore", "Pending", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA9.mancpn"), MancpnSerializer.Serialize("ns-x", "item-x", "app-x"));
        File.WriteAllBytes(Path.Combine(folder, ".egstore", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA9.manifest"), ScanFixture.GameManifest(withCatalogIds: false).WithCatalogIds("ns-x", "item-x", "app-x").Build());
        fx.Scan.AddEgi("ABCDEFABCDEFABCDEFABCDEFABCDEF01", folder, EgiStates.Incomplete, "ns-two", "item-two", "app-two");
        var import = await fx.ImportAsync(fx.CreateSecondGame());
        fx.RecycleBin.Recycled.Clear();

        Refused(fx, import.BackupId!, CleanupRefusalKind.NotConfirmedInstallation);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task EvidenceInPendingManifest_IsAccepted()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        File.Delete(Path.Combine(oldDir, ".egstore", ImportFixture.OldInstallationId + ".mancpn"));
        Directory.CreateDirectory(Path.Combine(oldDir, ".egstore", "Pending"));
        File.WriteAllBytes(
            Path.Combine(oldDir, ".egstore", "Pending", ImportFixture.OldInstallationId + ".manifest"),
            ScanFixture.GameManifest(withCatalogIds: false).WithCatalogIds("ns-two", "item-two", "app-two").Build());

        var result = fx.CreateService().CleanupLeftovers(id);

        Assert.Equal(CleanupItemStatus.Recycled, Assert.Single(result.Items).Status);
        Assert.False(Directory.Exists(oldDir));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task JournalPointingAtAnotherFolder_IsNotConfirmedByTheBackup(bool forgeReplacedDirToo)
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        var victim = Path.Combine(fx.Scan.Root, "victim", "Folder");
        Directory.CreateDirectory(Path.Combine(victim, ".egstore"));
        File.WriteAllBytes(Path.Combine(victim, ".egstore", "x.mancpn"), MancpnSerializer.Serialize("ns-two", "item-two", "app-two"));
        fx.EditJournal(id, j =>
        {
            j.Games[0].Leftovers[0].Path = victim;
            if (forgeReplacedDirToo)
            {
                j.Games[0].Replaces[0].Dir = victim;
            }
        });

        Refused(fx, id, CleanupRefusalKind.NotConfirmedByBackup);
        Assert.True(Directory.Exists(victim));
        Assert.True(Directory.Exists(oldDir));
    }

    [Theory]
    [InlineData(@"\\egsli-no-such-server\share\Game")]
    [InlineData(@"\\?\G:\egsli-test\Game")]
    [InlineData(@"\\.\G:\egsli-test\Game")]
    [InlineData(@"G:egsli-test\Game")]
    [InlineData(@"egsli-test\Game")]
    public async Task NonLocalLeftoverPath_IsRefused(string path)
    {
        var (fx, id, _) = await ImportReplacementAsync();
        using var owner = fx;
        fx.EditJournal(id, j =>
        {
            j.Games[0].Leftovers[0].Path = path;
            j.Games[0].Replaces[0].Dir = path;
        });

        Refused(fx, id, CleanupRefusalKind.NotLocalPath);
    }

    [Fact]
    public async Task BackupOfAnotherRegistry_IsRefused()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.EditJournal(id, j =>
        {
            j.RegistryDirectory = Path.Combine(fx.Scan.Root, "other-registry");
            foreach (var g in j.Games)
            {
                g.EgiPath = Path.Combine(j.RegistryDirectory, g.InstallationId + ".egi");
            }
        });

        var result = fx.CreateService().CleanupLeftovers(id);

        Assert.Equal(CleanupRefusalKind.RegistryMismatch, result.RefusalKind);
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task JunctionInAParentComponent_IsRefused()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        var parent = Path.GetDirectoryName(oldDir)!;
        Directory.Move(parent, parent + "-real");
        TestJunction.Create(parent, parent + "-real");

        var item = Refused(fx, id, CleanupRefusalKind.ReparsePoint);

        Assert.Contains(parent, item.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.True(Directory.Exists(Path.Combine(parent + "-real", "Second")));
    }

    [Fact]
    public async Task LeftoverItselfIsAJunction_IsRefused()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        Directory.Move(oldDir, oldDir + "-real");
        TestJunction.Create(oldDir, oldDir + "-real");

        Refused(fx, id, CleanupRefusalKind.ReparsePoint);
        Assert.True(Directory.Exists(oldDir + "-real"));
    }

    [Fact]
    public async Task RegisteredFolderReachingTheLeftoverThroughAJunction_IsAnOverlap()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        var link = Path.Combine(fx.Scan.Root, "link-to-old");
        TestJunction.Create(link, oldDir);
        fx.Scan.AddEgi("ABCDEFABCDEFABCDEFABCDEFABCDEF02", link, ns: "x", item: "y", app: "z");

        Refused(fx, id, CleanupRefusalKind.OverlapsRegisteredInstall);
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task UnreadableEgstore_IsRefused_NotThrown()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows ACL test.");
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        CleanupResult result;
        using (new DenyAccess(Path.Combine(oldDir, ".egstore"), FileSystemRights.ListDirectory))
        {
            result = fx.CreateService().CleanupLeftovers(id);
        }

        var item = Assert.Single(result.Items);
        Assert.Equal(CleanupItemStatus.Refused, item.Status);
        Assert.Contains(item.RefusalKind, new CleanupRefusalKind?[] { CleanupRefusalKind.CheckFailed, CleanupRefusalKind.NotConfirmedInstallation });
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task DryRun_DoesNotChangeTheJournal()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        var journal = File.ReadAllBytes(fx.JournalPath(id));

        var result = fx.CreateService().CleanupLeftovers(id, dryRun: true);

        Assert.Equal(CleanupItemStatus.Planned, Assert.Single(result.Items).Status);
        Assert.Equal(journal, File.ReadAllBytes(fx.JournalPath(id)));
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task EachMoveIsRecordedAtOnce_EvenWhenTheNextFolderStopsTheRun()
    {
        using var fx = new ImportFixture();
        var (_, oldA) = fx.AddReplaceableSecondGameEntry("0123456789ABCDEF0123456789ABCD0A", "SecondA");
        var (_, oldB) = fx.AddReplaceableSecondGameEntry("0123456789ABCDEF0123456789ABCD0B", "SecondB");
        var import = await fx.ImportAsync(fx.CreateSecondGame());
        Assert.Equal(2, import.Games[0].Leftovers.Count);
        fx.RecycleBin.Recycled.Clear();
        var first = import.Games[0].Leftovers[0].Path;
        var second = import.Games[0].Leftovers[1].Path;
        fx.RecycleBin.ThrowWhen = path => path == second ? new SimulatedCrashException() : null;

        Assert.Throws<SimulatedCrashException>(() => fx.CreateService().CleanupLeftovers(import.BackupId!));

        var cleanup = Assert.Single(fx.ReadJournal(import.BackupId!).Cleanups);
        Assert.Equal(first, cleanup.Path);
        Assert.Equal("Recycled", cleanup.Status);
        Assert.False(Directory.Exists(first));
        Assert.True(Directory.Exists(second));
        Assert.Contains(oldA, new[] { first, second });
        Assert.Contains(oldB, new[] { first, second });
    }

    [Fact]
    public async Task GameUndoneByARollback_IsNeverCleaned()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(id).Outcome);
        fx.RecycleBin.Recycled.Clear();

        var item = Refused(fx, id, CleanupRefusalKind.GameUndone);

        Assert.Contains("undone", item.Reason, StringComparison.Ordinal);
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task GameWhoseRollbackFailed_IsNeverCleaned()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi");
        fx.RecycleBin.FailWhen = path => path == egi;
        Assert.Equal(RollbackOutcome.Failed, fx.CreateService().Rollback(id).Outcome);
        Assert.Null(fx.ReadJournal(id).Games[0].UndoneAt);
        fx.RecycleBin.FailWhen = null;
        fx.RecycleBin.Recycled.Clear();

        Refused(fx, id, CleanupRefusalKind.GameUndone);
        Assert.True(Directory.Exists(oldDir));
    }

    [Theory]
    [InlineData("Skipped")]
    [InlineData("Failed")]
    public async Task RecordedRestoreOfTheReplacedEntryNotDone_IsNeverCleaned(string status)
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.EditJournal(id, j => j.Recoveries.Add(new JournalRollback
        {
            Outcome = "Completed",
            Actions = [$"{ScanFixture.Guid2}: RestoreReplacedEntry {status} {Path.Combine(fx.RegistryDir, ImportFixture.OldInstallationId + ".egi")} - test"],
        }));

        Refused(fx, id, CleanupRefusalKind.GameUndone);
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task RollbackThatSkippedTheGame_DoesNotBlockItsCleanup()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.EditJournal(id, j => j.Rollbacks.Add(new JournalRollback
        {
            Outcome = "Failed",
            Actions = [$"{ScanFixture.Guid2}: SkipGame Skipped {fx.Scan.GamesDir} - A later import owns this entry; it is left in place."],
        }));

        var result = fx.CreateService().CleanupLeftovers(id);

        Assert.Equal(CleanupItemStatus.Recycled, Assert.Single(result.Items).Status);
        Assert.False(Directory.Exists(oldDir));
    }

    [Theory]
    [InlineData("parent")]
    [InlineData("leftover")]
    public async Task JunctionAppearingBetweenTheChecksAndTheMove_IsRefused_NothingMoved(string where)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        var swapped = where == "parent" ? Path.GetDirectoryName(oldDir)! : oldDir;
        var service = fx.CreateService();
        var calls = 0;
        service.BeforeCleanupMove = path =>
        {
            calls++;
            Assert.Equal(oldDir, path, ignoreCase: true);
            Directory.Move(swapped, swapped + "-real");
            TestJunction.Create(swapped, swapped + "-real");
        };

        var result = service.CleanupLeftovers(id);

        Assert.Equal(1, calls);
        var item = Assert.Single(result.Items);
        Assert.Equal(CleanupItemStatus.Refused, item.Status);
        Assert.Equal(CleanupRefusalKind.ChangedBeforeMove, item.RefusalKind);
        Assert.Contains("junction", item.Reason, StringComparison.Ordinal);
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.True(Directory.Exists(where == "parent" ? Path.Combine(swapped + "-real", Path.GetFileName(oldDir)) : swapped + "-real"));
        Assert.Equal("Refused", Assert.Single(fx.ReadJournal(id).Cleanups).Status);
    }

    [Fact]
    public async Task DryRun_DoesNotCallTheMoveHook()
    {
        var (fx, id, _) = await ImportReplacementAsync();
        using var owner = fx;
        var service = fx.CreateService();
        service.BeforeCleanupMove = _ => throw new InvalidOperationException("must not be called");

        Assert.Equal(CleanupItemStatus.Planned, Assert.Single(service.CleanupLeftovers(id, dryRun: true).Items).Status);
    }

    [Fact]
    public async Task UncertainRecycleOfTheFolder_IsJudgedByTheDisk()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.RecycleBin.ThrowWhen = path => path == oldDir ? new RecycleBinException(RecycleBinErrorKind.Timeout, "Injected: timed out.") : null;

        var stillThere = Assert.Single(fx.CreateService().CleanupLeftovers(id).Items);

        Assert.Equal(CleanupItemStatus.Failed, stillThere.Status);
        Assert.True(stillThere.IsUncertain);
        Assert.Contains("may still be moved to the Recycle Bin later", stillThere.Reason, StringComparison.Ordinal);
        Assert.True(Directory.Exists(oldDir));

        fx.RecycleBin.ThrowWhen = path =>
        {
            if (path != oldDir)
            {
                return null;
            }

            Directory.Move(oldDir, Path.Combine(fx.Scan.Root, "gone-folder"));
            return new RecycleBinException(RecycleBinErrorKind.DeletedUnconfirmed, "Injected: gone.");
        };

        var gone = Assert.Single(fx.CreateService().CleanupLeftovers(id).Items);

        Assert.Equal(CleanupItemStatus.Recycled, gone.Status);
        Assert.True(gone.IsUncertain);
        Assert.Contains("Not confirmed", gone.Reason, StringComparison.Ordinal);
        Assert.Equal("Recycled", fx.ReadJournal(id).Cleanups.Last().Status);
    }

    [Fact]
    public async Task CertainOutcomesOfTheRecycleBin_AreNotMarkedUncertain()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        fx.RecycleBin.FailWhen = path => path == oldDir;

        var failed = Assert.Single(fx.CreateService().CleanupLeftovers(id).Items);

        Assert.Equal(CleanupItemStatus.Failed, failed.Status);
        Assert.False(failed.IsUncertain);
        Assert.True(Directory.Exists(oldDir));

        fx.RecycleBin.FailWhen = null;
        var moved = Assert.Single(fx.CreateService().CleanupLeftovers(id).Items);

        Assert.Equal(CleanupItemStatus.Recycled, moved.Status);
        Assert.False(moved.IsUncertain);
        Assert.Null(moved.Reason);
        Assert.False(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task UnreadableRegistryEntry_BlocksCleanup_WithItsName()
    {
        var (fx, id, oldDir) = await ImportReplacementAsync();
        using var owner = fx;
        File.WriteAllBytes(Path.Combine(fx.RegistryDir, "ABCDEFABCDEFABCDEFABCDEFABCDEF03.egi"), new byte[64]);

        var item = Refused(fx, id, CleanupRefusalKind.RegistryUnavailable);

        Assert.Contains("ABCDEFABCDEFABCDEFABCDEFABCDEF03.egi", item.Reason, StringComparison.Ordinal);
        Assert.True(Directory.Exists(oldDir));
    }
}
