using System.Text.Json;
using EgsLibraryImporter.Cli;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>CLI commands and exit codes on synthetic data, with the launcher and Recycle Bin fakes.</summary>
public sealed class CliCommandTests
{
    private static async Task<(int Code, string Output)> RunAsync(ImportFixture fx, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        string[] common = ["--epic-data", fx.Scan.EpicRoot, "--backup-dir", fx.BackupRoot];
        var all = args.Length > 0 && args[0] == "launcher" ? args : [.. args, .. common];
        var code = await CliApp.RunAsync(all, output, error, new CliEnvironment(fx.Services), TestContext.Current.CancellationToken);
        var text = output.ToString() + error.ToString();
        Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("manifestUris", text, StringComparison.OrdinalIgnoreCase);
        return (code, text);
    }

    [Fact]
    public async Task Scan_Text_ShowEgi_StrictSizes_AndMissingRoot()
    {
        using var fx = new ImportFixture();
        fx.AddForeignEntryWithManifestUris();
        var dir = fx.Scan.CreateGame("Sized", ScanFixture.GameManifest(), ScanFixture.Guid1, writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 100);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 251);

        var text = await RunAsync(fx, "scan", fx.Scan.GamesDir, "--show-egi");
        var strict = await RunAsync(fx, "scan", fx.Scan.GamesDir, "--strict-sizes");
        var missing = await RunAsync(fx, "scan", Path.Combine(fx.Scan.Root, "no-such-folder"));

