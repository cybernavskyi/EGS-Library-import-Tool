using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Scan statuses with the new launcher (eglv2): its installations list and the <c>.item</c> files waiting in <c>Manifests</c>.</summary>
public sealed class Eglv2ScanTests
{
    private const string OtherId = "EEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE5";

    [Fact]
    public async Task EmptyList_GameIsReady_ScanWorksWithTheNewLauncher()
    {
        using var fx = new ImportFixture();
        fx.Scan.UseEglv2();
        var dir = fx.CreateFirstGame();

        var scan = await fx.ScanAsync(dir);

        Assert.Equal(LauncherKind.Eglv2, scan.Launcher);
        Assert.True(scan.RegistryAvailable);
        Assert.Equal(fx.Scan.InstallationsPath(), scan.RegistryDirectory);
        Assert.NotNull(scan.Eglv2);
        var game = Assert.Single(scan.Games);
        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.NotNull(game.Draft);
        var plan = ImportPlanner.Plan(scan.Games, scan);
        Assert.Equal(LauncherKind.Eglv2, plan.Launcher);
        Assert.Equal(fx.Scan.ManifestsDir(), plan.RegistryDirectory);
        var planned = Assert.Single(plan.Games);
        Assert.Equal(Path.Combine(fx.Scan.ManifestsDir(), ScanFixture.Guid1 + ".item"), planned.EgiPath);
    }

