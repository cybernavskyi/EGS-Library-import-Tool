using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.History;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class HistoryTests
{
    private static readonly DateTime ImportTime = new(2026, 10, 2, 12, 0, 0);

    [Fact]
    public async Task AfterAnImport_TheImportCanBeUndone()
    {
        using var fx = new PresentationFixture();
        var first = fx.Import.CreateFirstGame();
        var second = fx.Import.CreateSecondGame();
        var result = await fx.Import.ImportAsync(first, second);
        var undone = new List<string>();
        var history = CreateHistory(fx, undone);
        Assert.Equal(HistoryLoadStatus.NotLoaded, history.LoadStatus);
        Assert.False(history.IsEmpty);

        await history.RefreshCommand.ExecuteAsync();

        Assert.Equal(HistoryLoadStatus.Loaded, history.LoadStatus);
        var item = Assert.Single(history.Items);
        Assert.Equal(result.BackupId, item.BackupId);
        Assert.Equal(ImportTime, item.LocalTime);
        Assert.Equal(UiText.FormatTime(ImportTime), item.TimeText);
        Assert.Equal(UiText.HistoryItemTitle(item.TimeText), item.Title);
        Assert.Equal(JournalOutcome.Completed, item.Outcome);
        Assert.Equal(UiText.JournalOutcomeText(JournalOutcome.Completed), item.OutcomeText);
        Assert.False(item.IsUnreadable);
        Assert.False(item.IsInterrupted);
        Assert.True(item.CanUndo);
        Assert.Null(item.Note);
        Assert.Equal(2, item.AddedNotUndoneCount);
        Assert.Equal(UiText.HistoryGamesSummary(2, 2, 0), item.GamesSummary);
        Assert.Equal(new[] { first, second }.Order(), item.Games.Select(g => g.Folder).Order());
        Assert.All(item.Games, g =>
        {
            Assert.Equal(JournalGameStatus.Imported, g.Status);
            Assert.Equal(UiText.JournalGameStatusText(JournalGameStatus.Imported), g.StatusText);
            Assert.False(g.IsUndone);
            Assert.Null(g.UndoneText);
        });
        Assert.Equal(0, item.LeftoverCount);
        Assert.Null(item.LeftoversText);
        Assert.Same(item, history.LatestUndoable);
        Assert.True(history.HasUndoable);
        Assert.Equal(UiText.LatestUndoableText(item.TimeText, 2), history.LatestUndoableText);

        Assert.True(history.UndoCommand.CanExecute(item));
        Assert.False(history.UndoCommand.CanExecute(null));
        await history.UndoCommand.ExecuteAsync(item);
        Assert.Equal(new[] { result.BackupId }, undone);
    }

    [Fact]
    public async Task AfterAnUndo_TheGamesAreMarkedAndNothingIsLeftToUndo()
    {
        using var fx = new PresentationFixture();
        var first = fx.Import.CreateFirstGame();
        var second = fx.Import.CreateSecondGame();
        var result = await fx.Import.ImportAsync(first, second);
        fx.Import.Time.Now = fx.Import.Time.Now.AddMinutes(30);
        Assert.Equal(RollbackOutcome.Completed, fx.Import.CreateService().Rollback(result.BackupId!).Outcome);
        var history = CreateHistory(fx);

        await history.RefreshAsync();

        var item = Assert.Single(history.Items);
        Assert.False(item.CanUndo);
        Assert.Equal(0, item.AddedNotUndoneCount);
        Assert.Equal(UiText.HistoryGamesSummary(2, 2, 2), item.GamesSummary);
        Assert.All(item.Games, g =>
        {
            Assert.True(g.IsUndone);
            Assert.Equal(UiText.HistoryUndoneText(UiText.FormatTime(ImportTime.AddMinutes(30))), g.UndoneText);
        });
        Assert.Null(history.LatestUndoable);
        Assert.False(history.HasUndoable);
        Assert.Null(history.LatestUndoableText);
        Assert.False(history.UndoCommand.CanExecute(item));
    }

    [Fact]
    public async Task InterruptedImport_IsMarked_AndCannotBeUndoneFromTheList()
    {
        using var fx = new PresentationFixture();
        var result = await fx.Import.ImportAsync(fx.Import.CreateFirstGame());
        fx.Import.EditJournal(result.BackupId!, j => j.Outcome = JournalOutcome.Applying);
        var history = CreateHistory(fx);

        await history.RefreshAsync();

        var item = Assert.Single(history.Items);
        Assert.True(item.IsInterrupted);
        Assert.False(item.IsUnreadable);
        Assert.False(item.CanUndo);
        Assert.Equal(1, item.AddedNotUndoneCount);
        Assert.Equal(UiText.JournalOutcomeText(JournalOutcome.Applying), item.OutcomeText);
        Assert.Equal(UiText.HistoryInterruptedText, item.Note);
        Assert.Null(history.LatestUndoable);
        Assert.False(history.UndoCommand.CanExecute(item));
    }

    [Fact]
    public async Task UnreadableRecord_IsListed_AndCannotBeUndone()
    {
        using var fx = new PresentationFixture();
        var folder = Path.Combine(fx.Import.BackupRoot, "20261001-090000");
        Directory.CreateDirectory(Path.Combine(folder, "registry"));
        File.WriteAllText(Path.Combine(folder, "journal.json"), "{ not json");
        var history = CreateHistory(fx);

        await history.RefreshAsync();

        var item = Assert.Single(history.Items);
        Assert.True(item.IsUnreadable);
        Assert.False(item.IsInterrupted);
        Assert.False(item.CanUndo);
        Assert.Null(item.Outcome);
        Assert.Equal(UiText.HistoryUnreadableTitle, item.OutcomeText);
        Assert.Equal(UiText.HistoryUnreadableText, item.Note);
        Assert.Equal(new DateTime(2026, 10, 1, 9, 0, 0), item.LocalTime);
        Assert.Empty(item.Games);
        Assert.Contains(folder, item.Details, StringComparison.Ordinal);
        Assert.Null(history.LatestUndoable);
        Assert.False(history.UndoCommand.CanExecute(item));
    }

    [Fact]
    public async Task LatestUndoable_IsTheNewestImportThatCanBeUndone()
    {
        using var fx = new PresentationFixture();
        var older = await fx.Import.ImportAsync(fx.Import.CreateFirstGame());
        fx.Import.Time.Now = fx.Import.Time.Now.AddHours(1);
        var newer = await fx.Import.ImportAsync(fx.Import.CreateSecondGame());
        Assert.NotEqual(older.BackupId, newer.BackupId);
        var history = CreateHistory(fx);

        await history.RefreshAsync();
        Assert.Equal(new[] { newer.BackupId, older.BackupId }, history.Items.Select(i => i.BackupId));
        Assert.Equal(newer.BackupId, history.LatestUndoable!.BackupId);

        // The newest one is undone: the older one is now the latest that can be undone.
        Assert.Equal(RollbackOutcome.Completed, fx.Import.CreateService().Rollback(newer.BackupId!).Outcome);
        await history.RefreshAsync();
        Assert.Equal(older.BackupId, history.LatestUndoable!.BackupId);

        // An interrupted newest import is skipped as well.
        fx.Import.EditJournal(newer.BackupId!, j => j.Outcome = JournalOutcome.Applying);
        await history.RefreshAsync();
        Assert.True(history.Items[0].IsInterrupted);
        Assert.Equal(older.BackupId, history.LatestUndoable!.BackupId);
    }

    [Fact]
    public async Task UndoIsUnavailable_WhileAnotherOperationWaits()
    {
        using var fx = new PresentationFixture();
        await fx.Import.ImportAsync(fx.Import.CreateFirstGame());
        var allowed = false;
        var undone = new List<string>();
        var history = CreateHistory(fx, undone, () => allowed);
        await history.RefreshAsync();
        var item = Assert.Single(history.Items);

        Assert.False(history.UndoCommand.CanExecute(item));
        await history.UndoAsync(item);
        Assert.Empty(undone);

        allowed = true;
        Assert.True(history.UndoCommand.CanExecute(item));
    }

    [Fact]
    public async Task FailedLoad_BecomesAMessage()
    {
        using var fx = new PresentationFixture();
        var notifications = new NotificationCenter();
        var history = new ImportHistoryViewModel(
            () => throw new InvalidOperationException("No backups"),
            fx.Import.Time,
            new BusyTracker(),
            notifications,
            _ => Task.CompletedTask,
            () => true);

        await history.RefreshAsync();

        Assert.Equal(HistoryLoadStatus.Failed, history.LoadStatus);
        Assert.True(history.LoadFailed);
        Assert.False(history.HasItems);
        Assert.False(history.IsEmpty);
        Assert.Null(history.LatestUndoable);
        var notice = Assert.Single(notifications.Items);
        Assert.Equal(UiText.HistoryLoadFailed(new InvalidOperationException()).Title, notice.Title);
        Assert.Contains("No backups", notice.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Initialize_LoadsTheHistory()
    {
        using var fx = new PresentationFixture();
        await fx.Import.ImportAsync(fx.Import.CreateFirstGame());
        var main = fx.CreateMain();

        await main.InitializeAsync();

        Assert.Equal(HistoryLoadStatus.Loaded, main.History.LoadStatus);
        Assert.NotNull(main.History.LatestUndoable);
        Assert.True(main.UndoLatestImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task FailedImportWithRollbackProblems_CanBeUndone_AndIsPickedAsLatestUndoable()
    {
        using var fx = new PresentationFixture();
        var dir = fx.Import.CreateFirstGame();
        var plan = await fx.Import.PlanAsync(dir);
        fx.Import.RecycleBin.FailWhen = path => path.EndsWith(".egi", StringComparison.OrdinalIgnoreCase);
        var service = fx.Import.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.ReplaceRevision)
            {
                throw new IOException("Injected revision failure");
            }
        };
        var result = service.Import(plan);
        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        var undone = new List<string>();
        var history = CreateHistory(fx, undone);

        await history.RefreshAsync();

        var item = Assert.Single(history.Items);
        Assert.True(item.CanUndo);
        Assert.Equal(0, item.AddedNotUndoneCount);
        Assert.Equal(1, item.FailedNeedsUndoCount);
        Assert.Same(item, history.LatestUndoable);
        Assert.True(history.HasUndoable);
        Assert.Equal(UiText.LatestUndoableText(item.TimeText, 0, 1), history.LatestUndoableText);
        Assert.DoesNotContain("0 games", history.LatestUndoableText!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(UiText.HistoryGamesSummary(0, 1, 0, 1), item.GamesSummary);
        Assert.DoesNotContain("0 of", item.GamesSummary!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0 games", item.GamesSummary!, StringComparison.OrdinalIgnoreCase);
        Assert.True(history.UndoCommand.CanExecute(item));
        await history.UndoCommand.ExecuteAsync(item);
        Assert.Equal(new[] { result.BackupId }, undone);

        // Once the partial changes are actually undone by a rollback, the backup is no longer undoable.
        fx.Import.RecycleBin.FailWhen = null;
        Assert.Equal(RollbackOutcome.Completed, fx.Import.CreateService().Rollback(result.BackupId!).Outcome);
        await history.RefreshAsync();

        var afterUndo = Assert.Single(history.Items);
        Assert.False(afterUndo.CanUndo);
        Assert.Equal(0, afterUndo.FailedNeedsUndoCount);
        Assert.Null(history.LatestUndoable);
        Assert.False(history.UndoCommand.CanExecute(afterUndo));
    }

    [Fact]
    public async Task FailedImportWithoutRollbackProblems_CannotBeUndone()
    {
        using var fx = new PresentationFixture();
        var dir = fx.Import.CreateFirstGame();
        var plan = await fx.Import.PlanAsync(dir);
        var service = fx.Import.CreateService();
        service.FaultInjection = (step, _) =>
        {
            if (step == ImportStep.RenameEgi)
            {
                throw new IOException("Injected failure");
            }
        };
        var result = service.Import(plan);
        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        var history = CreateHistory(fx);

        await history.RefreshAsync();

        var item = Assert.Single(history.Items);
        Assert.False(item.CanUndo);
        Assert.Equal(0, item.AddedNotUndoneCount);
        Assert.Equal(0, item.FailedNeedsUndoCount);
        Assert.Null(history.LatestUndoable);
    }

    private static ImportHistoryViewModel CreateHistory(PresentationFixture fx, List<string>? undone = null, Func<bool>? canStartUndo = null) => new(
        fx.Dependencies.CreateImportService,
        fx.Import.Time,
        new BusyTracker(),
        new NotificationCenter(),
        id =>
        {
            undone?.Add(id);
            return Task.CompletedTask;
        },
        canStartUndo ?? (() => true));
}
