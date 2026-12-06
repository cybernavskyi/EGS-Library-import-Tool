using EgsLibraryImporter.Cli;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// A backup folder of this tool's shape (with a <c>registry</c> copy) whose journal is missing, unreadable or invalid:
/// an import may have been interrupted there. It blocks imports, is listed separately, is never repaired or rotated,
/// and goes to the Recycle Bin only through an explicit dismiss.
/// </summary>
public sealed class PossiblyInterruptedBackupTests
{
    private const string Id = "20261001-090000";

    /// <summary>Creates <c>&lt;backups&gt;\&lt;id&gt;\registry\</c> with one copied file and the given journal state.</summary>
    private static string CreateFolder(ImportFixture fx, string journal, string id = Id)
    {
        var folder = Path.Combine(fx.BackupRoot, id);
        Directory.CreateDirectory(Path.Combine(folder, "registry"));
        File.WriteAllText(Path.Combine(folder, "registry", "Revision.json"), "{\"timestamp\":1,\"number\":9}");
        var path = Path.Combine(folder, "journal.json");
        switch (journal)
        {
            case "missing":
                break;
            case "zeros":
                File.WriteAllBytes(path, new byte[200]);
                break;
            case "garbage":
                File.WriteAllText(path, "{ not json");
                break;
            case "other-id":
                fx.WriteFinishedBackup(id);
                fx.EditJournal(id, j => j.BackupId = "20200101-000000");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(journal));
        }

