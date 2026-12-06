using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

/// <summary>
/// Flags and texts the window binds to directly: they are never null where the window needs a value, and they report
/// every change (a compiled binding does not call a function when an argument becomes null).
/// </summary>
public sealed class WindowSupportTests
{
    private const string UnreadableId = "20261001-090000";

    [Fact]
    public async Task LauncherCloseResult_FlagsAndTexts_FollowTheOutcome()
    {
        using var fx = new PresentationFixture();
        var main = fx.CreateMain();
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.Launcher.RefreshAsync();
        var launcher = main.Launcher;
        Assert.False(launcher.HasCloseResult);
        Assert.Null(launcher.CloseResultTitle);
        Assert.Null(launcher.CloseResultMessage);
        Assert.Equal(NotificationSeverity.Info, launcher.CloseResultSeverity);
        var recorder = new PropertyRecorder(launcher);

        launcher.RequestClose();
        await launcher.ConfirmCloseAsync();

        var result = Assert.IsType<Notification>(launcher.CloseResult);
        Assert.True(launcher.HasCloseResult);
        Assert.Equal(result.Title, launcher.CloseResultTitle);
        Assert.Equal(result.Message, launcher.CloseResultMessage);
        Assert.Equal(result.Details, launcher.CloseResultDetails);
        Assert.Equal(result.Severity, launcher.CloseResultSeverity);
        Assert.Contains(nameof(LauncherViewModel.HasCloseResult), recorder.Names);
        Assert.Contains(nameof(LauncherViewModel.CloseResultTitle), recorder.Names);

        recorder.Clear();
        launcher.DismissCloseResultCommand.Execute(null);

        Assert.False(launcher.HasCloseResult);
        Assert.Null(launcher.CloseResultTitle);
        Assert.Null(launcher.CloseResultMessage);
        Assert.Null(launcher.CloseResultDetails);
        Assert.Equal(NotificationSeverity.Info, launcher.CloseResultSeverity);
        foreach (var name in new[]
                 {
                     nameof(LauncherViewModel.HasCloseResult), nameof(LauncherViewModel.CloseResultTitle),
                     nameof(LauncherViewModel.CloseResultMessage), nameof(LauncherViewModel.CloseResultDetails),
                     nameof(LauncherViewModel.CloseResultSeverity),
                 })
        {
            Assert.Contains(name, recorder.Names);
        }
    }

    [Fact]
    public async Task StatusLine_IsTheActivityWhileBusy_AndReadyOtherwise()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();
        Assert.Equal(UiText.StatusReady, main.StatusLine);
        var values = new ValueRecorder<string>(main, nameof(MainViewModel.StatusLine), () => main.StatusLine);

        await main.InitializeAsync();

        Assert.Contains(UiText.ActivityCheckingLauncher, values.Values);
        Assert.Contains(UiText.ActivityScanning, values.Values);
        Assert.All(values.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
        Assert.Equal(UiText.StatusReady, values.Values[^1]);
        Assert.Equal(UiText.StatusReady, main.StatusLine);
        Assert.Null(main.CurrentActivity);
    }

