using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Text;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Conflict mixes, untrusted registry paths, junctions, inaccessible folders, id formats and canonical paths.</summary>
public sealed class ScannerSafetyTests
{
    private const string OldA = "0123456789ABCDEF0123456789ABCD0A";
    private const string OldB = "0123456789ABCDEF0123456789ABCD0B";

    [Fact]
    public async Task BlockingAndReplaceableConflict_IsBlocked_NothingReplaced()
    {
        using var fx = new ImportFixture();
        var installed = Path.Combine(fx.Scan.Root, "installed-copy");
        Directory.CreateDirectory(installed);
        fx.Scan.AddEgi(OldA, installed, EgiStates.Installed);
        fx.Scan.AddEgi(OldB, Path.Combine(fx.Scan.Root, "gone"), EgiStates.Incomplete);
        var dir = fx.CreateFirstGame();

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Equal(2, game.ConflictingEntries.Count);
        Assert.Null(game.Draft);
        Assert.Empty((await fx.PlanAsync(dir)).Games);
    }

    [Fact]
    public async Task TwoReplaceableConflicts_BothAreReplaced_AndBothComeBackOnRollback()
    {
        using var fx = new ImportFixture();
        var a = fx.Scan.AddEgi(OldA, Path.Combine(fx.Scan.Root, "gone-a"), EgiStates.Installed);
        var b = fx.Scan.AddEgi(OldB, Path.Combine(fx.Scan.Root, "gone-b"), EgiStates.Incomplete);
        var before = fx.RegistryFiles();
        var dir = fx.CreateFirstGame();

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);
        Assert.Equal(GameStatus.ConflictReplaceable, game.Status);
        Assert.Equal(new[] { a, b }.Order(StringComparer.OrdinalIgnoreCase), game.Draft!.ReplacesEgiFiles.Order(StringComparer.OrdinalIgnoreCase));

