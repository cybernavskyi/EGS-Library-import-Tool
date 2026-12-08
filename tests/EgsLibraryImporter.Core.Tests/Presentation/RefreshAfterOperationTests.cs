using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class RefreshAfterOperationTests
{
    [Fact]
    public async Task EmptyFolders_ResetsScanResults_AndReaddingFolderShowsNotStarted()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        File.Move(fx.Import.Paths.CatalogCachePath, fx.Import.Paths.CatalogCachePath + "-moved");
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();

        await main.InitializeAsync();
        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Single(main.Scan.Games);
        Assert.Single(main.Scan.FilteredGames);
        Assert.NotEmpty(main.Scan.Notices);
        Assert.NotNull(main.Scan.LastResult);
        Assert.NotNull(main.Scan.Summary);
        Assert.Equal(1, main.SelectedCount);
        Assert.False(main.Scan.FoldersChangedSinceScan);

        await main.Folders.RemoveFolderAsync(fx.GamesDir);
        Assert.False(main.Folders.HasFolders);
        Assert.True(main.Scan.FoldersChangedSinceScan);

        var selectionChangedCount = 0;
        main.Scan.SelectionChanged += (_, _) => selectionChangedCount++;

        await main.RefreshAfterOperationAsync();

        Assert.Empty(main.Scan.Games);
        Assert.Empty(main.Scan.FilteredGames);
        Assert.Empty(main.Scan.Notices);
        Assert.Null(main.Scan.LastResult);
        Assert.Equal(ScanState.NotStarted, main.Scan.State);
        Assert.False(main.Scan.FoldersChangedSinceScan);
        Assert.Null(main.Scan.OutdatedText);
        Assert.Null(main.Scan.Summary);
        Assert.Null(main.Scan.ErrorDetails);
        Assert.Null(main.Scan.ProgressText);
        Assert.Null(main.Scan.ProgressPath);
        Assert.Empty(main.SelectedGames);
        Assert.Equal(0, main.SelectedCount);
        Assert.Equal(0, main.ImportableCount);
        Assert.Equal(1, selectionChangedCount);
        Assert.Equal(ImportBlocker.NotScanned, main.ImportBlocker);
        Assert.Equal(UiText.ScanStateTitle(ScanState.NotStarted, false), main.Scan.StatusTitle);
        Assert.Equal(UiText.ScanStateText(ScanState.NotStarted, false), main.Scan.StatusText);

        var added = await main.Folders.AddFolderAsync(fx.GamesDir);
        Assert.True(added.IsAdded);
        Assert.Empty(main.Scan.Games);
        Assert.Empty(main.Scan.FilteredGames);
        Assert.Null(main.Scan.LastResult);
        Assert.Equal(ScanState.NotStarted, main.Scan.State);
        Assert.False(main.Scan.FoldersChangedSinceScan);
        Assert.Null(main.Scan.OutdatedText);
        Assert.Equal(ImportBlocker.NotScanned, main.ImportBlocker);
        Assert.False(main.CanImport);
        Assert.True(main.Scan.CanScan);
        Assert.Equal(UiText.ScanStateTitle(ScanState.NotStarted, true), main.Scan.StatusTitle);
        Assert.Equal(UiText.ScanStateText(ScanState.NotStarted, true), main.Scan.StatusText);
        Assert.Equal(UiText.ScanButton, main.Scan.ScanButtonText);
    }

    [Fact]
    public async Task NonEmptyFolders_RescansAndKeepsGameInList()
    {
        using var fx = new PresentationFixture();
        var gameDir = fx.Import.CreateFirstGame();
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();

        await main.InitializeAsync();
        var previousResult = main.Scan.LastResult;
        Assert.NotNull(previousResult);
        Assert.Equal(ScanState.Completed, main.Scan.State);

        await main.RefreshAfterOperationAsync();

        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.NotNull(main.Scan.LastResult);
        Assert.NotSame(previousResult, main.Scan.LastResult);
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(gameDir, game.Directory);
        Assert.Single(main.Scan.FilteredGames);
        Assert.False(main.Scan.FoldersChangedSinceScan);
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);
    }

    [Fact]
    public async Task RollbackWithEmptyFolders_ResetsScanResults_AndReaddingFolderShowsNotStarted()
    {
        using var fx = new PresentationFixture();
        var firstDir = fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        File.Move(fx.Import.Paths.CatalogCachePath, fx.Import.Paths.CatalogCachePath + "-moved");
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();

        await main.InitializeAsync();
        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Equal(2, main.Scan.Games.Count);

        // Import only the first game so the second stays Ready and selected after import.
        var secondGame = Assert.Single(main.Scan.Games, g => !string.Equals(g.Directory, firstDir, StringComparison.OrdinalIgnoreCase));
        secondGame.IsSelected = false;

        await main.ImportFlow.StartCommand.ExecuteAsync();
        Assert.Equal(ImportFlowState.Confirming, main.ImportFlow.State);
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(ImportOutcome.Completed, main.ImportFlow.Result!.Outcome);
        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Equal(2, main.Scan.Games.Count);
        Assert.NotEmpty(main.Scan.Notices);
        Assert.Equal(1, main.SelectedCount);

        // Remove the only folder, then undo the import from history.
        await main.Folders.RemoveFolderAsync(fx.GamesDir);
        Assert.False(main.Folders.HasFolders);
        Assert.True(main.Scan.FoldersChangedSinceScan);

        var selectionChangedCount = 0;
        main.Scan.SelectionChanged += (_, _) => selectionChangedCount++;

        var historyItem = Assert.Single(main.History.Items);
        Assert.True(historyItem.CanUndo);
        await main.History.UndoCommand.ExecuteAsync(historyItem);
        Assert.Equal(RollbackFlowState.Confirming, main.RollbackFlow.State);
        await main.RollbackFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(RollbackOutcome.Completed, main.RollbackFlow.Result!.Outcome);
        Assert.False(main.IsBusy);

        Assert.Empty(main.Scan.Games);
        Assert.Empty(main.Scan.FilteredGames);
        Assert.Empty(main.Scan.Notices);
        Assert.Null(main.Scan.LastResult);
        Assert.Equal(ScanState.NotStarted, main.Scan.State);
        Assert.False(main.Scan.FoldersChangedSinceScan);
        Assert.Null(main.Scan.OutdatedText);
        Assert.Null(main.Scan.Summary);
        Assert.Empty(main.SelectedGames);
        Assert.Equal(0, main.SelectedCount);
        Assert.Equal(1, selectionChangedCount);
        Assert.Equal(ImportBlocker.NotScanned, main.ImportBlocker);

        // Returning the folder leaves the list empty in the NotStarted state until the user scans again.
        var added = await main.Folders.AddFolderAsync(fx.GamesDir);
        Assert.True(added.IsAdded);
        Assert.Empty(main.Scan.Games);
        Assert.Empty(main.Scan.FilteredGames);
        Assert.Equal(ScanState.NotStarted, main.Scan.State);
        Assert.False(main.Scan.FoldersChangedSinceScan);
        Assert.Equal(ImportBlocker.NotScanned, main.ImportBlocker);
        Assert.True(main.Scan.CanScan);

        await main.RescanAsync();
        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Equal(2, main.Scan.Games.Count);
        Assert.All(main.Scan.Games, g => Assert.Equal(GameStatus.Ready, g.Status));
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);
    }
}
