using System.Text;
using System.Text.Json;
using EgsLibraryImporter.Core.Eglv2;

namespace EgsLibraryImporter.Core.Tests.TestSupport;

/// <summary>
/// Synthetic data of the new launcher (eglv2) inside a test folder: <c>installations.jsonl</c> in the shape the launcher
/// writes it (a header line, then one JSON line per installation or tombstone) and <c>.item</c> files in <c>Manifests</c>.
/// </summary>
internal static class Eglv2TestData
{
    public const string WrittenAt = "2026-12-08T10:00:00.000Z";

    public static string Header(int entries = 0, int version = 1) =>
        $"{{\"version\":{version},\"writtenAt\":\"{WrittenAt}\",\"entries\":{entries}}}";

    /// <summary>A live installation line with every field the launcher writes (unknown ones included).</summary>
    public static string Line(
        string installationId,
        string dir,
        string ns = ScanFixture.Ns,
        string item = ScanFixture.Item,
        string app = ScanFixture.App,
        string? parentInstallationId = null,
        bool complete = true,
        string version = "1.2.3")
    {
        var fields = new Dictionary<string, object?>
        {
            ["installationId"] = installationId,
            ["complete"] = complete,
            ["dir"] = dir,
            ["platform"] = "Windows",
            ["namespace"] = ns,
            ["itemId"] = item,
            ["artifactId"] = app,
            ["version"] = version,
            ["tags"] = Array.Empty<string>(),
        };
        if (parentInstallationId is not null)
        {
            fields["parentInstallationId"] = parentInstallationId;
        }

        fields["sidecar"] = new { revision = 0 };
        fields["launchCommand"] = string.Empty;
        fields["launchExecutable"] = "Game.exe";
        fields["writtenAt"] = WrittenAt;
        return JsonSerializer.Serialize(fields);
    }

    public static string Tombstone(string installationId) =>
        $"{{\"installationId\":\"{installationId}\",\"deleted\":true,\"writtenAt\":\"{WrittenAt}\"}}";

    /// <summary>Header plus the lines, each ending with LF (as the launcher writes it).</summary>
    public static byte[] ListBytes(params string[] entryLines) =>
        Encoding.UTF8.GetBytes(string.Concat(new[] { Header(entryLines.Length) }.Concat(entryLines).Select(l => l + "\n")));

    public static string InstallationsPath(this ScanFixture fx) => fx.Paths.Eglv2InstallationsPath!;

    public static string ManifestsDir(this ScanFixture fx) => fx.Paths.LauncherManifestsDir!;

    /// <summary>Turns the fixture into a new-launcher machine: writes <c>installations.jsonl</c> with these entries.</summary>
    public static string UseEglv2(this ScanFixture fx, params string[] entryLines) => fx.WriteInstallations(ListBytes(entryLines));

    public static string WriteInstallations(this ScanFixture fx, byte[] bytes)
    {
        var path = fx.InstallationsPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>
    /// Moves the EOSH registry folder out of the Epic data root (inside the test folder; nothing is deleted), as the
    /// new launcher's migration does.
    /// </summary>
    public static void MoveEoshRegistryAway(this ScanFixture fx)
    {
        var eosh = fx.Paths.EoshInstalledItemsDir;
        Directory.Move(eosh, Path.Combine(fx.Root, "eosh-moved-away"));
    }

    /// <summary>Writes an <c>.item</c> waiting in the <c>Manifests</c> folder.</summary>
    public static string WriteItem(
        this ScanFixture fx,
        string installationId,
        string dir,
        string ns = ScanFixture.Ns,
        string item = ScanFixture.Item,
        string app = ScanFixture.App)
    {
        Directory.CreateDirectory(fx.ManifestsDir());
        var path = Path.Combine(fx.ManifestsDir(), installationId + ItemSerializer.FileExtension);
        File.WriteAllBytes(path, ItemSerializer.Serialize(Data(installationId, dir, ns, item, app)));
        return path;
    }

    public static ItemData Data(
        string installationId,
        string dir,
        string ns = ScanFixture.Ns,
        string item = ScanFixture.Item,
        string app = ScanFixture.App) =>
        new()
        {
            InstallationGuid = installationId,
            InstallLocation = dir,
            ManifestLocation = dir + @"\.egstore",
            CompleteManifestPath = dir + @"\.egstore\" + installationId + ".manifest",
            PendingManifestPath = dir + @"\.egstore\Pending\" + installationId + ".manifest",
            LaunchCommand = string.Empty,
            LaunchExecutable = "Game.exe",
            Version = "1.2.3",
            DisplayName = "Test Game",
            InstallSize = 300,
            CatalogNamespace = ns,
            CatalogItemId = item,
            AppName = app,
        };
}
