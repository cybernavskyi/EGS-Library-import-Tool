using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Infrastructure;

public enum OperationFlowState
{
    /// <summary>Nothing is being prepared or shown.</summary>
    None,

    /// <summary>A trial run checks what would be done; nothing is changed.</summary>
    Checking,

    /// <summary>The check refused the operation; nothing was changed and no confirmation is offered.</summary>
    Refused,

    /// <summary>What would be done is shown and waits for the user's decision; nothing is changed yet.</summary>
    Confirming,

    /// <summary>The operation runs; it cannot be stopped halfway.</summary>
    Running,

    /// <summary>The operation ended (in any way); its result is shown.</summary>
    Finished,
}

/// <summary>
/// A writing operation on one backup: a trial run shows what would be done, the user confirms, the operation runs
/// and its result is shown; afterwards everything is read again. Nothing is changed before the confirmation, the
/// confirmation is offered only while nothing stands in the way, and the result is always read from the core's result
/// object, never from the last progress message. No method throws. Used from the interface thread.
/// </summary>
public abstract class OperationFlowViewModel : ObservableObject
{
    private readonly BusyTracker _busy;
    private readonly Func<bool> _canStart;
    private readonly Func<ImportBlocker> _confirmationBlocker;
    private readonly Func<Task> _afterOperation;

    private OperationFlowState _state = OperationFlowState.None;
    private string? _targetId;
    private string? _statusTitle;
    private string? _statusText;
    private string? _statusDetails;
    private NotificationSeverity _statusSeverity = NotificationSeverity.Info;
    private bool _hasWork;
    private string? _progressText;
    private string? _progressNote;
    private double _progressFraction;
    private int _runId;

