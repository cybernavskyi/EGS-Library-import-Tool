using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Every skip and failure branch of the rollback, forged journals and the pre-rollback copy.</summary>
public sealed class RollbackBranchTests
{
    private static async Task<(ImportFixture Fx, ImportResult Import, string Dir, string OldEgi)> ImportReplacementAsync()
    {
        var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var dir = fx.CreateSecondGame();
        var import = await fx.ImportAsync(dir);
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        return (fx, import, dir, oldEgi);
    }

    private static RollbackAction Action(RollbackResult result, RollbackActionKind kind) =>
        result.Games.SelectMany(g => g.Actions).Single(a => a.Kind == kind);

    [Fact]
    public async Task RecyclingTheEntryFails_IsFailed_AndTheRestIsSkipped()
    {
        var (fx, import, dir, oldEgi) = await ImportReplacementAsync();
        using var owner = fx;
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi");
        fx.RecycleBin.FailWhen = path => path == egi;

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Failed, result.Outcome);
        Assert.Equal(RollbackActionStatus.Failed, Action(result, RollbackActionKind.RecycleEntry).Status);
        Assert.Equal(RollbackActionStatus.Skipped, Action(result, RollbackActionKind.RestoreReplacedEntry).Status);
        Assert.Equal(RollbackActionStatus.Skipped, Action(result, RollbackActionKind.RecycleMancpn).Status);
        Assert.True(File.Exists(egi));
        Assert.False(File.Exists(oldEgi));
        Assert.Null(fx.ReadJournal(import.BackupId!).Games[0].UndoneAt);

