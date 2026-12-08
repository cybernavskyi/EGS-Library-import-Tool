using System.Reflection;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;

namespace EgsLibraryImporter.Core.Tests;

/// <summary><see cref="BackupInfo.GameEntries"/>: the journal's games as data, next to the unchanged text lines.</summary>
public sealed class BackupGameEntriesTests
{
    [Fact]
    public async Task AfterImport_ListsTheGameAsData()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var import = fx.CreateService().Import(plan);
        Assert.Equal(ImportOutcome.Completed, import.Outcome);

        var backup = Assert.Single(fx.CreateService().ListBackups());

        var game = Assert.Single(backup.GameEntries);
        Assert.Equal(dir, game.Directory);
        Assert.Equal("Test Game", game.Title);
        Assert.Equal(ScanFixture.App, game.ArtifactId);
        Assert.Equal(ScanFixture.Guid1, game.InstallationId);
        Assert.Equal(JournalGameStatus.Imported, game.Status);
        Assert.Null(game.UndoneAt);
        Assert.False(game.IsUndone);
        Assert.Empty(game.Leftovers);
        Assert.Equal(new[] { $"Test Game [Imported] {dir}" }, backup.Games);
    }

    [Fact]
    public async Task AfterReplacement_ListsTheLeftoverWithItsMeasurement()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var first = fx.CreateFirstGame();
        var dir = fx.CreateSecondGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(first, dir));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);

        var backup = Assert.Single(fx.CreateService().ListBackups());

        Assert.Equal(2, backup.GameEntries.Count);
        Assert.Empty(backup.GameEntries[0].Leftovers);
        var game = backup.GameEntries[1];
        Assert.Equal(dir, game.Directory);
        Assert.Equal("app-two", game.ArtifactId);
        Assert.Equal(ScanFixture.Guid2, game.InstallationId);
        Assert.Equal(JournalGameStatus.Imported, game.Status);
        var leftover = Assert.Single(game.Leftovers);
        Assert.Equal(oldDir, leftover.Path);
        Assert.Equal(ImportFixture.OldFolderContent.Files, leftover.FileCount);
        Assert.Equal(ImportFixture.OldFolderContent.Bytes, leftover.TotalBytes);
        Assert.False(leftover.IsLowerBound);
        Assert.Null(leftover.CleanedUpAt);
        Assert.False(leftover.IsCleanedUp);
        Assert.Equal(1, backup.LeftoverCount);
        Assert.Equal(new[] { $"Test Game [Imported] {first}", $"Second Game [Imported] {dir}" }, backup.Games);
    }

    [Fact]
    public async Task LeftoverCountedOnlyUpToTheLimit_IsMarkedAsLowerBound()
    {
        using var fx = new ImportFixture();
        fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        fx.EditJournal(import.BackupId!, j => j.Games[0].Leftovers[0].IsLowerBound = true);

        var leftover = Assert.Single(Assert.Single(Assert.Single(fx.CreateService().ListBackups()).GameEntries).Leftovers);

        Assert.True(leftover.IsLowerBound);
    }

    [Fact]
    public async Task AfterRollback_GameIsMarkedUndoneWithTheTime()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));
        fx.Time.Now = fx.Time.Now.AddMinutes(5);
        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Rollback(import.BackupId!).Outcome);

        var backup = Assert.Single(fx.CreateService().ListBackups());

        var game = Assert.Single(backup.GameEntries);
        Assert.Equal(JournalGameStatus.Imported, game.Status);
        Assert.True(game.IsUndone);
        Assert.Equal(new DateTimeOffset(2026, 10, 2, 12, 5, 0, TimeSpan.Zero), game.UndoneAt);
        Assert.Equal(new[] { $"Test Game [Imported, undone] {dir}" }, backup.Games);
    }

    [Fact]
    public async Task AfterCleanup_LeftoverIsMarkedCleanedUpWithTheTime()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        var gamesBefore = Assert.Single(fx.CreateService().ListBackups()).Games;
        fx.Time.Now = fx.Time.Now.AddMinutes(7);
        Assert.Equal(CleanupItemStatus.Recycled, Assert.Single(fx.CreateService().CleanupLeftovers(import.BackupId!).Items).Status);

        var backup = Assert.Single(fx.CreateService().ListBackups());

        var game = Assert.Single(backup.GameEntries);
        Assert.False(game.IsUndone);
        var leftover = Assert.Single(game.Leftovers);
        Assert.Equal(oldDir, leftover.Path);
        Assert.True(leftover.IsCleanedUp);
        Assert.Equal(new DateTimeOffset(2026, 10, 2, 12, 7, 0, TimeSpan.Zero), leftover.CleanedUpAt);
        Assert.Equal(gamesBefore, backup.Games);
    }

    [Fact]
    public async Task OnlyARecycledCleanupRecordOfTheSameFolderCounts()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        var at = new DateTimeOffset(2026, 10, 3, 8, 0, 0, TimeSpan.Zero);
        fx.EditJournal(import.BackupId!, j =>
        {
            j.Cleanups.Add(new JournalCleanup { At = at, Path = oldDir, Status = nameof(CleanupItemStatus.Refused), Reason = "Refused for the test." });
            j.Cleanups.Add(new JournalCleanup { At = at, Path = oldDir + "-other", Status = nameof(CleanupItemStatus.Recycled) });
        });

        Assert.False(OnlyLeftover(fx).IsCleanedUp);

        // The same folder written with another case and a trailing separator is the same folder.
        fx.EditJournal(import.BackupId!, j =>
            j.Cleanups.Add(new JournalCleanup { At = at.AddHours(1), Path = oldDir.ToUpperInvariant() + "\\", Status = nameof(CleanupItemStatus.Recycled) }));

        var leftover = OnlyLeftover(fx);
        Assert.True(leftover.IsCleanedUp);
        Assert.Equal(at.AddHours(1), leftover.CleanedUpAt);

        static BackupLeftoverInfo OnlyLeftover(ImportFixture fx) =>
            Assert.Single(Assert.Single(Assert.Single(fx.CreateService().ListBackups()).GameEntries).Leftovers);
    }

    [Fact]
    public async Task UnreadableJournal_HasNoEntries_OtherFieldsAsBefore()
    {
        using var fx = new ImportFixture();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateFirstGame()));
        File.WriteAllText(fx.JournalPath(import.BackupId!), "{ not json");

        var backup = Assert.Single(fx.CreateService().ListBackups());

        Assert.Empty(backup.GameEntries);
        Assert.Empty(backup.Games);
        Assert.Equal(import.BackupId, backup.Id);
        Assert.Equal(import.BackupPath, backup.Path);
        Assert.NotNull(backup.Error);
        Assert.True(backup.IsPossiblyInterrupted);
        Assert.Null(backup.Outcome);
        Assert.Null(backup.CreatedAt);
        Assert.Equal(0, backup.GameCount);
    }

    [Fact]
    public async Task TwoRecycledRecordsOfTheSameFolder_TheFirstInJournalOrderCounts()
    {
        using var fx = new ImportFixture();
        var (_, oldDir) = fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        var later = new DateTimeOffset(2026, 10, 3, 10, 0, 0, TimeSpan.Zero);
        var earlier = new DateTimeOffset(2026, 10, 3, 8, 0, 0, TimeSpan.Zero);
        fx.EditJournal(import.BackupId!, j =>
        {
            j.Cleanups.Add(new JournalCleanup { At = later, Path = oldDir, Status = nameof(CleanupItemStatus.Recycled) });
            j.Cleanups.Add(new JournalCleanup { At = earlier, Path = oldDir, Status = nameof(CleanupItemStatus.Recycled) });
        });

        var leftover = Assert.Single(Assert.Single(Assert.Single(fx.CreateService().ListBackups()).GameEntries).Leftovers);

        Assert.Equal(later, leftover.CleanedUpAt);
    }

    [Fact]
    public async Task AfterRecovery_KeptGameAndUndoneGame()
    {
        using var fx = new ImportFixture();
        fx.AddReplaceableSecondGameEntry();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var plan = await fx.PlanAsync(first, second);
        var service = fx.CreateService();
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == ImportStep.RecycleReplacedEntry)
            {
                throw new SimulatedCrashException();
            }
        };
        Assert.Throws<SimulatedCrashException>(() => service.Import(plan));
        var id = Assert.Single(fx.CreateService().FindIncompleteImports()).Id;
        Assert.Equal(JournalGameStatus.Applying, Assert.Single(fx.CreateService().ListBackups()).GameEntries[1].Status);
        fx.Time.Now = fx.Time.Now.AddMinutes(9);

        Assert.Equal(RollbackOutcome.Completed, fx.CreateService().Recover(id).Outcome);

        var backup = Assert.Single(fx.CreateService().ListBackups());
        Assert.Equal(2, backup.GameEntries.Count);
        var kept = backup.GameEntries[0];
        Assert.Equal(first, kept.Directory);
        Assert.Equal(JournalGameStatus.Imported, kept.Status);
        Assert.Null(kept.UndoneAt);
        var undone = backup.GameEntries[1];
        Assert.Equal(second, undone.Directory);
        Assert.Equal(JournalGameStatus.Failed, undone.Status);
        Assert.True(undone.IsUndone);
        Assert.Equal(new DateTimeOffset(2026, 10, 2, 12, 9, 0, TimeSpan.Zero), undone.UndoneAt);
        Assert.Empty(undone.Leftovers);
        Assert.Equal(new[] { $"Test Game [Imported] {first}", $"Second Game [Failed, undone] {second}" }, backup.Games);
    }

    [Fact]
    public async Task GameWithoutTitle_HasNullTitle_TextLineUsesTheArtifactId()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var import = fx.CreateService().Import(await fx.PlanAsync(dir));
        fx.EditJournal(import.BackupId!, j => j.Games[0].Title = null);

        var backup = Assert.Single(fx.CreateService().ListBackups());

        Assert.Null(Assert.Single(backup.GameEntries).Title);
        Assert.Equal(new[] { $"app-game [Imported] {dir}" }, backup.Games);
    }

    [Fact]
    public async Task FailedGameWithRollbackProblems_SetsHasRollbackProblems()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        fx.RecycleBin.FailWhen = path => path.EndsWith(".egi", StringComparison.OrdinalIgnoreCase);
        var service = fx.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.ReplaceRevision)
            {
                throw new IOException("Injected revision failure");
            }
        };
        var import = service.Import(plan);
        Assert.Equal(ImportOutcome.Failed, import.Outcome);

        var backup = Assert.Single(fx.CreateService().ListBackups());
        var game = Assert.Single(backup.GameEntries);
        Assert.Equal(JournalGameStatus.Failed, game.Status);
        Assert.False(game.IsUndone);
        Assert.True(game.HasRollbackProblems);

        // When rollback problems are empty, HasRollbackProblems is false.
        fx.EditJournal(import.BackupId!, j => j.Games[0].RollbackProblems.Clear());
        var cleared = Assert.Single(Assert.Single(fx.CreateService().ListBackups()).GameEntries);
        Assert.False(cleared.HasRollbackProblems);
    }

    [Fact]
    public async Task DefaultAppVersion_MatchesRootDirectoryBuildProps()
    {
        Assert.Equal("2.1.0", ImportSettings.DefaultAppVersion.Split('+')[0]);

        var presentationVersion = typeof(MainViewModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        Assert.NotNull(presentationVersion);
        Assert.Equal("2.1.0", presentationVersion.Split('+')[0]);

        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var plan = await fx.PlanAsync(dir);
        var service = new ImportService(fx.Settings with { AppVersion = ImportSettings.DefaultAppVersion }, fx.Services);
        var import = service.Import(plan);
        Assert.Equal(ImportOutcome.Completed, import.Outcome);

        var backup = Assert.Single(service.ListBackups());
        Assert.NotNull(backup.AppVersion);
        Assert.Equal("2.1.0", backup.AppVersion.Split('+')[0]);
    }
}
