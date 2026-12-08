using EgsLibraryImporter.Cli;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>The CLI on a synthetic sandbox, with the launcher and Recycle Bin fakes.</summary>
public sealed class CliEndToEndTests
{
    [Fact]
    public async Task Import_Backups_Rollback_OnSandbox()
    {
        using var fx = new ImportFixture();
        fx.AddForeignEntryWithManifestUris();
        var dir = fx.CreateFirstGame();
        var before = fx.RegistryFiles();
        var environment = new CliEnvironment(fx.Services);
        string[] common = ["--epic-data", fx.Scan.EpicRoot, "--backup-dir", fx.BackupRoot];
        var outputs = new List<string>();
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn");

        // Dry run: plan only.
        var dry = await RunAsync(environment, outputs, ["import", dir, .. common]);
        Assert.Equal(0, dry.Code);
        Assert.Contains("Dry run: nothing was written", dry.Output, StringComparison.Ordinal);
        Assert.Contains("\"installationId\":\"" + ScanFixture.Guid1 + "\"", dry.Output, StringComparison.Ordinal);
        Assert.Contains("number 9 -> 10", dry.Output, StringComparison.Ordinal);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.False(Directory.Exists(fx.BackupRoot));
        Assert.False(File.Exists(mancpn));

        // Import.
        var import = await RunAsync(environment, outputs, ["import", dir, "--yes", .. common]);
        Assert.Equal(0, import.Code);
        Assert.Contains("Import result: Completed", import.Output, StringComparison.Ordinal);
        Assert.Contains("Backup: 20261002-120000", import.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi")));
        Assert.True(File.Exists(mancpn));
        Assert.Equal(10, fx.ReadRevision().Number);

        // Backups.
        var backups = await RunAsync(environment, outputs, ["backups", .. common]);
        Assert.Equal(0, backups.Code);
        Assert.Contains("20261002-120000", backups.Output, StringComparison.Ordinal);
        Assert.Contains("1 imported of 1", backups.Output, StringComparison.Ordinal);

        // Rollback dry run, then for real.
        var afterImport = fx.RegistryFiles();
        var rollbackPlan = await RunAsync(environment, outputs, ["rollback", "20261002-120000", .. common]);
        Assert.Equal(0, rollbackPlan.Code);
        Assert.Contains("Planned", rollbackPlan.Output, StringComparison.Ordinal);
        ImportFixture.AssertSameFiles(afterImport, fx.RegistryFiles());

        var rollback = await RunAsync(environment, outputs, ["rollback", "20261002-120000", "--yes", .. common]);
        Assert.Equal(0, rollback.Code);
        Assert.Contains("Rollback result: Completed", rollback.Output, StringComparison.Ordinal);
        Assert.Equal(before.Keys, fx.RegistryFiles().Keys);
        foreach (var name in before.Keys.Where(n => n != "Revision.json"))
        {
            Assert.Equal(before[name], fx.RegistryFiles()[name]);
        }

        Assert.Equal(11, fx.ReadRevision().Number);
        Assert.False(File.Exists(mancpn));

        // No output ever shows manifestUris or their tokens.
        var all = string.Join("\n", outputs);
        Assert.DoesNotContain("token", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("manifestUris", all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NewLauncher_Scan_Import_Backups_Rollback_OnSandbox()
    {
        using var fx = new ImportFixture();
        fx.Scan.MoveEoshRegistryAway();
        var list = fx.Scan.UseEglv2();
        var listBytes = File.ReadAllBytes(list);
        var dir = fx.CreateFirstGame();
        var environment = new CliEnvironment(fx.Services);
        string[] common = ["--epic-data", fx.Scan.EpicRoot, "--backup-dir", fx.BackupRoot];
        var outputs = new List<string>();
        var item = Path.Combine(fx.Scan.ManifestsDir(), ScanFixture.Guid1 + ".item");

        var scan = await RunAsync(environment, outputs, ["scan", dir, "--show-egi", .. common]);
        Assert.Equal(0, scan.Code);
        Assert.Contains("Launcher: new Epic Games Launcher", scan.Output, StringComparison.Ordinal);
        Assert.Contains("Registry: " + list, scan.Output, StringComparison.Ordinal);
        Assert.Contains(".item preview", scan.Output, StringComparison.Ordinal);
        Assert.Contains("\"InstallationGuid\": \"" + ScanFixture.Guid1 + "\"", scan.Output, StringComparison.Ordinal);

        var status = await RunAsync(environment, outputs, ["launcher", "status", "--epic-data", fx.Scan.EpicRoot]);
        Assert.Equal(0, status.Code);
        Assert.Contains("Launcher: new Epic Games Launcher", status.Output, StringComparison.Ordinal);

        var dry = await RunAsync(environment, outputs, ["import", dir, .. common]);
        Assert.Equal(0, dry.Code);
        Assert.Contains("Launcher: new Epic Games Launcher", dry.Output, StringComparison.Ordinal);
        Assert.Contains("Dry run: nothing was written", dry.Output, StringComparison.Ordinal);
        Assert.Contains(item, dry.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(fx.Scan.ManifestsDir()));

        var import = await RunAsync(environment, outputs, ["import", dir, "--yes", .. common]);
        Assert.Equal(0, import.Code);
        Assert.Contains("Import result: Completed", import.Output, StringComparison.Ordinal);
        Assert.Contains(TextReport.Eglv2StartHint, import.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(item));
        Assert.Equal(listBytes, File.ReadAllBytes(list));

        var rescan = await RunAsync(environment, outputs, ["scan", dir, .. common]);
        Assert.Contains("PendingLauncherImport", rescan.Output, StringComparison.Ordinal);

        var backups = await RunAsync(environment, outputs, ["backups", .. common]);
        Assert.Equal(0, backups.Code);
        Assert.Contains("1 imported of 1", backups.Output, StringComparison.Ordinal);
        Assert.Contains("new launcher (.item files)", backups.Output, StringComparison.Ordinal);

        var rollbackPlan = await RunAsync(environment, outputs, ["rollback", "20261002-120000", .. common]);
        Assert.Equal(0, rollbackPlan.Code);
        Assert.Contains("Planned", rollbackPlan.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(item));

        var rollback = await RunAsync(environment, outputs, ["rollback", "20261002-120000", "--yes", .. common]);
        Assert.Equal(0, rollback.Code);
        Assert.Contains("Rollback result: Completed", rollback.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(item));
        Assert.Equal(listBytes, File.ReadAllBytes(list));
    }

    [Fact]
    public async Task NewLauncher_RollbackAfterTheLauncherTookTheGame_IsRefused_ExitCode4()
    {
        using var fx = new ImportFixture();
        fx.Scan.MoveEoshRegistryAway();
        fx.Scan.UseEglv2();
        var dir = fx.CreateFirstGame();
        var environment = new CliEnvironment(fx.Services);
        string[] common = ["--epic-data", fx.Scan.EpicRoot, "--backup-dir", fx.BackupRoot];
        Assert.Equal(0, (await RunAsync(environment, [], ["import", dir, "--yes", .. common])).Code);
        Eglv2ImportTests.LauncherTakes(fx, ScanFixture.Guid1, dir);

        var rollback = await RunAsync(environment, [], ["rollback", "20261002-120000", "--yes", .. common]);

        Assert.Equal(4, rollback.Code);
        Assert.Contains("Refused (AlreadyInLauncher)", rollback.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn")));
    }

    [Fact]
    public async Task NewLauncher_RollbackWhenTheLauncherTookOneOfTwoGames_UndoesTheOther_AndNamesTheTakenOne()
    {
        using var fx = new ImportFixture();
        fx.Scan.MoveEoshRegistryAway();
        fx.Scan.UseEglv2();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var environment = new CliEnvironment(fx.Services);
        string[] common = ["--epic-data", fx.Scan.EpicRoot, "--backup-dir", fx.BackupRoot];
        Assert.Equal(0, (await RunAsync(environment, [], ["import", first, second, "--yes", .. common])).Code);
        Eglv2ImportTests.LauncherTakes(fx, ScanFixture.Guid2, second, "ns-two", "item-two", "app-two");

        var rollback = await RunAsync(environment, [], ["rollback", "20261002-120000", "--yes", .. common]);

        Assert.Equal(0, rollback.Code);
        Assert.Contains("Rollback result: Completed", rollback.Output, StringComparison.Ordinal);
        Assert.Contains("Already in the launcher, not undone (removing a game in the launcher would also delete its files): Second Game", rollback.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(fx.Scan.ManifestsDir(), ScanFixture.Guid1 + ".item")));
        Assert.True(File.Exists(Path.Combine(second, ".egstore", ScanFixture.Guid2 + ".mancpn")));
    }

    [Fact]
    public async Task NoLauncherFound_ImportIsRefused_AndSaysSo()
    {
        using var fx = new ImportFixture();
        fx.Scan.MoveEoshRegistryAway();
        var dir = fx.CreateFirstGame();

        var result = await RunAsync(new CliEnvironment(fx.Services), [], ["import", dir, "--yes", "--epic-data", fx.Scan.EpicRoot, "--backup-dir", fx.BackupRoot]);

        Assert.NotEqual(0, result.Code);
        Assert.Contains("Launcher: not found", result.Output, StringComparison.Ordinal);
        Assert.Contains("No launcher data was found", result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(fx.BackupRoot));
        Assert.False(Directory.Exists(fx.Scan.ManifestsDir()));
    }

    [Fact]
    public async Task Import_WithLauncherRunning_IsRefused_ExitCode4()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var before = fx.RegistryFiles();
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 99));

        var result = await RunAsync(new CliEnvironment(fx.Services), [], ["import", dir, "--yes", "--epic-data", fx.Scan.EpicRoot, "--backup-dir", fx.BackupRoot]);

        Assert.Equal(4, result.Code);
        Assert.Contains("Refused (LauncherRunning)", result.Output, StringComparison.Ordinal);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.False(Directory.Exists(fx.BackupRoot));
    }

    [Fact]
    public async Task LauncherStatus_ListsProcesses()
    {
        using var fx = new ImportFixture();
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicOnlineServicesUserHelper", 77));

        var result = await RunAsync(new CliEnvironment(fx.Services), [], ["launcher", "status"]);

        Assert.Equal(0, result.Code);
        Assert.Contains("EpicOnlineServicesUserHelper (pid 77)", result.Output, StringComparison.Ordinal);
        Assert.Equal(0, fx.Launcher.CloseCalls);
    }

    [Fact]
    public async Task Verify_ReportsMatchAndMismatch()
    {
        using var fx = new ImportFixture();
        var builder = new ManifestBuilder { LaunchExe = "Game.exe" }.WithCatalogIds(ScanFixture.Ns, ScanFixture.Item, ScanFixture.App);
        builder.AddFileWithContent("Game.exe", "MZ verify"u8.ToArray());
        builder.AddFileWithContent("Data/a.pak", new byte[4096]);
        var dir = fx.Scan.CreateGame("Verified", builder);
        string[] args = ["verify", dir, "--epic-data", fx.Scan.EpicRoot];

        var ok = await RunAsync(new CliEnvironment(fx.Services), [], args);
        var pak = Path.Combine(dir, "Data", "a.pak");
        var bytes = File.ReadAllBytes(pak);
        bytes[100] = 1;
        File.WriteAllBytes(pak, bytes);
        var bad = await RunAsync(new CliEnvironment(fx.Services), [], args);

        Assert.Equal(0, ok.Code);
        Assert.Contains("all files match", ok.Output, StringComparison.Ordinal);
        Assert.Equal(6, bad.Code);
        Assert.Contains("hash:      Data/a.pak", bad.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("scan", "x", "--yes")]
    [InlineData("rollback")]
    [InlineData("import")]
    [InlineData("launcher", "close")]
    [InlineData("verify", "a", "b")]
    public async Task InvalidArguments_ExitCode1(params string[] args)
    {
        using var fx = new ImportFixture();

        var result = await RunAsync(new CliEnvironment(fx.Services), [], args);

        Assert.Equal(1, result.Code);
    }

    [Fact]
    public async Task Help_DocumentsExitCodes()
    {
        using var fx = new ImportFixture();

        var result = await RunAsync(new CliEnvironment(fx.Services), [], ["--help"]);

        Assert.Equal(0, result.Code);
        Assert.Contains("Exit codes:", result.Output, StringComparison.Ordinal);
        Assert.Contains("6  verify", result.Output, StringComparison.Ordinal);
    }

    private static async Task<(int Code, string Output)> RunAsync(CliEnvironment environment, List<string> log, string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await CliApp.RunAsync(args, output, error, environment, TestContext.Current.CancellationToken);
        var text = output.ToString() + error.ToString();
        log.Add(text);
        return (code, text);
    }
}
