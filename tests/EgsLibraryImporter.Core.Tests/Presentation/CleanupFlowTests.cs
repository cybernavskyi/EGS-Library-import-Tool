using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Cleanup;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class CleanupFlowTests
{
    [Fact]
    public async Task LeftoverFromTheImportResult_IsShownWithItsSize_AndMovedToTheRecycleBin()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        var import = main.ImportFlow;
        Assert.True(import.HasLeftovers);
        Assert.Equal(UiText.LeftoversText, import.LeftoversText);
        Assert.Equal(backupId, import.CleanupBackupId);
        Assert.True(import.CanCleanUpLeftovers);
        Assert.True(import.CleanUpLeftoversCommand.CanExecute(null));
        var flow = main.CleanupFlow;
        var states = new ValueRecorder<OperationFlowState>(flow, nameof(OperationFlowViewModel.State), () => flow.State);
        var progress = new ValueRecorder<string?>(flow, nameof(OperationFlowViewModel.ProgressText), () => flow.ProgressText);

        await import.CleanUpLeftoversCommand.ExecuteAsync();

        // One panel at a time: the import result made room for the cleanup.
        Assert.Equal(ImportFlowState.None, import.State);
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.False(main.IsBusy);
        Assert.Equal(backupId, flow.TargetId);
        Assert.Equal(UiText.CleanupConfirmTitle(1), flow.StatusTitle);
        Assert.Equal(UiText.CleanupConfirmText, flow.StatusText);
        Assert.Equal(1, flow.MovableCount);
        var (files, bytes) = ImportFixture.OldFolderContent;
        var planned = Assert.Single(flow.PlannedFolders);
        Assert.Equal(oldDir, planned.Path);
        Assert.True(planned.WillBeMoved);
        Assert.Equal(files, planned.FileCount);
        Assert.Equal(bytes, planned.TotalBytes);
        Assert.Equal(UiText.CleanupSizeText(files, bytes, isLowerBound: false), planned.SizeText);
        Assert.Equal(UiText.CleanupItemStatusText(CleanupItemStatus.Planned), planned.StatusText);
        Assert.Null(planned.ReasonText);
        Assert.Contains(UiText.CleanupLargeFolderNote, flow.ConfirmationNotes);
        Assert.True(flow.CanConfirm);
        Assert.True(Directory.Exists(oldDir));
        Assert.Empty(fx.Import.RecycleBin.Recycled);

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(
            new[] { OperationFlowState.Checking, OperationFlowState.Confirming, OperationFlowState.Running, OperationFlowState.Finished },
            states.Values);
        var texts = progress.Values.Where(t => t is not null).ToList();
        Assert.Contains(texts, t => t!.StartsWith("Moving folder 1 of 1", StringComparison.Ordinal));
        Assert.Equal(CleanupSummaryKind.AllMoved, flow.SummaryKind);
        Assert.Equal(UiText.CleanupSummaryTitle(CleanupSummaryKind.AllMoved), flow.StatusTitle);
        Assert.Equal(UiText.CleanupSummaryText(CleanupSummaryKind.AllMoved), flow.StatusText);
        Assert.Empty(flow.ResultNotes);
        Assert.Equal(NotificationSeverity.Success, flow.StatusSeverity);
        var moved = Assert.Single(flow.FolderResults);
        Assert.True(moved.WasMoved);
        Assert.True(moved.WasShownAsMovable);
        Assert.False(moved.IsUnconfirmed);
        Assert.False(moved.IsMovePending);
        Assert.Equal(UiText.CleanupItemStatusText(CleanupItemStatus.Recycled), moved.StatusText);
        Assert.False(Directory.Exists(oldDir));
        Assert.Equal(oldDir, Assert.Single(fx.Import.RecycleBin.RecycledPaths));

        // The history now shows the old folder as moved.
        Assert.False(main.IsBusy);
        var history = Assert.Single(main.History.Items);
        Assert.Equal(1, history.CleanedUpLeftoverCount);
        Assert.Equal(0, history.CleanableLeftoverCount);
        Assert.False(history.CanCleanUp);
        Assert.Equal(UiText.HistoryLeftoversText(1, 1), history.LeftoversText);
        Assert.False(main.History.CleanUpCommand.CanExecute(history));
        Assert.True(Assert.Single(main.Scan.Games).IsAlreadyRegistered);
    }

    [Fact]
    public async Task LeftoverFromTheHistory_CanBeCheckedAndCancelled_WithoutAChange()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        main.ImportFlow.CloseCommand.Execute(null);
        var item = Assert.Single(main.History.Items);
        Assert.Equal(1, item.CleanableLeftoverCount);
        Assert.True(item.CanCleanUp);
        Assert.Equal(UiText.CleanUpLeftoversButton, main.History.CleanUpButtonText);
        Assert.True(main.History.CleanUpCommand.CanExecute(item));
        var journal = File.ReadAllBytes(fx.Import.JournalPath(backupId));

        await main.History.CleanUpCommand.ExecuteAsync(item);

        var flow = main.CleanupFlow;
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.Equal(oldDir, Assert.Single(flow.PlannedFolders).Path);
        flow.CancelCommand.Execute(null);

        Assert.Equal(OperationFlowState.None, flow.State);
        Assert.Empty(flow.PlannedFolders);
        Assert.True(Directory.Exists(oldDir));
        Assert.Empty(fx.Import.RecycleBin.Recycled);
        Assert.Equal(journal, File.ReadAllBytes(fx.Import.JournalPath(backupId)));
        Assert.True(main.History.CleanUpCommand.CanExecute(item));
    }

    [Fact]
    public async Task FolderThatIsAJunction_IsRefusedWithItsReason_AndStays()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows junction test.");
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        Directory.Move(oldDir, oldDir + "-real");
        TestJunction.Create(oldDir, oldDir + "-real");
        var flow = main.CleanupFlow;

        await main.StartCleanupAsync(backupId);

        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.True(flow.HasNothingToDo);
        Assert.False(flow.CanConfirm);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        Assert.Equal(UiText.CleanupNothingMovableTitle, flow.StatusTitle);
        Assert.Equal(UiText.CleanupNothingMovableText, flow.StatusText);
        var folder = Assert.Single(flow.PlannedFolders);
        Assert.Equal(CleanupItemStatus.Refused, folder.Status);
        Assert.Equal(CleanupRefusalKind.ReparsePoint, folder.RefusalKind);
        Assert.Equal(UiText.CleanupItemStatusText(CleanupItemStatus.Refused), folder.StatusText);
        Assert.Equal(UiText.CleanupRefusalText(CleanupRefusalKind.ReparsePoint), folder.ReasonText);
        Assert.Null(folder.SizeText);
        await flow.ConfirmAsync();
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.True(Directory.Exists(oldDir + "-real"));
        Assert.Empty(fx.Import.RecycleBin.Recycled);
    }

    [Fact]
    public async Task RunningLauncher_IsTheReasonOnTheCheck_AndAfterClosingItTheFolderCanBeMoved()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();
        var flow = main.CleanupFlow;

        await main.StartCleanupAsync(backupId);

        Assert.True(flow.HasNothingToDo);
        var folder = Assert.Single(flow.PlannedFolders);
        Assert.Equal(CleanupRefusalKind.LauncherRunning, folder.RefusalKind);
        Assert.Equal(UiText.CleanupRefusalText(CleanupRefusalKind.LauncherRunning), folder.ReasonText);
        Assert.True(Directory.Exists(oldDir));

        fx.Launcher.SetRunning();
        await main.RefreshLauncherAsync();
        Assert.True(flow.CheckAgainCommand.CanExecute(null));
        await flow.CheckAgainCommand.ExecuteAsync();
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.True(Assert.Single(flow.PlannedFolders).WillBeMoved);
        Assert.True(flow.CanConfirm);
    }

    [Fact]
    public async Task LauncherStartedDuringTheConfirmation_BlocksIt()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        var flow = main.CleanupFlow;
        await main.StartCleanupAsync(backupId);
        Assert.True(flow.CanConfirm);
        Assert.Equal(ImportBlocker.None, flow.ConfirmBlocker);

        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();

        Assert.Equal(ImportBlocker.LauncherRunning, flow.ConfirmBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.LauncherRunning), flow.ConfirmUnavailableReason);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        await flow.ConfirmAsync();
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.True(Directory.Exists(oldDir));

        // A launcher that was not checked blocks it as well.
        fx.Launcher.ThrowOnQuery = new InvalidOperationException("Check failed");
        await main.RefreshLauncherAsync();
        Assert.Equal(ImportBlocker.LauncherCheckFailed, flow.ConfirmBlocker);
    }

    [Fact]
    public async Task LauncherStartedRightBeforeTheMove_IsAFolderRefusal_AndTheFolderStays()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        var flow = main.CleanupFlow;
        await main.StartCleanupAsync(backupId);
        Assert.True(flow.CanConfirm);

        // Started after the last check of the window: only the core sees it.
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(CleanupSummaryKind.NothingMoved, flow.SummaryKind);
        Assert.Equal(UiText.CleanupSummaryTitle(CleanupSummaryKind.NothingMoved), flow.StatusTitle);
        var folder = Assert.Single(flow.FolderResults);
        Assert.Equal(CleanupItemStatus.Refused, folder.Status);
        Assert.Equal(UiText.CleanupRefusalText(CleanupRefusalKind.LauncherRunning), folder.ReasonText);
        Assert.Equal(new[] { UiText.CleanupShownButNotMovedNote(1) }, flow.ResultNotes);
        Assert.True(Directory.Exists(oldDir));
        Assert.True(Assert.Single(main.History.Items).CanCleanUp);
    }

    [Fact]
    public async Task RecycleBinFailure_IsShownAsNotMoved_AndTheFolderStays()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        fx.Import.RecycleBin.FailWhen = path => string.Equals(path, oldDir, StringComparison.OrdinalIgnoreCase);
        var flow = main.CleanupFlow;

        await main.StartCleanupAsync(backupId);
        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(CleanupSummaryKind.NothingMoved, flow.SummaryKind);
        Assert.Equal(NotificationSeverity.Warning, flow.StatusSeverity);
        var folder = Assert.Single(flow.FolderResults);
        Assert.Equal(CleanupItemStatus.Failed, folder.Status);
        Assert.False(folder.IsMovePending);
        Assert.Equal(UiText.CleanupItemStatusText(CleanupItemStatus.Failed), folder.StatusText);
        Assert.Equal(UiText.CleanupFailedText, folder.ReasonText);
        Assert.Equal(new[] { UiText.CleanupShownButNotMovedNote(1) }, flow.ResultNotes);
        Assert.Contains(UiText.CleanupShownButNotMovedNote(1), flow.StatusText, StringComparison.Ordinal);
        Assert.Contains("Injected", folder.Details, StringComparison.Ordinal);
        Assert.True(Directory.Exists(oldDir));
        var history = Assert.Single(main.History.Items);
        Assert.Equal(0, history.CleanedUpLeftoverCount);
        Assert.True(history.CanCleanUp);
    }

    [Fact]
    public async Task UnconfirmedMove_HasItsOwnText()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        fx.Import.RecycleBin.ThrowWhen = path =>
        {
            if (!string.Equals(path, oldDir, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            Directory.Move(oldDir, Path.Combine(fx.Import.Scan.Root, "gone-folder"));
            return new RecycleBinException(RecycleBinErrorKind.DeletedUnconfirmed, "Injected: gone.");
        };
        var flow = main.CleanupFlow;

        await main.StartCleanupAsync(backupId);
        await flow.ConfirmCommand.ExecuteAsync();

        var folder = Assert.Single(flow.FolderResults);
        Assert.Equal(CleanupItemStatus.Recycled, folder.Status);
        Assert.True(folder.IsUnconfirmed);
        Assert.Equal(UiText.CleanupUnconfirmedStatusText, folder.StatusText);
        Assert.Equal(UiText.CleanupUnconfirmedText, folder.ReasonText);
        Assert.NotEqual(UiText.CleanupItemStatusText(CleanupItemStatus.Recycled), folder.StatusText);

        // Not a clean success: the whole result is a warning with its own text.
        Assert.Equal(CleanupSummaryKind.MovedUnconfirmed, flow.SummaryKind);
        Assert.Equal(UiText.CleanupSummaryTitle(CleanupSummaryKind.MovedUnconfirmed), flow.StatusTitle);
        Assert.Equal(new[] { UiText.CleanupUnconfirmedNote(1) }, flow.ResultNotes);
        Assert.Contains(UiText.CleanupUnconfirmedNote(1), flow.StatusText, StringComparison.Ordinal);
        Assert.Equal(NotificationSeverity.Warning, flow.StatusSeverity);
    }

    [Fact]
    public async Task MoveThatWindowsDidNotFinish_IsPending_NotAFailure_AndTheFolderStays()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        fx.Import.RecycleBin.ThrowWhen = path => string.Equals(path, oldDir, StringComparison.OrdinalIgnoreCase)
            ? new RecycleBinException(RecycleBinErrorKind.Timeout, "Injected: timed out.")
            : null;
        var flow = main.CleanupFlow;

        await main.StartCleanupAsync(backupId);
        await flow.ConfirmCommand.ExecuteAsync();

        var folder = Assert.Single(flow.FolderResults);
        Assert.Equal(CleanupItemStatus.Failed, folder.Status);
        Assert.True(folder.IsMovePending);
        Assert.False(folder.IsUnconfirmed);
        Assert.False(folder.WasMoved);
        Assert.Equal(UiText.CleanupPendingStatusText, folder.StatusText);
        Assert.Equal(UiText.CleanupPendingText, folder.ReasonText);
        Assert.Equal(CleanupSummaryKind.NothingMoved, flow.SummaryKind);
        Assert.Equal(new[] { UiText.CleanupPendingNote(1), UiText.CleanupShownButNotMovedNote(1) }, flow.ResultNotes);
        Assert.Contains(UiText.CleanupPendingNote(1), flow.StatusText, StringComparison.Ordinal);
        Assert.Equal(NotificationSeverity.Warning, flow.StatusSeverity);
        Assert.True(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task TheResultIsJudgedByFolders_NotByCounts()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateSecondGame();
        var (_, oldA) = fx.Import.AddReplaceableSecondGameEntry("0123456789ABCDEF0123456789ABCD0A", "SecondA");
        var (_, oldB) = fx.Import.AddReplaceableSecondGameEntry("0123456789ABCDEF0123456789ABCD0B", "SecondB");
        var main = await fx.CreateReadyMainAsync();
        Assert.Single(main.Scan.Games).IsSelected = true;
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(2, main.ImportFlow.Leftovers.Count);
        var backupId = main.ImportFlow.Result!.BackupId!;

        // On the check, folder A doesn't look like the old game (its game-name file is put aside): only B is shown.
        var mancpnA = Path.Combine(oldA, ".egstore", "0123456789ABCDEF0123456789ABCD0A.mancpn");
        var asideA = Path.Combine(oldA, "mancpn.aside");
        File.Move(mancpnA, asideA);
        var flow = main.CleanupFlow;
        await main.StartCleanupAsync(backupId);
        Assert.Equal(1, flow.MovableCount);
        Assert.Equal(oldB, Assert.Single(flow.PlannedFolders, f => f.WillBeMoved).Path, ignoreCase: true);

        // Before the move A becomes movable again and B can't be moved: one folder moved, as many as shown, but
        // not the one that was shown.
        File.Move(asideA, mancpnA);
        fx.Import.RecycleBin.FailWhen = path => string.Equals(path, oldB, StringComparison.OrdinalIgnoreCase);
        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(CleanupSummaryKind.PartlyMoved, flow.SummaryKind);
        Assert.NotEqual(CleanupSummaryKind.AllMoved, flow.SummaryKind);
        var a = flow.FolderResults.Single(f => string.Equals(f.Path, oldA, StringComparison.OrdinalIgnoreCase));
        var b = flow.FolderResults.Single(f => string.Equals(f.Path, oldB, StringComparison.OrdinalIgnoreCase));
        Assert.True(a.WasMoved);
        Assert.False(a.WasShownAsMovable);
        Assert.False(b.WasMoved);
        Assert.True(b.WasShownAsMovable);
        Assert.Equal(new[] { UiText.CleanupShownButNotMovedNote(1), UiText.CleanupNotShownButHandledNote(1) }, flow.ResultNotes);
        Assert.Contains(UiText.CleanupNotShownButHandledNote(1), flow.StatusText, StringComparison.Ordinal);
        Assert.Equal(NotificationSeverity.Warning, flow.StatusSeverity);
        Assert.False(Directory.Exists(oldA));
        Assert.True(Directory.Exists(oldB));
    }

    [Fact]
    public async Task RecordThatCouldNotBeSaved_IsSaidInTheMainText()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        var flow = main.CleanupFlow;
        await main.StartCleanupAsync(backupId);
        var journal = fx.Import.JournalPath(backupId);
        File.SetAttributes(journal, File.GetAttributes(journal) | FileAttributes.ReadOnly);
        try
        {
            await flow.ConfirmCommand.ExecuteAsync();
        }
        finally
        {
            File.SetAttributes(journal, File.GetAttributes(journal) & ~FileAttributes.ReadOnly);
        }

        Assert.NotNull(flow.Result!.Error);
        Assert.Equal(CleanupSummaryKind.AllMoved, flow.SummaryKind);
        Assert.Equal(new[] { UiText.CleanupRecordNotSavedNote }, flow.ResultNotes);
        Assert.Contains(UiText.CleanupRecordNotSavedNote, flow.StatusText, StringComparison.Ordinal);
        Assert.Equal(NotificationSeverity.Warning, flow.StatusSeverity);
        Assert.Contains(flow.Result.Error!, flow.StatusDetails, StringComparison.Ordinal);
        Assert.False(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task ImportWithoutOldFolders_HasNothingToMove_AndSaysWhy()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        var backupId = main.ImportFlow.Result!.BackupId!;
        Assert.False(main.ImportFlow.HasLeftovers);
        Assert.Null(main.ImportFlow.CleanupBackupId);
        Assert.False(main.ImportFlow.CleanUpLeftoversCommand.CanExecute(null));
        var item = Assert.Single(main.History.Items);
        Assert.False(item.CanCleanUp);
        Assert.False(main.History.CleanUpCommand.CanExecute(item));

        await main.StartCleanupAsync(backupId);

        var flow = main.CleanupFlow;
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.True(flow.HasNothingToDo);
        Assert.Equal(UiText.CleanupNothingRecordedTitle, flow.StatusTitle);
        Assert.Equal(UiText.CleanupNothingRecordedText, flow.StatusText);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task WholeRefusal_IsShownByItsCode()
    {
        using var fx = new PresentationFixture();
        var main = await fx.CreateReadyMainAsync();

        await main.StartCleanupAsync("20200101-000000");

        var flow = main.CleanupFlow;
        Assert.Equal(OperationFlowState.Refused, flow.State);
        Assert.Equal(CleanupRefusalKind.BackupNotFound, flow.RefusalKind);
        Assert.Equal(UiText.CleanupRefusalText(CleanupRefusalKind.BackupNotFound), flow.RefusalText);
        Assert.Equal(UiText.CleanupRefusedTitle, flow.StatusTitle);
        Assert.False(main.IsBusy);
    }

    [Fact]
    public async Task UnexpectedExceptionWhileMoving_DoesNotEscape()
    {
        using var fx = new PresentationFixture();
        var (main, oldDir, backupId) = await ImportReplacementAsync(fx);
        fx.Import.RecycleBin.ThrowWhen = path => string.Equals(path, oldDir, StringComparison.OrdinalIgnoreCase) ? new SimulatedCrashException() : null;
        var flow = main.CleanupFlow;

        await main.StartCleanupAsync(backupId);
        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(OperationFlowState.Finished, flow.State);
        Assert.Null(flow.Result);
        Assert.Null(flow.SummaryKind);
        Assert.Equal(UiText.CleanupUnexpectedTitle, flow.StatusTitle);
        Assert.Contains("Simulated crash", flow.StatusDetails, StringComparison.Ordinal);
        Assert.False(main.IsBusy);
        Assert.True(Directory.Exists(oldDir));
    }

    /// <summary>Imports "Second Game" so that it replaces an unfinished old entry whose folder stays as a leftover.</summary>
    internal static async Task<(MainViewModel Main, string OldDir, string BackupId)> ImportReplacementAsync(PresentationFixture fx)
    {
        fx.Import.CreateSecondGame();
        var (_, oldDir) = fx.Import.AddReplaceableSecondGameEntry();
        var main = await fx.CreateReadyMainAsync();
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(GameStatus.ConflictReplaceable, game.Status);
        game.IsSelected = true;
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(ImportOutcome.Completed, main.ImportFlow.Result!.Outcome);
        fx.Import.RecycleBin.Recycled.Clear();
        return (main, oldDir, main.ImportFlow.Result.BackupId!);
    }
}
