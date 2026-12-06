using System.Text;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Backup and application of an import plan on a synthetic registry.</summary>
public sealed class ImportApplyTests
{
    [Fact]
    public async Task OneGame_WritesExactBytes_EgiMancpnRevision()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var before = fx.RegistryFiles();

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Null(result.Refusal);
        Assert.Equal("20261002-120000", result.BackupId);
        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Imported, game.Status);
        Assert.Equal(10, game.RevisionNumber);
        Assert.Equal(result.BackupId, game.BackupId);

        var egstore = Path.Combine(dir, ".egstore");
        var jsonDir = dir.Replace("\\", "\\\\", StringComparison.Ordinal);
        var g = ScanFixture.Guid1;
        var expectedEgi =
            "{\"v4\":{\"installationId\":\"" + g + "\",\"state\":\"Installed\",\"revision\":\"08DEF5F63FDBF9A0000000000000000A\","
            + "\"dir\":\"" + jsonDir + "\",\"metaDir\":\"" + jsonDir + "\\\\.egstore\","
            + "\"manifestPath\":\"" + jsonDir + "\\\\.egstore\\\\" + g + ".manifest\","
            + "\"pendingManifestPath\":\"" + jsonDir + "\\\\.egstore\\\\Pending\\\\" + g + ".manifest\","
            + "\"platform\":\"Windows\",\"sandboxId\":\"ns-game\",\"itemId\":\"item-game\",\"artifactId\":\"app-game\","
            + "\"tags\":[],\"pendingTags\":[],\"stagedVersion\":\"\","
            + "\"manifestData\":{\"version\":\"1.2.3\",\"launchCommand\":\"-dx12\",\"launchExe\":\"Game.exe\",\"prereqSHA1Hash\":\"\",\"buildSize\":350},"
            + "\"pendingManifestData\":{\"version\":\"\",\"launchCommand\":\"\",\"launchExe\":\"\",\"prereqSHA1Hash\":\"\",\"buildSize\":0}}}";
        const string expectedMancpn = "{\r\n\t\"FormatVersion\": 0,\r\n\t\"CatalogNamespace\": \"ns-game\",\r\n\t\"CatalogItemId\": \"item-game\",\r\n\t\"AppName\": \"app-game\"\r\n}";
        const string expectedRevision = "{\"timestamp\":639218635115329952,\"number\":10}";

        var egiPath = Path.Combine(fx.RegistryDir, g + ".egi");
        Assert.Equal(Encoding.UTF8.GetBytes(expectedEgi), File.ReadAllBytes(egiPath));
        Assert.Equal(Encoding.ASCII.GetBytes(expectedMancpn), File.ReadAllBytes(Path.Combine(egstore, g + ".mancpn")));
        Assert.Equal(Encoding.ASCII.GetBytes(expectedRevision), File.ReadAllBytes(fx.Paths.EoshRevisionFilePath));
        Assert.Equal(new[] { Path.Combine(egstore, g + ".mancpn"), egiPath }, game.CreatedFiles);

        var after = fx.RegistryFiles();
        Assert.Equal(before.Keys.Append(g + ".egi").Order(StringComparer.OrdinalIgnoreCase), after.Keys);
        Assert.Empty(Directory.EnumerateFiles(fx.RegistryDir, "*.egsli-tmp"));
        Assert.Empty(Directory.EnumerateFiles(egstore, "*.egsli-tmp"));
        Assert.Empty(fx.RecycleBin.Recycled);
        Assert.Equal(9, result.RevisionBefore!.Value.Number);
        Assert.Equal(10, result.RevisionAfter!.Value.Number);
    }

    [Fact]
    public async Task TwoGames_AreImportedInOrder()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(first, second);

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(new long?[] { 10, 11 }, result.Games.Select(g => g.RevisionNumber));
        Assert.Equal(11, fx.ReadRevision().Number);
        Assert.Equal("08DEF5F63FDBF9A0000000000000000A", EgiSerializer.ReadFile(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi")).Revision);
        Assert.Equal("08DEF5F63FDBF9A0000000000000000B", EgiSerializer.ReadFile(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")).Revision);
        Assert.True(File.Exists(Path.Combine(second, ".egstore", ScanFixture.Guid2 + ".mancpn")));
    }

    [Fact]
    public async Task Replacement_RecyclesOldEntry_AndReportsLeftover()
    {
        using var fx = new ImportFixture();
        var (oldEgi, oldDir) = fx.AddReplaceableSecondGameEntry();
        var oldBytes = File.ReadAllBytes(oldEgi);
        var dir = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(dir);
        Assert.Single(plan.Games[0].Replaces);

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        var game = Assert.Single(result.Games);
        Assert.Equal(new[] { oldEgi }, game.RecycledFiles);
        Assert.False(File.Exists(oldEgi));
        var (original, heldAt) = Assert.Single(fx.RecycleBin.Recycled);
        Assert.Equal(oldEgi, original);
        Assert.Equal(oldBytes, File.ReadAllBytes(heldAt));
        Assert.True(File.Exists(Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi")));
        Assert.Equal(10, fx.ReadRevision().Number);
        var leftover = Assert.Single(game.Leftovers);
        var (files, bytes) = ImportFixture.OldFolderContent;
        Assert.Equal(new LeftoverFolder(oldDir, files, bytes), leftover);
        Assert.True(Directory.Exists(oldDir), "Leftovers are only suggested, never removed by the import.");

        var backupCopy = Path.Combine(result.BackupPath!, "registry", Path.GetFileName(oldEgi));
        Assert.Equal(oldBytes, File.ReadAllBytes(backupCopy));
    }

    [Fact]
    public async Task ExistingCorrectMancpn_IsKept_AndNotReportedAsCreated()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        ScanFixture.WriteMancpn(dir, ScanFixture.Guid1, ScanFixture.Ns, ScanFixture.Item, ScanFixture.App);
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn");
        var mancpnBytes = File.ReadAllBytes(mancpn);
        var mancpnTime = File.GetLastWriteTimeUtc(mancpn);
        var plan = await fx.PlanAsync(dir);

        var result = fx.CreateService().Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Imported, game.Status);
        Assert.Equal(new[] { Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi") }, game.CreatedFiles);
        Assert.Equal(mancpnBytes, File.ReadAllBytes(mancpn));
        Assert.Equal(mancpnTime, File.GetLastWriteTimeUtc(mancpn));
    }

    [Fact]
    public async Task MancpnWrittenByScanTime_ButMatching_IsAcceptedWithoutRewrite()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        Assert.True(plan.Games[0].WritesMancpn);
        ScanFixture.WriteMancpn(dir, ScanFixture.Guid1, ScanFixture.Ns, ScanFixture.Item, ScanFixture.App);

        var result = fx.CreateService().Import(plan);

        Assert.Equal(GameImportStatus.Imported, Assert.Single(result.Games).Status);
        Assert.DoesNotContain(result.Games[0].CreatedFiles, f => f.EndsWith(".mancpn", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(ImportStep.WriteMancpnTemp, false)]
    [InlineData(ImportStep.RenameMancpn, false)]
    [InlineData(ImportStep.WriteEgiTemp, false)]
    [InlineData(ImportStep.RecycleReplacedEntry, false)]
    [InlineData(ImportStep.RenameEgi, false)]
    [InlineData(ImportStep.WriteRevisionTemp, false)]
    [InlineData(ImportStep.ReplaceRevision, false)]
    [InlineData(ImportStep.Verify, false)]
    [InlineData(ImportStep.RecordResult, false)]
    [InlineData(ImportStep.WriteMancpnTemp, true)]
    [InlineData(ImportStep.RenameMancpn, true)]
    [InlineData(ImportStep.WriteEgiTemp, true)]
    [InlineData(ImportStep.RecycleReplacedEntry, true)]
    [InlineData(ImportStep.RenameEgi, true)]
    [InlineData(ImportStep.WriteRevisionTemp, true)]
    [InlineData(ImportStep.ReplaceRevision, true)]
    [InlineData(ImportStep.Verify, true)]
    public async Task FailureAtStep_UndoesThatGame_StopsTheBatch(ImportStep failingStep, bool afterTheChange)
    {
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var oldBytes = File.ReadAllBytes(oldEgi);
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var third = fx.CreateThirdGame();
        var plan = await fx.PlanAsync(first, second, third);
        Assert.Equal(3, plan.Games.Count);
        var registryBefore = fx.RegistryFiles();

        var service = fx.CreateService();
        var calls = 0;
        Action<ImportStep, string> inject = (step, path) =>
        {
            if (step != failingStep)
            {
                return;
            }

            calls++;
            var isSecondGame = step switch
            {
                ImportStep.WriteRevisionTemp or ImportStep.ReplaceRevision or ImportStep.RecordResult => calls == 2,
                ImportStep.RecycleReplacedEntry => true, // only the second game replaces an entry
                _ => path.Contains(ScanFixture.Guid2, StringComparison.OrdinalIgnoreCase),
            };
            if (isSecondGame)
            {
                throw new IOException("Injected failure at " + step);
            }
        };
        if (afterTheChange)
        {
            service.FaultInjectionAfter = inject;
        }
        else
        {
            service.FaultInjection = inject;
        }

        var result = service.Import(plan);

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        Assert.Equal(GameImportStatus.Imported, result.Games[0].Status);
        var failed = result.Games[1];
        Assert.Equal(GameImportStatus.Failed, failed.Status);
        Assert.Equal(failingStep, failed.FailedStep);
        Assert.Contains("Injected", failed.Reason, StringComparison.Ordinal);
        Assert.Empty(failed.RollbackProblems);
        Assert.Equal(GameImportStatus.NotStarted, result.Games[2].Status);

        // Registry = before + first game's entry; Revision.json = value after the first game.
        var expected = new SortedDictionary<string, byte[]>(registryBefore, StringComparer.OrdinalIgnoreCase)
        {
            [ScanFixture.Guid1 + ".egi"] = plan.Games[0].EgiBytes,
            ["Revision.json"] = new EoshRevision(ScanFixture.RevisionTimestamp, 10).ToRevisionFileBytes(),
        };
        ImportFixture.AssertSameFiles(expected, fx.RegistryFiles());
        Assert.Equal(oldBytes, File.ReadAllBytes(oldEgi));
        Assert.False(File.Exists(Path.Combine(second, ".egstore", ScanFixture.Guid2 + ".mancpn")));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(second, ".egstore"), "*.egsli-tmp"));
        Assert.False(File.Exists(Path.Combine(third, ".egstore", ImportFixture.Guid4 + ".mancpn")));
        Assert.True(File.Exists(Path.Combine(first, ".egstore", ScanFixture.Guid1 + ".mancpn")));

        var journal = ReadJournal(result);
        Assert.Equal(JournalOutcome.Failed, journal.Outcome);
        Assert.Equal(
            new[] { JournalGameStatus.Imported, JournalGameStatus.Failed, JournalGameStatus.NotStarted },
            journal.Games.Select(j => j.Status));
        Assert.Equal(failingStep, journal.Games[1].FailedStep);
    }

    [Fact]
    public async Task Verification_DetectsWrongBytesOnDisk_AndUndoes()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var before = fx.RegistryFiles();
        var service = fx.CreateService();
        service.FaultInjection = (step, path) =>
        {
            if (step == ImportStep.Verify)
            {
                File.WriteAllBytes(path, new byte[plan.Games[0].EgiBytes.Length]); // a "zeroed" file after a crash
            }
        };

        var result = service.Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Equal(ImportStep.Verify, game.FailedStep);
        Assert.Contains("differs", game.Reason, StringComparison.Ordinal);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.False(File.Exists(plan.Games[0].MancpnPath));
    }

    [Fact]
    public async Task UndoProblems_AreReported_WhenRecycleFailsDuringUndo()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.WriteRevisionTemp)
            {
                throw new IOException("Injected");
            }
        };
        fx.RecycleBin.FailWhen = path => path.EndsWith(".egi", StringComparison.OrdinalIgnoreCase);

        var result = service.Import(plan);

        var game = Assert.Single(result.Games);
        Assert.Equal(GameImportStatus.Failed, game.Status);
        Assert.Contains(game.RollbackProblems, p => p.Contains(ScanFixture.Guid1 + ".egi", StringComparison.Ordinal));
        Assert.True(File.Exists(plan.Games[0].EgiPath), "A file that cannot be recycled stays in place (never deleted permanently).");
    }

    [Fact]
    public async Task TempFilesOfEarlierRun_AreRecycledAndReported()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var staleEgi = Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi.egsli-tmp");
        var staleRevision = Path.Combine(fx.RegistryDir, "Revision.json.egsli-tmp");
        var staleMancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn.egsli-tmp");
        File.WriteAllBytes(staleEgi, new byte[100]);
        File.WriteAllBytes(staleRevision, new byte[44]);
        File.WriteAllBytes(staleMancpn, new byte[10]);

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(
            new[] { staleEgi, staleRevision, staleMancpn }.Order(StringComparer.OrdinalIgnoreCase),
            result.RecycledTempFiles.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(3, fx.RecycleBin.Recycled.Count);
        Assert.Empty(Directory.EnumerateFiles(fx.RegistryDir, "*.egsli-tmp"));
        Assert.Equal(plan.Games[0].EgiBytes, File.ReadAllBytes(plan.Games[0].EgiPath));
        Assert.Equal(3, ReadJournal(result).RecycledTempFiles.Count);
    }

    [Fact]
    public async Task Backup_HoldsByteCopies_AndJournalWithoutManifestUris()
    {
        using var fx = new ImportFixture();
        var foreign = fx.AddForeignEntryWithManifestUris();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry();
        var registryBefore = fx.RegistryFiles();
        var dir = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(dir);

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        var backup = result.BackupPath!;
        Assert.Equal(Path.Combine(fx.BackupRoot, result.BackupId!), backup);
        var copy = Directory.EnumerateFiles(Path.Combine(backup, "registry")).ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes);
        Assert.Equal(registryBefore.Keys, copy.Keys.Order(StringComparer.OrdinalIgnoreCase));
        foreach (var (name, bytes) in registryBefore)
        {
            Assert.Equal(bytes, copy[name]);
        }

        // The entry with manifestUris is copied byte for byte (allowed) ...
        Assert.Contains(ImportFixture.SecretUri, Encoding.UTF8.GetString(copy[Path.GetFileName(foreign)!]), StringComparison.Ordinal);

        // ... but the journal never contains them.
        var journalText = File.ReadAllText(Path.Combine(backup, "journal.json"));
        Assert.DoesNotContain(EgiSerializerTests.SecretToken, journalText, StringComparison.Ordinal);
        Assert.DoesNotContain("manifestUris", journalText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", journalText, StringComparison.OrdinalIgnoreCase);

        var journal = ReadJournal(result);
        Assert.Equal(ImportJournal.CurrentFormatVersion, journal.FormatVersion);
        Assert.Equal(result.BackupId, journal.BackupId);
        Assert.Equal("test-1.0", journal.AppVersion);
        Assert.Equal(fx.RegistryDir, journal.RegistryDirectory);
        Assert.Equal(9, journal.RevisionBefore!.Number);
        Assert.Equal(10, journal.RevisionAfter!.Number);
        Assert.Equal(JournalOutcome.Completed, journal.Outcome);
        Assert.Equal(registryBefore.Count, journal.BackupFiles.Count);
        var game = Assert.Single(journal.Games);
        Assert.Equal(JournalGameStatus.Imported, game.Status);
        Assert.Equal(dir, game.Directory);
        Assert.Equal(ScanFixture.Guid2, game.InstallationId);
        Assert.True(game.MancpnPlanned);
        Assert.True(game.MancpnCreated);
        Assert.Equal(Path.GetFileName(oldEgi), Assert.Single(game.Replaces).EgiFileName);
        Assert.Equal(new[] { oldEgi }, game.RecycledFiles);
        Assert.Single(game.Leftovers);

        // Listing.
        var info = Assert.Single(fx.CreateService().ListBackups());
        Assert.Equal(result.BackupId, info.Id);
        Assert.Equal(1, info.ImportedCount);
        Assert.Equal(1, info.LeftoverCount);
        Assert.Null(info.Error);
    }

    [Fact]
    public async Task Retention_KeepsTenNewest_SendsOlderToRecycleBin()
    {
        using var fx = new ImportFixture();
        var old = new List<string>();
        for (var i = 1; i <= 12; i++)
        {
            var id = $"202609{i:D2}-080000";
            fx.WriteFinishedBackup(id);
            old.Add(Path.Combine(fx.BackupRoot, id));
        }

        Directory.CreateDirectory(Path.Combine(fx.BackupRoot, "not-a-backup"));
        var plan = await fx.PlanAsync(fx.CreateFirstGame());

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Empty(result.Warnings);
        Assert.Equal(old.Take(3).Order(StringComparer.Ordinal), fx.RecycleBin.RecycledPaths.Order(StringComparer.Ordinal));
        var remaining = Directory.EnumerateDirectories(fx.BackupRoot).Select(Path.GetFileName).ToList();
        Assert.Equal(11, remaining.Count); // 10 backups + the unrelated folder
        Assert.Contains(result.BackupId, remaining);
        Assert.Contains("not-a-backup", remaining);
    }

    [Fact]
    public async Task Retention_NeverCountsOrMovesForeignFolders()
    {
        using var fx = new ImportFixture();

        // Backup-like names without our journal, a journal naming another backup, no registry sub-folder, garbage journal.
        // None of them has a registry sub-folder: one with it and without a usable journal blocks imports instead
        // (PossiblyInterruptedBackupTests).
        var foreign = new List<string>();
        for (var i = 1; i <= 12; i++)
        {
            var id = $"202608{i:D2}-080000";
            var folder = Path.Combine(fx.BackupRoot, id);
            Directory.CreateDirectory(folder);
            foreign.Add(folder);
            switch (i % 4)
            {
                case 1:
                    File.WriteAllText(Path.Combine(folder, "user-photo.txt"), "not a journal");
                    break;
                case 2:
                    fx.WriteFinishedBackup(id);
                    fx.EditJournal(id, j => j.BackupId = "20200101-000000");
                    Directory.Delete(Path.Combine(folder, "registry"));
                    break;
                case 3:
                    fx.WriteFinishedBackup(id);
                    Directory.Delete(Path.Combine(folder, "registry"));
                    break;
                default:
                    File.WriteAllBytes(Path.Combine(folder, "journal.json"), new byte[100]);
                    break;
            }
        }

        for (var i = 1; i <= 10; i++)
        {
            fx.WriteFinishedBackup($"202609{i:D2}-080000");
        }

        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(Path.Combine(fx.BackupRoot, "20260901-080000"), Assert.Single(fx.RecycleBin.RecycledPaths));
        Assert.All(foreign, f => Assert.True(Directory.Exists(f), f));
    }

    [Fact]
    public async Task Retention_KeepsInterruptedImports()
    {
        using var fx = new ImportFixture();
        for (var i = 1; i <= 10; i++)
        {
            fx.WriteFinishedBackup($"202609{i:D2}-080000");
        }

        // An interrupted import (of another registry, so it does not block this import) is the oldest backup.
        fx.WriteFinishedBackup("20260801-080000");
        fx.EditJournal("20260801-080000", j =>
        {
            j.Outcome = JournalOutcome.Applying;
            j.RegistryDirectory = Path.Combine(fx.Scan.Root, "another-registry");
        });
        var plan = await fx.PlanAsync(fx.CreateFirstGame());

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(Path.Combine(fx.BackupRoot, "20260901-080000"), Assert.Single(fx.RecycleBin.RecycledPaths));
        Assert.True(Directory.Exists(Path.Combine(fx.BackupRoot, "20260801-080000")));
    }

    [Fact]
    public async Task Retention_Failure_IsOnlyAWarning()
    {
        using var fx = new ImportFixture();
        for (var i = 1; i <= 10; i++)
        {
            fx.WriteFinishedBackup($"202609{i:D2}-080000");
        }

        fx.RecycleBin.FailWhen = path => path.Contains("20260901-080000", StringComparison.Ordinal);
        var plan = await fx.PlanAsync(fx.CreateFirstGame());

        var result = fx.CreateService().Import(plan);

        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Contains(result.Warnings, w => w.Contains("20260901-080000", StringComparison.Ordinal));
        Assert.True(Directory.Exists(Path.Combine(fx.BackupRoot, "20260901-080000")));
    }

    [Fact]
    public async Task BackupFailure_RefusesImport_NothingWrittenToRegistry()
    {
        using var fx = new ImportFixture();
        var foreign = fx.AddForeignEntryWithManifestUris();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var before = fx.RegistryFiles();

        ImportResult result;
        using (new FileStream(foreign, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = fx.CreateService().Import(plan);
        }

        Assert.Equal(ImportOutcome.Refused, result.Outcome);
        Assert.Equal(ImportRefusalKind.BackupFailed, result.Refusal!.Kind);
        Assert.NotNull(result.BackupId);
        ImportFixture.AssertSameFiles(before, fx.RegistryFiles());
        Assert.False(File.Exists(plan.Games[0].MancpnPath));
        Assert.Equal(JournalOutcome.BackupFailed, ReadJournal(result).Outcome);
        Assert.All(ReadJournal(result).Games, g => Assert.Equal(JournalGameStatus.NotStarted, g.Status));
    }

    [Fact]
    public async Task BackupFolderName_GetsSuffix_WhenTakenWithinTheSameSecond()
    {
        using var fx = new ImportFixture();
        Directory.CreateDirectory(Path.Combine(fx.BackupRoot, "20261002-120000"));
        var plan = await fx.PlanAsync(fx.CreateFirstGame());

        var result = fx.CreateService().Import(plan);

        Assert.Equal("20261002-120000-2", result.BackupId);
    }

    internal static ImportJournal ReadJournal(ImportResult result) =>
        ImportJournal.Parse(File.ReadAllBytes(Path.Combine(result.BackupPath!, "journal.json")));
}