        // A second attempt (recycling works again) completes the rollback.
        fx.RecycleBin.FailWhen = null;
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(import.BackupId!).Outcome);
        Assert.True(File.Exists(oldEgi));
        Assert.False(File.Exists(Path.Combine(dir, ".egstore", ScanFixture.Guid2 + ".mancpn")));
    }

    [Fact]
    public async Task RestoringTheReplacedEntryFails_IsFailed()
    {
        var (fx, import, _, oldEgi) = await ImportReplacementAsync();
        using var owner = fx;
        Directory.CreateDirectory(oldEgi + ".egsli-tmp"); // the temporary file cannot be created

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Failed, result.Outcome);
        Assert.Equal(RollbackActionStatus.Failed, Action(result, RollbackActionKind.RestoreReplacedEntry).Status);
        Assert.False(File.Exists(oldEgi));
        Directory.Delete(oldEgi + ".egsli-tmp");

        var retry = fx.CreateService().Rollback(import.BackupId!);
        Assert.Equal(RollbackOutcome.Completed, retry.Outcome);
        Assert.True(File.Exists(oldEgi));
    }

    [Fact]
    public async Task WritingRevisionFails_IsFailed_WithError()
    {
        var (fx, import, _, _) = await ImportReplacementAsync();
        using var owner = fx;
        Directory.CreateDirectory(fx.Paths.EoshRevisionFilePath + ".egsli-tmp");

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Failed, result.Outcome);
        Assert.Contains("Revision.json could not be updated", result.Error, StringComparison.Ordinal);
        Assert.Equal(10, fx.ReadRevision().Number);
        Directory.Delete(fx.Paths.EoshRevisionFilePath + ".egsli-tmp");
    }

    [Fact]
    public async Task EntryNowHoldsAnotherInstallationId_IsLeft()
    {
        var (fx, import, _, _) = await ImportReplacementAsync();
        using var owner = fx;
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi");
        var changed = EgiSerializer.ReadFile(egi) with { InstallationId = "99999999999999999999999999999999" };
        File.WriteAllBytes(egi, EgiSerializer.Serialize(changed));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackActionStatus.Skipped, Action(result, RollbackActionKind.RecycleEntry).Status);
        Assert.True(File.Exists(egi));

        // Its folder is still registered (by that entry): the .mancpn is kept; the old entry is not restored over it.
        Assert.Equal(RollbackActionStatus.Skipped, Action(result, RollbackActionKind.RecycleMancpn).Status);
    }

    [Theory]
    [InlineData("dir")]
    [InlineData("game")]
    public async Task EntryNowPointsToAnotherFolderOrGame_IsLeft(string change)
    {
        var (fx, import, _, _) = await ImportReplacementAsync();
        using var owner = fx;
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi");
        var record = EgiSerializer.ReadFile(egi);
        var changed = change == "dir" ? record with { Dir = Path.Combine(fx.Scan.Root, "elsewhere") } : record with { ArtifactId = "another-app" };
        File.WriteAllBytes(egi, EgiSerializer.Serialize(changed));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackActionStatus.Skipped, Action(result, RollbackActionKind.RecycleEntry).Status);
        Assert.Contains("another folder or game", Action(result, RollbackActionKind.RecycleEntry).Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(egi));
    }

    [Fact]
    public async Task MancpnNamingAnotherGame_IsKept()
    {
        var (fx, import, dir, _) = await ImportReplacementAsync();
        using var owner = fx;
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid2 + ".mancpn");
        File.WriteAllBytes(mancpn, MancpnSerializer.Serialize("x", "y", "z"));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackActionStatus.Skipped, Action(result, RollbackActionKind.RecycleMancpn).Status);
        Assert.True(File.Exists(mancpn));
    }

    [Fact]
    public async Task UnreadableMancpnOfThisImport_IsRecycled()
    {
        var (fx, import, dir, _) = await ImportReplacementAsync();
        using var owner = fx;
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid2 + ".mancpn");
        File.WriteAllBytes(mancpn, new byte[100]);

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackActionStatus.Done, Action(result, RollbackActionKind.RecycleMancpn).Status);
        Assert.False(File.Exists(mancpn));
    }

    [Fact]
    public async Task NoCopyInTheBackup_IsSkipped()
    {
        var (fx, import, _, oldEgi) = await ImportReplacementAsync();
        using var owner = fx;
        var name = Path.GetFileName(oldEgi);
        File.Move(Path.Combine(import.BackupPath!, "registry", name), Path.Combine(fx.Scan.Root, "moved-copy.egi"));
        fx.EditJournal(import.BackupId!, j => j.BackupFiles.RemoveAll(f => f.FileName == name));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        var restore = Action(result, RollbackActionKind.RestoreReplacedEntry);
        Assert.Equal(RollbackActionStatus.Skipped, restore.Status);
        Assert.Contains("no copy", restore.Reason, StringComparison.Ordinal);
        Assert.False(File.Exists(oldEgi));
    }

    [Fact]
    public async Task TargetOfTheRestoreExists_IsSkipped()
    {
        var (fx, import, _, oldEgi) = await ImportReplacementAsync();
        using var owner = fx;
        File.WriteAllBytes(oldEgi, EgiSerializer.Serialize(EgiSerializer.ReadFile(Path.Combine(import.BackupPath!, "registry", Path.GetFileName(oldEgi))) with { ArtifactId = "different-app" }));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Contains("exists now", Action(result, RollbackActionKind.RestoreReplacedEntry).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task JournalWithFailedOutcome_RollsBackTheImportedGames()
    {
        using var fx = new ImportFixture();
        var before = fx.RegistryFiles();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(first, second);
        var service = fx.CreateService();
        service.FaultInjection = (step, path) =>
        {
            if (step == ImportStep.RenameEgi && path.Contains(ScanFixture.Guid2, StringComparison.Ordinal))
            {
                throw new IOException("Injected");
            }
        };
        var import = service.Import(plan);
        Assert.Equal(ImportOutcome.Failed, import.Outcome);

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(ScanFixture.Guid1, Assert.Single(result.Games).InstallationId);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 11), fx.RegistryFiles());
    }

    [Fact]
    public async Task SecondRollback_SkipsTheGameAsAlreadyUndone()
    {
        var (fx, import, _, _) = await ImportReplacementAsync();
        using var owner = fx;
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(import.BackupId!).Outcome);
        var registry = fx.RegistryFiles();

        var again = fx.CreateService().Rollback(import.BackupId!);

        var skip = Action(again, RollbackActionKind.SkipGame);
        Assert.Contains("already undone", skip.Reason, StringComparison.Ordinal);
        Assert.Null(again.RevisionAfter);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
    }

    [Fact]
    public async Task LaterImportOwnsTheEntry_IsLeftWithItsMancpn()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var first = await fx.ImportAsync(dir);
        Assert.Equal(ImportOutcome.Completed, first.Outcome);

        // The user moves the folder; the second import replaces the entry of the same installation id.
        var moved = Path.Combine(fx.Scan.GamesDir, "FirstMoved");
        Directory.Move(dir, moved);
        fx.Time.Now = fx.Time.Now.AddMinutes(5);
        var second = await fx.ImportAsync(moved);
        Assert.Equal(ImportOutcome.Completed, second.Outcome);
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi");
        var registry = fx.RegistryFiles();

        var result = fx.CreateService().Rollback(first.BackupId!);

        var skip = Action(result, RollbackActionKind.SkipGame);
        Assert.Contains("later import owns", skip.Reason, StringComparison.Ordinal);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.Equal(moved, EgiSerializer.ReadFile(egi).Dir);
        Assert.True(File.Exists(Path.Combine(moved, ".egstore", ScanFixture.Guid1 + ".mancpn")));

        // Rolling back the later import first frees the earlier one.
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(second.BackupId!).Outcome);
        Assert.Equal(Path.Combine(fx.Scan.GamesDir, "First"), EgiSerializer.ReadFile(egi).Dir);
    }

    [Fact]
    public async Task FullyUndoneLaterGameWithARecycledUnreadableMancpn_DoesNotBlockTheEarlierRollback()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var first = await fx.ImportAsync(dir);
        Assert.Equal(ImportOutcome.Completed, first.Outcome);

        // The folder is moved and its .mancpn damaged; the second import of it fails and is undone completely.
        var moved = Path.Combine(fx.Scan.GamesDir, "FirstMoved");
        Directory.Move(dir, moved);
        File.WriteAllBytes(Path.Combine(moved, ".egstore", ScanFixture.Guid1 + ".mancpn"), new byte[100]);
        fx.Time.Now = fx.Time.Now.AddMinutes(5);
        var plan = await fx.PlanAsync(moved);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                throw new IOException("Injected");
            }
        };
        var second = service.Import(plan);

        Assert.Equal(ImportOutcome.Failed, second.Outcome);
        var game = Assert.Single(second.Games);
        Assert.Empty(game.RollbackProblems);
        Assert.Contains(game.Warnings, w => w.Contains("stays in the Recycle Bin", StringComparison.Ordinal));
        var journalGame = Assert.Single(fx.ReadJournal(second.BackupId!).Games);
        Assert.Empty(journalGame.RollbackProblems);
        Assert.Contains(journalGame.Warnings, w => w.Contains("stays in the Recycle Bin", StringComparison.Ordinal));

        // The earlier import is not blocked by the undone later game: its entry is removed.
        var result = fx.CreateService().Rollback(first.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.DoesNotContain(result.Games.SelectMany(g => g.Actions), a => a.Kind == RollbackActionKind.SkipGame);
        Assert.Equal(RollbackActionStatus.Done, Action(result, RollbackActionKind.RecycleEntry).Status);
        Assert.False(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi")));
    }

    [Fact]
    public async Task ForeignUnreadableEntry_RestoreOfTheReplacedEntryIsRefused()
    {
        var (fx, import, _, oldEgi) = await ImportReplacementAsync();
        using var owner = fx;
        var foreign = Path.Combine(fx.RegistryDir, "ABCDEFABCDEFABCDEFABCDEFABCDEF04.egi");
        File.WriteAllBytes(foreign, new byte[64]);

        var dry = fx.CreateService().Rollback(import.BackupId!, dryRun: true);
        var result = fx.CreateService().Rollback(import.BackupId!);

        foreach (var r in new[] { dry, result })
        {
            var restore = Action(r, RollbackActionKind.RestoreReplacedEntry);
            Assert.Equal(RollbackActionStatus.Skipped, restore.Status);
            Assert.Contains("unreadable entries that do not belong to this import", restore.Reason, StringComparison.Ordinal);
            Assert.Contains("ABCDEFABCDEFABCDEFABCDEFABCDEF04.egi", restore.Reason, StringComparison.Ordinal);
        }

        Assert.False(File.Exists(oldEgi));
        Assert.Equal(new byte[64], File.ReadAllBytes(foreign));
        Assert.False(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")));
    }

    public static TheoryData<string> ForgedJournals() => new()
    {
        "installationId-not-hex",
        "egiFileName-with-separator",
        "mancpnPath-elsewhere",
        "egiPath-elsewhere",
        "backupFile-with-separator",
        "backupId-mismatch",
        "directory-unc",
        "catalog-id-format",
    };

    [Theory]
    [MemberData(nameof(ForgedJournals))]
    public async Task ForgedJournalFields_AreRefused(string forgery)
    {
        var (fx, import, _, _) = await ImportReplacementAsync();
        using var owner = fx;
        fx.EditJournal(import.BackupId!, j =>
        {
            var g = j.Games[0];
            switch (forgery)
            {
                case "installationId-not-hex":
                    g.InstallationId = "..\\..\\Windows";
                    break;
                case "egiFileName-with-separator":
                    g.Replaces[0].EgiFileName = "..\\" + g.Replaces[0].EgiFileName;
                    break;
                case "mancpnPath-elsewhere":
                    g.MancpnPath = Path.Combine(fx.Scan.Root, "important.txt");
                    break;
                case "egiPath-elsewhere":
                    g.EgiPath = Path.Combine(fx.Scan.Root, g.InstallationId + ".egi");
                    break;
                case "backupFile-with-separator":
                    j.BackupFiles[0].FileName = "..\\..\\x.egi";
                    break;
                case "backupId-mismatch":
                    j.BackupId = "20200101-000000";
                    break;
                case "directory-unc":
                    g.Directory = @"\\server\share\Game";
                    g.MancpnPath = @"\\server\share\Game\.egstore\" + g.InstallationId + ".mancpn";
                    break;
                default:
                    g.ArtifactId = "app two";
                    break;
            }
        });
        var registry = fx.RegistryFiles();

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.JournalInvalid, result.Refusal!.Kind);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.Single(fx.RecycleBin.Recycled); // only the import's own move
    }

    [Fact]
    public async Task PreRollbackCopy_HoldsTheRegistryBeforeTheChanges()
    {
        var (fx, import, _, _) = await ImportReplacementAsync();
        using var owner = fx;
        var registry = fx.RegistryFiles();

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.NotNull(result.PreRollbackCopyPath);
        Assert.StartsWith(Path.Combine(import.BackupPath!, "pre-rollback-"), result.PreRollbackCopyPath, StringComparison.Ordinal);
        var copy = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(result.PreRollbackCopyPath!, "registry")))
        {
            copy[Path.GetFileName(file)] = File.ReadAllBytes(file);
        }

        ImportFixture.AssertSameFiles(registry, copy);

        // The backup is still a valid backup of this tool afterwards.
        Assert.Null(Assert.Single(fx.CreateService().ListBackups()).Error);
    }

    [Fact]
    public async Task RegistryChangedWhileTheRollbackWasPrepared_NothingIsChanged()
    {
        var (fx, import, _, _) = await ImportReplacementAsync();
        using var owner = fx;
        var service = fx.CreateService();
        service.BeforeUndoApply = _ => fx.Scan.AddEgi("ABCDEFABCDEFABCDEFABCDEFABCDEF55", Path.Combine(fx.Scan.Root, "x"), ns: "a", item: "b", app: "c");

        var result = service.Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.RegistryChanged, result.Refusal!.Kind);
        Assert.True(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")));
        Assert.Equal(10, fx.ReadRevision().Number);
    }

    [Fact]
    public async Task LauncherStartedWhileTheRollbackWasPrepared_NothingIsChanged()
    {
        var (fx, import, _, _) = await ImportReplacementAsync();
        using var owner = fx;
        var service = fx.CreateService();
        service.BeforeUndoApply = _ => fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 5));

        var result = service.Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.LauncherRunning, result.Refusal!.Kind);
        Assert.True(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")));
    }

    [Theory]
    [InlineData("plan-game-junction")]
    [InlineData("plan-egstore-junction")]
    [InlineData("apply-egstore-junction")]
    public async Task MancpnThroughJunction_IsSkippedAndNeverRecycled(string scenario)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        var (fx, import, dir, _) = await ImportReplacementAsync();
        using var owner = fx;
        var egstore = Path.Combine(dir, ".egstore");
        var mancpnName = ScanFixture.Guid2 + ".mancpn";
        var movedDir = Path.Combine(fx.Scan.Root, "moved-target");
        string realMancpn;

        void SwapToJunction()
        {
            if (scenario == "plan-game-junction")
            {
                Directory.Move(dir, movedDir);
                TestJunction.Create(dir, movedDir);
            }
            else
            {
                Directory.Move(egstore, movedDir);
                TestJunction.Create(egstore, movedDir);
            }
        }

        if (scenario == "plan-game-junction")
        {
            realMancpn = Path.Combine(movedDir, ".egstore", mancpnName);
            SwapToJunction();
        }
        else if (scenario == "plan-egstore-junction")
        {
            realMancpn = Path.Combine(movedDir, mancpnName);
            SwapToJunction();
        }
        else
        {
            realMancpn = Path.Combine(movedDir, mancpnName);
        }

        var service = fx.CreateService();
        if (scenario == "apply-egstore-junction")
        {
            service.BeforeUndoApply = _ => SwapToJunction();
        }

        var result = service.Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        var mancpnAction = Action(result, RollbackActionKind.RecycleMancpn);
        Assert.Equal(RollbackActionStatus.Skipped, mancpnAction.Status);
        Assert.Contains("junction or symbolic link", mancpnAction.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(realMancpn));
        Assert.DoesNotContain(fx.RecycleBin.RecycledPaths, p => p.EndsWith(mancpnName, StringComparison.OrdinalIgnoreCase));
    }
}
