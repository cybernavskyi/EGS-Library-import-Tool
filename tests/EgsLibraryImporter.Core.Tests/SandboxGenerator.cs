using System.Text;
using System.Text.Json;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// Not a test: writes a synthetic sandbox (Epic data root + two game folders) for a manual CLI run.
/// Runs only when <c>EGSLI_SANDBOX_DIR</c> names a folder that does not exist yet under the temp folder;
/// otherwise it is reported as skipped. Nothing outside that folder is written.
/// </summary>
public sealed class SandboxGenerator
{
    [Fact]
    public void GenerateSandbox()
    {
        var target = Environment.GetEnvironmentVariable("EGSLI_SANDBOX_DIR");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(target), "Manual helper: set EGSLI_SANDBOX_DIR to generate a CLI sandbox.");
        var root = Path.GetFullPath(target!);
        var tempBase = Path.GetFullPath(Path.GetTempPath());
        Assert.True(root.StartsWith(tempBase, StringComparison.OrdinalIgnoreCase), $"The sandbox must be under {tempBase}.");
        Assert.False(Directory.Exists(root) || File.Exists(root), "The sandbox folder must not exist yet.");

        var paths = EpicPaths.FromEpicDataRoot(Path.Combine(root, "epic"));
        Directory.CreateDirectory(paths.EoshInstalledItemsDir);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.CatalogCachePath)!);
        File.WriteAllBytes(paths.EoshRevisionFilePath, new EoshRevision(ScanFixture.RevisionTimestamp, 9).ToRevisionFileBytes());

        var catalog = new[]
        {
            new { title = "Sandbox Game One", id = "item-one", @namespace = "ns-one", categories = new[] { new { path = "games" } }, releaseInfo = new[] { new { id = "r1", appId = "app-one" } } },
            new { title = "Sandbox Game Two", id = "item-two", @namespace = "ns-two", categories = new[] { new { path = "games" } }, releaseInfo = new[] { new { id = "r2", appId = "app-two" } } },
        };
        File.WriteAllText(paths.CatalogCachePath, Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(catalog))));

        CreateGame(Path.Combine(root, "Games", "GameOne"), "11111111111111111111111111111111", "ns-one", "item-one", "app-one");
        CreateGame(Path.Combine(root, "Games", "GameTwo"), "22222222222222222222222222222222", "ns-two", "item-two", "app-two");

        // An unrelated registered game whose entry has manifestUris (must never show up in any output or journal).
        var foreignDir = Path.Combine(root, "Games", "Foreign");
        Directory.CreateDirectory(foreignDir);
        var foreign = EgiSerializer.Serialize(Record("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF0", foreignDir, EgiStates.Installed, "ns-foreign", "item-foreign", "app-foreign"));
        var foreignJson = Encoding.UTF8.GetString(foreign).Replace(
            "\"tags\":[]",
            "\"manifestUris\":[{\"uri\":\"https://download.example/m?token=SandboxSecret-123\"}],\"tags\":[]",
            StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(paths.EoshInstalledItemsDir, "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF0.egi"), foreignJson);

        // Game two is registered as Incomplete in an old folder with partial files: a replaceable conflict.
        var oldDir = Path.Combine(root, "OldLibrary", "GameTwo");
        Directory.CreateDirectory(Path.Combine(oldDir, ".egstore"));
        File.WriteAllBytes(Path.Combine(oldDir, "partial.bin"), new byte[64]);
        File.WriteAllBytes(Path.Combine(oldDir, ".egstore", "0123456789ABCDEF0123456789ABCDEF.mancpn"), MancpnSerializer.Serialize("ns-two", "item-two", "app-two"));
        File.WriteAllBytes(
            Path.Combine(paths.EoshInstalledItemsDir, "0123456789ABCDEF0123456789ABCDEF.egi"),
            EgiSerializer.Serialize(Record("0123456789ABCDEF0123456789ABCDEF", oldDir, EgiStates.Incomplete, "ns-two", "item-two", "app-two")));
    }

    /// <summary>
    /// Not a test: runs the CLI in-process on a sandbox made by <see cref="GenerateSandbox"/> with the real Recycle Bin,
    /// real clock and the real launcher implementation whose process names are replaced by names that never run
    /// (the real Epic Games Launcher on this machine must not block or be touched). Runs only when
    /// <c>EGSLI_SANDBOX_RUN_DIR</c> names such a sandbox under the temp folder. The log goes to <c>cli-run.log</c> in it.
    /// </summary>
    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task RunCliOnSandbox()
    {
        var target = Environment.GetEnvironmentVariable("EGSLI_SANDBOX_RUN_DIR");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(target), "Manual helper: set EGSLI_SANDBOX_RUN_DIR to run the CLI on a sandbox.");
        var root = Path.GetFullPath(target!);
        Assert.True(root.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase), "The sandbox must be under the temp folder.");
        Assert.True(Directory.Exists(Path.Combine(root, "epic")), "Not a sandbox.");

        var environment = new Cli.CliEnvironment(new Importing.ImportServices
        {
            Launcher = new Importing.EpicLauncher("egsli-absent-launcher", "egsli-absent-helper"),
            RecycleBin = new Importing.WindowsRecycleBin(),
            Time = TimeProvider.System,
        });
        string[] common = ["--epic-data", Path.Combine(root, "epic"), "--backup-dir", Path.Combine(root, "backups")];
        var games = new[] { Path.Combine(root, "Games", "GameOne"), Path.Combine(root, "Games", "GameTwo") };
        var log = new StringBuilder();

        async Task<int> Run(params string[] args)
        {
            using var output = new StringWriter();
            var code = await Cli.CliApp.RunAsync(args, output, output, environment, TestContext.Current.CancellationToken);
            log.Append("### egsli ").AppendJoin(' ', args).AppendLine();
            log.Append(output).Append("exit=").Append(code).AppendLine().AppendLine();
            return code;
        }

        try
        {
            Assert.Equal(0, await Run(["import", .. games, .. common]));
            Assert.Equal(0, await Run(["import", .. games, "--yes", .. common]));
            Assert.Equal(0, await Run(["backups", .. common]));
            var id = Directory.EnumerateDirectories(Path.Combine(root, "backups")).Select(Path.GetFileName).Single()!;
            Assert.Equal(0, await Run(["rollback", id, .. common]));
            Assert.Equal(0, await Run(["rollback", id, "--yes", .. common]));
            Assert.Equal(0, await Run(["backups", .. common]));
            await Run(["cleanup", id, .. common]);
        }
        finally
        {
            File.WriteAllText(Path.Combine(root, "cli-run.log"), log.ToString());
        }
    }

    /// <summary>
    /// Not a test: on a fresh sandbox made by <see cref="GenerateSandbox"/> (named by <c>EGSLI_SANDBOX_CRASH_DIR</c>),
    /// imports both games and stops the process-level run right after the entry of the second game is renamed (as a
    /// reboot would), zeroes that entry like an unflushed write, then runs the CLI: backups, scan, recover (plan),
    /// recover --yes, backups, import --yes, rollback --yes. Real Recycle Bin; the log goes to <c>cli-recover.log</c>.
    /// </summary>
    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task RunCrashAndRecoverOnSandbox()
    {
        var target = Environment.GetEnvironmentVariable("EGSLI_SANDBOX_CRASH_DIR");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(target), "Manual helper: set EGSLI_SANDBOX_CRASH_DIR to run a crash and recovery on a sandbox.");
        var root = Path.GetFullPath(target!);
        Assert.True(root.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase), "The sandbox must be under the temp folder.");
        Assert.True(Directory.Exists(Path.Combine(root, "epic")), "Not a sandbox.");
        Assert.False(Directory.Exists(Path.Combine(root, "backups")), "The sandbox was used already.");

        var services = new Importing.ImportServices
        {
            Launcher = new Importing.EpicLauncher("egsli-absent-launcher", "egsli-absent-helper"),
            RecycleBin = new Importing.WindowsRecycleBin(),
            Time = TimeProvider.System,
        };
        var environment = new Cli.CliEnvironment(services);
        string[] common = ["--epic-data", Path.Combine(root, "epic"), "--backup-dir", Path.Combine(root, "backups")];
        var games = new[] { Path.Combine(root, "Games", "GameOne"), Path.Combine(root, "Games", "GameTwo") };
        var log = new StringBuilder();

        async Task<int> Run(params string[] args)
        {
            using var output = new StringWriter();
            var code = await Cli.CliApp.RunAsync(args, output, output, environment, TestContext.Current.CancellationToken);
            log.Append("### egsli ").AppendJoin(' ', args).AppendLine();
            log.Append(output).Append("exit=").Append(code).AppendLine().AppendLine();
            return code;
        }

        try
        {
            var paths = EpicPaths.FromEpicDataRoot(Path.Combine(root, "epic"));
            var scan = await new Scanning.LibraryScanner(paths, new Scanning.ScanOptions { MaxDepth = 0 }).ScanAsync(games, null, TestContext.Current.CancellationToken);
            var plan = Importing.ImportPlanner.Plan(scan.Games, scan.Registry!);
            var service = new Importing.ImportService(new Importing.ImportSettings { Paths = paths, BackupRoot = Path.Combine(root, "backups") }, services);
            var crashedEntry = Path.Combine(paths.EoshInstalledItemsDir, "22222222222222222222222222222222.egi");
            service.FaultInjectionAfter = (step, path) =>
            {
                if (step == Importing.ImportStep.RenameEgi && string.Equals(path, crashedEntry, StringComparison.OrdinalIgnoreCase))
                {
                    throw new TestSupport.SimulatedCrashException();
                }
            };
            Assert.Throws<TestSupport.SimulatedCrashException>(() => service.Import(plan));
            File.WriteAllBytes(crashedEntry, new byte[new FileInfo(crashedEntry).Length]);
            log.AppendLine("### simulated reboot: import stopped after renaming the entry of GameTwo; the entry was zeroed").AppendLine();

            Assert.Equal(0, await Run(["backups", .. common]));
            Assert.Equal(0, await Run(["scan", Path.Combine(root, "Games"), .. common]));
            Assert.Equal(4, await Run(["import", .. games, "--yes", .. common]));
            var id = Directory.EnumerateDirectories(Path.Combine(root, "backups")).Select(Path.GetFileName).Single()!;
            Assert.Equal(0, await Run(["recover", id, .. common]));
            Assert.Equal(0, await Run(["recover", id, "--yes", .. common]));
            Assert.Equal(0, await Run(["backups", .. common]));
            Assert.Equal(0, await Run(["scan", Path.Combine(root, "Games"), .. common]));
            Assert.Equal(0, await Run(["import", games[1], "--yes", .. common]));
            var second = Directory.EnumerateDirectories(Path.Combine(root, "backups")).Select(Path.GetFileName).Where(n => n != id).Single()!;
            Assert.Equal(0, await Run(["rollback", second, "--yes", .. common]));
            Assert.Equal(0, await Run(["rollback", id, "--yes", .. common]));
            Assert.Equal(0, await Run(["backups", .. common]));
        }
        finally
        {
            File.WriteAllText(Path.Combine(root, "cli-recover.log"), log.ToString());
        }
    }

    private static void CreateGame(string dir, string guid, string ns, string item, string app)
    {
        var builder = new ManifestBuilder { AppName = app, BuildVersion = "1.0", LaunchExe = "Game.exe" }.WithCatalogIds(ns, item, app);
        builder.AddFileWithContent("Game.exe", Encoding.ASCII.GetBytes("MZ sandbox " + app));
        builder.AddFileWithContent("Data/data.pak", Encoding.ASCII.GetBytes(new string('d', 2048)));
        ScanFixture.WriteManifest(dir, guid, builder.Build());
        foreach (var file in builder.Files)
        {
            var path = Path.Combine(dir, file.Path.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, file.Content!);
        }
    }

    private static EgiRecord Record(string id, string dir, string state, string ns, string item, string app) => new()
    {
        InstallationId = id,
        State = state,
        Revision = new EoshRevision(ScanFixture.RevisionTimestamp, 3).ToRevisionString(),
        Dir = dir,
        MetaDir = dir + @"\.egstore",
        Platform = "Windows",
        SandboxId = ns,
        ItemId = item,
        ArtifactId = app,
    };
}
