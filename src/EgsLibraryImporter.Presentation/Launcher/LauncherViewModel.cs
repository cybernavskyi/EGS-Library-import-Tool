using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Launcher;

public enum LauncherState
{
    /// <summary>Not checked yet.</summary>
    Unknown,
    NotRunning,
    Running,

    /// <summary>The check itself failed; treated as "maybe running".</summary>
    CheckFailed,

    /// <summary>The user asked to close the launcher; waiting for the confirmation.</summary>
    ConfirmingClose,
    Closing,
}

/// <summary>
/// Whether the Epic Games Launcher runs, the banner that explains it, and closing it on an explicit, confirmed user
/// request. Checking only lists processes; nothing is started or stopped except by <see cref="ConfirmCloseAsync"/>.
/// </summary>
public sealed class LauncherViewModel : ObservableObject
{
    private readonly IEpicLauncher _launcher;
    private readonly BusyTracker _busy;
    private readonly NotificationCenter _notifications;
    private readonly Func<LauncherListBackupResult>? _saveListBeforeClose;

    private LauncherState _state = LauncherState.Unknown;
    private IReadOnlyList<string> _runningProcessNames = [];
    private string? _checkError;
    private Notification? _closeResult;
    private LauncherCloseStatus? _lastCloseStatus;
    private bool _closing;
    private int _refreshSequence;

