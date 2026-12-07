using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class RollbackFlowTests
{
    [Fact]
    public async Task LastImport_IsUndoneWithOneButton_AndTheGamesAreReadyAgain()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        var main = await ImportAllAsync(fx);
        var backupId = main.ImportFlow.Result!.BackupId;
        var flow = main.RollbackFlow;
        var states = new ValueRecorder<RollbackFlowState>(flow, nameof(RollbackFlowViewModel.State), () => flow.State);
        var progress = new ValueRecorder<string?>(flow, nameof(RollbackFlowViewModel.ProgressText), () => flow.ProgressText);
        Assert.True(main.UndoLatestImportCommand.CanExecute(null));
        Assert.Equal(backupId, main.History.LatestUndoable!.BackupId);

        await main.UndoLatestImportCommand.ExecuteAsync();

        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        Assert.Equal(ImportFlowState.None, main.ImportFlow.State);
        Assert.False(main.IsBusy);
        Assert.Equal(backupId, flow.BackupId);
        Assert.Equal(UiText.FormatTime(new DateTime(2026, 10, 2, 12, 0, 0)), flow.TimeText);
        Assert.Equal(UiText.RollbackConfirmTitle(flow.TimeText!), flow.StatusTitle);
        Assert.Equal(UiText.RollbackConfirmText, flow.StatusText);
        Assert.Equal(2, flow.PlannedGames.Count);
        Assert.All(flow.PlannedGames, g =>
        {
            Assert.Equal(UiText.RollbackGameSummary([RollbackActionStatus.Planned], isPlan: true), g.Summary);
            var entry = Assert.Single(g.Actions, a => a.Kind == RollbackActionKind.RecycleEntry);
            Assert.Equal(RollbackActionStatus.Planned, entry.Status);
            Assert.Equal(UiText.RollbackActionText(RollbackActionKind.RecycleEntry), entry.Text);
            Assert.Equal(UiText.RollbackActionStatusText(RollbackActionStatus.Planned), entry.StatusText);
        });
        Assert.False(flow.HasNothingToUndo);
        Assert.True(flow.ConfirmCommand.CanExecute(null));
        Assert.Contains(ScanFixture.Guid1 + ".egi", fx.Import.RegistryFiles().Keys);

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(
            new[] { RollbackFlowState.Checking, RollbackFlowState.Confirming, RollbackFlowState.Running, RollbackFlowState.Finished },
            states.Values);
        var texts = progress.Values.Where(t => t is not null).ToList();
        Assert.NotEmpty(texts);
        Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.Contains(texts, t => t!.Contains("(2 of 2)", StringComparison.Ordinal));
        Assert.Equal(RollbackOutcome.Completed, flow.Result!.Outcome);
        Assert.Equal(UiText.RollbackOutcomeTitle(RollbackOutcome.Completed), flow.StatusTitle);
        Assert.Equal(NotificationSeverity.Success, flow.StatusSeverity);
        Assert.All(flow.GameResults, g =>
        {
            Assert.False(g.HasFailure);
            Assert.Equal(UiText.RollbackGameSummary([RollbackActionStatus.Done], isPlan: false), g.Summary);
        });

        var files = fx.Import.RegistryFiles().Keys;
        Assert.DoesNotContain(ScanFixture.Guid1 + ".egi", files);
        Assert.DoesNotContain(ScanFixture.Guid2 + ".egi", files);

        // After the undo the games can be imported again, and the history says so.
        Assert.False(main.IsBusy);
        Assert.All(main.Scan.Games, g => Assert.Equal(GameStatus.Ready, g.Status));
        Assert.True(main.CanImport);
        var item = Assert.Single(main.History.Items);
        Assert.False(item.CanUndo);
        Assert.All(item.Games, g =>
        {
            Assert.True(g.IsUndone);
            Assert.Equal(UiText.HistoryUndoneText(UiText.FormatTime(new DateTime(2026, 10, 2, 12, 0, 0))), g.UndoneText);
        });
        Assert.Null(main.History.LatestUndoable);
        Assert.False(main.UndoLatestImportCommand.CanExecute(null));
        Assert.Empty(main.Notifications.Items);

        flow.CloseCommand.Execute(null);
        Assert.Equal(RollbackFlowState.None, flow.State);
    }

    [Fact]
    public async Task RunningLauncher_RefusesOnTheCheck_WithoutAConfirmation()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await ImportAllAsync(fx);
        var before = fx.Import.RegistryFiles();
        fx.Launcher.SetRunning("EpicGamesLauncher");
        var flow = main.RollbackFlow;

        await main.UndoLatestImportAsync();

        Assert.Equal(RollbackFlowState.Refused, flow.State);
        Assert.Equal(RollbackRefusalKind.LauncherRunning, flow.RefusalKind);
        Assert.Equal(UiText.RollbackRefusalText(RollbackRefusalKind.LauncherRunning), flow.RefusalText);
        Assert.Equal(UiText.RollbackRefusedTitle, flow.StatusTitle);
        Assert.Contains(flow.RefusalText!, flow.StatusText, StringComparison.Ordinal);
        Assert.Contains("EpicGamesLauncher", flow.StatusDetails, StringComparison.Ordinal);
        Assert.False(flow.CanConfirm);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        Assert.Empty(flow.PlannedGames);
        await flow.ConfirmAsync();
        Assert.Equal(RollbackFlowState.Refused, flow.State);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.False(main.IsBusy);

        // Once the launcher is closed, the same undo can be checked again.
        fx.Launcher.SetRunning();
        Assert.True(flow.CheckAgainCommand.CanExecute(null));
        await flow.CheckAgainCommand.ExecuteAsync();
        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        Assert.Null(flow.RefusalKind);
    }

    [Fact]
    public async Task CancelOnTheConfirmation_ChangesNothing()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await ImportAllAsync(fx);
        var before = fx.Import.RegistryFiles();
        var recycled = fx.Import.RecycleBin.Recycled.Count;

        await main.UndoLatestImportAsync();
        Assert.Equal(RollbackFlowState.Confirming, main.RollbackFlow.State);
        main.RollbackFlow.CancelCommand.Execute(null);

        Assert.Equal(RollbackFlowState.None, main.RollbackFlow.State);
        Assert.Null(main.RollbackFlow.BackupId);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Equal(recycled, fx.Import.RecycleBin.Recycled.Count);
        var backup = Assert.Single(fx.BackupFolders());
        Assert.Empty(Directory.GetDirectories(backup, "pre-rollback-*"));
        Assert.True(main.History.LatestUndoable!.CanUndo);
        Assert.True(main.UndoLatestImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task RecycleBinFailure_IsShownAsFailedFromTheResult()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await ImportAllAsync(fx);
        fx.Import.RecycleBin.FailWhen = path => path.EndsWith(".egi", StringComparison.OrdinalIgnoreCase);
        var flow = main.RollbackFlow;

        await main.UndoLatestImportAsync();
        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(RollbackFlowState.Finished, flow.State);
        Assert.Equal(RollbackOutcome.Failed, flow.Result!.Outcome);
        Assert.Equal(UiText.RollbackOutcomeTitle(RollbackOutcome.Failed), flow.StatusTitle);
        Assert.Equal(UiText.RollbackOutcomeText(RollbackOutcome.Failed), flow.StatusText);
        Assert.Equal(NotificationSeverity.Error, flow.StatusSeverity);
        var game = Assert.Single(flow.GameResults);
        Assert.True(game.HasFailure);
        Assert.Equal(UiText.RollbackGameSummary([RollbackActionStatus.Failed], isPlan: false), game.Summary);
        var entry = Assert.Single(game.Actions, a => a.Kind == RollbackActionKind.RecycleEntry);
        Assert.Equal(RollbackActionStatus.Failed, entry.Status);
        Assert.Equal(UiText.RollbackActionStatusText(RollbackActionStatus.Failed), entry.StatusText);
        Assert.Contains("Injected", entry.Details, StringComparison.Ordinal);
        Assert.Contains(ScanFixture.Guid1 + ".egi", fx.Import.RegistryFiles().Keys);

        // The import still counts as added and can be undone again.
        Assert.False(main.IsBusy);
        Assert.True(Assert.Single(main.History.Items).CanUndo);
        Assert.True(main.Scan.Games.Single().IsAlreadyRegistered);
    }

    [Fact]
    public async Task ImportAndUndo_DoNotRunWhileTheOtherWaitsForConfirmation()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        var main = await fx.CreateReadyMainAsync();
        main.Scan.Games.Single(g => g.Title == "Test Game").IsSelected = false;
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(ImportOutcome.Completed, main.ImportFlow.Result!.Outcome);
        main.ImportFlow.CloseCommand.Execute(null);

        // An undo waits for confirmation: a new import can't be prepared meanwhile.
        await main.UndoLatestImportAsync();
        Assert.Equal(RollbackFlowState.Confirming, main.RollbackFlow.State);
        Assert.False(main.CanImport);
        Assert.Equal(ImportBlocker.OtherOperationPending, main.ImportBlocker);
        Assert.False(main.ImportFlow.StartCommand.CanExecute(null));
        await main.ImportFlow.StartAsync();
        Assert.Equal(ImportFlowState.None, main.ImportFlow.State);
        Assert.False(main.CanStartRollback);
        Assert.False(main.History.UndoCommand.CanExecute(main.History.Items[0]));
        main.RollbackFlow.CancelCommand.Execute(null);
        Assert.True(main.ImportFlow.StartCommand.CanExecute(null));

        // An import waits for confirmation: no undo can be started meanwhile.
        await main.ImportFlow.StartCommand.ExecuteAsync();
        Assert.Equal(ImportFlowState.Confirming, main.ImportFlow.State);
        Assert.False(main.CanStartRollback);
        Assert.False(main.UndoLatestImportCommand.CanExecute(null));
        Assert.False(main.History.UndoCommand.CanExecute(main.History.Items[0]));
        await main.UndoLatestImportAsync();
        Assert.Equal(RollbackFlowState.None, main.RollbackFlow.State);
        main.ImportFlow.CancelCommand.Execute(null);
        Assert.True(main.CanStartRollback);
        Assert.True(main.UndoLatestImportCommand.CanExecute(null));
        Assert.True(main.History.UndoCommand.CanExecute(main.History.Items[0]));
    }

    [Fact]
    public async Task LauncherStartedDuringTheConfirmation_BlocksTheUndo_UntilItIsClosed()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await ImportAllAsync(fx);
        var flow = main.RollbackFlow;
        await main.UndoLatestImportAsync();
        Assert.True(flow.CanConfirm);
        Assert.Null(flow.ConfirmUnavailableReason);
        var before = fx.Import.RegistryFiles();
        var recorder = new PropertyRecorder(flow);

        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();

        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        Assert.Equal(ImportBlocker.LauncherRunning, flow.ConfirmBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.LauncherRunning), flow.ConfirmUnavailableReason);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        Assert.Contains(nameof(RollbackFlowViewModel.ConfirmUnavailableReason), recorder.Names);
        await flow.ConfirmAsync();
        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Empty(Directory.GetDirectories(Assert.Single(fx.BackupFolders()), "pre-rollback-*"));

        fx.Launcher.SetRunning();
        await main.RefreshLauncherAsync();
        Assert.True(flow.ConfirmCommand.CanExecute(null));
        await flow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(RollbackOutcome.Completed, flow.Result!.Outcome);
    }

    [Fact]
    public async Task DamagedChangeCounter_IsNamedAmongTheConfirmationNotes()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await ImportAllAsync(fx);
        var flow = main.RollbackFlow;
        await main.UndoLatestImportAsync();
        Assert.False(flow.RepairsRevision);
        Assert.Equal(new[] { UiText.RollbackKeepLauncherClosedNote }, flow.ConfirmationNotes);
        flow.CancelCommand.Execute(null);

        File.WriteAllBytes(fx.Import.Paths.EoshRevisionFilePath, new byte[16]);
        await main.UndoLatestImportAsync();

        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        Assert.True(flow.RepairsRevision);
        Assert.Contains(UiText.RollbackRevisionRepairNote, flow.ConfirmationNotes);
        await flow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(RollbackOutcome.Completed, flow.Result!.Outcome);
        Assert.True(flow.Result.RevisionRepaired);
    }

    [Fact]
    public async Task StartWithAnUnknownBackup_IsRefusedPlainly()
    {
        using var fx = new PresentationFixture();
        var main = await fx.CreateReadyMainAsync();

        await main.StartRollbackAsync("20200101-000000");

        Assert.Equal(RollbackFlowState.Refused, main.RollbackFlow.State);
        Assert.Equal(RollbackRefusalKind.BackupNotFound, main.RollbackFlow.RefusalKind);
        Assert.Equal(UiText.RollbackRefusalText(RollbackRefusalKind.BackupNotFound), main.RollbackFlow.RefusalText);
        Assert.False(main.IsBusy);
    }

    [Fact]
    public async Task RefusalAfterConfirmation_IncludesRefusalReasonInStatusText()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await ImportAllAsync(fx);
        var flow = main.RollbackFlow;
        var before = fx.Import.RegistryFiles();

        await main.UndoLatestImportAsync();
        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        Assert.True(flow.CanConfirm);

        // Launcher starts between confirmation display and execution without refreshing LauncherViewModel.
        fx.Launcher.SetRunning("EpicGamesLauncher");

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(RollbackFlowState.Finished, flow.State);
        Assert.Equal(RollbackOutcome.Refused, flow.Result!.Outcome);
        Assert.Equal(RollbackRefusalKind.LauncherRunning, flow.RefusalKind);
        var expectedReason = UiText.RollbackRefusalText(RollbackRefusalKind.LauncherRunning);
        Assert.Equal(expectedReason, flow.RefusalText);
        Assert.Equal(UiText.Sentences(UiText.RollbackOutcomeText(RollbackOutcome.Refused), expectedReason), flow.StatusText);
        Assert.Contains(expectedReason, flow.StatusText!, StringComparison.Ordinal);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.False(main.IsBusy);
    }

    /// <summary>Initializes the window model and imports every selected game.</summary>
    private static async Task<MainViewModel> ImportAllAsync(PresentationFixture fx)
    {
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(ImportOutcome.Completed, main.ImportFlow.Result!.Outcome);
        return main;
    }
}
