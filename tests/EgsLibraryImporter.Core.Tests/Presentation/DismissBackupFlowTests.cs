using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class DismissBackupFlowTests
{
    private const string Id = "20261001-090000";

    [Fact]
    public async Task FolderWithoutReadableRecord_GoesToTheRecycleBin_AndImportingIsUnblocked()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var folder = CreateUnreadableBackup(fx);
        var main = await fx.CreateReadyMainAsync();
        var item = Assert.Single(main.InterruptedImports.Items);
        Assert.Equal(InterruptedImportKind.UnreadableRecord, item.Kind);
        Assert.True(item.CanDismiss);
        Assert.False(item.CanRecover);
        Assert.Equal(ImportBlocker.InterruptedImport, main.ImportBlocker);
        Assert.False(main.RecoverCommand.CanExecute(item));
        Assert.True(main.DismissBackupCommand.CanExecute(item));
        var flow = main.DismissFlow;
        var states = new ValueRecorder<OperationFlowState>(flow, nameof(OperationFlowViewModel.State), () => flow.State);

        await main.DismissBackupCommand.ExecuteAsync(item);

        Assert.Equal(OperationFlowState.Confirming, flow.State);
        Assert.False(main.IsBusy);
        Assert.Equal(folder, flow.FolderPath);
        Assert.Equal(UiText.DismissConfirmTitle, flow.StatusTitle);
        Assert.Equal(UiText.DismissConfirmText(UiText.FormatTime(new DateTime(2026, 10, 1, 9, 0, 0))), flow.StatusText);
        Assert.Contains(UiText.DismissCheckLauncherNote, flow.ConfirmationNotes);
        Assert.Contains(UiText.DismissRecycleBinNote, flow.ConfirmationNotes);
        Assert.Contains(folder, flow.StatusDetails, StringComparison.Ordinal);
        Assert.True(Directory.Exists(folder));
        Assert.Empty(fx.Import.RecycleBin.Recycled);

        // The launcher's list is not touched, so a running launcher does not block this confirmation.
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();
        Assert.True(flow.CanConfirm);
        Assert.Null(flow.ConfirmUnavailableReason);

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(
            new[] { OperationFlowState.Checking, OperationFlowState.Confirming, OperationFlowState.Running, OperationFlowState.Finished },
            states.Values);
        Assert.Equal(DismissOutcome.Recycled, flow.Result!.Outcome);
        Assert.False(flow.IsUnconfirmed);
        Assert.Equal(UiText.DismissOutcomeTitle(DismissOutcome.Recycled, unconfirmed: false), flow.StatusTitle);
        Assert.Equal(UiText.DismissOutcomeText(DismissOutcome.Recycled, unconfirmed: false), flow.StatusText);
        Assert.Equal(NotificationSeverity.Success, flow.StatusSeverity);
        Assert.False(Directory.Exists(folder));
        Assert.Equal(folder, Assert.Single(fx.Import.RecycleBin.RecycledPaths));

        // The block is gone; only the launcher stands in the way now.
        Assert.False(main.IsBusy);
        Assert.False(main.InterruptedImports.HasItems);
        Assert.Empty(main.History.Items);
        Assert.Equal(ImportBlocker.LauncherRunning, main.ImportBlocker);
        fx.Launcher.SetRunning();
        await main.RefreshLauncherAsync();
        Assert.True(main.CanImport);
    }

    [Fact]
    public async Task CancelOnTheConfirmation_ChangesNothing()
    {
        using var fx = new PresentationFixture();
        var folder = CreateUnreadableBackup(fx);
        var main = await fx.CreateReadyMainAsync();

        await main.StartDismissAsync(Id);
        Assert.Equal(OperationFlowState.Confirming, main.DismissFlow.State);
        main.DismissFlow.CancelCommand.Execute(null);

        Assert.Equal(OperationFlowState.None, main.DismissFlow.State);
        Assert.Null(main.DismissFlow.FolderPath);
        Assert.True(Directory.Exists(folder));
        Assert.Empty(fx.Import.RecycleBin.Recycled);
        Assert.True(main.InterruptedImports.HasItems);
        Assert.True(main.DismissBackupCommand.CanExecute(main.InterruptedImports.Items[0]));
    }

    [Fact]
    public async Task RecordThatBecameReadable_IsRefusedByItsCode_AndTheFolderStays()
    {
        using var fx = new PresentationFixture();
        var folder = CreateUnreadableBackup(fx);
        var main = await fx.CreateReadyMainAsync();
        var flow = main.DismissFlow;
        await main.StartDismissAsync(Id);
        Assert.True(flow.CanConfirm);

        fx.Import.WriteFinishedBackup(Id);
        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(OperationFlowState.Finished, flow.State);
        Assert.Equal(DismissOutcome.Refused, flow.Result!.Outcome);
        Assert.Equal(DismissRefusalKind.JournalReadable, flow.RefusalKind);
        Assert.Equal(UiText.DismissRefusalText(DismissRefusalKind.JournalReadable), flow.RefusalText);
        Assert.Equal(UiText.DismissOutcomeTitle(DismissOutcome.Refused, unconfirmed: false), flow.StatusTitle);
        Assert.Contains(flow.RefusalText!, flow.StatusText, StringComparison.Ordinal);
        Assert.Equal(NotificationSeverity.Warning, flow.StatusSeverity);
        Assert.True(Directory.Exists(folder));
        Assert.Empty(fx.Import.RecycleBin.Recycled);

        // A readable record is a normal backup: it no longer blocks imports.
        Assert.False(main.InterruptedImports.HasItems);
    }

    [Fact]
    public async Task RefusalOnTheCheck_IsShownByItsCode()
    {
        using var fx = new PresentationFixture();
        var main = await fx.CreateReadyMainAsync();
        fx.Import.WriteFinishedBackup(Id);

        await main.StartDismissAsync(Id);

        var flow = main.DismissFlow;
        Assert.Equal(OperationFlowState.Refused, flow.State);
        Assert.Equal(DismissRefusalKind.JournalReadable, flow.RefusalKind);
        Assert.Equal(UiText.DismissRefusedTitle, flow.StatusTitle);
        Assert.Equal(UiText.Sentences(UiText.DismissRefusalText(DismissRefusalKind.JournalReadable), UiText.NothingChangedNote), flow.StatusText);
        Assert.False(flow.ConfirmCommand.CanExecute(null));
        Assert.True(flow.CheckAgainCommand.CanExecute(null));
        Assert.True(Directory.Exists(Path.Combine(fx.Import.BackupRoot, Id)));

        await main.StartDismissAsync("20200101-000000");
        Assert.Equal(DismissRefusalKind.BackupNotFound, flow.RefusalKind);
        Assert.Equal(UiText.DismissRefusalText(DismissRefusalKind.BackupNotFound), flow.RefusalText);
        Assert.False(main.IsBusy);
    }

    [Fact]
    public async Task RecycleBinFailure_LeavesTheFolder_AndSaysSo()
    {
        using var fx = new PresentationFixture();
        var folder = CreateUnreadableBackup(fx);
        var main = await fx.CreateReadyMainAsync();
        fx.Import.RecycleBin.FailWhen = path => path == folder;
        var flow = main.DismissFlow;

        await main.StartDismissAsync(Id);
        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(DismissOutcome.Failed, flow.Result!.Outcome);
        Assert.False(flow.IsUnconfirmed);
        Assert.Equal(UiText.DismissOutcomeTitle(DismissOutcome.Failed, unconfirmed: false), flow.StatusTitle);
        Assert.Equal(UiText.DismissOutcomeText(DismissOutcome.Failed, unconfirmed: false), flow.StatusText);
        Assert.Equal(NotificationSeverity.Error, flow.StatusSeverity);
        Assert.Contains("Injected", flow.StatusDetails, StringComparison.Ordinal);
        Assert.True(Directory.Exists(folder));
        Assert.True(main.InterruptedImports.HasItems);
        Assert.Equal(ImportBlocker.InterruptedImport, main.ImportBlocker);
    }

    [Fact]
    public async Task UnconfirmedMove_IsSaidPlainly()
    {
        using var fx = new PresentationFixture();
        var folder = CreateUnreadableBackup(fx);
        var main = await fx.CreateReadyMainAsync();
        fx.Import.RecycleBin.ThrowWhen = path =>
        {
            if (path != folder)
            {
                return null;
            }

            Directory.Move(folder, Path.Combine(fx.Import.Scan.Root, "gone-backup"));
            return new RecycleBinException(RecycleBinErrorKind.DeletedUnconfirmed, "Injected: gone.");
        };
        var flow = main.DismissFlow;

        await main.StartDismissAsync(Id);
        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(DismissOutcome.Recycled, flow.Result!.Outcome);
        Assert.True(flow.IsUnconfirmed);
        Assert.Equal(UiText.DismissOutcomeTitle(DismissOutcome.Recycled, unconfirmed: true), flow.StatusTitle);
        Assert.Equal(UiText.DismissOutcomeText(DismissOutcome.Recycled, unconfirmed: true), flow.StatusText);
        Assert.Equal(NotificationSeverity.Warning, flow.StatusSeverity);
        Assert.False(main.InterruptedImports.HasItems);
    }

    /// <summary>A backup folder of this program's shape whose record (journal) is damaged.</summary>
    private static string CreateUnreadableBackup(PresentationFixture fx)
    {
        var folder = Path.Combine(fx.Import.BackupRoot, Id);
        Directory.CreateDirectory(Path.Combine(folder, "registry"));
        File.WriteAllText(Path.Combine(folder, "journal.json"), "{ not json");
        return folder;
    }
}
