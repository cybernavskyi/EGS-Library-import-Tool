using System.Runtime.CompilerServices;
using System.Text.Json;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// Read-only checks against real data of the developer machine. The expectations come from the optional local file
/// <c>realdata.local.json</c> next to this source file (ignored by git; another file can be named with the
/// environment variable <c>EGSLI_REALDATA_FILE</c>, "none" disables). Without it every test is reported as skipped.
/// Format (every section optional):
/// <code>
/// {
///   "manifests": [ { "path": "...\\.egstore\\X.manifest", "version": "1.0", "launchExe": "Game.exe", "fileCount": 10,
///                    "buildSize": 123, "customFieldsEmpty": true,
///                    "catalogNamespace": "...", "catalogItemId": "...", "catalogAssetName": "..." } ],
///   "selections": [ { "dir": "...", "selectedGuid": "...", "otherManifestCount": 2, "othersHaveNoLaunchExe": true } ],
///   "incompleteGames": [ { "dir": "...", "missingCount": 437 } ],
///   "catalogItems": [ { "appId": "...", "title": "...", "namespace": "...", "id": "..." } ],
///   "registryReadsWithoutErrors": true,
///   "inaccessibleRoot": "C:\\System Volume Information"
/// }
/// </code>
/// A manifest whose version differs from the file is reported as skipped (the game was updated), not as a failure.
/// </summary>
public sealed class RealDataTests
{
    private const string EnvironmentVariable = "EGSLI_REALDATA_FILE";

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private sealed record ManifestExpectation(
        string Path,
        string Version,
        string LaunchExe,
        int FileCount,
        long BuildSize,
        bool? CustomFieldsEmpty,
        string? CatalogNamespace,
        string? CatalogItemId,
        string? CatalogAssetName);

    private sealed record SelectionExpectation(string Dir, string SelectedGuid, int OtherManifestCount, bool OthersHaveNoLaunchExe);

    private sealed record IncompleteExpectation(string Dir, int MissingCount);

    private sealed record CatalogExpectation(string AppId, string Title, string Namespace, string Id);

    private sealed record Expectations
    {
        public List<ManifestExpectation> Manifests { get; init; } = [];

        public List<SelectionExpectation> Selections { get; init; } = [];

        public List<IncompleteExpectation> IncompleteGames { get; init; } = [];

        public List<CatalogExpectation> CatalogItems { get; init; } = [];

        public bool RegistryReadsWithoutErrors { get; init; }

        public string? InaccessibleRoot { get; init; }
    }

    private static string SourceFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    private static Expectations Load()
    {
        var file = Environment.GetEnvironmentVariable(EnvironmentVariable);
        Assert.SkipWhen(string.Equals(file, "none", StringComparison.OrdinalIgnoreCase), $"Real-data tests disabled by {EnvironmentVariable}=none.");
        file = string.IsNullOrWhiteSpace(file) ? Path.Combine(SourceFolder(), "realdata.local.json") : file;
        Assert.SkipUnless(File.Exists(file), $"Local real-data file not present: {file}");
        return JsonSerializer.Deserialize<Expectations>(File.ReadAllText(file), Options) ?? new Expectations();
    }

    [Fact]
    public void Manifests_MatchTheLocalExpectations()
    {
        var expected = Load();
        Assert.SkipWhen(expected.Manifests.Count == 0, "No manifest expectations in the local file.");
        var changed = new List<string>();
        var checkedCount = 0;
        foreach (var m in expected.Manifests)
        {
            if (!File.Exists(m.Path))
            {
                changed.Add($"missing: {m.Path}");
                continue;
            }

            var manifest = ManifestReader.ReadFile(m.Path);
            if (manifest.BuildVersion != m.Version)
            {
                changed.Add($"{m.Path} now has version '{manifest.BuildVersion}' (expected '{m.Version}')");
                continue;
            }

            Assert.Equal(m.LaunchExe, manifest.LaunchExe);
            Assert.Equal(m.FileCount, manifest.Files.Count);
            Assert.Equal(m.BuildSize, manifest.BuildSize);
            if (m.CustomFieldsEmpty == true)
            {
                Assert.Empty(manifest.CustomFields);
            }

            if (m.CatalogNamespace is not null)
            {
                Assert.Equal(m.CatalogNamespace, manifest.CatalogNamespace);
                Assert.Equal(m.CatalogItemId, manifest.CatalogItemId);
                Assert.Equal(m.CatalogAssetName, manifest.CatalogAssetName);
            }

            checkedCount++;
        }

        Assert.SkipWhen(checkedCount == 0, "Real data changed: " + string.Join("; ", changed));
    }

