using System.Text;
using System.Text.Json;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Core.Tests.TestSupport;

internal sealed record TestCatalogItem(string AppId, string Title, string Namespace, string Id)
{
    /// <summary>
    /// <c>mainGameItem</c> of an add-on (DLC); null writes empty strings, as the launcher does for other items.
    /// </summary>
    public (string Namespace, string Id)? MainGame { get; init; }
}

/// <summary>Synthetic games folder plus a synthetic Epic data root (registry + catalog) in a temp folder.</summary>
internal sealed class ScanFixture : IDisposable
{
    public const string Ns = "ns-game";
    public const string Item = "item-game";
    public const string App = "app-game";
    public const string Title = "Test Game";
    public const string Guid1 = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1";
    public const string Guid2 = "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB2";
    public const string Guid3 = "CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC3";
    public const long RevisionTimestamp = 639218635115329952;
    public const long RevisionNumber = 9;

    private readonly TempDirectory _temp = new();

    public ScanFixture()
    {
        GamesDir = _temp.Combine("games");
        EpicRoot = _temp.Combine("epic");
        Paths = EpicPaths.FromEpicDataRoot(EpicRoot);
        Directory.CreateDirectory(GamesDir);
        Directory.CreateDirectory(Paths.EoshInstalledItemsDir);
        Directory.CreateDirectory(Path.GetDirectoryName(Paths.CatalogCachePath)!);
        File.WriteAllText(
            Paths.EoshRevisionFilePath,
            $"{{\"timestamp\":{RevisionTimestamp},\"number\":{RevisionNumber}}}");
    }

    public static TestCatalogItem DefaultCatalogItem { get; } = new(App, Title, Ns, Item);

    public string Root => _temp.Path;

    public string GamesDir { get; }

    public string EpicRoot { get; }

    public EpicPaths Paths { get; }

    public static ManifestBuilder GameManifest(bool withCatalogIds = true)
    {
        var builder = new ManifestBuilder
        {
            AppName = "MetaName",
            BuildVersion = "1.2.3",
            LaunchExe = "Game.exe",
            LaunchCommand = "-dx12",
        };
        builder.AddFile("Game.exe", 100);
        builder.AddFile("Data/pak0.pak", 200, 50);
        if (withCatalogIds)
        {
            builder.WithCatalogIds(Ns, Item, App);
        }

        return builder;
    }

    public string CreateGame(string relativeDir, ManifestBuilder builder, string guid = Guid1, bool writeFiles = true)
    {
        var dir = relativeDir.Length == 0 ? GamesDir : Path.Combine(GamesDir, relativeDir);
        WriteManifest(dir, guid, builder.Build());
        if (writeFiles)
        {
            foreach (var file in builder.Files)
            {
                if (file.Content is { } content)
                {
                    var path = Path.Combine(dir, file.Path.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllBytes(path, content);
                }
                else
                {
                    WriteGameFile(dir, file.Path, file.Size);
                }
            }
        }

        return dir;
    }

    public static string WriteManifest(string gameDir, string guid, byte[] content)
    {
        var egstore = Path.Combine(gameDir, ".egstore");
        Directory.CreateDirectory(egstore);
        var path = Path.Combine(egstore, guid + ".manifest");
        File.WriteAllBytes(path, content);
        return path;
    }

    public static void WriteGameFile(string gameDir, string relativePath, long size)
    {
        var path = Path.Combine(gameDir, relativePath.Replace('/', '\\'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        stream.SetLength(size);
    }

    public static void WriteMancpn(string gameDir, string guid, string ns, string item, string app) =>
        File.WriteAllBytes(
            Path.Combine(gameDir, ".egstore", guid + ".mancpn"),
            MancpnSerializer.Serialize(ns, item, app));

    public string AddEgi(
        string installationId,
        string dir,
        string state = EgiStates.Installed,
        string ns = Ns,
        string item = Item,
        string app = App)
    {
        var record = new EgiRecord
        {
            InstallationId = installationId,
            State = state,
            Revision = new EoshRevision(RevisionTimestamp, 3).ToRevisionString(),
            Dir = dir,
            MetaDir = dir + @"\.egstore",
            Platform = "Windows",
            SandboxId = ns,
            ItemId = item,
            ArtifactId = app,
        };
        var path = Path.Combine(Paths.EoshInstalledItemsDir, installationId + ".egi");
        File.WriteAllBytes(path, EgiSerializer.Serialize(record));
        return path;
    }

    public void WriteCatalog(params TestCatalogItem[] items)
    {
        var json = JsonSerializer.Serialize(items.Select(i => new
        {
            title = i.Title,
            id = i.Id,
            @namespace = i.Namespace,
            categories = new[] { new { path = "games" } },
            releaseInfo = new[] { new { id = "release", appId = i.AppId } },
            mainGameItem = new { id = i.MainGame?.Id ?? string.Empty, @namespace = i.MainGame?.Namespace ?? string.Empty },
        }));
        File.WriteAllText(Paths.CatalogCachePath, Convert.ToBase64String(Encoding.UTF8.GetBytes(json)));
    }

    public Task<ScanResult> ScanAsync(params string[] roots) => ScanAsync(new ScanOptions(), roots);

    public Task<ScanResult> ScanAsync(ScanOptions options, params string[] roots) =>
        new LibraryScanner(Paths, options).ScanAsync(
            roots.Length == 0 ? [GamesDir] : roots,
            null,
            TestContext.Current.CancellationToken);

    public void Dispose() => _temp.Dispose();
}

/// <summary>IProgress that runs the callback synchronously on the reporting thread.</summary>
internal sealed class SyncProgress<T>(Action<T> callback) : IProgress<T>
{
    public void Report(T value) => callback(value);
}
