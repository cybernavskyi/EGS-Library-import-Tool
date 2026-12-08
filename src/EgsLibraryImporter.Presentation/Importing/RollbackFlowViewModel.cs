using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Importing;

public enum RollbackFlowState
{
    /// <summary>No undo is being prepared or shown.</summary>
    None,

    /// <summary>A trial run checks what would be undone; nothing is changed.</summary>
    Checking,

    /// <summary>The check refused the undo; nothing was changed and no confirmation is offered.</summary>
    Refused,

    /// <summary>The plan is shown and waits for the user's decision; nothing is changed yet.</summary>
    Confirming,

    /// <summary>The undo runs; it cannot be stopped halfway.</summary>
    Running,

    /// <summary>The undo ended (in any way); its result is shown.</summary>
    Finished,
}

/// <summary>One action of an undo for one game: what is (or was) done, in plain words.</summary>
/// <param name="Details">The core's reason (for example why an action is skipped), technical; null when none.</param>
public sealed record RollbackActionItem(
    RollbackActionKind Kind,
    RollbackActionStatus Status,
    string Text,
    string StatusText,
    string Path,
    string? Details);

/// <summary>One game of an undo: a one-line summary and its actions.</summary>
public sealed record RollbackGameItem(
    string Title,
    string Folder,
    string Summary,
    bool HasFailure,
    IReadOnlyList<RollbackActionItem> Actions,
    string Details);

/// <summary>
/// Undoing an import (rollback): a trial run shows what would be done, the user confirms, the undo runs and its result
/// is shown. The result is always read from the <see cref="RollbackResult"/>, never from the last progress message.
/// Nothing is changed before the confirmation; the undo cannot be stopped halfway.
/// </summary>
public sealed class RollbackFlowViewModel : ObservableObject
{
    private readonly Func<ImportService> _createService;
    private readonly BusyTracker _busy;
    private readonly NotificationCenter _notifications;
    private readonly Func<bool> _canStart;
    private readonly Func<Task> _afterOperation;
    private readonly Func<ImportBlocker> _confirmationBlocker;

    private RollbackFlowState _state = RollbackFlowState.None;
    private IReadOnlyList<string> _confirmationNotes = [UiText.RollbackKeepLauncherClosedNote];
    private string? _backupId;
    private string? _timeText;
    private string? _statusTitle;
    private string? _statusText;
    private string? _statusDetails;
    private NotificationSeverity _statusSeverity = NotificationSeverity.Info;
    private RollbackRefusalKind? _refusalKind;
    private string? _refusalText;
    private IReadOnlyList<RollbackGameItem> _plannedGames = [];
    private bool _hasWork;
    private bool _repairsRevision;
    private string? _progressText;
    private string? _progressNote;
    private double _progressFraction;
    private RollbackResult? _result;

    /// <summary>The launcher of the import being undone (from the trial run).</summary>
    private LauncherKind _launcher = LauncherKind.Eosh;
    private IReadOnlyList<RollbackGameItem> _gameResults = [];
    private int _runId;

