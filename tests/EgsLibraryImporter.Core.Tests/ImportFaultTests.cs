using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Failures inside the write steps, moved game folders, unreadable .mancpn and journal write failures.</summary>
public sealed class ImportFaultTests
{
    [Theory]
    [InlineData(ImportStep.WriteEgiTemp)]
    [InlineData(ImportStep.RenameEgi)]
    [InlineData(ImportStep.ReplaceRevision)]
    public async Task UnauthorizedAccess_AtStep_IsUndone(ImportStep failing)
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var before = fx.RegistryFiles();
        var service = fx.CreateService();
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == failing)
            {
                throw new UnauthorizedAccessException("Injected access denied");
            }
        };

        var result = service.Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(failing, game.FailedStep);
        Assert.Empty(game.RollbackProblems);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(dir, ".egstore"), "*.mancpn"));
    }

    [Fact]
    public async Task RecycleBinDeniesTheReplacedEntry_IsUndone()
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var before = fx.RegistryFiles();
        var plan = await fx.PlanAsync(fx.CreateSecondGame());
        fx.RecycleBin.ThrowWhen = path => path == oldEgi ? new UnauthorizedAccessException("denied") : null;

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportStep.RecycleReplacedEntry, Assert.Single(result.Games).FailedStep);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
    }

    [Fact]
    public async Task TargetCreatedByAnotherProgramRightBeforeTheRename_IsLeftAlone()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var target = plan.Games[0].EgiPath;
        var racer = "racing program content"u8.ToArray();
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                File.WriteAllBytes(target, racer);
            }
        };

        var result = service.Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(ImportStep.RenameEgi, game.FailedStep);
        Assert.Equal(racer, File.ReadAllBytes(target));
        Assert.DoesNotContain(target, fx.RecycleBin.RecycledPaths);
        Assert.Empty(Directory.EnumerateFiles(fx.RegistryDir, "*.egsli-tmp"));
        Assert.Equal(9, fx.ReadRevision().Number);
    }

    [Theory]
    [InlineData(EgiStates.Incomplete, true)]
    [InlineData(EgiStates.Installed, false)]
    public async Task MovedGameFolder_SameInstallationId_IsReplaced(string oldState, bool oldFolderExists)
    {
        using var fx = new ImportFixture();
        var oldDir = Path.Combine(fx.Scan.Root, "old-place", "First");
        if (oldFolderExists)
        {
            Directory.CreateDirectory(oldDir);
        }

        var oldEgi = fx.Scan.AddEgi(ScanFixture.Guid1, oldDir, oldState);
        var oldBytes = File.ReadAllBytes(oldEgi);
        var before = fx.RegistryFiles();
        var dir = fx.CreateFirstGame();

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);
        Assert.Equal(GameStatus.ConflictReplaceable, game.Status);
        Assert.Equal(new[] { oldEgi }, game.Draft!.ReplacesEgiFiles);

        var import = fx.CreateService().Import(await fx.PlanAsync(dir));

        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        var record = EgiSerializer.ReadFile(oldEgi);
        Assert.Equal(dir, record.Dir);
        Assert.Equal(EgiStates.Installed, record.State);
        var (original, heldAt) = Assert.Single(fx.RecycleBin.Recycled);
        Assert.Equal(oldEgi, original);
        Assert.Equal(oldBytes, File.ReadAllBytes(heldAt));
        Assert.Equal(oldFolderExists, import.Games[0].Leftovers.Count == 1);

        var rollback = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 11), fx.RegistryFiles());
    }

    [Fact]
    public async Task MovedGameFolder_OldEntryInstalledAtExistingFolder_IsBlocked()
    {
        using var fx = new ImportFixture();
        var oldDir = Path.Combine(fx.Scan.Root, "old-place", "First");
        Directory.CreateDirectory(oldDir);
        fx.Scan.AddEgi(ScanFixture.Guid1, oldDir, EgiStates.Installed);
        var dir = fx.CreateFirstGame();

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Null(game.Draft);
    }

    [Theory]
    [InlineData(ImportStep.RecycleReplacedEntry)]
    [InlineData(ImportStep.RenameEgi)]
    [InlineData(ImportStep.ReplaceRevision)]
    public async Task MovedGameFolder_FailureAfterStep_RestoresTheOldEntry(ImportStep failing)
    {
        using var fx = new ImportFixture();
        var oldEgi = fx.Scan.AddEgi(ScanFixture.Guid1, Path.Combine(fx.Scan.Root, "gone"), EgiStates.Installed);
        var before = fx.RegistryFiles();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var service = fx.CreateService();
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == failing)
            {
                throw new IOException("Injected");
            }
        };

        var result = service.Import(plan);

        Assert.Equal(GameImportStatus.Failed, Assert.Single(result.Games).Status);
        Assert.Empty(result.Games[0].RollbackProblems);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.True(File.Exists(oldEgi));
    }

    [Theory]
    [InlineData("zeros")]
    [InlineData("garbage")]
    [InlineData("empty-fields")]
    public async Task UnreadableMancpn_IsRecycledAndRewritten_WithWarning(string kind)
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn");
        byte[] bad = kind switch
        {
            "zeros" => new byte[120],
            "garbage" => "\u0001\u0002not json"u8.ToArray(),
            _ => MancpnSerializer.Serialize(string.Empty, string.Empty, ScanFixture.App),
        };
        File.WriteAllBytes(mancpn, bad);

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);
        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Equal(MancpnState.Invalid, game.MancpnState);
        Assert.Contains(game.Warnings, w => w.Contains("Recycle Bin", StringComparison.Ordinal));

        var result = fx.CreateService().Import(await fx.PlanAsync(dir));

        var imported = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Imported, imported.Status);
        Assert.Contains(imported.Warnings, w => w.Contains("unreadable", StringComparison.Ordinal));
        Assert.Equal(new MancpnData(ScanFixture.Ns, ScanFixture.Item, ScanFixture.App), MancpnSerializer.ReadFile(mancpn));
        var (original, heldAt) = fx.RecycleBin.Recycled.Single(r => r.Original == mancpn);
        Assert.Equal(bad, File.ReadAllBytes(heldAt));
        Assert.True(fx.ReadJournal(result.BackupId!).Games[0].RecycledUnreadableMancpn);
    }

    [Fact]
    public async Task PartialMancpnNamingAnotherGame_IsMancpnConflict_AndNeverTouched()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn");
        var foreign = MancpnSerializer.Serialize(string.Empty, "other-item", "other-app");
        File.WriteAllBytes(mancpn, foreign);

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.MancpnConflict, game.Status);
        Assert.Equal(MancpnState.Foreign, game.MancpnState);
        Assert.Null(game.Draft);
        var plan = await fx.PlanAsync(dir);
        Assert.Empty(plan.Games);
        Assert.Equal(foreign, File.ReadAllBytes(mancpn));
    }

    [Fact]
    public async Task MancpnBecameForeignAfterTheScan_IsRejected()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn");
        File.WriteAllBytes(mancpn, MancpnSerializer.Serialize(string.Empty, string.Empty, "other-app"));

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportRejectionKind.ForeignMancpn, Assert.Single(result.Games).RejectionKind);
        Assert.Equal(MancpnSerializer.Serialize(string.Empty, string.Empty, "other-app"), File.ReadAllBytes(mancpn));
    }

    [Fact]
    public async Task JournalCannotBeWrittenAfterTheGame_TheGameIsUndone_AndTheBatchStops()
    {
        using var fx = new ImportFixture();
        var before = fx.RegistryFiles();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(first, second);
        var service = fx.CreateService();
        string? journal = null;
        service.FaultInjectionAfter = (step, path) =>
        {
            if (step == ImportStep.Verify && journal is null)
            {
                journal = Directory.EnumerateFiles(fx.BackupRoot, "journal.json", SearchOption.AllDirectories).Single();
                File.SetAttributes(journal, FileAttributes.ReadOnly);
            }
        };

        ImportResult result;
        try
        {
            result = service.Import(plan);
        }
        finally
        {
            if (journal is not null)
            {
                File.SetAttributes(journal, FileAttributes.Normal);
            }
        }

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        Assert.Equal(GameImportStatus.Failed, result.Games[0].Status);
        Assert.Equal(ImportStep.RecordResult, result.Games[0].FailedStep);
        Assert.Equal(GameImportStatus.NotStarted, result.Games[1].Status);
        Assert.Contains(result.Warnings, w => w.Contains("journal could not be updated", StringComparison.Ordinal));
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(first, ".egstore"), "*.mancpn"));

        // The journal on disk still says "applying": the interrupted import is found and recovers to the same state.
        var interrupted = Assert.Single(fx.CreateService().FindIncompleteImports());
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Recover(interrupted.Id).Outcome);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
    }

    [Fact]
    public async Task JournalCannotBeWrittenBeforeTheFirstChange_NothingIsWritten()
    {
        using var fx = new ImportFixture();
        var before = fx.RegistryFiles();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var service = fx.CreateService();
        string? journal = null;
        fx.RecycleBin.ThrowWhen = path =>
        {
            // The first Recycle Bin call of this import is the stale temporary file below: lock the journal right then.
            journal ??= Directory.EnumerateFiles(fx.BackupRoot, "journal.json", SearchOption.AllDirectories).Single();
            File.SetAttributes(journal, FileAttributes.ReadOnly);
            return null;
        };
        File.WriteAllBytes(Path.Combine(fx.RegistryDir, "stale.egi.egsli-tmp"), [1]);

        ImportResult result;
        try
        {
            result = service.Import(plan);
        }
        finally
        {
            if (journal is not null)
            {
                File.SetAttributes(journal, FileAttributes.Normal);
            }
        }

        Assert.Equal(ImportRefusalKind.JournalWriteFailed, result.Refusal!.Kind);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(dir, ".egstore"), "*.mancpn"));
    }

    [Fact]
    public async Task CyrillicSpaceAndApostropheInTheGamePath_ImportAndRollback()
    {
        using var fx = new ImportFixture();
        var before = fx.RegistryFiles();
        var dir = fx.CreateFirstGame("Игры 2026\\Death's Door Тест");

        var import = await fx.ImportAsync(dir);

        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        var record = EgiSerializer.ReadFile(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi"));
        Assert.Equal(dir, record.Dir);
        Assert.Equal(Path.Combine(dir, ".egstore"), record.MetaDir);
        Assert.Contains("Игры 2026\\\\Death's Door Тест", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi"))), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn")));

        var rollback = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 11), fx.RegistryFiles());
        Assert.False(File.Exists(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn")));
    }

    [Fact]
    public async Task RegistryChangedDuringTempCleanup_StopsBeforeWritingFirstGame()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var staleTemp = Path.Combine(fx.RegistryDir, "stale.egi.egsli-tmp");
        File.WriteAllBytes(staleTemp, [1]);
        string? foreign = null;
        fx.RecycleBin.ThrowWhen = path =>
        {
            if (path == staleTemp && foreign is null)
            {
                foreign = fx.Scan.AddEgi("ABCDEFABCDEFABCDEFABCDEFABCDEF99", Path.Combine(fx.Scan.Root, "other"), ns: "a", item: "b", app: "c");
            }

            return null;
        };

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.NotStarted, game.Status);
        Assert.Contains("changed during the import", game.Reason, StringComparison.Ordinal);
        Assert.False(File.Exists(plan.Games[0].EgiPath));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(dir, ".egstore"), "*.mancpn"));
        Assert.Equal(9, fx.ReadRevision().Number);
        Assert.NotNull(foreign);
        Assert.True(File.Exists(foreign));
    }
}
