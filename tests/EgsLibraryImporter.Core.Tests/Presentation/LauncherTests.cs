using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class LauncherTests
{
    private static (LauncherViewModel Model, ScriptedLauncher Launcher, BusyTracker Busy, NotificationCenter Notifications) Create()
    {
        var launcher = new ScriptedLauncher();
        var busy = new BusyTracker();
        var notifications = new NotificationCenter();
        return (new LauncherViewModel(launcher, busy, notifications), launcher, busy, notifications);
    }

    [Fact]
    public async Task Banner_FollowsTheCheck()
    {
        var (model, launcher, _, _) = Create();
        Assert.Equal(LauncherState.Unknown, model.State);
        Assert.True(model.IsBannerVisible);
        Assert.Equal(UiText.LauncherBannerTitle(LauncherState.Unknown), model.BannerTitle);

        launcher.SetRunning("EpicGamesLauncher", "EOSHelper");
        await model.RefreshAsync();
        Assert.Equal(LauncherState.Running, model.State);
        Assert.True(model.IsRunning);
        Assert.False(model.IsConfirmedClosed);
        Assert.True(model.IsBannerVisible);
        Assert.Equal(NotificationSeverity.Warning, model.BannerSeverity);
        Assert.Equal(UiText.LauncherBannerText(LauncherState.Running), model.BannerText);
        Assert.Contains("EpicGamesLauncher", model.BannerDetails, StringComparison.Ordinal);
        Assert.Contains("EOSHelper", model.BannerDetails, StringComparison.Ordinal);
        Assert.True(model.CanRequestClose);

        launcher.SetRunning();
        await model.RefreshAsync();
        Assert.Equal(LauncherState.NotRunning, model.State);
        Assert.True(model.IsConfirmedClosed);
        Assert.False(model.IsBannerVisible);
        Assert.False(model.CanRequestClose);

        launcher.ThrowOnQuery = new InvalidOperationException("CORE-QUERY-FAILED");
        await model.RefreshCommand.ExecuteAsync();
        Assert.Equal(LauncherState.CheckFailed, model.State);
        Assert.False(model.IsConfirmedClosed);
        Assert.Equal(NotificationSeverity.Error, model.BannerSeverity);
        Assert.Contains("CORE-QUERY-FAILED", model.BannerDetails, StringComparison.Ordinal);
        Assert.DoesNotContain("CORE-QUERY-FAILED", model.BannerText, StringComparison.Ordinal);
    }

    [Fact]
    public void BannerTexts_ExistForEveryState()
    {
        foreach (var state in Enum.GetValues<LauncherState>())
        {
            Assert.False(string.IsNullOrWhiteSpace(UiText.LauncherBannerTitle(state)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.LauncherBannerText(state)));
        }
    }

    [Fact]
    public async Task Close_NeedsTheRequestAndTheConfirmation()
    {
        var (model, launcher, _, _) = Create();
        launcher.SetRunning("EpicGamesLauncher");
        await model.RefreshAsync();

        await model.ConfirmCloseAsync();
        await model.ConfirmCloseCommand.ExecuteAsync();
        Assert.Equal(0, launcher.CloseCalls);
        Assert.False(model.ConfirmCloseCommand.CanExecute(null));

        model.RequestCloseCommand.Execute(null);
        Assert.Equal(LauncherState.ConfirmingClose, model.State);
        Assert.True(model.IsConfirmingClose);
        Assert.Equal(UiText.LauncherConfirmText, model.ConfirmationText);
        Assert.Contains("download", model.ConfirmationText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("game", model.ConfirmationText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, launcher.CloseCalls);

        // A timer refresh while the user decides keeps the question open.
        await model.RefreshAsync();
        Assert.Equal(LauncherState.ConfirmingClose, model.State);
        Assert.Equal(0, launcher.CloseCalls);
    }

    [Fact]
    public async Task CancellingTheConfirmation_ReturnsToRunning_WithoutClosing()
    {
        var (model, launcher, busy, _) = Create();
        launcher.SetRunning("EpicGamesLauncher");
        await model.RefreshAsync();
        model.RequestClose();

        model.CancelCloseCommand.Execute(null);

        Assert.Equal(LauncherState.Running, model.State);
        Assert.Equal(0, launcher.CloseCalls);
        Assert.False(busy.IsBusy);
        Assert.Null(model.CloseResult);
    }

    [Fact]
    public async Task RequestClose_DoesNothing_WhenTheLauncherIsNotRunning()
    {
        var (model, launcher, _, _) = Create();
        await model.RefreshAsync();

        model.RequestClose();

        Assert.Equal(LauncherState.NotRunning, model.State);
        Assert.False(model.RequestCloseCommand.CanExecute(null));
        Assert.Equal(0, launcher.CloseCalls);
    }

    public static TheoryData<LauncherCloseStatus> CloseStatuses()
    {
        var data = new TheoryData<LauncherCloseStatus>();
        foreach (var status in Enum.GetValues<LauncherCloseStatus>())
        {
            data.Add(status);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(CloseStatuses))]
    public async Task EveryCloseOutcome_IsExplained_AndTheStateIsCheckedAgain(LauncherCloseStatus status)
    {
        var (model, launcher, busy, _) = Create();
        launcher.SetRunning("EpicGamesLauncher");
        var result = status switch
        {
            LauncherCloseStatus.OtherProcessesRunning => new LauncherCloseResult(status, [new EpicProcessInfo("EpicGamesLauncher", 1000)])
            {
                OtherProcesses = [new EpicProcessInfo("SampleGame", 77)],
            },
            LauncherCloseStatus.Timeout => new LauncherCloseResult(status, [new EpicProcessInfo("EpicGamesLauncher", 1000)]),
            LauncherCloseStatus.Failed => new LauncherCloseResult(status, [new EpicProcessInfo("EpicGamesLauncher", 1000)], "CORE-CLOSE-ERROR"),
            LauncherCloseStatus.AccessDenied => new LauncherCloseResult(status, [new EpicProcessInfo("EpicGamesLauncher", 1000)], "CORE-DENIED"),
            _ => new LauncherCloseResult(status, []),
        };
        launcher.CloseResult = () => result;
        await model.RefreshAsync();
        var queriesBefore = launcher.QueryCalls;
        model.RequestClose();

        await model.ConfirmCloseCommand.ExecuteAsync();

        Assert.Equal(1, launcher.CloseCalls);
        Assert.False(busy.IsBusy);
        Assert.Equal(status, model.LastCloseStatus);
        Assert.Equal(UiText.LauncherCloseOutcome(result), model.CloseResult);
        Assert.True(launcher.QueryCalls > queriesBefore);
        var notice = model.CloseResult!;
        Assert.False(string.IsNullOrWhiteSpace(notice.Title));
        Assert.False(string.IsNullOrWhiteSpace(notice.Message));
        switch (status)
        {
            case LauncherCloseStatus.Closed:
                Assert.Equal(NotificationSeverity.Success, notice.Severity);
                Assert.Equal(LauncherState.NotRunning, model.State);
                break;
            case LauncherCloseStatus.OtherProcessesRunning:
                Assert.Contains("SampleGame", notice.Message, StringComparison.Ordinal);
                Assert.Equal(LauncherState.Running, model.State);
                break;
            case LauncherCloseStatus.Timeout:
                Assert.Contains("EpicGamesLauncher", notice.Message, StringComparison.Ordinal);
                Assert.Equal(LauncherState.Running, model.State);
                break;
            case LauncherCloseStatus.Failed:
                Assert.Equal(NotificationSeverity.Error, notice.Severity);
                Assert.DoesNotContain("CORE-CLOSE-ERROR", notice.Message, StringComparison.Ordinal);
                Assert.Contains("CORE-CLOSE-ERROR", notice.Details, StringComparison.Ordinal);
                Assert.Equal(LauncherState.Running, model.State);
                break;
            default:
                Assert.Equal(NotificationSeverity.Error, notice.Severity);
                Assert.Equal(LauncherState.Running, model.State);
                break;
        }

        Assert.All(
            Enum.GetValues<LauncherCloseStatus>().Where(s => s != status),
            other => Assert.NotEqual(UiText.LauncherCloseOutcome(new LauncherCloseResult(other, [])).Title, notice.Title));

        model.DismissCloseResultCommand.Execute(null);
        Assert.Null(model.CloseResult);
    }

    [Fact]
    public async Task ListCopyFails_TheLauncherIsNotClosed_AndTheReasonIsShown()
    {
        var launcher = new ScriptedLauncher();
        var busy = new BusyTracker();
        var calls = 0;
        var model = new LauncherViewModel(launcher, busy, new NotificationCenter(), () =>
        {
            calls++;
            return new LauncherListBackupResult { Error = "CORE-COPY-FAILED" };
        });
        launcher.SetRunning("EpicGamesLauncher");
        await model.RefreshAsync();
        model.RequestClose();

        await model.ConfirmCloseCommand.ExecuteAsync();

        Assert.Equal(1, calls);
        Assert.Equal(0, launcher.CloseCalls);
        Assert.False(busy.IsBusy);
        Assert.Equal(LauncherCloseStatus.Failed, model.LastCloseStatus);
        Assert.Equal(LauncherState.Running, model.State);
        var notice = model.CloseResult!;
        Assert.Equal(NotificationSeverity.Error, notice.Severity);
        Assert.Equal(UiText.LauncherListBackupFailed("x", null).Title, notice.Title);
        Assert.Contains("left open", notice.Message, StringComparison.Ordinal);
        Assert.Contains("CORE-COPY-FAILED", notice.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("CORE-COPY-FAILED", notice.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListCopied_TheLauncherIsClosed_AndTheCopyIsNamedInTheDetails()
    {
        var launcher = new ScriptedLauncher();
        var model = new LauncherViewModel(launcher, new BusyTracker(), new NotificationCenter(), () =>
            new LauncherListBackupResult { Folder = @"D:\Backups\launcher-close-1", CopiedFiles = [@"D:\Backups\launcher-close-1\installations.jsonl"] });
        launcher.SetRunning("EpicGamesLauncher");
        await model.RefreshAsync();
        model.RequestClose();

        await model.ConfirmCloseCommand.ExecuteAsync();

        Assert.Equal(1, launcher.CloseCalls);
        Assert.Equal(LauncherCloseStatus.Closed, model.LastCloseStatus);
        Assert.Equal(NotificationSeverity.Success, model.CloseResult!.Severity);
        Assert.Contains(@"D:\Backups\launcher-close-1", model.CloseResult.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExceptionWhileClosing_BecomesAnOutcome_AndClearsBusy()
    {
        var (model, launcher, busy, notifications) = Create();
        launcher.SetRunning("EpicGamesLauncher");
        launcher.ThrowOnClose = new InvalidOperationException("CORE-BOOM");
        await model.RefreshAsync();
        model.RequestClose();

        await model.ConfirmCloseCommand.ExecuteAsync();

        Assert.False(busy.IsBusy);
        Assert.False(model.ConfirmCloseCommand.IsRunning);
        Assert.Equal(LauncherCloseStatus.Failed, model.LastCloseStatus);
        Assert.Equal(NotificationSeverity.Error, model.CloseResult!.Severity);
        Assert.Contains("CORE-BOOM", model.CloseResult.Details, StringComparison.Ordinal);
        Assert.Equal(LauncherState.Running, model.State);
        Assert.Empty(notifications.Items);
    }

    [Fact]
    public async Task SecondConfirmation_WhileClosing_DoesNotStartASecondClose()
    {
        var (model, launcher, busy, _) = Create();
        launcher.SetRunning("EpicGamesLauncher");
        launcher.PendingClose = new TaskCompletionSource<LauncherCloseResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        await model.RefreshAsync();
        model.RequestClose();

        var first = model.ConfirmCloseCommand.ExecuteAsync();
        Assert.True(SpinWait.SpinUntil(() => launcher.CloseCalls == 1, TimeSpan.FromSeconds(10)));
        Assert.True(busy.IsBusy);
        Assert.Equal(UiText.ActivityClosingLauncher, busy.CurrentActivity);
        Assert.Equal(LauncherState.Closing, model.State);
        Assert.False(model.ConfirmCloseCommand.CanExecute(null));

        await model.ConfirmCloseCommand.ExecuteAsync();
        await model.ConfirmCloseAsync();
        model.RequestClose();
        Assert.Equal(1, launcher.CloseCalls);

        launcher.PendingClose.SetResult(new LauncherCloseResult(LauncherCloseStatus.Closed, []));
        await first;

        Assert.Equal(1, launcher.CloseCalls);
        Assert.False(busy.IsBusy);
        Assert.Equal(LauncherState.NotRunning, model.State);
    }

    [Fact]
    public async Task Close_IsNotOffered_WhileAnotherOperationRuns()
    {
        var (model, launcher, busy, _) = Create();
        launcher.SetRunning("EpicGamesLauncher");
        await model.RefreshAsync();

        using (busy.TryBegin("other"))
        {
            Assert.False(model.CanRequestClose);
            model.RequestClose();
            Assert.Equal(LauncherState.Running, model.State);
        }

        model.RequestClose();
        using (busy.TryBegin("other"))
        {
            await model.ConfirmCloseAsync();
        }

        Assert.Equal(0, launcher.CloseCalls);
        Assert.Equal(LauncherState.ConfirmingClose, model.State);
    }
}
