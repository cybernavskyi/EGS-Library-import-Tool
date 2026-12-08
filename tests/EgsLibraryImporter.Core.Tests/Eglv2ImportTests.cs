using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Import, backup, rollback and recovery with the new launcher (eglv2): <c>.item</c> files in <c>Manifests</c>.</summary>
public sealed class Eglv2ImportTests
{
    private const string ForeignId = "F0F0F0F0F0F0F0F0F0F0F0F0F0F0F0F0";

    internal static async Task<ImportPlan> PlanAsync(ImportFixture fx, params string[] dirs)
    {
        var scan = await fx.ScanAsync(dirs);
        Assert.Equal(LauncherKind.Eglv2, scan.Launcher);
        return ImportPlanner.Plan(scan.Games, scan);
    }

    /// <summary>A new-launcher machine with one unrelated installation in the list, the EOSH registry moved away.</summary>
    internal static string UseEglv2WithForeignGame(ImportFixture fx)
    {
        fx.Scan.MoveEoshRegistryAway();
        var foreignDir = Path.Combine(fx.Scan.Root, "foreign-game");
        Directory.CreateDirectory(foreignDir);
        return fx.Scan.UseEglv2(Eglv2TestData.Line(ForeignId, foreignDir, "ns-foreign", "item-foreign", "app-foreign"));
    }

    /// <summary>
    /// What the new launcher does when it starts: it moves the <c>.item</c> out of <c>Manifests</c> (into its own
    /// <c>import-scan</c> folder) and appends the installation to its list.
    /// </summary>
    internal static void LauncherTakes(ImportFixture fx, string installationId, string dir, string ns = ScanFixture.Ns, string item = ScanFixture.Item, string app = ScanFixture.App)
    {
        var source = Path.Combine(fx.Scan.ManifestsDir(), installationId + ".item");
        var target = Path.Combine(fx.Paths.Eglv2DataDir!, "import-scan", "v1-items", installationId + ".item");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(source, target);
        File.AppendAllText(fx.Scan.InstallationsPath(), Eglv2TestData.Line(installationId, dir, ns, item, app) + "\n");
    }

    private static string ItemPath(ImportFixture fx, string installationId) => Path.Combine(fx.Scan.ManifestsDir(), installationId + ".item");

    private static string MancpnPath(string dir, string installationId) => Path.Combine(dir, ".egstore", installationId + ".mancpn");