    /// <param name="saveListBeforeClose">
    /// Runs before the launcher is closed: keeps a copy of the new launcher's list of installations. When it fails, the
    /// launcher is not closed.
    /// </param>
    public LauncherViewModel(
        IEpicLauncher launcher,
        BusyTracker busy,
        NotificationCenter notifications,
        Func<LauncherListBackupResult>? saveListBeforeClose = null)
    {
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(notifications);
        _launcher = launcher;
        _busy = busy;
        _notifications = notifications;
        _saveListBeforeClose = saveListBeforeClose;

        RefreshCommand = new AsyncCommand(RefreshAsync, null, notifications.ReportUnexpected);
        RequestCloseCommand = new RelayCommand(RequestClose, () => CanRequestClose, notifications.ReportUnexpected);
        ConfirmCloseCommand = new AsyncCommand(ConfirmCloseAsync, () => _state == LauncherState.ConfirmingClose && !_busy.IsBusy, notifications.ReportUnexpected);
        CancelCloseCommand = new RelayCommand(CancelClose, () => _state == LauncherState.ConfirmingClose, notifications.ReportUnexpected);
        DismissCloseResultCommand = new RelayCommand(() => CloseResult = null, () => _closeResult is not null, notifications.ReportUnexpected);

        _busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                RaiseCommands();
            }
        };
    }

    public LauncherState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(IsConfirmedClosed));
                OnPropertyChanged(nameof(IsConfirmingClose));
                OnPropertyChanged(nameof(CanRequestClose));
                RaiseBannerChanged();
                RaiseCommands();
            }
        }
    }

    /// <summary>The last check found launcher processes (also while the close is being confirmed or runs).</summary>
    public bool IsRunning => _state is LauncherState.Running or LauncherState.ConfirmingClose or LauncherState.Closing;

    /// <summary>The last check succeeded and found no launcher process: the only state in which importing is possible.</summary>
    public bool IsConfirmedClosed => _state == LauncherState.NotRunning;

    public bool IsConfirmingClose => _state == LauncherState.ConfirmingClose;

    public bool CanRequestClose => _state == LauncherState.Running && !_busy.IsBusy;

    /// <summary>Names of the running launcher processes found by the last check.</summary>
    public IReadOnlyList<string> RunningProcessNames
    {
        get => _runningProcessNames;
        private set
        {
            if (SetProperty(ref _runningProcessNames, value))
            {
                OnPropertyChanged(nameof(BannerDetails));
            }
        }
    }

    public string BannerTitle => UiText.LauncherBannerTitle(_state);

    public string BannerText => UiText.LauncherBannerText(_state);

    public NotificationSeverity BannerSeverity => UiText.LauncherBannerSeverity(_state);

    /// <summary>The banner is shown in every state except "closed" (then a short line is enough).</summary>
    public bool IsBannerVisible => _state != LauncherState.NotRunning;

    /// <summary>Technical details for the banner: running processes, or why the check failed.</summary>
    public string? BannerDetails => _state switch
    {
        LauncherState.CheckFailed => _checkError,
        LauncherState.Running or LauncherState.ConfirmingClose or LauncherState.Closing when _runningProcessNames.Count > 0 =>
            UiText.LauncherRunningProcesses(_runningProcessNames),
        _ => null,
    };

    public string ConfirmationTitle => UiText.LauncherConfirmTitle;

    public string ConfirmationText => UiText.LauncherConfirmText;

    /// <summary>Outcome of the last close attempt, until the user dismisses it.</summary>
    public Notification? CloseResult
    {
        get => _closeResult;
        private set
        {
            if (SetProperty(ref _closeResult, value))
            {
                OnPropertyChanged(nameof(HasCloseResult));
                OnPropertyChanged(nameof(CloseResultTitle));
                OnPropertyChanged(nameof(CloseResultMessage));
                OnPropertyChanged(nameof(CloseResultDetails));
                OnPropertyChanged(nameof(CloseResultSeverity));
                DismissCloseResultCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>An outcome of closing the launcher is shown (<see cref="CloseResult"/> is set).</summary>
    public bool HasCloseResult => _closeResult is not null;

    /// <summary>Title of <see cref="CloseResult"/>; null when none is shown.</summary>
    public string? CloseResultTitle => _closeResult?.Title;

    /// <summary>Text of <see cref="CloseResult"/>; null when none is shown.</summary>
    public string? CloseResultMessage => _closeResult?.Message;

    /// <summary>Technical details of <see cref="CloseResult"/>; null when none are shown.</summary>
    public string? CloseResultDetails => _closeResult?.Details;

    /// <summary>Severity of <see cref="CloseResult"/>; <see cref="NotificationSeverity.Info"/> when none is shown.</summary>
    public NotificationSeverity CloseResultSeverity => _closeResult?.Severity ?? NotificationSeverity.Info;

    public LauncherCloseStatus? LastCloseStatus
    {
        get => _lastCloseStatus;
        private set => SetProperty(ref _lastCloseStatus, value);
    }

    public AsyncCommand RefreshCommand { get; }

    public RelayCommand RequestCloseCommand { get; }

    public AsyncCommand ConfirmCloseCommand { get; }

    public RelayCommand CancelCloseCommand { get; }

    public RelayCommand DismissCloseResultCommand { get; }

    /// <summary>
    /// Reads the running launcher processes on a background thread. Not tied to the busy state (the window calls it on
    /// a timer); when checks overlap, only the newest one is applied. Never throws.
    /// </summary>
    public async Task RefreshAsync()
    {
        var sequence = ++_refreshSequence;
        try
        {
            IReadOnlyList<EpicProcessInfo> processes;
            try
            {
                processes = await Task.Run(() => _launcher.GetRegistryProcesses() ?? []);
            }
            catch (Exception ex)
            {
                if (sequence == _refreshSequence && !_closing)
                {
                    _checkError = ex.ToString();
                    RunningProcessNames = [];
                    State = LauncherState.CheckFailed;
                    OnPropertyChanged(nameof(BannerDetails));
                }

                return;
            }

            if (sequence != _refreshSequence)
            {
                return;
            }

            _checkError = null;
            RunningProcessNames = processes.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (_closing)
            {
                return;
            }

            var running = processes.Count > 0;
            State = running
                ? _state == LauncherState.ConfirmingClose ? LauncherState.ConfirmingClose : LauncherState.Running
                : LauncherState.NotRunning;
            OnPropertyChanged(nameof(BannerDetails));
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>First step of closing: asks for the confirmation. Nothing is closed here.</summary>
    public void RequestClose()
    {
        if (!CanRequestClose)
        {
            return;
        }

        CloseResult = null;
        State = LauncherState.ConfirmingClose;
    }

    /// <summary>Leaves the confirmation without closing anything.</summary>
    public void CancelClose()
    {
        if (_state == LauncherState.ConfirmingClose)
        {
            State = LauncherState.Running;
        }
    }

    /// <summary>
    /// Second step: closes the launcher (only after <see cref="RequestClose"/>), shows the outcome and checks again.
    /// Never throws.
    /// </summary>
    public async Task ConfirmCloseAsync()
    {
        if (_state != LauncherState.ConfirmingClose)
        {
            return;
        }

        using var operation = _busy.TryBegin(UiText.ActivityClosingLauncher);
        if (operation is null)
        {
            return;
        }

        try
        {
            _closing = true;
            State = LauncherState.Closing;
            try
            {
                var saved = _saveListBeforeClose is { } save ? await Task.Run(save) : null;
                if (saved is { Error: { } saveError })
                {
                    // Without the copy the launcher is left running.
                    LastCloseStatus = LauncherCloseStatus.Failed;
                    CloseResult = UiText.LauncherListBackupFailed(saveError, saved.Folder);
                }
                else
                {
                    var result = await Task.Run(() => _launcher.CloseLauncherAsync());
                    LastCloseStatus = result.Status;
                    var outcome = UiText.LauncherCloseOutcome(result);
                    CloseResult = saved?.Folder is { } folder ? UiText.WithLauncherListCopy(outcome, folder) : outcome;
                }
            }
            catch (Exception ex)
            {
                LastCloseStatus = LauncherCloseStatus.Failed;
                CloseResult = UiText.LauncherCloseFailed(ex.ToString());
            }
            finally
            {
                _closing = false;
            }

            // Until the new check is in, the launcher counts as running.
            State = LauncherState.Running;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _closing = false;
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Refreshes localized banner and confirmation texts after a live language switch and clears stale close result.</summary>
    public void RefreshLocalizedTexts()
    {
        CloseResult = null;
        RaiseBannerChanged();
        OnPropertyChanged(nameof(ConfirmationTitle));
        OnPropertyChanged(nameof(ConfirmationText));
    }

    private void RaiseBannerChanged()
    {
        OnPropertyChanged(nameof(BannerTitle));
        OnPropertyChanged(nameof(BannerText));
        OnPropertyChanged(nameof(BannerSeverity));
        OnPropertyChanged(nameof(IsBannerVisible));
        OnPropertyChanged(nameof(BannerDetails));
    }

    private void RaiseCommands()
    {
        OnPropertyChanged(nameof(CanRequestClose));
        RequestCloseCommand.RaiseCanExecuteChanged();
        ConfirmCloseCommand.RaiseCanExecuteChanged();
        CancelCloseCommand.RaiseCanExecuteChanged();
    }
}
