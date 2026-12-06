using System.Runtime.CompilerServices;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class RecoveryFlowTests
{
    [Fact]
    public async Task GameThatStaysInTheLauncher_GetsTheCalmStatusText_InThePlanAndTheResult()
    {
        using var fx = new PresentationFixture();
        var main = await InterruptedImportAsync(fx);
        var flow = main.RecoveryFlow;

        await main.RecoverCommand.ExecuteAsync(Assert.Single(main.InterruptedImports.Items));

        var kept = Assert.Single(flow.PlannedGames, g => g.Role == RecoveryGameRole.KeptImported);
        var skip = Assert.Single(kept.Actions);
        Assert.Equal(RollbackActionKind.SkipGame, skip.Kind);
        Assert.Equal(RollbackActionStatus.Skipped, skip.Status);
        Assert.Equal(UiText.GameLeftAsItIsStatus, skip.StatusText);

        // The game that is undone keeps the usual texts.
        var undone = Assert.Single(flow.PlannedGames, g => g.Role == RecoveryGameRole.Undone);
        Assert.All(undone.Actions, a => Assert.Equal(UiText.RollbackActionStatusText(a.Status), a.StatusText));

        await flow.ConfirmCommand.ExecuteAsync();

        var keptResult = Assert.Single(flow.GameResults, g => g.Role == RecoveryGameRole.KeptImported);
        Assert.Equal(UiText.GameLeftAsItIsStatus, Assert.Single(keptResult.Actions).StatusText);
    }

    [Fact]
    public async Task InterruptedImport_IsRecovered_TheCompleteGameStays_AndImportingIsAvailableAgain()
    {
        using var fx = new PresentationFixture();
        var main = await InterruptedImportAsync(fx);
        var item = Assert.Single(main.InterruptedImports.Items);
        Assert.Equal(InterruptedImportKind.Interrupted, item.Kind);
        Assert.True(item.CanRecover);
        Assert.False(item.CanDismiss);
        Assert.Equal(UiText.InterruptedActionButton(InterruptedImportKind.Interrupted), item.ActionButtonText);
        Assert.Equal(ImportBlocker.InterruptedImport, main.ImportBlocker);
        Assert.True(main.RecoverCommand.CanExecute(item));
        Assert.False(main.DismissBackupCommand.CanExecute(item));
        var flow = main.RecoveryFlow;
        var states = new ValueRecorder<OperationFlowState>(flow, nameof(OperationFlowViewModel.State), () => flow.State);
        var progress = new ValueRecorder<string?>(flow, nameof(OperationFlowViewModel.ProgressText), () => flow.ProgressText);
        var before = fx.Import.RegistryFiles();
        var recycled = fx.Import.RecycleBin.Recycled.Count;

        await main.RecoverCommand.ExecuteAsync(item);

        // The trial run shows the plan and changes nothing.
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.False(main.IsBusy);
        Assert.Equal(item.BackupId, flow.TargetId);
        Assert.Equal(UiText.FormatTime(new DateTime(2026, 10, 2, 12, 0, 0)), flow.TimeText);
        Assert.Equal(UiText.RecoveryConfirmTitle(flow.TimeText!), flow.StatusTitle);
        Assert.Equal(UiText.RecoveryConfirmText, flow.StatusText);
        Assert.True(flow.ChangesLauncherList);
        Assert.False(flow.RepairsRevision);
        Assert.Equal(new[] { UiText.RecoveryKeepLauncherClosedNote }, flow.ConfirmationNotes);
        var undone = Assert.Single(flow.PlannedGames, g => g.Role == RecoveryGameRole.Undone);
        Assert.Equal("Test Game", undone.Title);
        Assert.Equal(UiText.RecoveryGameSummary(RecoveryGameRole.Undone, [RollbackActionStatus.Planned], isPlan: true), undone.Summary);
        Assert.Contains(undone.Actions, a => a.Status == RollbackActionStatus.Planned && a.Kind == RollbackActionKind.RecycleMancpn);
        var kept = Assert.Single(flow.PlannedGames, g => g.Role == RecoveryGameRole.KeptImported);
        Assert.Equal("Second Game", kept.Title);
        Assert.Equal(UiText.RecoveryGameSummary(RecoveryGameRole.KeptImported, [RollbackActionStatus.Skipped], isPlan: true), kept.Summary);
        Assert.True(flow.CanConfirm);
        Assert.Equal(UiText.RecoveryConfirmButton, flow.ConfirmButtonText);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Equal(recycled, fx.Import.RecycleBin.Recycled.Count);

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(
            new[] { OperationFlowState.Checking, OperationFlowState.Confirming, OperationFlowState.Running, OperationFlowState.Finished },
            states.Values);
        var texts = progress.Values.Where(t => t is not null).ToList();
        Assert.Contains(UiText.RecoveryStarting, texts);
        Assert.Contains(texts, t => t!.Contains("Test Game (1 of 1)", StringComparison.Ordinal));
        Assert.Null(flow.ProgressText);
        Assert.Equal(RollbackOutcome.Completed, flow.Result!.Outcome);
        Assert.True(flow.Result.IsRecovery);
        Assert.Equal(UiText.RecoveryOutcomeTitle(RollbackOutcome.Completed), flow.StatusTitle);
        Assert.Equal(UiText.RecoveryOutcomeText(RollbackOutcome.Completed), flow.StatusText);
        Assert.Equal(NotificationSeverity.Success, flow.StatusSeverity);
        var undoneResult = Assert.Single(flow.GameResults, g => g.Role == RecoveryGameRole.Undone);
        Assert.False(undoneResult.HasFailure);
        Assert.Equal(UiText.RecoveryGameSummary(RecoveryGameRole.Undone, [RollbackActionStatus.Done], isPlan: false), undoneResult.Summary);
        Assert.Contains(UiText.DetailPreRecoveryCopy, flow.StatusDetails, StringComparison.Ordinal);

        // The complete game stays registered, the partial one is gone, and importing is available again.
        var files = fx.Import.RegistryFiles().Keys;
        Assert.Contains(ScanFixture.Guid2 + ".egi", files);
        Assert.DoesNotContain(ScanFixture.Guid1 + ".egi", files);
        Assert.False(main.IsBusy);
        Assert.False(main.InterruptedImports.HasItems);
        Assert.True(main.Scan.Games.Single(g => g.Title == "Second Game").IsAlreadyRegistered);
        Assert.Equal(GameStatus.Ready, main.Scan.Games.Single(g => g.Title == "Test Game").Status);
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);
        Assert.True(main.CanImport);
        Assert.False(Assert.Single(main.History.Items).IsInterrupted);
        Assert.Empty(main.Notifications.Items);

        flow.CloseCommand.Execute(null);
        Assert.Equal(OperationFlowState.None, flow.State);
        Assert.Null(flow.Result);
    }

    [Fact]
    public async Task RunningLauncher_RefusesOnTheCheck_AndTheSameRecoveryCanBeCheckedAgain()
    {
        using var fx = new PresentationFixture();
        var main = await InterruptedImportAsync(fx);
        var item = Assert.Single(main.InterruptedImports.Items);
        var journal = File.ReadAllBytes(fx.Import.JournalPath(item.BackupId));
        var before = fx.Import.RegistryFiles();
        fx.Launcher.SetRunning("EpicGamesLauncher");
        var flow = main.RecoveryFlow;

        await main.StartRecoveryAsync(item.BackupId);

        Assert.Equal(OperationFlowState.Refused, flow.State);
        Assert.Equal(RollbackRefusalKind.LauncherRunning, flow.RefusalKind);
        Assert.Equal(UiText.RecoveryRefusalText(RollbackRefusalKind.LauncherRunning), flow.RefusalText);
        Assert.Equal(UiText.RecoveryRefusedTitle, flow.StatusTitle);
        Assert.Contains(flow.RefusalText!, flow.StatusText, StringComparison.Ordinal);
        Assert.Contains(UiText.NothingChangedNote, flow.StatusText, StringComparison.Ordinal);
        Assert.Contains("EpicGamesLauncher", flow.StatusDetails, StringComparison.Ordinal);
        Assert.Empty(flow.PlannedGames);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        await flow.ConfirmAsync();
        Assert.Equal(OperationFlowState.Refused, flow.State);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Equal(journal, File.ReadAllBytes(fx.Import.JournalPath(item.BackupId)));
        Assert.False(main.IsBusy);

        fx.Launcher.SetRunning();
        Assert.True(flow.CheckAgainCommand.CanExecute(null));
        await flow.CheckAgainCommand.ExecuteAsync();
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.Null(flow.RefusalKind);
        Assert.True(flow.CanConfirm);
    }

    [Fact]
    public async Task LauncherStartedDuringTheConfirmation_BlocksIt_UntilItIsClosed()
    {
        using var fx = new PresentationFixture();
        var main = await InterruptedImportAsync(fx);
        var flow = main.RecoveryFlow;
        await main.StartRecoveryAsync(main.InterruptedImports.Items[0].BackupId);
        Assert.True(flow.CanConfirm);
        var before = fx.Import.RegistryFiles();

        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();

        Assert.Equal(ImportBlocker.LauncherRunning, flow.ConfirmBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.LauncherRunning), flow.ConfirmUnavailableReason);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        await flow.ConfirmAsync();
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());

        fx.Launcher.SetRunning();
        await main.RefreshLauncherAsync();
        Assert.True(flow.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task CancelOnTheConfirmation_ChangesNothing()
    {
        using var fx = new PresentationFixture();
        var main = await InterruptedImportAsync(fx);
        var item = Assert.Single(main.InterruptedImports.Items);
        var journal = File.ReadAllBytes(fx.Import.JournalPath(item.BackupId));
        var before = fx.Import.RegistryFiles();
        var recycled = fx.Import.RecycleBin.Recycled.Count;

        await main.RecoverCommand.ExecuteAsync(item);
        Assert.Equal(OperationFlowState.Confirming, main.RecoveryFlow.State);
        main.RecoveryFlow.CancelCommand.Execute(null);

        Assert.Equal(OperationFlowState.None, main.RecoveryFlow.State);
        Assert.Null(main.RecoveryFlow.TargetId);
        Assert.Empty(main.RecoveryFlow.PlannedGames);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Equal(recycled, fx.Import.RecycleBin.Recycled.Count);
        Assert.Equal(journal, File.ReadAllBytes(fx.Import.JournalPath(item.BackupId)));
        Assert.Empty(Directory.GetDirectories(Path.Combine(fx.Import.BackupRoot, item.BackupId), "pre-recovery-*"));
        await main.InterruptedImports.RefreshAsync();
        Assert.True(main.InterruptedImports.HasItems);
        Assert.True(main.RecoverCommand.CanExecute(item));
    }

    [Fact]
    public async Task ImportStoppedBeforeAnyChange_IsOnlyMarkedFinished()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.WriteFinishedBackup("20261001-080000");
        fx.Import.EditJournal("20261001-080000", j => j.Outcome = JournalOutcome.BackingUp);
        var main = await fx.CreateReadyMainAsync();
        Assert.Equal(ImportBlocker.InterruptedImport, main.ImportBlocker);
        var flow = main.RecoveryFlow;
        var before = fx.Import.RegistryFiles();

        await main.RecoverCommand.ExecuteAsync(Assert.Single(main.InterruptedImports.Items));

        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.False(flow.ChangesLauncherList);
        Assert.Equal(UiText.RecoveryConfirmNoChangesText, flow.StatusText);
        Assert.False(flow.HasNothingToDo);
        Assert.True(flow.CanConfirm);

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(RollbackOutcome.Completed, flow.Result!.Outcome);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.False(main.InterruptedImports.HasItems);
        Assert.True(main.CanImport);
    }

    [Fact]
    public async Task UnexpectedExceptions_DoNotEscape_AndEndTheBusyState()
    {
        using var fx = new PresentationFixture();
        var fail = new StrongBox<bool>(false);
        fx.ServiceFactory = (settings, services) =>
        {
            if (fail.Value)
            {
                fail.Value = false;
                throw new InvalidOperationException("No service");
            }

            return new ImportService(settings, services);
        };
        fx.Import.WriteFinishedBackup("20261001-080000");
        fx.Import.EditJournal("20261001-080000", j => j.Outcome = JournalOutcome.BackingUp);
        var main = await fx.CreateReadyMainAsync();
        var flow = main.RecoveryFlow;

        // On the check: shown as a refusal of the check, nothing changed.
        fail.Value = true;
        await main.StartRecoveryAsync("20261001-080000");
        Assert.Equal(OperationFlowState.Refused, flow.State);
        Assert.Equal(UiText.RecoveryCheckUnexpectedText, flow.StatusText);
        Assert.Contains("No service", flow.StatusDetails, StringComparison.Ordinal);
        Assert.False(main.IsBusy);

        // While it runs: the result is unknown, everything is read again.
        await flow.CheckAgainCommand.ExecuteAsync();
        Assert.Equal(OperationFlowState.Confirming, flow.State);
        fail.Value = true;
        await flow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(OperationFlowState.Finished, flow.State);
        Assert.Null(flow.Result);
        Assert.Equal(UiText.RecoveryUnexpectedTitle, flow.StatusTitle);
        Assert.Contains("No service", flow.StatusDetails, StringComparison.Ordinal);
        Assert.False(main.IsBusy);
        Assert.Null(main.CurrentActivity);
        Assert.True(main.InterruptedImports.HasItems);
    }

    [Fact]
    public async Task FailureWhileReadingTheBackups_DoesNotStopTheCheck()
    {
        using var fx = new PresentationFixture();
        var main = await InterruptedImportAsync(fx);
        var flow = main.RecoveryFlow;
        flow.ReadBackups = _ => throw new InvalidOperationException("Backups can't be listed");

        await main.StartRecoveryAsync(main.InterruptedImports.Items[0].BackupId);

        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.True(flow.CanConfirm);
        Assert.Equal("Test Game", Assert.Single(flow.PlannedGames, g => g.Role == RecoveryGameRole.Undone).Title);
        Assert.Equal("Second Game", Assert.Single(flow.PlannedGames, g => g.Role == RecoveryGameRole.LeftAsIs).Title);
        Assert.DoesNotContain(flow.PlannedGames, g => g.Role == RecoveryGameRole.KeptImported);
        Assert.Empty(main.Notifications.Items);

        await flow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(RollbackOutcome.Completed, flow.Result!.Outcome);
        Assert.False(main.InterruptedImports.HasItems);
    }

    [Fact]
    public async Task UnknownBackup_IsRefusedPlainly()
    {
        using var fx = new PresentationFixture();
        var main = await fx.CreateReadyMainAsync();

        await main.StartRecoveryAsync("20200101-000000");

        Assert.Equal(OperationFlowState.Refused, main.RecoveryFlow.State);
        Assert.Equal(RollbackRefusalKind.BackupNotFound, main.RecoveryFlow.RefusalKind);
        Assert.Equal(UiText.RecoveryRefusalText(RollbackRefusalKind.BackupNotFound), main.RecoveryFlow.RefusalText);
        Assert.False(main.IsBusy);
    }

    /// <summary>
    /// Two games are imported and the process "dies" while the second one ("Test Game") is being written: the first
    /// ("Second Game") is added completely, the import stays unfinished.
    /// </summary>
    internal static async Task<MainViewModel> InterruptedImportAsync(PresentationFixture fx)
    {
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        var crash = new StrongBox<bool>(true);
        fx.ServiceFactory = (settings, services) => new ImportService(settings, services)
        {
            FaultInjection = (step, path) =>
            {
                if (crash.Value && step == ImportStep.RenameEgi && path.Contains(ScanFixture.Guid1, StringComparison.OrdinalIgnoreCase))
                {
                    throw new SimulatedCrashException();
                }
            },
        };
        var main = await fx.CreateReadyMainAsync();
        Assert.Equal(2, main.SelectedCount);
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        Assert.Null(main.ImportFlow.Result);
        Assert.Equal(UiText.ImportUnexpectedTitle, main.ImportFlow.StatusTitle);
        crash.Value = false;
        Assert.True(main.InterruptedImports.HasItems);
        return main;
    }
}