    private static async Task<(ImportResult Import, string Dir)> ImportFirstAsync(ImportFixture fx)
    {
        UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await PlanAsync(fx, dir));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        return (import, dir);
    }

    [Fact]
    public async Task Import_CreatesManifestsFolder_WritesItemAndMancpn_NeverTouchesTheList()
    {
        using var fx = new ImportFixture();
        var list = UseEglv2WithForeignGame(fx);
        var listBytes = File.ReadAllBytes(list);
        var listTime = File.GetLastWriteTimeUtc(list);
        var dir = fx.CreateFirstGame();
        Assert.False(Directory.Exists(fx.Scan.ManifestsDir()));
        var plan = await PlanAsync(fx, dir);

        var import = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.Equal(LauncherKind.Eglv2, import.Launcher);
        Assert.Null(import.RevisionBefore);
        var item = ItemPath(fx, ScanFixture.Guid1);
        Assert.Equal([MancpnPath(dir, ScanFixture.Guid1), item], Assert.Single(import.Games).CreatedFiles);
        var bytes = File.ReadAllBytes(item);
        var draft = Assert.Single(plan.Games).Draft;
        Assert.Equal(ItemSerializer.Serialize(ItemData.FromDraft(draft, ScanFixture.Title)), bytes);
        Assert.Equal(new ItemSummary(ScanFixture.Guid1, dir, ScanFixture.Ns, ScanFixture.Item, ScanFixture.App), ItemSerializer.Parse(bytes));
        Assert.Contains("\"DisplayName\": \"Test Game\"", System.Text.Encoding.ASCII.GetString(bytes), StringComparison.Ordinal);
        Assert.Equal(new MancpnData(ScanFixture.Ns, ScanFixture.Item, ScanFixture.App), MancpnSerializer.Parse(File.ReadAllBytes(MancpnPath(dir, ScanFixture.Guid1))));
        Assert.Equal(listBytes, File.ReadAllBytes(list));
        Assert.Equal(listTime, File.GetLastWriteTimeUtc(list));
        Assert.Equal([ScanFixture.Guid1 + ".item"], Directory.EnumerateFiles(fx.Scan.ManifestsDir()).Select(Path.GetFileName));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(dir, ".egstore"), "*" + DurableFile.TempSuffix));
        Assert.False(Directory.Exists(fx.Paths.EoshInstalledItemsDir));
    }

    [Fact]
    public async Task Import_Backup_HoldsAnExactCopyOfTheList_AndTheCreatedFiles()
    {
        using var fx = new ImportFixture();
        var list = UseEglv2WithForeignGame(fx);
        var listBytes = File.ReadAllBytes(list);
        var dir = fx.CreateFirstGame();

        var import = fx.CreateService().Import(await PlanAsync(fx, dir));

        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        var journal = fx.ReadJournal(import.BackupId!);
        Assert.Equal(LauncherKind.Eglv2, journal.Launcher);
        Assert.True(journal.IsEglv2);
        Assert.Equal(fx.Scan.ManifestsDir(), journal.RegistryDirectory);
        Assert.Equal(JournalOutcome.Completed, journal.Outcome);
        var copy = Assert.Single(journal.BackupFiles);
        Assert.Equal(EpicPaths.Eglv2InstallationsFileName, copy.FileName);
        Assert.Equal(listBytes.Length, copy.Length);
        Assert.Equal(BackupStore.Sha256(listBytes), copy.Sha256);
        Assert.Equal(listBytes, File.ReadAllBytes(Path.Combine(fx.BackupRoot, import.BackupId!, "registry", EpicPaths.Eglv2InstallationsFileName)));
        Assert.Equal([EpicPaths.Eglv2InstallationsFileName], Directory.EnumerateFiles(Path.Combine(fx.BackupRoot, import.BackupId!, "registry")).Select(Path.GetFileName));
        var game = Assert.Single(journal.Games);
        Assert.Equal(JournalGameStatus.Imported, game.Status);
        Assert.Equal(ItemPath(fx, ScanFixture.Guid1), game.EgiPath);
        Assert.Equal(BackupStore.Sha256(File.ReadAllBytes(game.EgiPath)), game.ItemSha256);
        Assert.True(game.MancpnCreated);
        Assert.Equal([MancpnPath(dir, ScanFixture.Guid1), ItemPath(fx, ScanFixture.Guid1)], game.CreatedFiles);
        Assert.Empty(game.Replaces);
        var backup = Assert.Single(fx.CreateService().ListBackups());
        Assert.Equal(LauncherKind.Eglv2, backup.Launcher);
    }

    [Fact]
    public async Task Import_ItemWithTheTargetNameAppearedAfterTheScan_IsRefused_NothingWritten()
    {
        using var fx = new ImportFixture();
        UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await PlanAsync(fx, dir);
        Directory.CreateDirectory(fx.Scan.ManifestsDir());
        var item = ItemPath(fx, ScanFixture.Guid1);
        File.WriteAllText(item, "someone else's file");

        var import = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Refused, import.Outcome);
        Assert.Equal(ImportRefusalKind.RegistryChanged, import.Refusal!.Kind);
        Assert.Equal(LauncherKind.Eglv2, import.Launcher);
        Assert.Equal("someone else's file", File.ReadAllText(item));
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.CreateService().ListBackups());
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Import_ListChangedAfterTheScan_IsRefused()
    {
        using var fx = new ImportFixture();
        var list = UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await PlanAsync(fx, dir);
        File.AppendAllText(list, Eglv2TestData.Line("ABABABABABABABABABABABABABABABAB", Path.Combine(fx.Scan.Root, "x"), "a", "b", "c") + "\n");

        var import = fx.CreateService().Import(plan);

        Assert.Equal(ImportRefusalKind.RegistryChanged, import.Refusal!.Kind);
        Assert.False(Directory.Exists(fx.Scan.ManifestsDir()));
    }

    [Fact]
    public async Task Import_ListBrokenAfterTheScan_IsRefused()
    {
        using var fx = new ImportFixture();
        var list = UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await PlanAsync(fx, dir);
        File.AppendAllText(list, "{broken\n");

        var import = fx.CreateService().Import(plan);

        Assert.Equal(ImportRefusalKind.RegistryChanged, import.Refusal!.Kind);
        Assert.False(Directory.Exists(fx.Scan.ManifestsDir()));
    }

    [Fact]
    public async Task Import_LauncherRunning_IsRefused()
    {
        using var fx = new ImportFixture();
        UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await PlanAsync(fx, dir);
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 77));

        var import = fx.CreateService().Import(plan);

        Assert.Equal(ImportRefusalKind.LauncherRunning, import.Refusal!.Kind);
        Assert.False(Directory.Exists(fx.Scan.ManifestsDir()));
    }

    [Fact]
    public async Task Import_ItemAppearsJustBeforeTheRename_GameFails_AndIsUndone()
    {
        using var fx = new ImportFixture();
        UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await PlanAsync(fx, dir);
        var service = fx.CreateService();
        var other = Path.Combine(fx.Scan.ManifestsDir(), "ABABABABABABABABABABABABABABABAB.item");
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == ImportStep.WriteEgiTemp)
            {
                File.WriteAllText(other, "x");
            }
        };

        var import = service.Import(plan);

        Assert.Equal(ImportOutcome.Failed, import.Outcome);
        Assert.Equal(GameImportStatus.Failed, Assert.Single(import.Games).Status);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1) + DurableFile.TempSuffix));
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public async Task Rollback_BeforeTheLauncherTookTheItem_RecyclesItemAndMancpn()
    {
        using var fx = new ImportFixture();
        var (import, dir) = await ImportFirstAsync(fx);
        var listBytes = File.ReadAllBytes(fx.Scan.InstallationsPath());
        var item = ItemPath(fx, ScanFixture.Guid1);
        var mancpn = MancpnPath(dir, ScanFixture.Guid1);

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(LauncherKind.Eglv2, result.Launcher);
        Assert.Null(result.Refusal);
        var game = Assert.Single(result.Games);
        Assert.Contains(game.Actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Done && a.Path == item);
        Assert.Contains(game.Actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Done && a.Path == mancpn);
        Assert.False(File.Exists(item));
        Assert.False(File.Exists(mancpn));
        Assert.Equal(new[] { item, mancpn }.Order(StringComparer.Ordinal), fx.RecycleBin.RecycledPaths.Order(StringComparer.Ordinal));
        Assert.True(Directory.Exists(fx.Scan.ManifestsDir()));
        Assert.Equal(listBytes, File.ReadAllBytes(fx.Scan.InstallationsPath()));
        var journal = fx.ReadJournal(import.BackupId!);
        Assert.Equal("Completed", Assert.Single(journal.Rollbacks).Outcome);
        Assert.NotNull(Assert.Single(journal.Games).UndoneAt);
    }

    [Fact]
    public async Task Rollback_DryRun_ChangesNothing()
    {
        using var fx = new ImportFixture();
        var (import, dir) = await ImportFirstAsync(fx);

        var result = fx.CreateService().Rollback(import.BackupId!, dryRun: true);

        Assert.Equal(RollbackOutcome.DryRun, result.Outcome);
        Assert.Contains(Assert.Single(result.Games).Actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Planned);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Rollback_AfterTheLauncherTookTheItem_IsRefused_NothingChanged()
    {
        using var fx = new ImportFixture();
        var (import, dir) = await ImportFirstAsync(fx);
        LauncherTakes(fx, ScanFixture.Guid1, dir);
        var listBytes = File.ReadAllBytes(fx.Scan.InstallationsPath());

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Refused, result.Outcome);
        Assert.Equal(LauncherKind.Eglv2, result.Launcher);
        Assert.Equal(RollbackRefusalKind.AlreadyInLauncher, result.Refusal!.Kind);
        var taken = Assert.Single(result.Refusal.GamesInLauncher);
        Assert.Equal(dir, taken.Directory);
        Assert.Equal(ScanFixture.Title, taken.Title);
        Assert.Contains("delete its files", result.Refusal.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.Equal(listBytes, File.ReadAllBytes(fx.Scan.InstallationsPath()));
        Assert.Empty(fx.ReadJournal(import.BackupId!).Rollbacks);
    }

    [Fact]
    public async Task Rollback_OneOfTwoGamesTaken_UndoesTheOther_AndNamesTheTakenOne()
    {
        using var fx = new ImportFixture();
        UseEglv2WithForeignGame(fx);
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var import = fx.CreateService().Import(await PlanAsync(fx, first, second));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        LauncherTakes(fx, ScanFixture.Guid2, second, "ns-two", "item-two", "app-two");
        var listBytes = File.ReadAllBytes(fx.Scan.InstallationsPath());

        var dry = fx.CreateService().Rollback(import.BackupId!, dryRun: true);
        Assert.Equal(RollbackOutcome.DryRun, dry.Outcome);
        Assert.Equal(second, Assert.Single(dry.GamesInLauncher).Directory);
        Assert.Empty(fx.RecycleBin.Recycled);

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Null(result.Refusal);
        var taken = Assert.Single(result.GamesInLauncher);
        Assert.Equal(second, taken.Directory);
        Assert.Contains(result.Games.Single(g => g.Directory == second).Actions, a => a.Kind == RollbackActionKind.SkipGame && a.Status == RollbackActionStatus.Skipped);

        // The first game is undone (its .item and .mancpn go to the Recycle Bin), the taken one keeps its .mancpn.
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(MancpnPath(first, ScanFixture.Guid1)));
        Assert.True(File.Exists(MancpnPath(second, ScanFixture.Guid2)));
        Assert.Equal(
            new[] { ItemPath(fx, ScanFixture.Guid1), MancpnPath(first, ScanFixture.Guid1) }.Order(StringComparer.Ordinal),
            fx.RecycleBin.RecycledPaths.Order(StringComparer.Ordinal));
        Assert.Equal(listBytes, File.ReadAllBytes(fx.Scan.InstallationsPath()));
        var journal = fx.ReadJournal(import.BackupId!);
        Assert.NotNull(journal.Games.Single(g => g.InstallationId == ScanFixture.Guid1).UndoneAt);
        Assert.Null(journal.Games.Single(g => g.InstallationId == ScanFixture.Guid2).UndoneAt);

        // A second rollback has nothing left but the taken game: the old refusal.
        var again = fx.CreateService().Rollback(import.BackupId!);
        Assert.Equal(RollbackRefusalKind.AlreadyInLauncher, again.Refusal!.Kind);
        Assert.Equal(second, Assert.Single(again.Refusal.GamesInLauncher).Directory);
    }

    [Fact]
    public async Task Rollback_OneGameTaken_TheOtherHasNothingLeftToUndo_IsRefused_NotCompletedEmpty()
    {
        using var fx = new ImportFixture();
        UseEglv2WithForeignGame(fx);
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var import = fx.CreateService().Import(await PlanAsync(fx, first, second));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        LauncherTakes(fx, ScanFixture.Guid2, second, "ns-two", "item-two", "app-two");

        // The files of the first game are gone already (removed by hand): nothing of it is left to undo.
        File.Move(ItemPath(fx, ScanFixture.Guid1), Path.Combine(fx.Scan.Root, "moved.item"));
        File.Move(MancpnPath(first, ScanFixture.Guid1), Path.Combine(fx.Scan.Root, "moved.mancpn"));

        var dry = fx.CreateService().Rollback(import.BackupId!, dryRun: true);
        var result = fx.CreateService().Rollback(import.BackupId!);

        foreach (var r in new[] { dry, result })
        {
            Assert.Equal(RollbackOutcome.Refused, r.Outcome);
            Assert.Equal(RollbackRefusalKind.AlreadyInLauncher, r.Refusal!.Kind);
            Assert.Equal(second, Assert.Single(r.Refusal.GamesInLauncher).Directory);
            Assert.Contains("Nothing else of this import is left to undo", r.Refusal.Message, StringComparison.Ordinal);
        }

        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.True(File.Exists(MancpnPath(second, ScanFixture.Guid2)));
        var journal = fx.ReadJournal(import.BackupId!);
        Assert.Empty(journal.Rollbacks);
        Assert.All(journal.Games, g => Assert.Null(g.UndoneAt));
    }

    [Fact]
    public async Task Rollback_ItemGoneButNotInTheList_SkipsItAndRecyclesTheMancpn()
    {
        using var fx = new ImportFixture();
        var (import, dir) = await ImportFirstAsync(fx);
        var item = ItemPath(fx, ScanFixture.Guid1);
        File.Move(item, Path.Combine(fx.Scan.Root, "moved-by-user.item"));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        var actions = Assert.Single(result.Games).Actions;
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Skipped);
        Assert.Contains(actions, a => a.Kind == RollbackActionKind.RecycleMancpn && a.Status == RollbackActionStatus.Done);
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
    }

    [Fact]
    public async Task Rollback_ItemReplacedByAnotherFile_LeavesItInPlace()
    {
        using var fx = new ImportFixture();
        var (import, dir) = await ImportFirstAsync(fx);
        var item = ItemPath(fx, ScanFixture.Guid1);
        File.WriteAllBytes(item, ItemSerializer.Serialize(Eglv2TestData.Data(ScanFixture.Guid1, Path.Combine(fx.Scan.Root, "other"))));
        var bytes = File.ReadAllBytes(item);

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Contains(Assert.Single(result.Games).Actions, a => a.Kind == RollbackActionKind.RecycleEntry && a.Status == RollbackActionStatus.Skipped);
        Assert.Equal(bytes, File.ReadAllBytes(item));
        Assert.DoesNotContain(item, fx.RecycleBin.RecycledPaths);
    }

    [Fact]
    public async Task Rollback_LauncherRunning_IsRefused()
    {
        using var fx = new ImportFixture();
        var (import, _) = await ImportFirstAsync(fx);
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 77));

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.LauncherRunning, result.Refusal!.Kind);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Rollback_ListUnreadable_IsRefused()
    {
        using var fx = new ImportFixture();
        var (import, _) = await ImportFirstAsync(fx);
        File.AppendAllText(fx.Scan.InstallationsPath(), "{broken\n");

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.RegistryUnavailable, result.Refusal!.Kind);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Rollback_BackupCopyOfTheListDamaged_IsRefused()
    {
        using var fx = new ImportFixture();
        var (import, _) = await ImportFirstAsync(fx);
        File.AppendAllText(Path.Combine(fx.BackupRoot, import.BackupId!, "registry", EpicPaths.Eglv2InstallationsFileName), "x");

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.BackupCorrupt, result.Refusal!.Kind);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Rollback_OnAMachineWithoutTheNewLauncher_IsRefused()
    {
        using var fx = new ImportFixture();
        var (import, _) = await ImportFirstAsync(fx);
        var eglv2Dir = Path.GetDirectoryName(fx.Scan.InstallationsPath())!;
        Directory.Move(eglv2Dir, eglv2Dir + ".away");

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Refused, result.Outcome);
        Assert.True(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Recovery_CrashBeforeTheItemRename_RecyclesTheTemporaryFilesAndTheMancpn()
    {
        using var fx = new ImportFixture();
        UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await PlanAsync(fx, dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                throw new SimulatedCrashException();
            }
        };
        Assert.Throws<SimulatedCrashException>(() => service.Import(plan));
        var id = Assert.Single(fx.CreateService().FindIncompleteImports()).Id;
        var temp = ItemPath(fx, ScanFixture.Guid1) + DurableFile.TempSuffix;
        Assert.True(File.Exists(temp));

        var result = fx.CreateService().Recover(id);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.True(result.IsRecovery);
        Assert.False(File.Exists(temp));
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid1)));
        Assert.False(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Contains(temp, fx.RecycleBin.RecycledPaths);
        Assert.Empty(fx.CreateService().FindIncompleteImports());

        // The game can be imported again afterwards.
        var again = fx.CreateService().Import(await PlanAsync(fx, dir));
        Assert.Equal(ImportOutcome.Completed, again.Outcome);
    }

    [Fact]
    public async Task Recovery_TheLauncherAlreadyTookTheItem_KeepsTheGame()
    {
        using var fx = new ImportFixture();
        UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var plan = await PlanAsync(fx, dir);
        var service = fx.CreateService();
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                throw new SimulatedCrashException();
            }
        };
        Assert.Throws<SimulatedCrashException>(() => service.Import(plan));
        var id = Assert.Single(fx.CreateService().FindIncompleteImports()).Id;
        LauncherTakes(fx, ScanFixture.Guid1, dir);

        var result = fx.CreateService().Recover(id);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Contains(Assert.Single(result.Games).Actions, a => a.Kind == RollbackActionKind.SkipGame && a.Status == RollbackActionStatus.Skipped);
        Assert.True(File.Exists(MancpnPath(dir, ScanFixture.Guid1)));
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.Empty(fx.CreateService().FindIncompleteImports());
    }

    [Fact]
    public async Task Import_WhileAnEarlierImportIsInterrupted_IsRefused()
    {
        using var fx = new ImportFixture();
        UseEglv2WithForeignGame(fx);
        var dir = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var firstPlan = await PlanAsync(fx, dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                throw new SimulatedCrashException();
            }
        };
        Assert.Throws<SimulatedCrashException>(() => service.Import(firstPlan));

        var import = fx.CreateService().Import(await PlanAsync(fx, second));

        Assert.Equal(ImportRefusalKind.IncompleteImportPending, import.Refusal!.Kind);
        Assert.False(File.Exists(ItemPath(fx, ScanFixture.Guid2)));
    }
}
