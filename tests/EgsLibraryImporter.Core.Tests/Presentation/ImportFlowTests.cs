using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class ImportFlowTests
{
    [Fact]
    public async Task TwoGames_AreImported_AndTheListIsSearchedAgain()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        var main = await fx.CreateReadyMainAsync();
        Assert.True(main.CanImport);
        Assert.Equal(2, main.SelectedCount);
        var flow = main.ImportFlow;
        var states = new ValueRecorder<ImportFlowState>(flow, nameof(ImportFlowViewModel.State), () => flow.State);
        var progress = new ValueRecorder<string?>(flow, nameof(ImportFlowViewModel.ProgressText), () => flow.ProgressText);

        await flow.StartCommand.ExecuteAsync();

        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.False(main.IsBusy);
        Assert.Equal(UiText.ImportConfirmTitle(2), flow.StatusTitle);
        Assert.Equal(UiText.ImportConfirmText, flow.StatusText);
        Assert.Equal(new[] { "Second Game", "Test Game" }, flow.PlannedGames.Select(g => g.Title));
        Assert.All(flow.PlannedGames, g => Assert.False(g.ReplacesOldEntry));
        Assert.Empty(flow.RejectedGames);
        Assert.False(flow.HasNothingToImport);
        Assert.Equal(3, flow.ConfirmationNotes.Count);
        Assert.True(flow.ConfirmCommand.CanExecute(null));
        Assert.False(flow.StartCommand.CanExecute(null));
        Assert.Empty(fx.BackupFolders());

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(
            new[] { ImportFlowState.Planning, ImportFlowState.Confirming, ImportFlowState.Running, ImportFlowState.Finished },
            states.Values);
        var texts = progress.Values.Where(t => t is not null).ToList();
        Assert.NotEmpty(texts);
        Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.Contains(texts, t => t!.Contains("Second Game (1 of 2)", StringComparison.Ordinal));
        Assert.Contains(texts, t => t!.Contains("Test Game (2 of 2)", StringComparison.Ordinal));

        var result = Assert.IsType<ImportResult>(flow.Result);
        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(UiText.ImportOutcomeTitle(ImportOutcome.Completed), flow.StatusTitle);
        Assert.Equal(NotificationSeverity.Success, flow.StatusSeverity);
        Assert.All(flow.GameResults, g =>
        {
            Assert.Equal(GameImportStatus.Imported, g.Status);
            Assert.Equal(UiText.GameImportedText, g.Explanation);
        });
        Assert.Equal(2, flow.GameResults.Count);
        Assert.Equal(UiText.LauncherStartHint, flow.LauncherHint);
        Assert.False(flow.HasLeftovers);
        Assert.Equal(result.BackupId, flow.UndoBackupId);
        Assert.True(flow.UndoCommand.CanExecute(null));
        Assert.Null(flow.ProgressText);

        var files = fx.Import.RegistryFiles();
        Assert.Contains(ScanFixture.Guid1 + ".egi", files.Keys);
        Assert.Contains(ScanFixture.Guid2 + ".egi", files.Keys);
        Assert.Equal(ScanFixture.RevisionNumber + 2, fx.Import.ReadRevision().Number);

        // Everything was read again after the import.
        Assert.False(main.IsBusy);
        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Equal(2, main.Scan.Games.Count);
        Assert.All(main.Scan.Games, g => Assert.True(g.IsAlreadyRegistered));
        Assert.Equal(ImportBlocker.NothingSelected, main.ImportBlocker);
        var history = Assert.Single(main.History.Items);
        Assert.Equal(result.BackupId, history.BackupId);
        Assert.True(history.CanUndo);
        Assert.Same(history, main.History.LatestUndoable);
        Assert.Empty(main.Notifications.Items);

        flow.CloseCommand.Execute(null);
        Assert.Equal(ImportFlowState.None, flow.State);
        Assert.Null(flow.Result);
    }

    [Fact]
    public async Task CancelOnTheConfirmation_WritesNothing()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        var before = fx.Import.RegistryFiles();
        var queries = fx.Launcher.QueryCalls;

        await main.ImportFlow.StartCommand.ExecuteAsync();
        Assert.Equal(ImportFlowState.Confirming, main.ImportFlow.State);
        main.ImportFlow.CancelCommand.Execute(null);

        Assert.Equal(ImportFlowState.None, main.ImportFlow.State);
        Assert.Empty(main.ImportFlow.PlannedGames);
        Assert.Null(main.ImportFlow.StatusTitle);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Empty(fx.BackupFolders());
        Assert.Empty(fx.Import.RecycleBin.Recycled);
        Assert.Equal(queries, fx.Launcher.QueryCalls);
        Assert.False(main.IsBusy);
        Assert.True(main.CanImport);
        Assert.True(main.ImportFlow.StartCommand.CanExecute(null));
        Assert.False(main.ImportFlow.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task PlanWithARejectedGame_ShowsTheReason_AndImportsTheOther()
    {
        using var fx = new PresentationFixture();
        var dir = fx.Import.CreateFirstGame();
        var scan = await fx.Import.ScanAsync(dir);
        var real = Assert.Single(scan.Games);
        var forged = real with
        {
            Directory = Path.Combine(fx.GamesDir, "Forged"),
            Draft = real.Draft! with { ArtifactId = "not a valid id!" },
        };
        var afterCalls = 0;
        var flow = CreateFlow(fx, [new GameItemViewModel(real), new GameItemViewModel(forged)], scan, () => afterCalls++);

        await flow.StartAsync();

        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.Equal(dir, Assert.Single(flow.PlannedGames).Folder);
        var rejected = Assert.Single(flow.RejectedGames);
        Assert.True(flow.HasRejectedGames);
        Assert.Equal(ImportRejectionKind.InvalidIdentifier, rejected.Kind);
        Assert.Equal(UiText.RejectionText(ImportRejectionKind.InvalidIdentifier), rejected.Reason);
        Assert.Equal(forged.Directory, rejected.Folder);
        Assert.Contains("catalog id", rejected.Details, StringComparison.Ordinal);
        Assert.True(flow.CanConfirm);

        await flow.ConfirmAsync();

        Assert.Equal(ImportFlowState.Finished, flow.State);
        Assert.Equal(ImportOutcome.Completed, flow.Result!.Outcome);
        Assert.Equal(GameImportStatus.Imported, flow.GameResults.Single(g => g.Folder == dir).Status);
        var skipped = flow.GameResults.Single(g => g.Folder == forged.Directory);
        Assert.Equal(GameImportStatus.Rejected, skipped.Status);
        Assert.Equal(ImportRejectionKind.InvalidIdentifier, skipped.RejectionKind);
        Assert.Equal(UiText.RejectionText(ImportRejectionKind.InvalidIdentifier), skipped.Explanation);
        Assert.Equal(1, afterCalls);
    }

    [Fact]
    public async Task NothingToImport_OffersNoConfirmation()
    {
        using var fx = new PresentationFixture();
        var dir = fx.Import.CreateFirstGame();
        var scan = await fx.Import.ScanAsync(dir);
        var real = Assert.Single(scan.Games);
        var forged = real with { Draft = real.Draft! with { ArtifactId = "not a valid id!" } };
        var afterCalls = 0;
        var flow = CreateFlow(fx, [new GameItemViewModel(forged)], scan, () => afterCalls++);
        var before = fx.Import.RegistryFiles();

        await flow.StartAsync();

        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.True(flow.HasNothingToImport);
        Assert.Empty(flow.PlannedGames);
        Assert.Single(flow.RejectedGames);
        Assert.Equal(UiText.NothingToImportTitle, flow.StatusTitle);
        Assert.Equal(UiText.NothingToImportText, flow.StatusText);
        Assert.False(flow.CanConfirm);
        Assert.False(flow.ConfirmCommand.CanExecute(null));

        await flow.ConfirmAsync();

        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.Equal(0, afterCalls);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Empty(fx.BackupFolders());
        flow.CancelCommand.Execute(null);
        Assert.Equal(ImportFlowState.None, flow.State);
    }

    [Fact]
    public async Task PlanningError_IsExplained_AndNothingIsWritten()
    {
        using var fx = new PresentationFixture();
        var dir = fx.Import.CreateFirstGame();
        var scan = await fx.Import.ScanAsync(dir);
        var game = Assert.Single(scan.Games);
        var flow = CreateFlow(fx, [new GameItemViewModel(game), new GameItemViewModel(game)], scan, () => { });

        await flow.StartAsync();

        Assert.Equal(ImportFlowState.PlanFailed, flow.State);
        Assert.Equal(UiText.ImportPlanFailedTitle, flow.StatusTitle);
        Assert.StartsWith(UiText.ImportPlanningErrorText(ImportPlanningErrorKind.DuplicateGame), flow.StatusText, StringComparison.Ordinal);
        Assert.Contains("selected twice", flow.StatusDetails, StringComparison.Ordinal);
        Assert.False(flow.CanConfirm);
        Assert.True(flow.StartCommand.CanExecute(null));
        Assert.Empty(fx.BackupFolders());
        flow.CloseCommand.Execute(null);
        Assert.Equal(ImportFlowState.None, flow.State);
    }

    [Fact]
    public async Task NothingLeftAfterTheLastChecks_IsShownFromTheResult()
    {
        using var fx = new PresentationFixture();
        var dir = fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();
        var manifest = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".manifest");
        File.SetLastWriteTimeUtc(manifest, File.GetLastWriteTimeUtc(manifest).AddMinutes(1));
        var before = fx.Import.RegistryFiles();

        await main.ImportFlow.ConfirmCommand.ExecuteAsync();

        var flow = main.ImportFlow;
        Assert.Equal(ImportFlowState.Finished, flow.State);
        Assert.Equal(ImportOutcome.NothingToImport, flow.Result!.Outcome);
        Assert.Equal(UiText.ImportOutcomeTitle(ImportOutcome.NothingToImport), flow.StatusTitle);
        var game = Assert.Single(flow.GameResults);
        Assert.Equal(GameImportStatus.Rejected, game.Status);
        Assert.Equal(UiText.RejectionText(ImportRejectionKind.ManifestChanged), game.Explanation);
        Assert.Null(flow.UndoBackupId);
        Assert.False(flow.UndoCommand.CanExecute(null));
        Assert.Null(flow.LauncherHint);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.False(main.IsBusy);
    }

    [Fact]
    public async Task LauncherStartedAfterTheConfirmation_IsARefusal_AndNothingIsWritten()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();
        Assert.Equal(ImportFlowState.Confirming, main.ImportFlow.State);
        fx.Launcher.SetRunning("EpicGamesLauncher");
        var before = fx.Import.RegistryFiles();
        var flow = main.ImportFlow;
        var progress = new ValueRecorder<string?>(flow, nameof(ImportFlowViewModel.ProgressText), () => flow.ProgressText);

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(ImportFlowState.Finished, flow.State);
        var result = flow.Result!;
        Assert.Equal(ImportOutcome.Refused, result.Outcome);
        Assert.Equal(ImportRefusalKind.LauncherRunning, result.Refusal!.Kind);
        Assert.Equal(UiText.ImportOutcomeTitle(ImportOutcome.Refused), flow.StatusTitle);
        Assert.Equal(UiText.ImportRefusalText(ImportRefusalKind.LauncherRunning), flow.RefusalText);

        // The core reported the checking stage before it refused; the outcome still comes from the result.
        Assert.Contains(UiText.ImportPhaseText(ImportPhase.Checking), progress.Values);
        Assert.Null(flow.ProgressText);
        var game = Assert.Single(flow.GameResults);
        Assert.Equal(GameImportStatus.NotStarted, game.Status);
        Assert.Equal(UiText.GameNotStartedText(ImportOutcome.Refused), game.Explanation);
        Assert.Contains("EpicGamesLauncher", flow.StatusDetails, StringComparison.Ordinal);
        Assert.Null(flow.UndoBackupId);
        Assert.Null(flow.LauncherHint);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Empty(fx.BackupFolders());

        // The launcher was checked again afterwards.
        Assert.Equal(LauncherState.Running, main.Launcher.State);
        Assert.Equal(ImportBlocker.LauncherRunning, main.ImportBlocker);
        Assert.False(main.IsBusy);
    }

    [Fact]
    public async Task FailureOfTheSecondGame_IsUndone_AndTheThirdIsNotStarted()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        fx.Import.CreateThirdGame();
        fx.ServiceFactory = (settings, services) => new ImportService(settings, services)
        {
            FaultInjection = (step, path) =>
            {
                if (step == ImportStep.RenameEgi && path.Contains(ScanFixture.Guid1, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("Injected failure");
                }
            },
        };
        var main = await fx.CreateReadyMainAsync();
        Assert.Equal(3, main.SelectedCount);
        var flow = main.ImportFlow;
        await flow.StartCommand.ExecuteAsync();
        Assert.Equal(new[] { "Second Game", "Test Game", "Third Game" }, flow.PlannedGames.Select(g => g.Title));

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(ImportFlowState.Finished, flow.State);
        Assert.Equal(ImportOutcome.Failed, flow.Result!.Outcome);
        Assert.Equal(UiText.ImportOutcomeTitle(ImportOutcome.Failed), flow.StatusTitle);
        Assert.Equal(UiText.ImportOutcomeText(ImportOutcome.Failed, canUndo: true), flow.StatusText);
        Assert.Equal(NotificationSeverity.Error, flow.StatusSeverity);
        Assert.Equal(3, flow.GameResults.Count);

        Assert.Equal(GameImportStatus.Imported, flow.GameResults[0].Status);

        var failed = flow.GameResults[1];
        Assert.Equal("Test Game", failed.Title);
        Assert.Equal(GameImportStatus.Failed, failed.Status);
        Assert.Equal(ImportStep.RenameEgi, failed.FailedStep);
        Assert.True(failed.ChangesUndone);
        Assert.False(failed.NeedsRepair);
        Assert.Equal(UiText.GameFailedText(ImportStep.RenameEgi, fullyUndone: true), failed.Explanation);
        Assert.Contains("Injected failure", failed.Details, StringComparison.Ordinal);

        var third = flow.GameResults[2];
        Assert.Equal(GameImportStatus.NotStarted, third.Status);
        Assert.Equal(UiText.GameNotStartedText(ImportOutcome.Failed), third.Explanation);

        Assert.NotNull(flow.UndoBackupId);
        var files = fx.Import.RegistryFiles().Keys;
        Assert.Contains(ScanFixture.Guid2 + ".egi", files);
        Assert.DoesNotContain(ScanFixture.Guid1 + ".egi", files);
        Assert.DoesNotContain(ImportFixture.Guid4 + ".egi", files);

        // Statuses after the new search match the disk.
        Assert.True(main.Scan.Games.Single(g => g.Title == "Second Game").IsAlreadyRegistered);
        Assert.Equal(GameStatus.Ready, main.Scan.Games.Single(g => g.Title == "Test Game").Status);
        Assert.Equal(GameStatus.Ready, main.Scan.Games.Single(g => g.Title == "Third Game").Status);
        Assert.False(main.InterruptedImports.HasItems);
        Assert.True(Assert.Single(main.History.Items).CanUndo);
        Assert.False(main.IsBusy);
    }

    [Fact]
    public async Task ReplacedEntry_IsShownBeforehand_AndItsFolderAsALeftover()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateSecondGame();
        var (_, oldDir) = fx.Import.AddReplaceableSecondGameEntry();
        var main = await fx.CreateReadyMainAsync();
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(GameStatus.ConflictReplaceable, game.Status);
        game.IsSelected = true;
        var flow = main.ImportFlow;

        await flow.StartCommand.ExecuteAsync();

        var planned = Assert.Single(flow.PlannedGames);
        Assert.True(planned.ReplacesOldEntry);
        Assert.True(planned.LeavesLeftover);
        Assert.Equal(UiText.ImportReplacementText(oldDir, oldFolderExists: true), Assert.Single(planned.ReplacementNotes));

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(ImportOutcome.Completed, flow.Result!.Outcome);
        Assert.True(flow.HasLeftovers);
        var leftover = Assert.Single(flow.Leftovers);
        var (files, bytes) = ImportFixture.OldFolderContent;
        Assert.Equal(oldDir, leftover.Path);
        Assert.Equal(files, leftover.FileCount);
        Assert.Equal(bytes, leftover.TotalBytes);
        Assert.False(leftover.IsLowerBound);
        Assert.Equal(UiText.LeftoverText(oldDir, files, bytes, isLowerBound: false), leftover.Text);
        Assert.Equal("Second Game", leftover.GameTitle);
        Assert.True(Directory.Exists(oldDir));

        var history = Assert.Single(main.History.Items);
        Assert.Equal(1, history.LeftoverCount);
        Assert.Equal(0, history.CleanedUpLeftoverCount);
        Assert.Equal(UiText.HistoryLeftoversText(1, 0), history.LeftoversText);
    }

    [Fact]
    public async Task UnexpectedException_DoesNotEscape_AndEndsTheBusyState()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.ServiceFactory = (settings, services) => new ImportService(settings, services)
        {
            FaultInjection = (_, _) => throw new SimulatedCrashException(),
        };
        var main = await fx.CreateReadyMainAsync();
        var flow = main.ImportFlow;
        await flow.StartCommand.ExecuteAsync();

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.False(main.IsBusy);
        Assert.Null(main.CurrentActivity);
        Assert.Equal(ImportFlowState.Finished, flow.State);
        Assert.Null(flow.Result);
        Assert.Equal(UiText.ImportUnexpectedTitle, flow.StatusTitle);
        Assert.Contains("Simulated crash", flow.StatusDetails, StringComparison.Ordinal);
        Assert.Null(flow.UndoBackupId);

        // The interrupted journal is found by the check after the operation and blocks new imports.
        Assert.True(main.InterruptedImports.HasItems);
        Assert.Equal(ImportBlocker.InterruptedImport, main.ImportBlocker);
        var history = Assert.Single(main.History.Items);
        Assert.True(history.IsInterrupted);
        Assert.False(history.CanUndo);
        Assert.False(flow.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task ServiceThatCannotBeCreated_DoesNotEscape()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        // From the confirmation on, no service can be created (the check for unfinished imports before it uses the
        // same seam and has to succeed, otherwise importing is not offered at all).
        var noService = false;
        fx.ServiceFactory = (settings, services) =>
            noService ? throw new InvalidOperationException("No service") : new ImportService(settings, services);
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();
        noService = true;

        await main.ImportFlow.ConfirmCommand.ExecuteAsync();

        Assert.False(main.IsBusy);
        Assert.Equal(ImportFlowState.Finished, main.ImportFlow.State);
        Assert.Equal(UiText.ImportUnexpectedTitle, main.ImportFlow.StatusTitle);
        Assert.Contains("No service", main.ImportFlow.StatusDetails, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_WhenImportingIsUnavailable_DoesNothing()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();
        Assert.False(main.CanImport);

        Assert.False(main.ImportFlow.StartCommand.CanExecute(null));
        await main.ImportFlow.StartAsync();
        await main.ImportFlow.ConfirmAsync();

        Assert.Equal(ImportFlowState.None, main.ImportFlow.State);
        Assert.False(main.IsBusy);
        Assert.Empty(fx.BackupFolders());

        // Nothing selected is the same.
        fx.Launcher.SetRunning();
        await main.RefreshLauncherAsync();
        Assert.True(main.CanImport);
        Assert.True(main.ImportFlow.StartCommand.CanExecute(null));
        main.Scan.Games[0].IsSelected = false;
        Assert.False(main.ImportFlow.StartCommand.CanExecute(null));
        await main.ImportFlow.StartAsync();
        Assert.Equal(ImportFlowState.None, main.ImportFlow.State);
    }

    [Fact]
    public async Task ImportedGameWithAnAddOnThatIsNotOn_GetsTheAddOnHint()
    {
        using var fx = new PresentationFixture();
        var dir = fx.Import.CreateFirstGame();
        var scan = await fx.Import.ScanAsync(dir);
        var game = Assert.Single(scan.Games);
        var withAddOn = game with
        {
            AddOns =
            [
                new ScannedAddOn
                {
                    CatalogNamespace = "ns-addon",
                    CatalogItemId = "item-addon",
                    Title = "Sample Add-on",
                    BuildSize = 10,
                    InstallationGuids = [],
                    RegisteredInstallationIds = [],
                },
            ],
        };
        var flow = CreateFlow(fx, [new GameItemViewModel(withAddOn)], scan, () => { });

        await flow.StartAsync();
        await flow.ConfirmAsync();

        Assert.Equal(ImportOutcome.Completed, flow.Result!.Outcome);
        Assert.Equal(UiText.AddOnHint, flow.AddOnHint);
        Assert.Equal(UiText.AddOnHint, Assert.Single(flow.GameResults).AddOnHint);
    }

    [Fact]
    public async Task LauncherStartedDuringTheConfirmation_BlocksIt_UntilItIsClosed()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var created = 0;
        fx.ServiceFactory = (settings, services) =>
        {
            Interlocked.Increment(ref created);
            return new ImportService(settings, services);
        };
        var main = await fx.CreateReadyMainAsync();
        var flow = main.ImportFlow;
        await flow.StartCommand.ExecuteAsync();
        Assert.True(flow.CanConfirm);
        Assert.Equal(ImportBlocker.None, flow.ConfirmBlocker);
        Assert.Null(flow.ConfirmUnavailableReason);
        var recorder = new PropertyRecorder(flow);
        var servicesBefore = Volatile.Read(ref created);

        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();

        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.Equal(ImportBlocker.LauncherRunning, flow.ConfirmBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.LauncherRunning), flow.ConfirmUnavailableReason);
        Assert.False(flow.CanConfirm);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        Assert.Contains(nameof(ImportFlowViewModel.ConfirmUnavailableReason), recorder.Names);
        Assert.Contains(nameof(ImportFlowViewModel.CanConfirm), recorder.Names);

        // Called directly, the confirmation checks the same condition: the import is not run.
        await flow.ConfirmAsync();
        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.Equal(servicesBefore, Volatile.Read(ref created));
        Assert.Empty(fx.BackupFolders());

        // A launcher whose check fails also blocks it, with its own reason.
        fx.Launcher.ThrowOnQuery = new InvalidOperationException("Check failed");
        await main.RefreshLauncherAsync();
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.LauncherCheckFailed), flow.ConfirmUnavailableReason);
        fx.Launcher.ThrowOnQuery = null;

        // Closed again: the plan shown can be confirmed and the import runs.
        fx.Launcher.SetRunning();
        await main.RefreshLauncherAsync();
        Assert.True(flow.CanConfirm);
        Assert.Null(flow.ConfirmUnavailableReason);
        await flow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(ImportOutcome.Completed, flow.Result!.Outcome);
    }

    [Fact]
    public async Task NewSearchDuringTheConfirmation_ClosesTheFlow_WithAMessage()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        var flow = main.ImportFlow;
        await flow.StartCommand.ExecuteAsync();
        Assert.Equal(ImportFlowState.Confirming, flow.State);
        var before = fx.Import.RegistryFiles();

        await main.RescanAsync();

        Assert.Equal(ImportFlowState.None, flow.State);
        Assert.Empty(flow.PlannedGames);
        Assert.Contains(main.Notifications.Items, n => n == UiText.ImportPlanOutdated);
        await flow.ConfirmAsync();
        Assert.Equal(ImportFlowState.None, flow.State);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Empty(fx.BackupFolders());

        // A new import can be prepared from the new search.
        Assert.True(flow.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task OutdatedPlan_IsNotImported_EvenWhenConfirmedDirectly()
    {
        using var fx = new PresentationFixture();
        var dir = fx.Import.CreateFirstGame();
        var scan = await fx.Import.ScanAsync(dir);
        ScanResult? current = scan;
        var notifications = new NotificationCenter();
        var afterCalls = 0;
        var flow = CreateFlow(fx, [new GameItemViewModel(Assert.Single(scan.Games))], scan, () => afterCalls++, () => current, notifications);
        await flow.StartAsync();
        Assert.True(flow.CanConfirm);

        current = await fx.Import.ScanAsync(dir);
        await flow.ConfirmAsync();

        Assert.Equal(ImportFlowState.None, flow.State);
        Assert.Equal(UiText.ImportPlanOutdated, Assert.Single(notifications.Items));
        Assert.Equal(0, afterCalls);
        Assert.Empty(fx.BackupFolders());
    }

    [Fact]
    public async Task InterruptedImportFoundDuringTheConfirmation_BlocksIt()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        var flow = main.ImportFlow;
        await flow.StartCommand.ExecuteAsync();
        Assert.True(flow.CanConfirm);

        fx.Import.WriteFinishedBackup("20261001-080000");
        fx.Import.EditJournal("20261001-080000", j => j.Outcome = JournalOutcome.BackingUp);
        await main.InterruptedImports.RefreshAsync();

        Assert.True(main.InterruptedImports.HasItems);
        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.Equal(ImportBlocker.InterruptedImport, flow.ConfirmBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.InterruptedImport), flow.ConfirmUnavailableReason);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        await flow.ConfirmAsync();
        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.Single(fx.BackupFolders());
    }

    [Fact]
    public async Task FailedImportThatChangedNothing_DoesNotPointToTheUndoButton()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.ServiceFactory = (settings, services) => new ImportService(settings, services)
        {
            FaultInjection = (step, _) =>
            {
                if (step == ImportStep.RenameEgi)
                {
                    throw new IOException("Injected failure");
                }
            },
        };
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();

        await main.ImportFlow.ConfirmCommand.ExecuteAsync();

        var flow = main.ImportFlow;
        Assert.Equal(ImportOutcome.Failed, flow.Result!.Outcome);
        Assert.Null(flow.UndoBackupId);
        Assert.False(flow.UndoCommand.CanExecute(null));
        Assert.Equal(UiText.ImportOutcomeText(ImportOutcome.Failed, canUndo: false), flow.StatusText);
        Assert.NotEqual(UiText.ImportOutcomeText(ImportOutcome.Failed, canUndo: true), flow.StatusText);
    }

    [Fact]
    public void ConfirmationNotes_NameHowManyBackupsAreKept()
    {
        using var fx = new PresentationFixture();
        var main = fx.CreateMain();

        Assert.Equal(UiText.ImportBackupNote(ImportSettings.DefaultBackupsToKeep), main.ImportFlow.ConfirmationNotes[0]);
        Assert.Contains(UiText.FormatCount(ImportSettings.DefaultBackupsToKeep) + " imports", main.ImportFlow.ConfirmationNotes[0], StringComparison.Ordinal);
        Assert.Contains("latest import only", UiText.ImportBackupNote(1), StringComparison.Ordinal);
        Assert.Equal(3, main.ImportFlow.ConfirmationNotes.Count);
    }

    [Fact]
    public async Task FailedFirstGameWithRollbackProblems_UsesPartialChangeOutcomeText_AndCanBeUndoneFromHistory()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.RecycleBin.FailWhen = path => path.EndsWith(".egi", StringComparison.OrdinalIgnoreCase);
        fx.ServiceFactory = (settings, services) => new ImportService(settings, services)
        {
            FaultInjection = (step, _) =>
            {
                if (step == ImportStep.ReplaceRevision)
                {
                    throw new IOException("Injected revision failure");
                }
            },
        };
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();

        await main.ImportFlow.ConfirmCommand.ExecuteAsync();

        var flow = main.ImportFlow;
        Assert.Equal(ImportOutcome.Failed, flow.Result!.Outcome);
        Assert.NotNull(flow.UndoBackupId);
        Assert.True(flow.UndoCommand.CanExecute(null));
        Assert.Equal(UiText.ImportOutcomeText(ImportOutcome.Failed, canUndo: true, anyImported: false), flow.StatusText);
        Assert.DoesNotContain("Games added before it", flow.StatusText!, StringComparison.OrdinalIgnoreCase);
        var historyItem = Assert.Single(main.History.Items);
        Assert.True(historyItem.CanUndo);
        Assert.Same(historyItem, main.History.LatestUndoable);
        Assert.True(main.UndoLatestImportCommand.CanExecute(null));

        // Clearing the Recycle Bin fault lets the user undo it from the main screen / history.
        fx.Import.RecycleBin.FailWhen = null;
        await main.UndoLatestImportCommand.ExecuteAsync();
        Assert.Equal(RollbackFlowState.Confirming, main.RollbackFlow.State);
        await main.RollbackFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(RollbackOutcome.Completed, main.RollbackFlow.Result!.Outcome);
        Assert.False(Assert.Single(main.History.Items).CanUndo);
        Assert.Null(main.History.LatestUndoable);
    }

    [Fact]
    public async Task UncheckingAGameDuringConfirmation_ClosesThePlan_AndPreventsStaleImport()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        var main = await fx.CreateReadyMainAsync();
        Assert.Equal(2, main.SelectedCount);
        var flow = main.ImportFlow;
        await flow.StartCommand.ExecuteAsync();
        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.Equal(2, flow.PlannedGames.Count);
        Assert.True(main.Scan.Games[0].CanChangeSelection);
        var before = fx.Import.RegistryFiles();

        main.Scan.Games[0].IsSelected = false;

        Assert.Equal(ImportFlowState.None, flow.State);
        Assert.Empty(flow.PlannedGames);
        Assert.Contains(main.Notifications.Items, n => n == UiText.ImportPlanOutdated);
        await flow.ConfirmAsync();
        Assert.Equal(ImportFlowState.None, flow.State);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Empty(fx.BackupFolders());
        Assert.True(flow.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckingAnAdditionalGameDuringConfirmation_ClosesThePlan_AndPreventsStaleImport()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        var main = await fx.CreateReadyMainAsync();
        var second = main.Scan.Games.Single(g => g.Title == "Second Game");
        second.IsSelected = false;
        var flow = main.ImportFlow;
        await flow.StartCommand.ExecuteAsync();
        Assert.Equal(ImportFlowState.Confirming, flow.State);
        Assert.Single(flow.PlannedGames);
        Assert.True(second.CanChangeSelection);
        var before = fx.Import.RegistryFiles();

        second.IsSelected = true;

        Assert.Equal(ImportFlowState.None, flow.State);
        Assert.Empty(flow.PlannedGames);
        Assert.Contains(main.Notifications.Items, n => n == UiText.ImportPlanOutdated);
        await flow.ConfirmAsync();
        Assert.Equal(ImportFlowState.None, flow.State);
        ImportFixture.AssertSameFiles(before, fx.Import.RegistryFiles());
        Assert.Empty(fx.BackupFolders());
        Assert.True(flow.StartCommand.CanExecute(null));
    }

    private static ImportFlowViewModel CreateFlow(
        PresentationFixture fx,
        IReadOnlyList<GameItemViewModel> games,
        ScanResult scan,
        Action afterOperation,
        Func<ScanResult?>? currentScan = null,
        NotificationCenter? notifications = null)
    {
        var dependencies = fx.Dependencies;
        return new ImportFlowViewModel(
            dependencies.CreateImportService,
            new BusyTracker(),
            notifications ?? new NotificationCenter(),
            () => true,
            () => new ImportSelection(games, scan),
            () => ImportBlocker.None,
            currentScan ?? (() => scan),
            () =>
            {
                afterOperation();
                return Task.CompletedTask;
            },
            _ => Task.CompletedTask,
            ImportSettings.DefaultBackupsToKeep);
    }
}