    /// <param name="canStart">Whether the operation can be checked now (no other operation waits for a confirmation).</param>
    /// <param name="confirmationBlocker">What stands in the way of confirming a shown operation now.</param>
    /// <param name="afterOperation">Brings everything up to date after the operation; called while the busy state is held.</param>
    private protected OperationFlowViewModel(
        BusyTracker busy,
        NotificationCenter notifications,
        Func<bool> canStart,
        Func<ImportBlocker> confirmationBlocker,
        Func<Task> afterOperation)
    {
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(canStart);
        ArgumentNullException.ThrowIfNull(confirmationBlocker);
        ArgumentNullException.ThrowIfNull(afterOperation);
        _busy = busy;
        Notifications = notifications;
        _canStart = canStart;
        _confirmationBlocker = confirmationBlocker;
        _afterOperation = afterOperation;

        ConfirmCommand = new AsyncCommand(ConfirmAsync, () => CanConfirm, notifications.ReportUnexpected);
        CancelCommand = new RelayCommand(Cancel, () => _state is OperationFlowState.Confirming or OperationFlowState.Refused, notifications.ReportUnexpected);
        CloseCommand = new RelayCommand(Close, () => _state is OperationFlowState.Finished or OperationFlowState.Refused, notifications.ReportUnexpected);
        CheckAgainCommand = new AsyncCommand(CheckAgainAsync, () => CanCheckAgain, notifications.ReportUnexpected);

        _busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                RaiseCommands();
            }
        };
    }

    private protected NotificationCenter Notifications { get; }

    public OperationFlowState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsActive));
                OnPropertyChanged(nameof(IsChecking));
                OnPropertyChanged(nameof(IsRefused));
                OnPropertyChanged(nameof(IsConfirming));
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(IsFinished));
                RaiseCommands();
            }
        }
    }

    /// <summary>Something of the operation is shown (any state except <see cref="OperationFlowState.None"/>).</summary>
    public bool IsActive => _state != OperationFlowState.None;

    public bool IsChecking => _state == OperationFlowState.Checking;

    public bool IsRefused => _state == OperationFlowState.Refused;

    /// <summary>The trial run's result waits for the user's decision.</summary>
    public bool IsConfirming => _state == OperationFlowState.Confirming;

    public bool IsRunning => _state == OperationFlowState.Running;

    public bool IsFinished => _state == OperationFlowState.Finished;

    /// <summary>The operation can be checked now: no operation runs and nothing else waits for a confirmation.</summary>
    public bool CanStart =>
        (_state is OperationFlowState.None or OperationFlowState.Refused or OperationFlowState.Finished)
        && !_busy.IsBusy
        && SafeCanStart();

    /// <summary>The trial run found something to do and nothing stands in the way (<see cref="ConfirmBlocker"/>).</summary>
    public bool CanConfirm => _state == OperationFlowState.Confirming && _hasWork && ConfirmBlocker == ImportBlocker.None;

    /// <summary>
    /// While an operation with something to do is shown: what stands in the way of confirming it now (another
    /// operation, the launcher running or not checked); <see cref="ImportBlocker.None"/> otherwise.
    /// </summary>
    public ImportBlocker ConfirmBlocker
    {
        get
        {
            if (_state != OperationFlowState.Confirming || !_hasWork)
            {
                return ImportBlocker.None;
            }

            try
            {
                return _confirmationBlocker();
            }
            catch (Exception ex)
            {
                Notifications.ReportUnexpected(ex);
                return ImportBlocker.Busy;
            }
        }
    }

    /// <summary>One plain reason why the shown operation can't be confirmed right now; null when it can (or none is shown).</summary>
    public string? ConfirmUnavailableReason => UiText.ImportBlockedReason(ConfirmBlocker);

    /// <summary>The trial run found nothing that can be done: an explanation is shown instead of the confirmation.</summary>
    public bool HasNothingToDo => _state == OperationFlowState.Confirming && !_hasWork;

    /// <summary>After a refusal, or when nothing could be done: the same operation can be checked again.</summary>
    public bool CanCheckAgain =>
        (_state == OperationFlowState.Refused || HasNothingToDo)
        && _targetId is not null
        && !_busy.IsBusy
        && SafeCanStart();

    /// <summary>The backup the operation works on.</summary>
    public string? TargetId
    {
        get => _targetId;
        private set => SetProperty(ref _targetId, value);
    }

    public string? StatusTitle
    {
        get => _statusTitle;
        private set => SetProperty(ref _statusTitle, value);
    }

    public string? StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Technical details of the current state (texts of the core, paths); shown only on request.</summary>
    public string? StatusDetails
    {
        get => _statusDetails;
        private set => SetProperty(ref _statusDetails, value);
    }

    public NotificationSeverity StatusSeverity
    {
        get => _statusSeverity;
        private set => SetProperty(ref _statusSeverity, value);
    }

    public abstract string ConfirmButtonText { get; }

    public string CancelButtonText => UiText.CancelButton;

    public string CloseButtonText => UiText.CloseButton;

    public string CheckAgainButtonText => UiText.CheckAgainButton;

    /// <summary>What happens right now, in plain words (while the operation runs).</summary>
    public string? ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    /// <summary>A note for the current stage (for example that the Recycle Bin can take a while); null when none.</summary>
    public string? ProgressNote
    {
        get => _progressNote;
        private set => SetProperty(ref _progressNote, value);
    }

    /// <summary>Done part of the operation, 0 to 1.</summary>
    public double ProgressFraction
    {
        get => _progressFraction;
        private set => SetProperty(ref _progressFraction, value);
    }

    /// <summary>Shown while the operation runs (why to wait).</summary>
    public abstract string RunningNote { get; }

    public AsyncCommand ConfirmCommand { get; }

    /// <summary>Leaves the confirmation (or a refusal) without changing anything.</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>Closes the result (or a refusal).</summary>
    public RelayCommand CloseCommand { get; }

    /// <summary>After a refusal, or when nothing could be done (for example once the launcher is closed): checks again.</summary>
    public AsyncCommand CheckAgainCommand { get; }

    private protected abstract string CheckingActivity { get; }

    private protected abstract string RunningActivity { get; }

    private protected abstract string CheckingTitle { get; }

    private protected abstract string CheckingText { get; }

    private protected abstract string RefusedTitle { get; }

    private protected abstract string CheckUnexpectedText { get; }

    private protected abstract string RunningTitle { get; }

    private protected abstract string StartingText { get; }

    private protected abstract string UnexpectedTitle { get; }

    private protected abstract string UnexpectedText { get; }

    /// <summary>
    /// Checks with a trial run what the operation on <paramref name="targetId"/> would do and shows it for confirmation
    /// (or the reason why it cannot be done). Nothing is changed. Never throws.
    /// </summary>
    public Task StartAsync(string targetId) => StartCoreAsync(targetId, recheck: false);

    /// <summary>
    /// Runs the confirmed operation, shows its result and then brings everything up to date. Never throws.
    /// </summary>
    public async Task ConfirmAsync()
    {
        try
        {
            // The same conditions as the command's, checked here too: the window may call this directly.
            if (!CanConfirm || _targetId is not { } targetId)
            {
                return;
            }

            using var operation = _busy.TryBegin(RunningActivity);
            if (operation is null)
            {
                return;
            }

            var run = ++_runId;
            ProgressText = StartingText;
            ProgressNote = null;
            ProgressFraction = 0;
            SetStatus(RunningTitle, RunningNote, null, NotificationSeverity.Info);
            State = OperationFlowState.Running;

            try
            {
                await RunCoreAsync(targetId, run);
            }
            catch (Exception ex)
            {
                ShowUnexpected(ex);
            }

            _busy.Update(UiText.ActivityUpdatingAfterOperation);
            try
            {
                await _afterOperation();
            }
            catch (Exception ex)
            {
                Notifications.ReportUnexpected(ex);
            }
        }
        catch (Exception ex)
        {
            if (_state == OperationFlowState.Running)
            {
                ShowUnexpected(ex);
            }
            else
            {
                Notifications.ReportUnexpected(ex);
            }
        }
    }

    /// <summary>Leaves the confirmation (or a refusal) without changing anything.</summary>
    public void Cancel()
    {
        if (_state is OperationFlowState.Confirming or OperationFlowState.Refused)
        {
            Reset();
            State = OperationFlowState.None;
        }
    }

    /// <summary>Closes the result (or a refusal).</summary>
    public void Close()
    {
        if (_state is OperationFlowState.Finished or OperationFlowState.Refused)
        {
            Reset();
            State = OperationFlowState.None;
        }
    }

    internal void RaiseCommands()
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(ConfirmBlocker));
        OnPropertyChanged(nameof(ConfirmUnavailableReason));
        OnPropertyChanged(nameof(HasNothingToDo));
        OnPropertyChanged(nameof(CanCheckAgain));
        ConfirmCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        CloseCommand.RaiseCanExecuteChanged();
        CheckAgainCommand.RaiseCanExecuteChanged();
    }

    /// <summary>The trial run: ends with <see cref="ShowRefusal"/>, <see cref="ShowConfirmation"/> or <see cref="ShowCheckFailed"/>. The core runs through <c>Task.Run</c>.</summary>
    private protected abstract Task CheckCoreAsync(string targetId);

    /// <summary>The operation itself: ends with <see cref="ShowResult"/>. The core runs through <c>Task.Run</c>.</summary>
    /// <param name="run">The run; progress reports are applied only while <see cref="IsCurrentRun"/> holds.</param>
    private protected abstract Task RunCoreAsync(string targetId, int run);

    /// <summary>Clears what the subclass shows (plan, result, refusal).</summary>
    private protected abstract void ResetDetails();

    /// <summary>Called when a check starts, after the reset (for example to show when the import was made).</summary>
    private protected virtual void OnStarting(string targetId)
    {
    }

    /// <summary>Called when the operation failed unexpectedly (the result is unknown).</summary>
    private protected virtual void OnUnexpected()
    {
    }

    private protected bool IsCurrentRun(int run) => run == _runId && _state == OperationFlowState.Running;

    private protected void ShowRefusal(string text, string? details)
    {
        SetStatus(RefusedTitle, UiText.Sentences(text, UiText.NothingChangedNote), details, NotificationSeverity.Warning);
        State = OperationFlowState.Refused;
    }

    private protected void ShowCheckFailed(string details)
    {
        SetStatus(RefusedTitle, CheckUnexpectedText, details, NotificationSeverity.Error);
        State = OperationFlowState.Refused;
    }

    /// <param name="hasWork">The trial run found something to do: the confirmation is offered; otherwise the text explains why not.</param>
    private protected void ShowConfirmation(bool hasWork, string title, string text, string? details, NotificationSeverity severity)
    {
        _hasWork = hasWork;
        SetStatus(title, text, details, severity);
        State = OperationFlowState.Confirming;
        RaiseCommands();
    }

    private protected void ShowResult(string title, string text, string? details, NotificationSeverity severity)
    {
        ProgressText = null;
        ProgressNote = null;
        SetStatus(title, text, details, severity);
        State = OperationFlowState.Finished;
    }

    private protected void SetProgress(string? text, string? note, double fraction)
    {
        ProgressText = text;
        ProgressNote = note;
        ProgressFraction = Math.Clamp(fraction, 0, 1);
    }

    private async Task StartCoreAsync(string targetId, bool recheck)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(targetId) || !(recheck ? CanCheckAgain : CanStart))
            {
                return;
            }

            using var operation = _busy.TryBegin(CheckingActivity);
            if (operation is null)
            {
                return;
            }

            Reset();
            TargetId = targetId;
            OnStarting(targetId);
            SetStatus(CheckingTitle, CheckingText, null, NotificationSeverity.Info);
            State = OperationFlowState.Checking;

            await CheckCoreAsync(targetId);
        }
        catch (Exception ex)
        {
            if (_state == OperationFlowState.Checking)
            {
                ShowCheckFailed(ex.ToString());
            }
            else
            {
                Notifications.ReportUnexpected(ex);
            }
        }
    }

    private Task CheckAgainAsync() => _targetId is { } id ? StartCoreAsync(id, recheck: true) : Task.CompletedTask;

    private void ShowUnexpected(Exception exception)
    {
        OnUnexpected();
        ShowResult(UnexpectedTitle, UnexpectedText, exception.ToString(), NotificationSeverity.Error);
    }

    private bool SafeCanStart()
    {
        try
        {
            return _canStart();
        }
        catch (Exception ex)
        {
            Notifications.ReportUnexpected(ex);
            return false;
        }
    }

    private void SetStatus(string title, string text, string? details, NotificationSeverity severity)
    {
        StatusTitle = title;
        StatusText = text;
        StatusDetails = details;
        StatusSeverity = severity;
    }

    private void Reset()
    {
        _runId++;
        _hasWork = false;
        TargetId = null;
        ResetDetails();
        ProgressText = null;
        ProgressNote = null;
        ProgressFraction = 0;
        StatusTitle = null;
        StatusText = null;
        StatusDetails = null;
        StatusSeverity = NotificationSeverity.Info;
    }
}