    /// <summary>
    /// The <c>.item</c> for the new launcher carries the manifest's build size as <c>InstallSize</c> (what the launcher
    /// itself wrote for these games). The game folders are only read; the Epic data root is a temp folder holding only an
    /// empty data folder of the new launcher, so the real launcher state is not involved.
    /// </summary>
    [Fact]
    public async Task Manifests_ItemInstallSizeIsTheBuildSize()
    {
        var expected = Load();
        Assert.SkipWhen(expected.Manifests.Count == 0, "No manifest expectations in the local file.");
        using var temp = new TestSupport.TempDirectory();
        var paths = EpicPaths.FromEpicDataRoot(temp.Path);

        // An empty new launcher's data folder in the temp root: without any launcher data every game is
        // "launcher not found" and has no draft to check.
        Directory.CreateDirectory(paths.Eglv2DataDir!);
        Assert.Equal(LauncherKind.Eglv2, paths.DetectLauncher());
        var changed = new List<string>();
        var checkedCount = 0;
        foreach (var m in expected.Manifests)
        {
            var gameDir = Path.GetDirectoryName(Path.GetDirectoryName(m.Path)!)!;
            if (!File.Exists(m.Path))
            {
                changed.Add($"missing: {m.Path}");
                continue;
            }

            var scan = await new LibraryScanner(paths, new ScanOptions { MaxDepth = 0 })
                .ScanAsync([gameDir], null, TestContext.Current.CancellationToken);
            var game = scan.Games.SingleOrDefault();
            if (game?.Draft is not { } draft
                || !string.Equals(game.SelectedManifest?.FilePath, m.Path, StringComparison.OrdinalIgnoreCase)
                || game.SelectedManifest?.BuildVersion != m.Version)
            {
                changed.Add($"{gameDir}: not ready with this manifest now ({game?.Status})");
                continue;
            }

            var item = Eglv2.ItemData.FromDraft(draft, game.Title);
            Assert.Equal(m.BuildSize, item.InstallSize);
            Assert.Contains(
                $"\"InstallSize\": {m.BuildSize.ToString(System.Globalization.CultureInfo.InvariantCulture)},",
                System.Text.Encoding.ASCII.GetString(Eglv2.ItemSerializer.Serialize(item)),
                StringComparison.Ordinal);
            checkedCount++;
        }

        Assert.SkipWhen(checkedCount == 0, "Real data changed: " + string.Join("; ", changed));
    }

    [Fact]
    public async Task Selections_MatchTheLocalExpectations()
    {
        var expected = Load();
        Assert.SkipWhen(expected.Selections.Count == 0, "No selection expectations in the local file.");
        foreach (var s in expected.Selections)
        {
            var result = await new LibraryScanner(EpicPaths.CreateDefault())
                .ScanAsync([s.Dir], null, TestContext.Current.CancellationToken);
            var game = Assert.Single(result.Games);
            Assert.Equal(s.SelectedGuid, game.SelectedManifest?.InstallationGuid);
            Assert.Equal(s.OtherManifestCount, game.OtherManifests.Count);
            if (s.OthersHaveNoLaunchExe)
            {
                Assert.All(game.OtherManifests, m => Assert.Equal(string.Empty, m.LaunchExe));
            }
        }
    }

    [Fact]
    public async Task IncompleteGames_AreIncompleteFiles()
    {
        var expected = Load();
        Assert.SkipWhen(expected.IncompleteGames.Count == 0, "No incomplete-game expectations in the local file.");
        foreach (var g in expected.IncompleteGames)
        {
            var result = await new LibraryScanner(EpicPaths.CreateDefault())
                .ScanAsync([g.Dir], null, TestContext.Current.CancellationToken);
            var game = Assert.Single(result.Games);
            Assert.Equal(GameStatus.IncompleteFiles, game.Status);
            Assert.Equal(g.MissingCount, game.Files!.MissingCount);
        }
    }

    [Fact]
    public void Catalog_HasTheExpectedItems()
    {
        var expected = Load();
        Assert.SkipWhen(expected.CatalogItems.Count == 0, "No catalog expectations in the local file.");
        var paths = EpicPaths.CreateDefault();
        Assert.SkipUnless(File.Exists(paths.CatalogCachePath), "Catalog cache not present.");

        var catalog = CatalogReader.Load(paths.CatalogCachePath);

        Assert.True(catalog.IsAvailable, catalog.Error);
        foreach (var c in expected.CatalogItems)
        {
            var item = catalog.FindByAppId(c.AppId);
            Assert.NotNull(item);
            Assert.Equal(c.Title, item.Title);
            Assert.Equal(c.Namespace, item.Namespace);
            Assert.Equal(c.Id, item.Id);
        }
    }

    [Fact]
    public void EoshRegistry_ReadsWithoutErrors()
    {
        var expected = Load();
        Assert.SkipUnless(expected.RegistryReadsWithoutErrors, "Not requested by the local file.");
        var paths = EpicPaths.CreateDefault();
        Assert.SkipUnless(Directory.Exists(paths.EoshInstalledItemsDir), "EOSH registry not present.");

        var snapshot = EoshRegistryReader.Read(paths.EoshInstalledItemsDir, TestContext.Current.CancellationToken);

        Assert.True(snapshot.DirectoryExists);
        Assert.Null(snapshot.DirectoryError);
        Assert.Null(snapshot.RevisionError);
        Assert.NotNull(snapshot.Revision);
        Assert.All(snapshot.Entries, e => Assert.True(e.IsValid, $"{Path.GetFileName(e.FilePath)}: {e.ErrorKind} {e.Error}"));
    }

    [Fact]
    public async Task InaccessibleRoot_IsReportedNotThrown()
    {
        var expected = Load();
        Assert.SkipWhen(expected.InaccessibleRoot is null, "Not requested by the local file.");
        var root = expected.InaccessibleRoot!;
        Assert.SkipUnless(Directory.Exists(root), $"Not present: {root}");

        var result = await new LibraryScanner(EpicPaths.CreateDefault())
            .ScanAsync([root], null, TestContext.Current.CancellationToken);

        Assert.Empty(result.Games);
        Assert.Contains(result.InaccessiblePaths, p => string.Equals(p.Path, root, StringComparison.OrdinalIgnoreCase));
    }
}
