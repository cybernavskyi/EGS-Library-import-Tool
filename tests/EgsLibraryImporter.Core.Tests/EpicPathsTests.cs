using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Which launcher is on disk, and where the real paths point. Synthetic folders only.</summary>
public sealed class EpicPathsTests
{
    private static EpicPaths PathsIn(TempDirectory temp) => EpicPaths.FromEpicDataRoot(temp.Combine("Epic"));

    [Fact]
    public void NewLauncherFolder_WinsOverALeftoverEoshRegistry()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        Directory.CreateDirectory(paths.EoshInstalledItemsDir);
        Directory.CreateDirectory(paths.Eglv2DataDir!);
        File.WriteAllBytes(paths.Eglv2InstallationsPath!, Eglv2TestData.ListBytes());

        Assert.Equal(LauncherKind.Eglv2, paths.DetectLauncher());
    }

    [Fact]
    public void NewLauncherFolderWithoutAnyList_NextToAnEoshRegistry_IsALeftover_EoshIsUsed()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        Directory.CreateDirectory(paths.EoshInstalledItemsDir);
        Directory.CreateDirectory(paths.Eglv2DataDir!);

        Assert.Equal(LauncherKind.Eosh, paths.DetectLauncher());
    }

    [Fact]
    public void FreshNewLauncherFolder_WithoutAList_AndWithoutEosh_IsTheNewLauncher_WithAnEmptyList()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        Directory.CreateDirectory(paths.Eglv2DataDir!);

        Assert.Equal(LauncherKind.Eglv2, paths.DetectLauncher());
        var list = Eglv2InstallationsReader.Read(paths.Eglv2InstallationsPath!);
        Assert.True(list.IsReadable);
        Assert.Empty(list.Installations);
    }

    [Fact]
    public void NewLauncherFolder_WithOnlyThePreviousList_IsTheNewLauncher_WithAnUnreadableList()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        Directory.CreateDirectory(paths.EoshInstalledItemsDir);
        Directory.CreateDirectory(paths.Eglv2DataDir!);
        File.WriteAllBytes(paths.Eglv2PreviousInstallationsPath!, Eglv2TestData.ListBytes());

        Assert.Equal(LauncherKind.Eglv2, paths.DetectLauncher());
        Assert.False(Eglv2InstallationsReader.Read(paths.Eglv2InstallationsPath!).IsReadable);
    }

    [Fact]
    public void OnlyTheEoshRegistry_IsEosh()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        Directory.CreateDirectory(paths.EoshInstalledItemsDir);

        Assert.Equal(LauncherKind.Eosh, paths.DetectLauncher());
    }

    [Fact]
    public void NothingOnDisk_IsNone()
    {
        using var temp = new TempDirectory();

        Assert.Equal(LauncherKind.None, PathsIn(temp).DetectLauncher());
    }

    [Fact]
    public void NewLauncherFolder_WithoutAKnownManifestsFolder_IsNotTheNewLauncher()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp) with { LauncherManifestsDir = null };
        Directory.CreateDirectory(paths.Eglv2DataDir!);

        Assert.Equal(LauncherKind.None, paths.DetectLauncher());
    }

    [Fact]
    public void PreviousListPath_IsNextToTheList()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);

        Assert.Equal(Path.Combine(temp.Combine("Epic"), "com.epicgames.eglv2", "installations.jsonl.prev"), paths.Eglv2PreviousInstallationsPath);
    }

    [Fact]
    public void CreateDefault_PointsAtLocalAppDataAndProgramData()
    {
        // Paths only: nothing on disk is read or written.
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        var paths = EpicPaths.CreateDefault();

        Assert.Equal(Path.Combine(local, "com.epicgames.eglv2"), paths.Eglv2DataDir);
        Assert.Equal(Path.Combine(local, "com.epicgames.eglv2", "installations.jsonl"), paths.Eglv2InstallationsPath);
        Assert.Equal(Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests"), paths.LauncherManifestsDir);
        Assert.Equal(Path.Combine(programData, "Epic", "EpicOnlineServicesShared", "InstallHelper", "InstalledItems"), paths.EoshInstalledItemsDir);
        Assert.Equal(Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Catalog", "catcache.bin"), paths.CatalogCachePath);
    }
}