        return folder;
    }

    private static async Task<(int Code, string Output)> RunCliAsync(ImportFixture fx, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        string[] all = [.. args, "--epic-data", fx.Scan.EpicRoot, "--backup-dir", fx.BackupRoot];
        var code = await CliApp.RunAsync(all, output, error, new CliEnvironment(fx.Services), TestContext.Current.CancellationToken);
        return (code, output.ToString() + error.ToString());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zeros")]
    [InlineData("garbage")]
    [InlineData("other-id")]
    public async Task FolderWithoutUsableJournal_BlocksImport_WithTheFolderAndAHint(string journal)
    {
        using var fx = new ImportFixture();
        var folder = CreateFolder(fx, journal);
        var registry = fx.RegistryFiles();

        var result = await fx.ImportAsync(fx.CreateFirstGame());

        Assert.Equal(ImportOutcome.Refused, result.Outcome);
        Assert.Equal(ImportRefusalKind.PossiblyInterruptedImport, result.Refusal!.Kind);
        Assert.Contains(folder, result.Refusal.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("dismiss that backup folder (it is moved to the Recycle Bin)", result.Refusal.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { Id }, result.PossiblyInterruptedBackupIds);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.Equal(new[] { Id }, Directory.GetDirectories(fx.BackupRoot).Select(Path.GetFileName));

        var listed = Assert.Single(fx.CreateService().FindPossiblyInterruptedImports());
        Assert.Equal(Id, listed.Id);
        Assert.True(listed.IsPossiblyInterrupted);
        Assert.NotNull(listed.Error);
        Assert.Empty(fx.CreateService().FindIncompleteImports());
    }

    [Fact]
    public async Task FoldersThatAreNotOfThisToolsShape_DoNotBlock()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        using var fx = new ImportFixture();

        // No registry sub-folder.
        Directory.CreateDirectory(Path.Combine(fx.BackupRoot, "20261001-080000"));
        File.WriteAllText(Path.Combine(fx.BackupRoot, "20261001-080000", "journal.json"), "garbage");

        // The backup folder is a junction.
        var target = Path.Combine(fx.Scan.Root, "elsewhere");
        Directory.CreateDirectory(Path.Combine(target, "registry"));
        Directory.CreateDirectory(fx.BackupRoot);
        TestJunction.Create(Path.Combine(fx.BackupRoot, "20261001-070000"), target);

        // The registry sub-folder is a junction.
        var withLink = Path.Combine(fx.BackupRoot, "20261001-060000");
        Directory.CreateDirectory(withLink);
        TestJunction.Create(Path.Combine(withLink, "registry"), target);

        // Not a backup-id name.
        Directory.CreateDirectory(Path.Combine(fx.BackupRoot, "my-notes", "registry"));

        Assert.Empty(fx.CreateService().FindPossiblyInterruptedImports());
        Assert.DoesNotContain(fx.CreateService().ListBackups(), b => b.IsPossiblyInterrupted);
        Assert.Equal(ImportOutcome.Completed, (await fx.ImportAsync(fx.CreateFirstGame())).Outcome);
    }

    [Fact]
    public async Task RetentionNeverMovesIt_AndDismissFreesTheImport()
    {
        using var fx = new ImportFixture();
        var folder = CreateFolder(fx, "garbage");
        for (var i = 1; i <= 12; i++)
        {
            fx.WriteFinishedBackup($"202609{i:D2}-080000");
        }

        var blocked = await fx.ImportAsync(fx.CreateFirstGame());
        Assert.Equal(ImportRefusalKind.PossiblyInterruptedImport, blocked.Refusal!.Kind);
        Assert.Empty(fx.RecycleBin.Recycled);

        var dry = fx.CreateService().DismissBackup(Id, dryRun: true);
        Assert.Equal(DismissOutcome.DryRun, dry.Outcome);
        Assert.NotNull(dry.JournalError);
        Assert.True(Directory.Exists(folder));
        Assert.Empty(fx.RecycleBin.Recycled);

        var dismissed = fx.CreateService().DismissBackup(Id);
        Assert.Equal(DismissOutcome.Recycled, dismissed.Outcome);
        Assert.Equal(folder, Assert.Single(fx.RecycleBin.RecycledPaths));
        Assert.False(Directory.Exists(folder));

        // The import runs now; retention moves only finished backups of this tool.
        var import = await fx.ImportAsync(fx.CreateFirstGame());
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.All(fx.RecycleBin.RecycledPaths.Skip(1), p => Assert.StartsWith(Path.Combine(fx.BackupRoot, "202609"), p, StringComparison.Ordinal));
    }

    [Fact]
    public void Dismiss_RefusesEverythingElse()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        using var fx = new ImportFixture();
        var service = fx.CreateService();

        Assert.Equal(DismissRefusalKind.InvalidBackupId, service.DismissBackup(@"..\..\Windows").RefusalKind);
        Assert.Equal(DismissRefusalKind.InvalidBackupId, service.DismissBackup("my-notes").RefusalKind);
        Assert.Equal(DismissRefusalKind.BackupNotFound, service.DismissBackup("20261001-010101").RefusalKind);

        // A normal backup with a readable journal.
        fx.WriteFinishedBackup("20261001-020000");
        Assert.Equal(DismissRefusalKind.JournalReadable, service.DismissBackup("20261001-020000").RefusalKind);

        // No registry sub-folder.
        Directory.CreateDirectory(Path.Combine(fx.BackupRoot, "20261001-030000"));
        Assert.Equal(DismissRefusalKind.NotABackupFolder, service.DismissBackup("20261001-030000").RefusalKind);

        // Junctions.
        var target = Path.Combine(fx.Scan.Root, "elsewhere");
        Directory.CreateDirectory(Path.Combine(target, "registry"));
        TestJunction.Create(Path.Combine(fx.BackupRoot, "20261001-040000"), target);
        Assert.Equal(DismissRefusalKind.ReparsePoint, service.DismissBackup("20261001-040000").RefusalKind);
        var withLink = Path.Combine(fx.BackupRoot, "20261001-050000");
        Directory.CreateDirectory(withLink);
        TestJunction.Create(Path.Combine(withLink, "registry"), target);
        Assert.Equal(DismissRefusalKind.ReparsePoint, service.DismissBackup("20261001-050000").RefusalKind);

        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.True(Directory.Exists(Path.Combine(target, "registry")));
        Assert.True(Directory.Exists(Path.Combine(fx.BackupRoot, "20261001-020000")));
    }

    [Fact]
    public void Dismiss_IsRefusedWhileAnotherOperationHoldsTheLock()
    {
        using var fx = new ImportFixture();
        var folder = CreateFolder(fx, "missing");
        using var holding = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            using var held = OperationLock.TryAcquire(fx.RegistryDir);
            if (held is not null)
            {
                holding.Set();
                release.Wait(TimeSpan.FromSeconds(30));
            }
        });
        holder.Start();
        Assert.True(holding.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        DismissResult result;
        try
        {
            result = fx.CreateService().DismissBackup(Id);
        }
        finally
        {
            release.Set();
            holder.Join();
        }

        Assert.Equal(DismissRefusalKind.OperationInProgress, result.RefusalKind);
        Assert.True(Directory.Exists(folder));
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public void Dismiss_UncertainRecycle_IsJudgedByTheDisk()
    {
        using var fx = new ImportFixture();
        var folder = CreateFolder(fx, "missing");
        fx.RecycleBin.ThrowWhen = path => path == folder ? new RecycleBinException(RecycleBinErrorKind.Timeout, "Injected: timed out.") : null;

        var stillThere = fx.CreateService().DismissBackup(Id);

        Assert.Equal(DismissOutcome.Failed, stillThere.Outcome);
        Assert.Contains(stillThere.Warnings, w => w.Contains("may still be moved", StringComparison.Ordinal));
        Assert.True(Directory.Exists(folder));

        fx.RecycleBin.ThrowWhen = path =>
        {
            if (path != folder)
            {
                return null;
            }

            Directory.Move(folder, Path.Combine(fx.Scan.Root, "gone-backup"));
            return new RecycleBinException(RecycleBinErrorKind.DeletedUnconfirmed, "Injected: gone.");
        };

        var gone = fx.CreateService().DismissBackup(Id);

        Assert.Equal(DismissOutcome.Recycled, gone.Outcome);
        Assert.Contains(gone.Warnings, w => w.Contains("deleted permanently", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cli_BackupsShowsItSeparately_ImportPlanMentionsIt_DismissPlansThenMoves()
    {
        using var fx = new ImportFixture();
        var folder = CreateFolder(fx, "zeros");
        fx.WriteFinishedBackup("20260901-080000");
        var dir = fx.CreateFirstGame();

        var backups = await RunCliAsync(fx, "backups");
        var importPlan = await RunCliAsync(fx, "import", dir);
        var import = await RunCliAsync(fx, "import", dir, "--yes");
        var plan = await RunCliAsync(fx, "backups", "dismiss", Id);
        var existsAfterPlan = Directory.Exists(folder);
        var dismissed = await RunCliAsync(fx, "backups", "dismiss", Id, "--yes");
        var normal = await RunCliAsync(fx, "backups", "dismiss", "20260901-080000", "--yes");
        var badUsage = await RunCliAsync(fx, "backups", "remove", Id);

        Assert.Equal(0, backups.Code);
        Assert.Contains("Possibly interrupted imports (registry copy without a usable journal; imports are refused until they are dismissed): 1 - " + Id, backups.Output, StringComparison.Ordinal);
        Assert.Contains("egsli backups dismiss " + Id, backups.Output, StringComparison.Ordinal);
        Assert.Contains("POSSIBLY INTERRUPTED", backups.Output, StringComparison.Ordinal);
        Assert.Equal(0, importPlan.Code);
        Assert.Contains("Possibly interrupted import " + Id, importPlan.Output, StringComparison.Ordinal);
        Assert.Equal(4, import.Code);
        Assert.Contains("Refused (PossiblyInterruptedImport)", import.Output, StringComparison.Ordinal);
        Assert.Equal(0, plan.Code);
        Assert.Contains("dismiss plan", plan.Output, StringComparison.Ordinal);
        Assert.Contains("Result: DryRun", plan.Output, StringComparison.Ordinal);
        Assert.True(existsAfterPlan);
        Assert.Equal(0, dismissed.Code);
        Assert.Contains("Result: Recycled", dismissed.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(folder));
        Assert.Equal(4, normal.Code);
        Assert.Contains("Refused (JournalReadable)", normal.Output, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(fx.BackupRoot, "20260901-080000")));
        Assert.Equal(1, badUsage.Code);
        Assert.Equal(folder, Assert.Single(fx.RecycleBin.RecycledPaths));
    }
}