    [Fact]
    public async Task HasImportUnavailableReason_FollowsTheBlocker()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);
        Assert.False(main.HasImportUnavailableReason);
        var flags = new ValueRecorder<bool>(main, nameof(MainViewModel.HasImportUnavailableReason), () => main.HasImportUnavailableReason);

        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();
        Assert.True(main.HasImportUnavailableReason);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.LauncherRunning), main.ImportUnavailableReason);

        // Closing the launcher lifts the block: the flag and the reason go together.
        fx.Launcher.SetRunning();
        await main.RefreshLauncherAsync();
        Assert.False(main.HasImportUnavailableReason);
        Assert.Null(main.ImportUnavailableReason);
        Assert.Equal(new[] { true, false }, flags.Values);
    }

    [Fact]
    public void OtherOperationPending_ComesRightAfterBusy()
    {
        var good = TestGames.Result();
        var noRegistry = TestGames.Result(b => b.RegistryAvailable = false);
        var failed = InterruptedCheckStatus.Failed;
        Assert.Equal(ImportBlocker.Busy, ImportAvailability.Evaluate(true, ScanState.Cancelled, noRegistry, true, failed, LauncherState.Running, 0, otherOperationPending: true));
        Assert.Equal(ImportBlocker.OtherOperationPending, ImportAvailability.Evaluate(false, ScanState.Cancelled, noRegistry, true, failed, LauncherState.Running, 0, otherOperationPending: true));
        Assert.Equal(ImportBlocker.NotScanned, ImportAvailability.Evaluate(false, ScanState.Cancelled, noRegistry, true, failed, LauncherState.Running, 0, otherOperationPending: false));
        Assert.Equal(ImportBlocker.OtherOperationPending, ImportAvailability.Evaluate(false, ScanState.Completed, good, false, InterruptedCheckStatus.Succeeded, LauncherState.NotRunning, 1, otherOperationPending: true));
        Assert.False(string.IsNullOrWhiteSpace(UiText.ImportBlockedReason(ImportBlocker.OtherOperationPending)));
    }

    [Fact]
    public async Task AnotherOperationWaitingForConfirmation_IsTheReasonImportIsUnavailable()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var folder = Path.Combine(fx.Import.BackupRoot, UnreadableId);
        Directory.CreateDirectory(Path.Combine(folder, "registry"));
        File.WriteAllText(Path.Combine(folder, "journal.json"), "{ not json");
        var main = await fx.CreateReadyMainAsync();
        Assert.Equal(ImportBlocker.InterruptedImport, main.ImportBlocker);
        var item = Assert.Single(main.InterruptedImports.Items);

        // The removal of the backup folder waits for confirmation: that is the reason now (it ranks above the rest).
        await main.DismissBackupCommand.ExecuteAsync(item);
        Assert.Equal(OperationFlowState.Confirming, main.DismissFlow.State);
        Assert.Equal(ImportBlocker.OtherOperationPending, main.ImportBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.OtherOperationPending), main.ImportUnavailableReason);
        Assert.True(main.HasImportUnavailableReason);
        Assert.False(main.ImportFlow.StartCommand.CanExecute(null));

        // Cancelled: the earlier reason is back.
        main.DismissFlow.CancelCommand.Execute(null);
        Assert.Equal(ImportBlocker.InterruptedImport, main.ImportBlocker);

        // Moved away: a shown result of another operation does not block (starting the import closes it).
        await main.DismissBackupCommand.ExecuteAsync(item);
        await main.DismissFlow.ConfirmCommand.ExecuteAsync();
        Assert.Equal(OperationFlowState.Finished, main.DismissFlow.State);
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);

        // The import's own confirmation is not "another operation".
        await main.ImportFlow.StartCommand.ExecuteAsync();
        Assert.Equal(ImportFlowState.Confirming, main.ImportFlow.State);
        Assert.Equal(OperationFlowState.None, main.DismissFlow.State);
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);
        Assert.False(main.HasImportUnavailableReason);
    }

    [Fact]
    public async Task ImportResult_OffersUndoAndCleanup_UntilItIsClosed()
    {
        using var fx = new PresentationFixture();
        var (main, _, _) = await CleanupFlowTests.ImportReplacementAsync(fx);
        var flow = main.ImportFlow;
        Assert.True(flow.OffersUndo);
        Assert.True(flow.OffersCleanup);
        Assert.Equal(flow.UndoBackupId is not null, flow.OffersUndo);
        var recorder = new PropertyRecorder(flow);

        flow.CloseCommand.Execute(null);

        Assert.False(flow.OffersUndo);
        Assert.False(flow.OffersCleanup);
        Assert.Contains(nameof(ImportFlowViewModel.OffersUndo), recorder.Names);
        Assert.Contains(nameof(ImportFlowViewModel.OffersCleanup), recorder.Names);
    }

    [Fact]
    public void Flows_GiveTheirButtonTexts()
    {
        using var fx = new PresentationFixture();
        var main = fx.CreateMain();
        Assert.Equal(UiText.CheckAgainButton, main.RollbackFlow.CheckAgainButtonText);
        Assert.Equal(UiText.CloseButton, main.RollbackFlow.CloseButtonText);
        Assert.Equal(UiText.CloseButton, main.ImportFlow.CloseButtonText);
        Assert.Equal(main.RecoveryFlow.CheckAgainButtonText, main.RollbackFlow.CheckAgainButtonText);
    }

    [Fact]
    public async Task FolderAddedByPath_IsNoLongerSuggested_AndTheSummaryFollows()
    {
        using var fx = new ScanFixture();
        var first = Path.Combine(fx.GamesDir, "First");
        var otherParent = Path.Combine(fx.Root, "more-games");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(otherParent);
        fx.AddEgi(ScanFixture.Guid1, first);
        fx.AddEgi(ScanFixture.Guid3, Path.Combine(otherParent, "Third"), app: "app-three");
        var folders = new ScanFoldersViewModel(new MemorySettingsStore(), fx.Paths, new NotificationCenter());
        await folders.LoadAsync();
        Assert.Equal(new[] { fx.GamesDir, otherParent }.Order(StringComparer.OrdinalIgnoreCase), folders.Suggestions);
        Assert.Equal(UiText.NoFoldersText, folders.FoldersSummary);
        var recorder = new PropertyRecorder(folders);

        // Typed or chosen in the folder picker: the same path as a suggestion.
        var result = await folders.AddFolderAsync(fx.GamesDir);

        Assert.True(result.IsAdded);
        Assert.Equal(new[] { otherParent }, folders.Suggestions);
        Assert.Contains(nameof(ScanFoldersViewModel.FoldersSummary), recorder.Names);
        Assert.Equal(UiText.FoldersSummary([fx.GamesDir]), folders.FoldersSummary);
        Assert.Contains(fx.GamesDir, folders.FoldersSummary, StringComparison.Ordinal);

        // A folder that contains a suggestion covers it as well.
        await folders.AddFolderAsync(fx.Root);
        Assert.Empty(folders.Suggestions);
        Assert.False(folders.HasSuggestions);
        Assert.Equal(new[] { fx.Root }, folders.Folders);

        // A refused folder leaves the suggestions as they are.
        await folders.RemoveFolderAsync(fx.Root);
        var before = folders.Suggestions.ToList();
        Assert.NotEmpty(before);
        await folders.AddFolderAsync(Path.Combine(fx.Root, "does-not-exist"));
        Assert.Equal(before, folders.Suggestions);
    }
}