    [Fact]
    public async Task SameGameSameFolder_IsAlreadyRegistered()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        fx.Scan.UseEglv2(Eglv2TestData.Line(OtherId, dir.ToUpperInvariant() + "\\", complete: false));

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.AlreadyRegistered, game.Status);
        Assert.Equal(OtherId, game.RegisteredEntry!.InstallationId);
        Assert.Contains("new launcher", game.Reason, StringComparison.Ordinal);
        Assert.Null(game.Draft);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SameGameOtherFolder_IsABlockingConflict_NeverReplaceable(bool oldFolderExists)
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var other = Path.Combine(fx.Scan.Root, "elsewhere", "First");
        if (oldFolderExists)
        {
            Directory.CreateDirectory(other);
        }

        fx.Scan.UseEglv2(Eglv2TestData.Line(OtherId, other, complete: false));

        var scan = await fx.ScanAsync(dir);
        var game = Assert.Single(scan.Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Equal(other, Assert.Single(game.ConflictingEntries).Dir);
        Assert.Contains(oldFolderExists ? "folder exists" : "folder missing", game.Reason, StringComparison.Ordinal);
        Assert.Null(game.Draft);
        var plan = ImportPlanner.Plan(scan.Games, scan);
        Assert.Empty(plan.Games);
        Assert.Single(plan.Rejected);
    }

    [Fact]
    public async Task DeletedEntry_DoesNotCount()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        fx.Scan.UseEglv2(Eglv2TestData.Line(OtherId, dir), Eglv2TestData.Tombstone(OtherId));

        Assert.Equal(GameStatus.Ready, Assert.Single((await fx.ScanAsync(dir)).Games).Status);
    }

    [Fact]
    public async Task OtherGameWithThisInstallationId_Blocks()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        fx.Scan.UseEglv2(Eglv2TestData.Line(ScanFixture.Guid1, Path.Combine(fx.Scan.Root, "x"), "ns-x", "item-x", "app-x"));

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Contains(ScanFixture.Guid1, game.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItemWaitingInManifests_ForThisGameAndFolder_IsPending()
    {
        using var fx = new ImportFixture();
        fx.Scan.UseEglv2();
        var dir = fx.CreateFirstGame();
        var item = fx.Scan.WriteItem(OtherId, dir);

        var scan = await fx.ScanAsync(dir);
        var game = Assert.Single(scan.Games);

        Assert.Equal(GameStatus.PendingLauncherImport, game.Status);
        Assert.Equal(item, game.PendingItemPath);
        Assert.Null(game.Draft);
        var plan = ImportPlanner.Plan(scan.Games, scan);
        Assert.Empty(plan.Games);
    }

    [Fact]
    public async Task ItemWaitingInManifests_WithThisInstallationId_EvenUnreadable_IsPending()
    {
        using var fx = new ImportFixture();
        fx.Scan.UseEglv2();
        var dir = fx.CreateFirstGame();
        Directory.CreateDirectory(fx.Scan.ManifestsDir());
        var item = Path.Combine(fx.Scan.ManifestsDir(), ScanFixture.Guid1 + ".item");
        File.WriteAllText(item, "{ cut short");

        var scan = await fx.ScanAsync(dir);
        var game = Assert.Single(scan.Games);

        Assert.Equal(GameStatus.PendingLauncherImport, game.Status);
        Assert.Equal(item, game.PendingItemPath);
        Assert.Equal([ScanFixture.Guid1 + ".item"], scan.UnreadableRegistryEntries);
        Assert.Contains(scan.Warnings, w => w.Contains(ScanFixture.Guid1 + ".item", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ItemWaitingInManifests_ForThisGameAtAnotherFolder_Blocks()
    {
        using var fx = new ImportFixture();
        fx.Scan.UseEglv2();
        var dir = fx.CreateFirstGame();
        fx.Scan.WriteItem(OtherId, Path.Combine(fx.Scan.Root, "elsewhere"));

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Contains("another folder", game.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItemOfAnotherGameWithThisInstallationId_Blocks()
    {
        using var fx = new ImportFixture();
        fx.Scan.UseEglv2();
        var dir = fx.CreateFirstGame();
        fx.Scan.WriteItem(ScanFixture.Guid1, Path.Combine(fx.Scan.Root, "x"), "ns-x", "item-x", "app-x");

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Contains("app-x", game.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnreadableList_EveryGameIsLauncherListUnavailable_AndPlanningIsRefused()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        fx.Scan.WriteInstallations(Eglv2TestData.ListBytes(Eglv2TestData.Line(OtherId, dir)).Concat("{broken\n"u8.ToArray()).ToArray());

        var scan = await fx.ScanAsync(dir);
        var game = Assert.Single(scan.Games);

        Assert.Equal(LauncherKind.Eglv2, scan.Launcher);
        Assert.False(scan.RegistryAvailable);
        Assert.Equal(GameStatus.LauncherListUnavailable, game.Status);
        Assert.Null(game.Draft);
        Assert.Contains(scan.Warnings, w => w.Contains("Importing is blocked", StringComparison.Ordinal));
        var error = Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scan.Games, scan));
        Assert.Equal(ImportPlanningErrorKind.RegistryUnavailable, error.Kind);
    }

    [Fact]
    public async Task LeftoverEoshRegistry_IsIgnored_WithTheNewLauncher()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        fx.Scan.AddEgi(ScanFixture.Guid1, dir);
        fx.Scan.UseEglv2();

        var scan = await fx.ScanAsync(dir);

        Assert.Equal(LauncherKind.Eglv2, scan.Launcher);
        Assert.Equal(GameStatus.Ready, Assert.Single(scan.Games).Status);
    }

    [Fact]
    public async Task NoLauncherFound_ScanSaysNone_AndPlanningIsRefused()
    {
        using var fx = new ImportFixture();
        fx.Scan.MoveEoshRegistryAway();
        var dir = fx.CreateFirstGame();

        var scan = await fx.ScanAsync(dir);

        Assert.Equal(LauncherKind.None, scan.Launcher);
        Assert.False(scan.RegistryAvailable);
        Assert.Null(scan.Eglv2);
        var game = Assert.Single(scan.Games);
        Assert.Equal(GameStatus.LauncherNotFound, game.Status);
        Assert.Contains("no launcher", game.Reason, StringComparison.Ordinal);
        var error = Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scan.Games, scan));
        Assert.Equal(ImportPlanningErrorKind.RegistryUnavailable, error.Kind);
    }

    [Fact]
    public async Task EoshRegistryOnly_StillWorksAsBefore()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        fx.Scan.AddEgi(ScanFixture.Guid1, dir);

        var scan = await fx.ScanAsync(dir);

        Assert.Equal(LauncherKind.Eosh, scan.Launcher);
        Assert.Null(scan.Eglv2);
        Assert.Equal(GameStatus.AlreadyRegistered, Assert.Single(scan.Games).Status);
    }

    [Fact]
    public async Task GameMissingFromTheAvailableCatalog_IsNotInLibrary_AsWithEosh()
    {
        using var fx = new ImportFixture();
        fx.Scan.UseEglv2();
        var builder = ScanFixture.GameManifest(withCatalogIds: false).WithCatalogIds("ns-new", "item-new", "app-new");
        var dir = fx.Scan.CreateGame("New", builder, ScanFixture.Guid1);

        var scan = await fx.ScanAsync(dir);
        var game = Assert.Single(scan.Games);

        Assert.Equal(LauncherKind.Eglv2, scan.Launcher);
        Assert.Equal(GameStatus.NotInLibrary, game.Status);
        Assert.DoesNotContain(game.Warnings, w => w.Contains("checks ownership", StringComparison.Ordinal));
        var plan = ImportPlanner.Plan(scan.Games, scan);
        Assert.Empty(plan.Games);
        Assert.Equal(ImportRejectionKind.StatusNotImportable, Assert.Single(plan.Rejected).Kind);
    }

    [Fact]
    public async Task RegisteredAddOn_IsRecognisedFromTheList()
    {
        using var fx = new ImportFixture();
        fx.Scan.WriteCatalog(
            ScanFixture.DefaultCatalogItem,
            AddOnScanTests.AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        var dir = fx.CreateFirstGame();
        ScanFixture.WriteManifest(dir, OtherId, AddOnScanTests.AddOnManifest().Build());
        const string dlcInstallation = "DDDDDDDDDDDDDDDDDDDDDDDDDDDDDDD9";
        fx.Scan.UseEglv2(
            Eglv2TestData.Line(ScanFixture.Guid1, dir),
            Eglv2TestData.Line(dlcInstallation, dir, ScanFixture.Ns, AddOnScanTests.DlcItem, AddOnScanTests.DlcApp, parentInstallationId: ScanFixture.Guid1));

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.AlreadyRegistered, game.Status);
        var addOn = Assert.Single(game.AddOns);
        Assert.Equal([dlcInstallation], addOn.RegisteredInstallationIds);
        Assert.DoesNotContain(game.Warnings, w => w.Contains("belongs to app", StringComparison.Ordinal));
    }
}