        var import = await fx.ImportAsync(dir);
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));

        var rollback = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 11), fx.RegistryFiles());
    }

    [Fact]
    public async Task ReplaceableConflict_TakesPriorityOverNotInLibrary()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(new TestCatalogItem("other-app", "Other", "ns2", "item2"));
        fx.AddEgi(OldA, Path.Combine(fx.Root, "gone"), EgiStates.Incomplete);
        fx.CreateGame("MyGame", ScanFixture.GameManifest());

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.ConflictReplaceable, game.Status);
    }

    [Theory]
    [InlineData(@"\\egsli-no-such-server\share\Game")]
    [InlineData(@"\\?\C:\Games\Game")]
    [InlineData(@"\\.\C:\Games\Game")]
    [InlineData(@"Games\Game")]
    [InlineData(@"C:Game")]
    public async Task ConflictWithNonLocalFolder_IsBlocked_WithoutTouchingThePath(string foreignDir)
    {
        using var fx = new ImportFixture();
        fx.Scan.AddEgi(OldA, foreignDir, EgiStates.Incomplete);
        var dir = fx.CreateFirstGame();

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        var conflict = Assert.Single(game.ConflictingEntries);
        Assert.True(conflict.DirIsUntrusted);
        Assert.True(conflict.DirExists);
        Assert.False(conflict.IsReplaceable);
        Assert.Contains(game.Warnings, w => w.Contains("not a local drive path", StringComparison.Ordinal));
    }

    [Fact]
    public void LeftoverMeasure_NeverTouchesNonLocalPaths_AndStopsAtTheLimit()
    {
        using var temp = new TempDirectory();
        for (var i = 0; i < 30; i++)
        {
            File.WriteAllBytes(temp.Combine($"f{i:D2}.bin"), [1, 2]);
        }

        var limited = ImportService.MeasureFolder(temp.Path, maxEntries: 10);
        var full = ImportService.MeasureFolder(temp.Path);
        var unc = ImportService.MeasureFolder(@"\\egsli-no-such-server\share");

        Assert.True(limited.IsTruncated);
        Assert.Equal(10, limited.FileCount);
        Assert.False(full.IsTruncated);
        Assert.Equal((30, 60L), (full.FileCount, full.TotalBytes));
        Assert.True(unc.IsTruncated);
        Assert.Equal(0, unc.FileCount);
    }

    [Fact]
    public async Task NonHexManifestName_IsListedButNeverACandidate()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest(), "NotAnInstallationId");

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.UnsupportedManifest, game.Status);
        Assert.Null(game.Draft);
        var other = Assert.Single(game.OtherManifests);
        Assert.Equal(ManifestErrorKind.InvalidFileName, other.ErrorKind);

        // With a valid manifest next to it, only that one is used.
        ScanFixture.WriteManifest(dir, ScanFixture.Guid1, ScanFixture.GameManifest().Build());
        var again = Assert.Single((await fx.ScanAsync()).Games);
        Assert.Equal(GameStatus.Ready, again.Status);
        Assert.Equal(ScanFixture.Guid1, again.Draft!.InstallationId);
        Assert.Contains(again.OtherManifests, m => m.ErrorKind == ManifestErrorKind.InvalidFileName);
    }

    [Theory]
    [InlineData("ns with space", "item", "app")]
    [InlineData("ns", "item/../x", "app")]
    [InlineData("ns", "item", "\u0418\u0433\u0440\u0430")]
    [InlineData("ns", "item", "app\"quote")]
    public async Task IdentifiersWithUnsupportedFormat_AreUnidentified(string ns, string item, string app)
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var builder = ScanFixture.GameManifest(withCatalogIds: false).WithCatalogIds(ns, item, app);
        fx.CreateGame("MyGame", builder);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Unidentified, game.Status);
        Assert.Contains("unsupported format", game.Reason, StringComparison.Ordinal);
        Assert.Null(game.Draft);
    }

    [Fact]
    public async Task IdentifiersFromMancpnWithUnsupportedFormat_AreUnidentified()
    {
        using var fx = new ScanFixture();
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        File.WriteAllText(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn"), "{\"CatalogNamespace\":\"ns\",\"CatalogItemId\":\"it em\",\"AppName\":\"app\"}");

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Unidentified, game.Status);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task FolderWithoutListRight_IsReportedAsInaccessible()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows ACL test.");
        using var fx = new ScanFixture();
        fx.CreateGame("Visible", ScanFixture.GameManifest());
        var hidden = Path.Combine(fx.GamesDir, "Locked");
        Directory.CreateDirectory(Path.Combine(hidden, "Inner"));

        ScanResult result;
        using (new DenyAccess(hidden, FileSystemRights.ListDirectory))
        {
            result = await fx.ScanAsync();
        }

        Assert.Single(result.Games);
        Assert.Contains(result.InaccessiblePaths, p => p.Path == hidden);
    }

    [Fact]
    public async Task JunctionsAndHiddenSystemFolders_AreSkipped_AndReported()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        using var fx = new ScanFixture();
        var target = Path.Combine(fx.Root, "elsewhere");
        var realGame = Path.GetFullPath(fx.CreateGame(Path.Combine("..", "elsewhere", "GameBehindJunction"), ScanFixture.GameManifest()));
        var junction = Path.Combine(fx.GamesDir, "Linked");
        TestJunction.Create(junction, target);

        // A game whose .egstore is a junction.
        var egstoreGame = Path.Combine(fx.GamesDir, "EgstoreLinked");
        Directory.CreateDirectory(egstoreGame);
        TestJunction.Create(Path.Combine(egstoreGame, ".egstore"), Path.Combine(realGame, ".egstore"));

        var system = Path.Combine(fx.GamesDir, "SystemStuff");
        fx.CreateGame("SystemStuff", ScanFixture.GameManifest());
        var inner = Path.Combine(fx.GamesDir, "Hidden");
        fx.CreateGame(Path.Combine("Hidden", "Game"), ScanFixture.GameManifest());
        File.SetAttributes(inner, FileAttributes.Hidden | FileAttributes.System | FileAttributes.Directory);

        var result = await fx.ScanAsync();

        Assert.Equal(new[] { system }, result.Games.Select(g => g.Directory));
        Assert.Contains(result.SkippedFolders, s => s.Path == junction && s.Reason.Contains("Junction", StringComparison.Ordinal));
        Assert.Contains(result.SkippedFolders, s => s.Path == egstoreGame && s.Reason.Contains(".egstore", StringComparison.Ordinal));
        Assert.Contains(result.SkippedFolders, s => s.Path == inner && s.Reason.Contains("Hidden system", StringComparison.Ordinal));
        Assert.Equal(result.SkippedFolders.Count, result.SkippedFolderCount);
        File.SetAttributes(inner, FileAttributes.Directory);
    }

    [Fact]
    public async Task DepthLimit_IsReported()
    {
        using var fx = new ScanFixture();
        fx.CreateGame(Path.Combine("a", "b", "Deep"), ScanFixture.GameManifest());

        var result = await fx.ScanAsync(new ScanOptions { MaxDepth = 1 });

        Assert.Empty(result.Games);
        Assert.Contains(result.SkippedFolders, s => s.Path == Path.Combine(fx.GamesDir, "a") && s.Reason.Contains("depth limit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GamePath_IsWrittenInTheRealCase_WithLongNames()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame("Mixed Case Game");
        var lower = dir.ToLowerInvariant() + "\\";

        var game = Assert.Single((await fx.ScanAsync(lower)).Games);

        Assert.Equal(dir, game.Directory);
        Assert.Equal(dir, game.Draft!.Dir);
        Assert.Equal(Path.Combine(dir, ".egstore"), game.Draft.MetaDir);
        Assert.Equal(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".manifest"), game.Draft.ManifestPath);
        Assert.True(char.IsUpper(game.Draft.Dir[0]));
    }

    [Fact]
    public async Task GamePath_GivenAsShortName_IsWrittenWithLongNames()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame("A Rather Long Game Folder Name");
        var shortPath = ShortPath(dir);
        Assert.SkipWhen(shortPath is null || string.Equals(shortPath, dir, StringComparison.OrdinalIgnoreCase), "8.3 names are disabled on this volume.");

        var game = Assert.Single((await fx.ScanAsync(shortPath!)).Games);

        Assert.Equal(dir, game.Draft!.Dir);
    }

    private static string? ShortPath(string path)
    {
        var buffer = new StringBuilder(1024);
        var length = GetShortPathName(path, buffer, buffer.Capacity);
        return length == 0 ? null : buffer.ToString();
    }

    [DllImport("kernel32.dll", EntryPoint = "GetShortPathNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetShortPathName(string lpszLongPath, StringBuilder lpszShortPath, int cchBuffer);
}
