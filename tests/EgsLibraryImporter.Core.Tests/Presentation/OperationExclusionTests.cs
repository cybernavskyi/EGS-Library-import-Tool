using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Verification;

namespace EgsLibraryImporter.Core.Tests.Presentation;

/// <summary>One operation at a time, and one operation panel on the screen at a time.</summary>
public sealed class OperationExclusionTests
{
    private const string UnreadableId = "20261001-090000";

    [Fact]
    public async Task AnOperationWaitingForConfirmation_BlocksEveryOtherOne()
    {
        using var fx = new PresentationFixture();
        var (main, _, backupId) = await CleanupFlowTests.ImportReplacementAsync(fx);
        var folder = Path.Combine(fx.Import.BackupRoot, UnreadableId);
        Directory.CreateDirectory(Path.Combine(folder, "registry"));
        File.WriteAllText(Path.Combine(folder, "journal.json"), "{ not json");
        await main.InterruptedImports.RefreshAsync();
        await main.History.RefreshAsync();
        var unreadable = Assert.Single(main.InterruptedImports.Items);
        var history = main.History.Items.Single(i => i.BackupId == backupId);
        var game = Assert.Single(main.Scan.Games);
        main.ImportFlow.CloseCommand.Execute(null);

        void AssertOthersAreBlocked()
        {
            Assert.False(main.CleanupFlow.CanStart);
            Assert.False(main.DismissFlow.CanStart);
            Assert.False(main.History.CleanUpCommand.CanExecute(history));
            Assert.False(main.DismissBackupCommand.CanExecute(unreadable));
            Assert.False(main.RollbackFlow.CanStart);
            Assert.False(main.UndoLatestImportCommand.CanExecute(null));
            Assert.False(main.History.UndoCommand.CanExecute(history));
            Assert.False(main.FileCheck.CanStart);
            Assert.False(main.CheckFilesCommand.CanExecute(game));
            Assert.False(main.ImportFlow.CanStart);
            Assert.False(main.RecoveryFlow.CanStart);
        }

        Assert.True(main.History.CleanUpCommand.CanExecute(history));
        Assert.True(main.DismissBackupCommand.CanExecute(unreadable));
        Assert.True(main.CheckFilesCommand.CanExecute(game));
        Assert.True(main.UndoLatestImportCommand.CanExecute(null));

        // The cleanup waits for confirmation.
        await main.History.CleanUpCommand.ExecuteAsync(history);
        Assert.Equal(OperationFlowState.Confirming, main.CleanupFlow.State);
        AssertOthersAreBlocked();
        await main.StartDismissAsync(UnreadableId);
        await main.StartFileCheckAsync(game);
        await main.UndoLatestImportAsync();
        Assert.Equal(OperationFlowState.None, main.DismissFlow.State);
        Assert.Equal(FileCheckState.None, main.FileCheck.State);
        Assert.Equal(RollbackFlowState.None, main.RollbackFlow.State);
        main.CleanupFlow.CancelCommand.Execute(null);

        // The removal of the unreadable backup waits for confirmation.
        await main.DismissBackupCommand.ExecuteAsync(unreadable);
        Assert.Equal(OperationFlowState.Confirming, main.DismissFlow.State);
        Assert.False(main.CleanupFlow.CanStart);
        AssertOthersAreBlocked();
        await main.StartCleanupAsync(backupId);
        Assert.Equal(OperationFlowState.None, main.CleanupFlow.State);
        main.DismissFlow.CancelCommand.Execute(null);

        // An undo waits for confirmation.
        await main.UndoLatestImportAsync();
        Assert.Equal(RollbackFlowState.Confirming, main.RollbackFlow.State);
        Assert.False(main.CleanupFlow.CanStart);
        Assert.False(main.DismissFlow.CanStart);
        Assert.False(main.FileCheck.CanStart);
        Assert.False(main.History.CleanUpCommand.CanExecute(history));
        main.RollbackFlow.CancelCommand.Execute(null);

        // Nothing waits any more: everything is available again.
        Assert.True(main.History.CleanUpCommand.CanExecute(history));
        Assert.True(main.DismissBackupCommand.CanExecute(unreadable));
        Assert.True(main.CheckFilesCommand.CanExecute(game));
        Assert.True(main.UndoLatestImportCommand.CanExecute(null));
        Assert.False(main.IsBusy);
    }

    [Fact]
    public async Task StartingAnOperation_ClosesTheShownResultOfAnother()
    {
        using var fx = new PresentationFixture();
        var (main, _, backupId) = await CleanupFlowTests.ImportReplacementAsync(fx);
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(ImportFlowState.Finished, main.ImportFlow.State);

        // A file check closes the import result.
        await main.CheckFilesCommand.ExecuteAsync(game);
        Assert.Equal(FileCheckState.Completed, main.FileCheck.State);
        Assert.Equal(ImportFlowState.None, main.ImportFlow.State);

        // A cleanup closes the file check result.
        await main.StartCleanupAsync(backupId);
        Assert.Equal(FileCheckState.None, main.FileCheck.State);
        await main.CleanupFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(OperationFlowState.Finished, main.CleanupFlow.State);

        // An undo closes the cleanup result, and a file check closes the undo result.
        await main.UndoLatestImportAsync();
        Assert.Equal(OperationFlowState.None, main.CleanupFlow.State);
        Assert.Equal(RollbackFlowState.Confirming, main.RollbackFlow.State);
        await main.RollbackFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(RollbackFlowState.Finished, main.RollbackFlow.State);
        await main.CheckFilesCommand.ExecuteAsync(Assert.Single(main.Scan.Games));
        Assert.Equal(RollbackFlowState.None, main.RollbackFlow.State);
        Assert.Equal(FileCheckState.Completed, main.FileCheck.State);
        Assert.False(main.IsBusy);
    }
}