        Assert.Equal(0, text.Code);
        Assert.Contains("Status:           Ready", text.Output, StringComparison.Ordinal);
        Assert.Contains(".egi preview:", text.Output, StringComparison.Ordinal);
        Assert.Contains("\"installationId\":\"" + ScanFixture.Guid1 + "\"", text.Output, StringComparison.Ordinal);
        Assert.Contains("Summary: 1 game folder(s): Ready 1", text.Output, StringComparison.Ordinal);
        Assert.Equal(0, strict.Code);
        Assert.Contains("Status:           IncompleteFiles", strict.Output, StringComparison.Ordinal);
        Assert.Equal(2, missing.Code);
        Assert.Contains("Folder was not found", missing.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scan_Json_IsValidJson()
    {
        using var fx = new ImportFixture();
        fx.AddForeignEntryWithManifestUris();
        fx.CreateFirstGame();

        var (code, output) = await RunAsync(fx, "scan", fx.Scan.GamesDir, "--json", "--show-egi");

        Assert.Equal(0, code);
        using var document = JsonDocument.Parse(output);
        var game = document.RootElement.GetProperty("games")[0];
        Assert.Equal("Ready", game.GetProperty("status").GetString());
        Assert.Contains(ScanFixture.Guid1, game.GetProperty("egiPreview").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, document.RootElement.GetProperty("skippedFolderCount").GetInt32());
    }

    [Fact]
    public async Task Scan_DepthLimitSkips_AreOneCountLine_ListedWithVerbose_AndInJson()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        using var fx = new ImportFixture();
        fx.CreateFirstGame();
        for (var chain = 0; chain < 3; chain++)
        {
            // Folder at depth 8 below the root with a sub-folder: skipped at the depth limit.
            var parts = new[] { fx.Scan.GamesDir, "deep" + chain }.Concat(Enumerable.Range(2, 8).Select(n => "l" + n)).ToArray();
            Directory.CreateDirectory(Path.Combine(parts));
        }

        var target = Path.Combine(fx.Scan.Root, "link-target");
        Directory.CreateDirectory(target);
        TestJunction.Create(Path.Combine(fx.Scan.GamesDir, "link"), target);

        var text = await RunAsync(fx, "scan", fx.Scan.GamesDir);
        var verbose = await RunAsync(fx, "scan", fx.Scan.GamesDir, "--verbose");
        var json = await RunAsync(fx, "scan", fx.Scan.GamesDir, "--json");
        var misuse = await RunAsync(fx, "import", fx.Scan.GamesDir, "--verbose");

        Assert.Equal(0, text.Code);
        Assert.Contains("Skipped: 3 folder(s) at depth limit 8", text.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("The depth limit (", text.Output, StringComparison.Ordinal);
        Assert.Contains("link - Junction or symbolic link; not followed.", text.Output, StringComparison.Ordinal);
        Assert.Contains("Summary: 1 game folder(s): Ready 1", text.Output, StringComparison.Ordinal);

        Assert.Equal(0, verbose.Code);
        Assert.Equal(3, verbose.Output.Split('\n').Count(l => l.StartsWith("Skipped: ", StringComparison.Ordinal) && l.Contains("The depth limit (8 level(s) below the root)", StringComparison.Ordinal)));
        Assert.DoesNotContain("at depth limit 8", verbose.Output, StringComparison.Ordinal);
        Assert.Contains("link - Junction or symbolic link; not followed.", verbose.Output, StringComparison.Ordinal);

        Assert.Equal(0, json.Code);
        using var document = JsonDocument.Parse(json.Output);
        Assert.Equal(4, document.RootElement.GetProperty("skippedFolders").GetArrayLength());
        Assert.Equal(4, document.RootElement.GetProperty("skippedFolderCount").GetInt32());
        Assert.Equal(3, document.RootElement.GetProperty("depthLimitSkippedCount").GetInt32());

        Assert.Equal(1, misuse.Code);
    }

    [Fact]
    public async Task ControlCharactersFromUntrustedData_AreEscaped()
    {
        using var fx = new ImportFixture();
        fx.Scan.WriteCatalog(new TestCatalogItem(ScanFixture.App, "Evil\u001b[2J\u202eTitle\r\nFake: line", ScanFixture.Ns, ScanFixture.Item));
        var builder = ScanFixture.GameManifest();
        builder.BuildVersion = "1.0\u0007\u001b]0;pwned\u0007";
        var dir = fx.Scan.CreateGame("Evil", builder);

        var text = await RunAsync(fx, "scan", dir);
        var json = await RunAsync(fx, "scan", dir, "--json");
        var import = await RunAsync(fx, "import", dir);

        foreach (var output in new[] { text.Output, import.Output })
        {
            Assert.DoesNotContain('\u001b', output);
            Assert.DoesNotContain('\u0007', output);
            Assert.DoesNotContain('\u202e', output);
            Assert.Contains("Evil\\u001B[2J\\u202ETitle\\u000D\\u000AFake: line", output, StringComparison.Ordinal);
        }

        Assert.Contains("1.0\\u0007\\u001B]0;pwned\\u0007", text.Output, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', json.Output);
        using var document = JsonDocument.Parse(json.Output);
        Assert.Equal("Evil\u001b[2J\u202eTitle\r\nFake: line", document.RootElement.GetProperty("games")[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task NoLauncherFound_ScanTextAndJson_SayLauncherNotFound_NotReady()
    {
        using var fx = new ImportFixture();
        fx.Scan.MoveEoshRegistryAway();
        var dir = fx.CreateFirstGame();

        var text = await RunAsync(fx, "scan", dir);
        var json = await RunAsync(fx, "scan", dir, "--json");

        Assert.Equal(0, text.Code);
        Assert.Contains("Status:", text.Output, StringComparison.Ordinal);
        Assert.Contains("LauncherNotFound", text.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Ready", text.Output, StringComparison.Ordinal);
        Assert.Contains("Summary: 1 game folder(s): LauncherNotFound 1", text.Output, StringComparison.Ordinal);

        Assert.Equal(0, json.Code);
        using var document = JsonDocument.Parse(json.Output);
        Assert.Equal("LauncherNotFound", document.RootElement.GetProperty("games")[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task AddOns_ScanListsThem_ImportPlanAndResultShowTheHintOnce()
    {
        const string registeredId = "0123456789ABCDEF0123456789ABCDEF";
        using var fx = new ImportFixture();
        fx.Scan.WriteCatalog(
            ScanFixture.DefaultCatalogItem,
            AddOnScanTests.AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)),
            new TestCatalogItem("app-dlc-two", "Test Add-on Two", ScanFixture.Ns, "item-dlc-two") { MainGame = (ScanFixture.Ns, ScanFixture.Item) });
        var dir = fx.CreateFirstGame();
        ScanFixture.WriteManifest(dir, ScanFixture.Guid2, AddOnScanTests.AddOnManifest().Build());
        ScanFixture.WriteManifest(dir, ScanFixture.Guid3, AddOnScanTests.AddOnManifest(item: "item-dlc-two").Build());
        fx.Scan.AddEgi(registeredId, dir, item: "item-dlc-two", app: "app-dlc-two");

        var text = await RunAsync(fx, "scan", dir);
        var json = await RunAsync(fx, "scan", dir, "--json");
        var plan = await RunAsync(fx, "import", dir);
        var import = await RunAsync(fx, "import", dir, "--yes");
        var again = await RunAsync(fx, "import", dir);

        Assert.Equal(0, text.Code);
        Assert.Contains("Add-ons:          2", text.Output, StringComparison.Ordinal);
        Assert.Contains($"- {AddOnScanTests.DlcTitle}: item {AddOnScanTests.DlcItem}, manifest {ScanFixture.Guid2}, 100 bytes - not registered", text.Output, StringComparison.Ordinal);
        Assert.Contains($"- Test Add-on Two: item item-dlc-two, manifest {ScanFixture.Guid3}, 100 bytes - registered (entry {registeredId})", text.Output, StringComparison.Ordinal);
        Assert.Equal(1, Occurrences(text.Output, "Add-on hint:      " + TextReport.AddOnHint));

        Assert.Equal(0, json.Code);
        using (var document = JsonDocument.Parse(json.Output))
        {
            var addOns = document.RootElement.GetProperty("games")[0].GetProperty("addOns");
            Assert.Equal(2, addOns.GetArrayLength());
            Assert.Equal(AddOnScanTests.DlcItem, addOns[0].GetProperty("catalogItemId").GetString());
            Assert.False(addOns[0].GetProperty("isRegistered").GetBoolean());
            Assert.Equal(ScanFixture.Guid2, addOns[0].GetProperty("installationGuids")[0].GetString());
            Assert.True(addOns[1].GetProperty("isRegistered").GetBoolean());
            Assert.Equal(registeredId, addOns[1].GetProperty("registeredInstallationIds")[0].GetString());
        }

        Assert.Equal(0, plan.Code);
        Assert.Contains("Add-ons that are not registered (the import does not register add-ons):", plan.Output, StringComparison.Ordinal);
        Assert.Contains($"Add-on:               {AddOnScanTests.DlcTitle} (item {AddOnScanTests.DlcItem})", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Test Add-on Two (item", plan.Output, StringComparison.Ordinal);
        Assert.Equal(1, Occurrences(plan.Output, TextReport.AddOnHint));
        Assert.True(plan.Output.IndexOf(TextReport.AddOnHint, StringComparison.Ordinal) < plan.Output.IndexOf("Dry run:", StringComparison.Ordinal));

        Assert.Equal(0, import.Code);
        Assert.Equal(1, Occurrences(import.Output, TextReport.AddOnHint));
        Assert.True(import.Output.IndexOf("Import result: Completed", StringComparison.Ordinal) < import.Output.IndexOf(TextReport.AddOnHint, StringComparison.Ordinal));

        // Registered now: nothing to import, so no hint from the import command.
        Assert.Contains("Status:           AlreadyRegistered", again.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(TextReport.AddOnHint, again.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddOns_AllRegistered_NoHint()
    {
        using var fx = new ImportFixture();
        fx.Scan.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnScanTests.AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        var dir = fx.CreateFirstGame();
        ScanFixture.WriteManifest(dir, ScanFixture.Guid2, AddOnScanTests.AddOnManifest().Build());
        fx.Scan.AddEgi("0123456789ABCDEF0123456789ABCDEF", dir, item: AddOnScanTests.DlcItem, app: AddOnScanTests.DlcApp);

        var text = await RunAsync(fx, "scan", dir);
        var plan = await RunAsync(fx, "import", dir);

        Assert.Contains("registered (entry 0123456789ABCDEF0123456789ABCDEF)", text.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(TextReport.AddOnHint, text.Output, StringComparison.Ordinal);
        Assert.Contains("Dry run:", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(TextReport.AddOnHint, plan.Output, StringComparison.Ordinal);
    }

    private static int Occurrences(string text, string value)
    {
        var count = 0;
        for (var i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    [Fact]
    public void SafeTextWriter_EscapesOnlyControlAndBidiCharacters()
    {
        Assert.Equal("a\\u001Bb \\u202E \\u0085 \\u2028 Игра ✓", SafeTextWriter.Sanitize("a\u001bb \u202e \u0085 \u2028 Игра ✓"));
        using var inner = new StringWriter();
        var writer = new SafeTextWriter(inner);
        writer.WriteLine("x\ny");
        writer.Write('\t');
        Assert.Equal("x\\u000Ay" + inner.NewLine + "\\u0009", inner.ToString());
    }

    [Fact]
    public async Task Import_ExitCodes_2_4_5()
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var dir = fx.CreateSecondGame();

        var missing = await RunAsync(fx, "import", Path.Combine(fx.Scan.Root, "no-such-folder"), "--yes");
        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 1));
        var refused = await RunAsync(fx, "import", dir, "--yes");
        fx.Launcher.Running.Clear();
        fx.RecycleBin.FailWhen = path => path == oldEgi;
        var failed = await RunAsync(fx, "import", dir, "--yes");

        Assert.Equal(2, missing.Code);
        Assert.Equal(4, refused.Code);
        Assert.Contains("Refused (LauncherRunning)", refused.Output, StringComparison.Ordinal);
        Assert.Equal(5, failed.Code);
        Assert.Contains("Failed step:", failed.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(oldEgi));
    }

    [Fact]
    public async Task Cleanup_WithoutYes_TouchesNothing_ThenCodes0_4_5()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = await fx.ImportAsync(fx.CreateSecondGame());
        var id = import.BackupId!;
        fx.RecycleBin.Recycled.Clear();
        var journal = File.ReadAllBytes(fx.JournalPath(id));

        var plan = await RunAsync(fx, "cleanup", id);
        Assert.Equal(0, plan.Code);
        Assert.Contains("[Planned]", plan.Output, StringComparison.Ordinal);
        Assert.True(Directory.Exists(oldDir));
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.Equal(journal, File.ReadAllBytes(fx.JournalPath(id)));

        fx.Launcher.Running.Add(new EpicProcessInfo("EpicGamesLauncher", 1));
        var refused = await RunAsync(fx, "cleanup", id, "--yes");
        Assert.Equal(4, refused.Code);
        Assert.True(Directory.Exists(oldDir));
        fx.Launcher.Running.Clear();

        fx.RecycleBin.FailWhen = _ => true;
        var failed = await RunAsync(fx, "cleanup", id, "--yes");
        Assert.Equal(5, failed.Code);
        Assert.True(Directory.Exists(oldDir));
        fx.RecycleBin.FailWhen = null;

        var done = await RunAsync(fx, "cleanup", id, "--yes");
        Assert.Equal(0, done.Code);
        Assert.False(Directory.Exists(oldDir));

        var bad = await RunAsync(fx, "cleanup", "not-an-id");
        Assert.Equal(4, bad.Code);
    }

    [Fact]
    public async Task Cleanup_MixedBackup_Returns0WhenAtLeastOneActionable_And4WhenAllRefused()
    {
        using var fx = new ImportFixture();
        const string firstOldId = "0123456789ABCDEF0123456789ABCDE1";
        var oldFirstDir = Path.Combine(fx.Scan.Root, "old-install", "First");
        Directory.CreateDirectory(Path.Combine(oldFirstDir, ".egstore"));
        File.WriteAllBytes(Path.Combine(oldFirstDir, "old.bin"), new byte[10]);
        File.WriteAllBytes(
            Path.Combine(oldFirstDir, ".egstore", firstOldId + ".mancpn"),
            Core.Eosh.MancpnSerializer.Serialize(ScanFixture.Ns, ScanFixture.Item, ScanFixture.App));
        fx.Scan.AddEgi(firstOldId, oldFirstDir, Core.Eosh.EgiStates.Incomplete);
        var (_, oldSecondDir) = fx.AddReplaceableSecondGameEntry();

        var import = await fx.ImportAsync(fx.CreateFirstGame(), fx.CreateSecondGame());
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        var id = import.BackupId!;

        // Remove the first old folder so it becomes Refused (DoesNotExist), while the second remains valid.
        Directory.Delete(oldFirstDir, recursive: true);

        var mixedDryRun = await RunAsync(fx, "cleanup", id);
        Assert.Equal(0, mixedDryRun.Code);
        Assert.Contains("[Refused]", mixedDryRun.Output, StringComparison.Ordinal);
        Assert.Contains("[Planned]", mixedDryRun.Output, StringComparison.Ordinal);
        Assert.True(Directory.Exists(oldSecondDir));

        var mixedApply = await RunAsync(fx, "cleanup", id, "--yes");
        Assert.Equal(0, mixedApply.Code);
        Assert.Contains("[Refused]", mixedApply.Output, StringComparison.Ordinal);
        Assert.Contains("[Recycled]", mixedApply.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(oldSecondDir));

        // Now all leftovers are Refused -> both dry-run and --yes return 4.
        var allRefusedDryRun = await RunAsync(fx, "cleanup", id);
        var allRefusedApply = await RunAsync(fx, "cleanup", id, "--yes");
        Assert.Equal(4, allRefusedDryRun.Code);
        Assert.Equal(4, allRefusedApply.Code);
    }

    [Fact]
    public async Task Backups_ShowsInterruptedImport_RecoverPlansThenRecovers()
    {
        using var fx = new ImportFixture();
        var before = fx.RegistryFiles();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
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
        var crashed = fx.RegistryFiles();

        var backups = await RunAsync(fx, "backups");
        var blocked = await RunAsync(fx, "import", fx.CreateSecondGame(), "--yes");
        var recoverPlan = await RunAsync(fx, "recover", id);
        var unchanged = fx.RegistryFiles();
        var recover = await RunAsync(fx, "recover", id, "--yes");
        var again = await RunAsync(fx, "recover", id, "--yes");

        Assert.Equal(0, backups.Code);
        Assert.Contains("Interrupted imports: 1 - " + id, backups.Output, StringComparison.Ordinal);
        Assert.Contains("INTERRUPTED - run: egsli recover " + id, backups.Output, StringComparison.Ordinal);
        Assert.Equal(4, blocked.Code);
        Assert.Contains("IncompleteImportPending", blocked.Output, StringComparison.Ordinal);
        Assert.Equal(0, recoverPlan.Code);
        Assert.Contains("recovery plan", recoverPlan.Output, StringComparison.Ordinal);
        ImportFixture.AssertSameFiles(crashed, unchanged);
        Assert.Equal(0, recover.Code);
        Assert.Contains("Recovery result: Completed", recover.Output, StringComparison.Ordinal);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 10), fx.RegistryFiles());
        Assert.Equal(4, again.Code);
        Assert.Contains("NotIncomplete", again.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rollback_PrintsThePreRollbackCopy()
    {
        using var fx = new ImportFixture();
        var import = await fx.ImportAsync(fx.CreateFirstGame());

        var result = await RunAsync(fx, "rollback", import.BackupId!, "--yes");

        Assert.Equal(0, result.Code);
        Assert.Contains("Copy of the registry before the changes:", result.Output, StringComparison.Ordinal);
    }
}