    /// <param name="canStart">Whether an undo can be checked now (no operation runs, nothing else waits for confirmation).</param>
    /// <param name="confirmationBlocker">What stands in the way of confirming a shown undo now (see <see cref="ImportAvailability.EvaluateUndoConfirmation"/>).</param>
    /// <param name="afterOperation">Brings everything up to date after the undo; called while the busy state is held.</param>
    internal RollbackFlowViewModel(
        Func<ImportService> createService,
        BusyTracker busy,
        NotificationCenter notifications,
        Func<bool> canStart,
        Func<ImportBlocker> confirmationBlocker,
        Func<Task> afterOperation)
    {
        ArgumentNullException.ThrowIfNull(createService);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(canStart);
        ArgumentNullException.ThrowIfNull(confirmationBlocker);
        ArgumentNullException.ThrowIfNull(afterOperation);
        _createService = createService;
        _busy = busy;
        _notifications = notifications;
        _canStart = canStart;
        _confirmationBlocker = confirmationBlocker;
        _afterOperation = afterOperation;

        ConfirmCommand = new AsyncCommand(ConfirmAsync, () => CanConfirm, notifications.ReportUnexpected);
        CancelCommand = new RelayCommand(Cancel, () => _state is RollbackFlowState.Confirming or RollbackFlowState.Refused, notifications.ReportUnexpected);
        CloseCommand = new RelayCommand(Close, () => _state is RollbackFlowState.Finished or RollbackFlowState.Refused, notifications.ReportUnexpected);
        CheckAgainCommand = new AsyncCommand(CheckAgainAsync, () => _state == RollbackFlowState.Refused && _backupId is not null && CanStart, notifications.ReportUnexpected);

        _busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                RaiseCommands();
            }
        };
    }

    public RollbackFlowState State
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

    public bool IsActive => _state != RollbackFlowState.None;

    public bool IsChecking => _state == RollbackFlowState.Checking;

    public bool IsRefused => _state == RollbackFlowState.Refused;

    /// <summary>The plan waits for the user's decision.</summary>
    public bool IsConfirming => _state == RollbackFlowState.Confirming;

    public bool IsRunning => _state == RollbackFlowState.Running;

    public bool IsFinished => _state == RollbackFlowState.Finished;

    /// <summary>An undo can be checked now: no operation runs and no other undo or import waits for confirmation.</summary>
    public bool CanStart =>
        (_state is RollbackFlowState.None or RollbackFlowState.Refused or RollbackFlowState.Finished)
        && !_busy.IsBusy
        && SafeCanStart();

    /// <summary>The plan is shown, has something to do, and nothing stands in the way (<see cref="ConfirmBlocker"/>).</summary>
    public bool CanConfirm => _state == RollbackFlowState.Confirming && _hasWork && ConfirmBlocker == ImportBlocker.None;

    /// <summary>
    /// While an undo with something to do is shown: what stands in the way of confirming it now (another operation,
    /// the launcher running or not checked); <see cref="ImportBlocker.None"/> otherwise.
    /// </summary>
    public ImportBlocker ConfirmBlocker
    {
        get
        {
            if (_state != RollbackFlowState.Confirming || !_hasWork)
            {
                return ImportBlocker.None;
            }

            try
            {
                return _confirmationBlocker();
            }
            catch (Exception ex)
            {
                _notifications.ReportUnexpected(ex);
                return ImportBlocker.Busy;
            }
        }
    }

    /// <summary>One plain reason why the shown undo can't be confirmed right now; null when it can (or none is shown).</summary>
    public string? ConfirmUnavailableReason => UiText.ImportBlockedReason(ConfirmBlocker);

    /// <summary>The backup (import) being undone.</summary>
    public string? BackupId
    {
        get => _backupId;
        private set => SetProperty(ref _backupId, value);
    }

    /// <summary>When the import being undone was made, as text.</summary>
    public string? TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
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

    /// <summary>Technical details of the current state; shown only on request.</summary>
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

    /// <summary>Why the check or the undo was refused; null otherwise.</summary>
    public RollbackRefusalKind? RefusalKind
    {
        get => _refusalKind;
        private set => SetProperty(ref _refusalKind, value);
    }

    /// <summary>Why the check or the undo was refused, in plain words; null otherwise.</summary>
    public string? RefusalText
    {
        get => _refusalText;
        private set => SetProperty(ref _refusalText, value);
    }

    // ---------------------------------------------------------------- Confirmation

    /// <summary>What the undo would do for each game (from the trial run).</summary>
    public IReadOnlyList<RollbackGameItem> PlannedGames
    {
        get => _plannedGames;
        private set => SetProperty(ref _plannedGames, value);
    }

    /// <summary>The trial run found nothing left to undo: no confirmation is offered.</summary>
    public bool HasNothingToUndo => _state == RollbackFlowState.Confirming && !_hasWork;

    /// <summary>The damaged change counter file of the launcher will be repaired as well.</summary>
    public bool RepairsRevision
    {
        get => _repairsRevision;
        private set => SetProperty(ref _repairsRevision, value);
    }

    /// <summary>What the user should know before confirming (the launcher closed; the repair of the change counter when it is needed).</summary>
    public IReadOnlyList<string> ConfirmationNotes
    {
        get => _confirmationNotes;
        private set => SetProperty(ref _confirmationNotes, value);
    }

    public string ConfirmButtonText => UiText.RollbackConfirmButton;

    public string CancelButtonText => UiText.CancelButton;

    public string CloseButtonText => UiText.CloseButton;

    public string CheckAgainButtonText => UiText.CheckAgainButton;

    // ---------------------------------------------------------------- Progress

    public string? ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public string? ProgressNote
    {
        get => _progressNote;
        private set => SetProperty(ref _progressNote, value);
    }

    /// <summary>Done part of the undo, 0 to 1, counted by games.</summary>
    public double ProgressFraction
    {
        get => _progressFraction;
        private set => SetProperty(ref _progressFraction, value);
    }

    public string RunningNote => UiText.RollbackRunningNote;

    // ---------------------------------------------------------------- Result

    /// <summary>The result of the undo; null before it finished or when it failed unexpectedly.</summary>
    public RollbackResult? Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    public IReadOnlyList<RollbackGameItem> GameResults
    {
        get => _gameResults;
        private set => SetProperty(ref _gameResults, value);
    }

    // ---------------------------------------------------------------- Commands

    public AsyncCommand ConfirmCommand { get; }

    /// <summary>Leaves the confirmation (or a refusal) without changing anything.</summary>
    public RelayCommand CancelCommand { get; }

    public RelayCommand CloseCommand { get; }

    /// <summary>After a refusal (for example once the launcher is closed): checks the same undo again.</summary>
    public AsyncCommand CheckAgainCommand { get; }

    /// <summary>
    /// Checks with a trial run what undoing the import <paramref name="backupId"/> would do, and shows it for
    /// confirmation (or the reason why it cannot be undone). Nothing is changed. Never throws.
    /// </summary>
    public async Task StartAsync(string backupId)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(backupId) || !CanStart)
            {
                return;
            }

            using var operation = _busy.TryBegin(UiText.ActivityCheckingUndo);
            if (operation is null)
            {
                return;
            }

            Reset();
            BackupId = backupId;
            TimeText = InterruptedImportsViewModel.TimeFromId(backupId) is { } time ? UiText.FormatTime(time) : UiText.UnknownTime;
            SetStatus(UiText.RollbackCheckingTitle, UiText.RollbackCheckingText, null, NotificationSeverity.Info);
            State = RollbackFlowState.Checking;

            RollbackResult result;
            try
            {
                result = await Task.Run(() => _createService().Rollback(backupId, dryRun: true));
            }
            catch (Exception ex)
            {
                CheckFailed(ex.ToString());
                return;
            }

            if (result.Outcome == RollbackOutcome.Refused)
            {
                Refuse(result);
                return;
            }

            if (result.Outcome != RollbackOutcome.DryRun)
            {
                CheckFailed(UiText.DetailUnexpectedTrialOutcome(result.Outcome));
                return;
            }

            _launcher = result.Launcher;
            PlannedGames = result.Games.Select(g => ToItem(g, isPlan: true, _launcher)).ToList();
            RepairsRevision = result.RevisionRepaired;
            ConfirmationNotes = result.RevisionRepaired
                ? [UiText.RollbackKeepLauncherClosedNote, UiText.RollbackRevisionRepairNote]
                : [UiText.RollbackKeepLauncherClosedNote];
            _hasWork = result.RevisionRepaired || result.Games.Any(g => g.Actions.Any(a => a.Status == RollbackActionStatus.Planned));
            if (_hasWork)
            {
                SetStatus(
                    UiText.RollbackConfirmTitle(_timeText ?? UiText.UnknownTime),
                    UiText.Sentences(UiText.RollbackConfirmTextFor(result.Launcher), InLauncherNote(result)),
                    ResultDetails(result),
                    NotificationSeverity.Info);
            }
            else
            {
                SetStatus(UiText.NothingToUndoTitle, UiText.NothingToUndoText, ResultDetails(result), NotificationSeverity.Info);
            }

            State = RollbackFlowState.Confirming;
            RaiseCommands();
        }
        catch (Exception ex)
        {
            if (_state == RollbackFlowState.Checking)
            {
                CheckFailed(ex.ToString());
            }
            else
            {
                _notifications.ReportUnexpected(ex);
            }
        }
    }

    /// <summary>
    /// Runs the confirmed undo, shows its result and then brings the launcher state, the unfinished imports, the
    /// history and the game list up to date. Never throws.
    /// </summary>
    public async Task ConfirmAsync()
    {
        try
        {
            if (!CanConfirm || _backupId is not { } backupId)
            {
                return;
            }

            using var operation = _busy.TryBegin(UiText.ActivityUndoing);
            if (operation is null)
            {
                return;
            }

            var run = ++_runId;
            ProgressText = UiText.RollbackStarting;
            ProgressNote = null;
            ProgressFraction = 0;
            SetStatus(UiText.RollbackRunningTitle, UiText.RollbackRunningNote, null, NotificationSeverity.Info);
            State = RollbackFlowState.Running;

            var progress = new UiProgress<RollbackProgress>(
                p =>
                {
                    if (run == _runId && _state == RollbackFlowState.Running)
                    {
                        ApplyProgress(p);
                    }
                },
                _notifications.ReportUnexpected);

            try
            {
                var result = await Task.Run(() => _createService().Rollback(backupId, dryRun: false, progress));
                ApplyResult(result);
            }
            catch (Exception ex)
            {
                ApplyUnexpected(ex);
            }

            _busy.Update(UiText.ActivityUpdatingAfterOperation);
            try
            {
                await _afterOperation();
            }
            catch (Exception ex)
            {
                _notifications.ReportUnexpected(ex);
            }
        }
        catch (Exception ex)
        {
            if (_state == RollbackFlowState.Running)
            {
                ApplyUnexpected(ex);
            }
            else
            {
                _notifications.ReportUnexpected(ex);
            }
        }
    }

    /// <summary>Leaves the confirmation (or a refusal) without changing anything.</summary>
    public void Cancel()
    {
        if (_state is RollbackFlowState.Confirming or RollbackFlowState.Refused)
        {
            Reset();
            State = RollbackFlowState.None;
        }
    }

    public void Close()
    {
        if (_state is RollbackFlowState.Finished or RollbackFlowState.Refused)
        {
            Reset();
            State = RollbackFlowState.None;
        }
    }

    private Task CheckAgainAsync() => _backupId is { } id ? StartAsync(id) : Task.CompletedTask;

    internal void RaiseCommands()
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(ConfirmBlocker));
        OnPropertyChanged(nameof(ConfirmUnavailableReason));
        OnPropertyChanged(nameof(HasNothingToUndo));
        ConfirmCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        CloseCommand.RaiseCanExecuteChanged();
        CheckAgainCommand.RaiseCanExecuteChanged();
    }

    private bool SafeCanStart()
    {
        try
        {
            return _canStart();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
            return false;
        }
    }

    private void Refuse(RollbackResult result)
    {
        var kind = result.Refusal?.Kind;
        RefusalKind = kind;
        RefusalText = kind is { } k ? UiText.RollbackRefusalText(k) : null;
        SetStatus(
            UiText.RollbackRefusedTitle,
            UiText.Sentences(RefusalText ?? UiText.RollbackCheckUnexpectedText, UiText.NothingChangedNote),
            ResultDetails(result),
            NotificationSeverity.Warning);
        State = RollbackFlowState.Refused;
    }

    private void CheckFailed(string details)
    {
        RefusalKind = null;
        RefusalText = null;
        SetStatus(UiText.RollbackRefusedTitle, UiText.RollbackCheckUnexpectedText, details, NotificationSeverity.Error);
        State = RollbackFlowState.Refused;
    }

    private void ApplyProgress(RollbackProgress progress)
    {
        ProgressText = UiText.RollbackProgressText(progress, _launcher);
        ProgressNote = UiText.RollbackProgressNote(progress);
        ProgressFraction = progress.Phase switch
        {
            RollbackPhase.UndoingGame when progress.GameCount > 0 =>
                Math.Clamp((progress.GameNumber - 1) / (double)progress.GameCount, 0, 1),
            RollbackPhase.UpdatingRevision or RollbackPhase.Finishing => 1,
            _ => _progressFraction,
        };
    }

    private void ApplyResult(RollbackResult result)
    {
        Result = result;
        ProgressText = null;
        ProgressNote = null;
        _launcher = result.Launcher;
        GameResults = result.Games.Select(g => ToItem(g, isPlan: false, _launcher)).ToList();
        RefusalKind = result.Refusal?.Kind;
        RefusalText = result.Refusal is { } refusal ? UiText.RollbackRefusalText(refusal.Kind) : null;
        var text = UiText.Sentences(UiText.RollbackOutcomeText(result.Outcome), InLauncherNote(result));
        SetStatus(
            UiText.RollbackOutcomeTitle(result.Outcome),
            RefusalText is { } reason ? UiText.Sentences(text, reason) : text,
            ResultDetails(result),
            UiText.RollbackOutcomeSeverity(result.Outcome));
        State = RollbackFlowState.Finished;
    }

    private void ApplyUnexpected(Exception exception)
    {
        Result = null;
        ProgressText = null;
        ProgressNote = null;
        SetStatus(UiText.RollbackUnexpectedTitle, UiText.RollbackUnexpectedText, exception.ToString(), NotificationSeverity.Error);
        State = RollbackFlowState.Finished;
    }

    /// <summary>The games the launcher already added (kept by a rollback that undoes the others); empty when none.</summary>
    private static string InLauncherNote(RollbackResult result) =>
        result.Refusal is null && result.GamesInLauncher.Count > 0 ? UiText.RollbackSomeInLauncherNote(result.GamesInLauncher) : string.Empty;

    private static RollbackGameItem ToItem(GameRollbackResult game, bool isPlan, LauncherKind launcher)
    {
        var actions = game.Actions
            .Select(a => new RollbackActionItem(
                a.Kind,
                a.Status,
                UiText.RollbackActionText(a.Kind, launcher),
                UiText.RollbackActionStatusText(a.Kind, a.Status),
                a.Path,
                a.Reason is null ? null : UiText.TechnicalLine(a.Path, a.Reason)))
            .ToList();
        var details = new List<string>
        {
            UiText.TechnicalLine(UiText.DetailFolder, game.Directory),
            UiText.TechnicalLine(UiText.DetailInstallationId, game.InstallationId),
        };
        details.AddRange(game.Actions.Select(UiText.DetailRollbackAction));
        return new RollbackGameItem(
            UiText.GameName(game.Title, game.Directory),
            game.Directory,
            UiText.RollbackGameSummary(game.Actions.Select(a => a.Status).ToList(), isPlan),
            game.Actions.Any(a => a.Status == RollbackActionStatus.Failed),
            actions,
            string.Join(Environment.NewLine, details));
    }

    private static string? ResultDetails(RollbackResult result)
    {
        var lines = new List<string> { UiText.TechnicalLine(UiText.DetailBackup, result.BackupId) };
        if (result.Refusal is { } refusal)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailReason, refusal.Message));
            lines.AddRange(refusal.Processes.Select(p => UiText.TechnicalLine(UiText.DetailRunningProcess, UiText.DetailProcess(p))));
        }

        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailError, result.Error));
        }

        if (result.PreRollbackCopyPath is { } copy)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailPreUndoCopy, copy));
        }

        lines.AddRange(result.UnreadableRegistryEntries.Select(f => UiText.TechnicalLine(UiText.DetailUnreadableEntry, f)));
        lines.AddRange(result.Warnings.Select(w => UiText.TechnicalLine(UiText.DetailNote, w)));
        return string.Join(Environment.NewLine, lines);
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
        _launcher = LauncherKind.Eosh;
        BackupId = null;
        TimeText = null;
        RefusalKind = null;
        RefusalText = null;
        PlannedGames = [];
        RepairsRevision = false;
        ConfirmationNotes = [UiText.RollbackKeepLauncherClosedNote];
        ProgressText = null;
        ProgressNote = null;
        ProgressFraction = 0;
        Result = null;
        GameResults = [];
        StatusTitle = null;
        StatusText = null;
        StatusDetails = null;
        StatusSeverity = NotificationSeverity.Info;
    }
}
