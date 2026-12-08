using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Importing;

public enum ImportFlowState
{
    /// <summary>No import is being prepared or shown.</summary>
    None,

    /// <summary>The plan is being built; nothing is written.</summary>
    Planning,

    /// <summary>The plan could not be built; nothing was written. Only closing or starting again is possible.</summary>
    PlanFailed,

    /// <summary>The plan is shown and waits for the user's decision; nothing is written yet.</summary>
    Confirming,

    /// <summary>The import runs; it cannot be stopped halfway.</summary>
    Running,

    /// <summary>The import ended (in any way); its result is shown.</summary>
    Finished,
}

/// <summary>A game of the plan, as shown before the confirmation.</summary>
/// <param name="ReplacementNotes">For every launcher entry the game replaces: what happens to it and its folder.</param>
/// <param name="LeavesLeftover">A replaced entry's folder still exists and will stay on the disk as a leftover.</param>
public sealed record ImportPlanGameItem(
    string Title,
    string Folder,
    IReadOnlyList<string> ReplacementNotes,
    bool LeavesLeftover)
{
    public bool ReplacesOldEntry => ReplacementNotes.Count > 0;
}

/// <summary>A selected game that will not be (or was not) imported, and why in plain words.</summary>
public sealed record ImportRejectedGameItem(string Title, string Folder, ImportRejectionKind Kind, string Reason, string Details);

/// <summary>The outcome of one game of a finished import.</summary>
/// <param name="ChangesUndone">For a failed game: all of its partial changes were undone.</param>
/// <param name="NeedsRepair">A failed game whose changes could not all be undone: the import has to be undone.</param>
/// <param name="AddOnHint">For an imported game with add-ons that are not turned on yet: how to turn them on.</param>
public sealed record ImportGameResultItem(
    string Title,
    string Folder,
    GameImportStatus Status,
    string StatusText,
    string Explanation,
    ImportStep? FailedStep,
    ImportRejectionKind? RejectionKind,
    bool ChangesUndone,
    bool NeedsRepair,
    string? AddOnHint,
    string Details);

/// <summary>A folder of a replaced installation that is still on the disk after the import.</summary>
public sealed record LeftoverItem(string GameTitle, string Path, int FileCount, long TotalBytes, bool IsLowerBound, string Text);

/// <summary>What the import starts from: the selected games and the search they come from.</summary>
internal sealed record ImportSelection(IReadOnlyList<GameItemViewModel> Games, ScanResult Scan);

/// <summary>
/// Importing the selected games: plan, confirmation, the import itself and its result. The result is always read
/// from the <see cref="ImportResult"/>, never from the last progress message. Nothing is written before the
/// confirmation; the import cannot be stopped halfway (it takes seconds, and stopping it would leave an interrupted
/// import behind).
/// </summary>
public sealed class ImportFlowViewModel : ObservableObject
{
    private readonly Func<ImportService> _createService;
    private readonly BusyTracker _busy;
    private readonly NotificationCenter _notifications;
    private readonly Func<bool> _canStart;
    private readonly Func<ImportSelection?> _getSelection;
    private readonly Func<Task> _afterOperation;
    private readonly Func<string, Task> _startUndo;
    private readonly Func<ImportBlocker> _confirmationBlocker;
    private readonly Func<ScanResult?> _currentScan;
    private readonly Func<string, Task>? _startCleanup;
    private readonly Func<bool>? _canStartCleanup;

    private ImportFlowState _state = ImportFlowState.None;
    private ImportPlan? _plan;
    private ScanResult? _planScan;
    private Dictionary<string, GameItemViewModel> _selected = new(StringComparer.OrdinalIgnoreCase);
    private string? _statusTitle;
    private string? _statusText;
    private string? _statusDetails;
    private NotificationSeverity _statusSeverity = NotificationSeverity.Info;
    private IReadOnlyList<ImportPlanGameItem> _plannedGames = [];
    private IReadOnlyList<ImportRejectedGameItem> _rejectedGames = [];
    private string? _progressText;
    private string? _progressNote;
    private double _progressFraction;
    private ImportResult? _result;
    private string? _refusalText;
    private IReadOnlyList<ImportGameResultItem> _gameResults = [];
    private IReadOnlyList<LeftoverItem> _leftovers = [];
    private string? _launcherHint;
    private string? _addOnHint;
    private string? _undoBackupId;
    private string? _cleanupBackupId;
    private int _runId;

    /// <param name="canStart">Whether importing is available now (the main screen's conditions).</param>
    /// <param name="getSelection">The selected games and the search they come from.</param>
    /// <param name="confirmationBlocker">What stands in the way of confirming a shown plan now (see <see cref="ImportAvailability.EvaluateConfirmation"/>).</param>
    /// <param name="currentScan">The result of the current search; a shown plan built from another one is out of date.</param>
    /// <param name="afterOperation">Brings everything up to date after the import; called while the busy state is held.</param>
    /// <param name="startUndo">Starts the undo of an import by its backup id.</param>
    /// <param name="backupsToKeep">How many backups of the latest imports are kept (for the confirmation).</param>
    /// <param name="startCleanup">Starts moving the old folders left by an import to the Recycle Bin (by its backup id); null: not offered.</param>
    /// <param name="canStartCleanup">Whether such a cleanup can be started now.</param>
    internal ImportFlowViewModel(
        Func<ImportService> createService,
        BusyTracker busy,
        NotificationCenter notifications,
        Func<bool> canStart,
        Func<ImportSelection?> getSelection,
        Func<ImportBlocker> confirmationBlocker,
        Func<ScanResult?> currentScan,
        Func<Task> afterOperation,
        Func<string, Task> startUndo,
        int backupsToKeep,
        Func<string, Task>? startCleanup = null,
        Func<bool>? canStartCleanup = null)
    {
        ArgumentNullException.ThrowIfNull(createService);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(canStart);
        ArgumentNullException.ThrowIfNull(getSelection);
        ArgumentNullException.ThrowIfNull(confirmationBlocker);
        ArgumentNullException.ThrowIfNull(currentScan);
        ArgumentNullException.ThrowIfNull(afterOperation);
        ArgumentNullException.ThrowIfNull(startUndo);
        _createService = createService;
        _busy = busy;
        _notifications = notifications;
        _canStart = canStart;
        _getSelection = getSelection;
        _confirmationBlocker = confirmationBlocker;
        _currentScan = currentScan;
        _afterOperation = afterOperation;
        _startUndo = startUndo;
        _startCleanup = startCleanup;
        _canStartCleanup = canStartCleanup;
        ConfirmationNotes = [UiText.ImportBackupNote(backupsToKeep), UiText.ImportKeepLauncherClosedNote, UiText.ImportNoInterruptNote];

        StartCommand = new AsyncCommand(StartAsync, () => CanStart, notifications.ReportUnexpected);
        ConfirmCommand = new AsyncCommand(ConfirmAsync, () => CanConfirm, notifications.ReportUnexpected);
        CancelCommand = new RelayCommand(Cancel, () => _state is ImportFlowState.Confirming or ImportFlowState.PlanFailed, notifications.ReportUnexpected);
        CloseCommand = new RelayCommand(Close, () => _state is ImportFlowState.Finished or ImportFlowState.PlanFailed, notifications.ReportUnexpected);
        UndoCommand = new AsyncCommand(UndoAsync, () => CanUndo, notifications.ReportUnexpected);
        CleanUpLeftoversCommand = new AsyncCommand(CleanUpLeftoversAsync, () => CanCleanUpLeftovers, notifications.ReportUnexpected);

        _busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                RaiseCommands();
            }
        };
    }

    public ImportFlowState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsActive));
                OnPropertyChanged(nameof(IsPlanning));
                OnPropertyChanged(nameof(IsPlanFailed));
                OnPropertyChanged(nameof(IsConfirming));
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(IsFinished));
                RaiseCommands();
            }
        }
    }

    /// <summary>Something of the import is shown (any state except <see cref="ImportFlowState.None"/>).</summary>
    public bool IsActive => _state != ImportFlowState.None;

    public bool IsPlanning => _state == ImportFlowState.Planning;

    public bool IsPlanFailed => _state == ImportFlowState.PlanFailed;

    /// <summary>The plan waits for the user's decision.</summary>
    public bool IsConfirming => _state == ImportFlowState.Confirming;

    public bool IsRunning => _state == ImportFlowState.Running;

    public bool IsFinished => _state == ImportFlowState.Finished;

    /// <summary>An import can be prepared now: importing is available and no import is being confirmed or runs.</summary>
    public bool CanStart =>
        (_state is ImportFlowState.None or ImportFlowState.PlanFailed or ImportFlowState.Finished)
        && !_busy.IsBusy
        && SafeCanStart();

    /// <summary>The plan is shown, has something to import, and nothing stands in the way (<see cref="ConfirmBlocker"/>).</summary>
    public bool CanConfirm =>
        _state == ImportFlowState.Confirming && _plan is { Games.Count: > 0 } && ConfirmBlocker == ImportBlocker.None;

    /// <summary>
    /// While a plan with games is shown: what stands in the way of confirming it now (for example the launcher was
    /// started meanwhile); <see cref="ImportBlocker.None"/> otherwise.
    /// </summary>
    public ImportBlocker ConfirmBlocker
    {
        get
        {
            if (_state != ImportFlowState.Confirming || _plan is not { Games.Count: > 0 })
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

    /// <summary>One plain reason why the shown plan can't be confirmed right now; null when it can (or no plan is shown).</summary>
    public string? ConfirmUnavailableReason => UiText.ImportBlockedReason(ConfirmBlocker);

    /// <summary>Headline of the current state.</summary>
    public string? StatusTitle
    {
        get => _statusTitle;
        private set => SetProperty(ref _statusTitle, value);
    }

    /// <summary>What the current state means, in plain words.</summary>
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

    // ---------------------------------------------------------------- Confirmation

    /// <summary>Games that will be added, in the order they are written.</summary>
    public IReadOnlyList<ImportPlanGameItem> PlannedGames
    {
        get => _plannedGames;
        private set => SetProperty(ref _plannedGames, value);
    }

    /// <summary>Selected games that will not be imported, with the reason.</summary>
    public IReadOnlyList<ImportRejectedGameItem> RejectedGames
    {
        get => _rejectedGames;
        private set
        {
            if (SetProperty(ref _rejectedGames, value))
            {
                OnPropertyChanged(nameof(HasRejectedGames));
            }
        }
    }

    public bool HasRejectedGames => _rejectedGames.Count > 0;

    public string RejectedHeader => UiText.ImportRejectedHeader;

    /// <summary>The plan was built but none of the selected games can be imported: no confirmation is offered.</summary>
    public bool HasNothingToImport => _state == ImportFlowState.Confirming && _plan is { Games.Count: 0 };

    /// <summary>What the user should know before confirming: backup and undo, launcher closed, no stopping halfway.</summary>
    public IReadOnlyList<string> ConfirmationNotes { get; }

    public string ConfirmButtonText => UiText.ImportConfirmButton;

    public string CancelButtonText => UiText.CancelButton;

    public string CloseButtonText => UiText.CloseButton;

    // ---------------------------------------------------------------- Progress

    /// <summary>What happens right now, in plain words (while the import runs).</summary>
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

    /// <summary>Done part of the import, 0 to 1, counted by games.</summary>
    public double ProgressFraction
    {
        get => _progressFraction;
        private set => SetProperty(ref _progressFraction, value);
    }

    /// <summary>Why the import cannot be stopped; shown while it runs.</summary>
    public string RunningNote => UiText.ImportRunningNote;

    // ---------------------------------------------------------------- Result

    /// <summary>The result of the import; null before it finished or when it failed unexpectedly.</summary>
    public ImportResult? Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    /// <summary>For a refused import: why, in plain words.</summary>
    public string? RefusalText
    {
        get => _refusalText;
        private set => SetProperty(ref _refusalText, value);
    }

    public IReadOnlyList<ImportGameResultItem> GameResults
    {
        get => _gameResults;
        private set => SetProperty(ref _gameResults, value);
    }

    /// <summary>Folders of replaced installations that are still on the disk; <see cref="CleanUpLeftoversCommand"/> can move them to the Recycle Bin.</summary>
    public IReadOnlyList<LeftoverItem> Leftovers
    {
        get => _leftovers;
        private set
        {
            if (SetProperty(ref _leftovers, value))
            {
                OnPropertyChanged(nameof(HasLeftovers));
            }
        }
    }

    public bool HasLeftovers => _leftovers.Count > 0;

    public string LeftoversTitle => UiText.LeftoversTitle;

    public string LeftoversText => UiText.LeftoversText;

    /// <summary>Set when games were added: start the launcher to see them.</summary>
    public string? LauncherHint
    {
        get => _launcherHint;
        private set => SetProperty(ref _launcherHint, value);
    }

    /// <summary>Set when an added game has add-ons that are not turned on yet.</summary>
    public string? AddOnHint
    {
        get => _addOnHint;
        private set => SetProperty(ref _addOnHint, value);
    }

    /// <summary>The backup of the finished import when it changed something and can be undone; null otherwise.</summary>
    public string? UndoBackupId
    {
        get => _undoBackupId;
        private set
        {
            if (SetProperty(ref _undoBackupId, value))
            {
                OnPropertyChanged(nameof(OffersUndo));
                OnPropertyChanged(nameof(CanUndo));
                UndoCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// The finished import changed something and its undo is offered (<see cref="UndoBackupId"/> is set). Whether the
    /// undo can be started right now is <see cref="CanUndo"/>.
    /// </summary>
    public bool OffersUndo => _undoBackupId is not null;

    public bool CanUndo => _state == ImportFlowState.Finished && _undoBackupId is not null && !_busy.IsBusy;

    /// <summary>The backup of the finished import when it left old folders that can be offered for cleanup; null otherwise.</summary>
    public string? CleanupBackupId
    {
        get => _cleanupBackupId;
        private set
        {
            if (SetProperty(ref _cleanupBackupId, value))
            {
                OnPropertyChanged(nameof(OffersCleanup));
                OnPropertyChanged(nameof(CanCleanUpLeftovers));
                CleanUpLeftoversCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// The finished import left old folders and their cleanup is offered (<see cref="CleanupBackupId"/> is set). Whether
    /// it can be started right now is <see cref="CanCleanUpLeftovers"/>.
    /// </summary>
    public bool OffersCleanup => _cleanupBackupId is not null;

    /// <summary>The old folders of the finished import can be offered for moving to the Recycle Bin now.</summary>
    public bool CanCleanUpLeftovers =>
        _state == ImportFlowState.Finished && _cleanupBackupId is not null && !_busy.IsBusy && SafeCanStartCleanup();

    public string CleanUpLeftoversButtonText => UiText.CleanUpLeftoversButton;

    public string UndoButtonText => UiText.UndoThisImportButton;

    /// <summary>What undoing this import does; for the new launcher it works only until the launcher takes the files.</summary>
    public string UndoText => UiText.UndoThisImportTextFor(_result?.Launcher ?? LauncherKind.Eosh);

    // ---------------------------------------------------------------- Commands

    public AsyncCommand StartCommand { get; }

    public AsyncCommand ConfirmCommand { get; }

    /// <summary>Leaves the confirmation (or a failed plan) without changing anything.</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>Closes the result.</summary>
    public RelayCommand CloseCommand { get; }

    /// <summary>Starts the undo of the finished import.</summary>
    public AsyncCommand UndoCommand { get; }

    /// <summary>Starts moving the old folders left by the finished import to the Recycle Bin (asks for confirmation first).</summary>
    public AsyncCommand CleanUpLeftoversCommand { get; }

    /// <summary>Builds the plan of the selected games and shows it for confirmation. Nothing is written. Never throws.</summary>
    public async Task StartAsync()
    {
        try
        {
            if (!CanStart)
            {
                return;
            }

            var selection = _getSelection();
            if (selection is null || selection.Games.Count == 0)
            {
                return;
            }

            using var operation = _busy.TryBegin(UiText.ActivityPreparingImport);
            if (operation is null)
            {
                return;
            }

            Reset();
            _planScan = selection.Scan;
            _selected = new Dictionary<string, GameItemViewModel>(StringComparer.OrdinalIgnoreCase);
            foreach (var game in selection.Games)
            {
                _selected.TryAdd(game.Directory, game);
            }

            SetStatus(UiText.ImportPlanningTitle, UiText.ImportPlanningText, null, NotificationSeverity.Info);
            State = ImportFlowState.Planning;

            var scan = selection.Scan;
            var readable = scan.Launcher switch
            {
                LauncherKind.Eglv2 => scan.Eglv2 is { IsReadable: true },
                LauncherKind.Eosh => scan.Registry is not null,
                _ => false,
            };
            if (!readable)
            {
                PlanFailed(UiText.ImportPlanningErrorText(ImportPlanningErrorKind.RegistryUnavailable, scan.Launcher), scan.RegistryDirectory);
                return;
            }

            var games = selection.Games.Select(g => g.Game).ToList();
            ImportPlan plan;
            try
            {
                plan = await Task.Run(() => ImportPlanner.Plan(games, scan));
            }
            catch (ImportPlanningException ex)
            {
                PlanFailed(UiText.ImportPlanningErrorText(ex.Kind, scan.Launcher), ex.Message);
                return;
            }

            if (!IsPlanCurrent())
            {
                AbandonOutdatedPlan();
                return;
            }

            ApplyPlan(plan);
        }
        catch (Exception ex)
        {
            if (_state == ImportFlowState.Planning)
            {
                PlanFailed(UiText.ImportPlanUnexpectedText, ex.ToString());
            }
            else
            {
                _notifications.ReportUnexpected(ex);
            }
        }
    }

    /// <summary>
    /// Runs the confirmed import, shows its result and then brings the launcher state, the unfinished imports, the
    /// history and the game list up to date. Never throws.
    /// </summary>
    public async Task ConfirmAsync()
    {
        try
        {
            // The same conditions as the command's, checked here too: the window may call this directly.
            if (!CanConfirm || _plan is not { } plan)
            {
                return;
            }

            if (!IsPlanCurrent())
            {
                AbandonOutdatedPlan();
                return;
            }

            using var operation = _busy.TryBegin(UiText.ActivityImporting);
            if (operation is null)
            {
                return;
            }

            var run = ++_runId;
            ProgressText = UiText.ImportStarting;
            ProgressNote = null;
            ProgressFraction = 0;
            SetStatus(UiText.ImportRunningTitle, UiText.ImportRunningNote, null, NotificationSeverity.Info);
            State = ImportFlowState.Running;

            var progress = new UiProgress<ImportProgress>(
                p =>
                {
                    if (run == _runId && _state == ImportFlowState.Running)
                    {
                        ApplyProgress(p);
                    }
                },
                _notifications.ReportUnexpected);

            try
            {
                var result = await Task.Run(() => _createService().Import(plan, progress));
                ApplyResult(result);
            }
            catch (Exception ex)
            {
                ApplyUnexpected(ex);
            }

            _busy.Update(UiText.ActivityUpdatingAfterOperation);
            await RunAfterOperationAsync();
        }
        catch (Exception ex)
        {
            if (_state == ImportFlowState.Running)
            {
                ApplyUnexpected(ex);
            }
            else
            {
                _notifications.ReportUnexpected(ex);
            }
        }
    }

    /// <summary>Leaves the confirmation (or a failed plan) without changing anything.</summary>
    public void Cancel()
    {
        if (_state is ImportFlowState.Confirming or ImportFlowState.PlanFailed)
        {
            Reset();
            State = ImportFlowState.None;
        }
    }

    /// <summary>Closes the result (or a failed plan).</summary>
    public void Close()
    {
        if (_state is ImportFlowState.Finished or ImportFlowState.PlanFailed)
        {
            Reset();
            State = ImportFlowState.None;
        }
    }

    /// <summary>Starts the undo of the finished import. Never throws.</summary>
    public async Task UndoAsync()
    {
        try
        {
            if (CanUndo && _undoBackupId is { } id)
            {
                await _startUndo(id);
            }
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Starts moving the old folders left by the finished import to the Recycle Bin (confirmation first). Never throws.</summary>
    public async Task CleanUpLeftoversAsync()
    {
        try
        {
            if (CanCleanUpLeftovers && _cleanupBackupId is { } id && _startCleanup is not null)
            {
                await _startCleanup(id);
            }
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>
    /// Called when the search or its selection changed: a plan that waits for the confirmation is out of date, so the
    /// flow is closed with a message. Nothing is written.
    /// </summary>
    internal void CheckPlanIsCurrent()
    {
        if (_state == ImportFlowState.Confirming && !IsPlanCurrent())
        {
            AbandonOutdatedPlan();
        }
    }

    private bool IsPlanCurrent()
    {
        try
        {
            if (_planScan is null || !ReferenceEquals(_currentScan(), _planScan))
            {
                return false;
            }

            var current = _getSelection();
            if (current is null || !ReferenceEquals(current.Scan, _planScan))
            {
                return false;
            }

            var currentFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var game in current.Games)
            {
                if (!currentFolders.Add(game.Directory) || !_selected.ContainsKey(game.Directory))
                {
                    return false;
                }
            }

            return currentFolders.Count == _selected.Count;
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
            return false;
        }
    }

    private void AbandonOutdatedPlan()
    {
        Reset();
        State = ImportFlowState.None;
        _notifications.Add(UiText.ImportPlanOutdated);
    }

    internal void RaiseCommands()
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(ConfirmBlocker));
        OnPropertyChanged(nameof(ConfirmUnavailableReason));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanCleanUpLeftovers));
        OnPropertyChanged(nameof(HasNothingToImport));
        StartCommand.RaiseCanExecuteChanged();
        ConfirmCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        CloseCommand.RaiseCanExecuteChanged();
        UndoCommand.RaiseCanExecuteChanged();
        CleanUpLeftoversCommand.RaiseCanExecuteChanged();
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

    private bool SafeCanStartCleanup()
    {
        if (_startCleanup is null || _canStartCleanup is null)
        {
            return false;
        }

        try
        {
            return _canStartCleanup();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
            return false;
        }
    }

    private async Task RunAfterOperationAsync()
    {
        try
        {
            await _afterOperation();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    private void ApplyPlan(ImportPlan plan)
    {
        _plan = plan;
        PlannedGames = plan.Games.Select(ToPlanItem).ToList();
        RejectedGames = plan.Rejected
            .Select(r => new ImportRejectedGameItem(
                UiText.GameName(r.Title, r.Directory),
                r.Directory,
                r.Kind,
                UiText.RejectionText(r.Kind),
                UiText.TechnicalLine(UiText.DetailReason, r.Reason)))
            .ToList();

        if (plan.Games.Count == 0)
        {
            SetStatus(UiText.NothingToImportTitle, UiText.NothingToImportText, null, NotificationSeverity.Warning);
        }
        else
        {
            SetStatus(UiText.ImportConfirmTitle(plan.Games.Count), UiText.ImportConfirmText, null, NotificationSeverity.Info);
        }

        State = ImportFlowState.Confirming;
        RaiseCommands();
    }

    private static ImportPlanGameItem ToPlanItem(PlannedGame game) => new(
        UiText.GameName(game.Title, game.Directory),
        game.Directory,
        game.Replaces.Select(r => UiText.ImportReplacementText(r.Dir, r.DirExists)).ToList(),
        game.Replaces.Any(r => r.DirExists));

    private void PlanFailed(string text, string? details)
    {
        _plan = null;
        SetStatus(UiText.ImportPlanFailedTitle, UiText.Sentences(text, UiText.NothingChangedNote), details, NotificationSeverity.Warning);
        State = ImportFlowState.PlanFailed;
    }

    private void ApplyProgress(ImportProgress progress)
    {
        ProgressText = UiText.ImportProgressText(progress);
        ProgressNote = UiText.ImportProgressNote(progress);
        ProgressFraction = progress.Phase switch
        {
            ImportPhase.WritingGame or ImportPhase.UndoingGame when progress.GameCount > 0 =>
                Math.Clamp((progress.GameNumber - 1) / (double)progress.GameCount, 0, 1),
            ImportPhase.Finishing or ImportPhase.RotatingBackups => 1,
            _ => _progressFraction,
        };
    }

    private void ApplyResult(ImportResult result)
    {
        Result = result;
        OnPropertyChanged(nameof(UndoText));
        RefusalText = result.Refusal is { } refusal ? UiText.ImportRefusalText(refusal.Kind) : null;
        GameResults = result.Games.Select(g => ToResultItem(g, result.Outcome)).ToList();
        Leftovers = result.Games
            .Where(g => g.Status == GameImportStatus.Imported)
            .SelectMany(g => g.Leftovers.Select(l => new LeftoverItem(
                UiText.GameName(g.Title, g.Directory),
                l.Path,
                l.FileCount,
                l.TotalBytes,
                l.IsTruncated,
                UiText.LeftoverText(l.Path, l.FileCount, l.TotalBytes, l.IsTruncated))))
            .ToList();

        var imported = result.Games.Any(g => g.Status == GameImportStatus.Imported);
        LauncherHint = imported ? UiText.LauncherStartHintFor(result.Launcher) : null;
        AddOnHint = GameResults.Any(g => g.AddOnHint is not null) ? UiText.AddOnHint : null;

        var wroteSomething = imported || result.Games.Any(g => g.Status == GameImportStatus.Failed && g.RollbackProblems.Count > 0);
        ProgressText = null;
        ProgressNote = null;
        SetStatus(
            UiText.ImportOutcomeTitle(result.Outcome),
            UiText.ImportOutcomeText(result.Outcome, canUndo: wroteSomething && result.BackupId is not null, anyImported: imported),
            ResultDetails(result),
            UiText.ImportOutcomeSeverity(result.Outcome));
        State = ImportFlowState.Finished;
        UndoBackupId = wroteSomething ? result.BackupId : null;
        CleanupBackupId = Leftovers.Count > 0 ? result.BackupId : null;
    }

    private void ApplyUnexpected(Exception exception)
    {
        Result = null;
        ProgressText = null;
        ProgressNote = null;
        SetStatus(UiText.ImportUnexpectedTitle, UiText.ImportUnexpectedText, exception.ToString(), NotificationSeverity.Error);
        State = ImportFlowState.Finished;
        UndoBackupId = null;
        CleanupBackupId = null;
    }

    private ImportGameResultItem ToResultItem(GameImportResult game, ImportOutcome outcome)
    {
        var undone = game.Status == GameImportStatus.Failed && game.RollbackProblems.Count == 0;
        var explanation = game.Status switch
        {
            GameImportStatus.Imported => UiText.GameImportedText,
            GameImportStatus.Failed => UiText.GameFailedText(game.FailedStep, undone),
            GameImportStatus.Rejected when game.RejectionKind is { } kind => UiText.RejectionText(kind),
            GameImportStatus.Rejected => UiText.RejectionText(ImportRejectionKind.StatusNotImportable),
            _ => UiText.GameNotStartedText(outcome),
        };

        var addOnHint = game.Status == GameImportStatus.Imported
                        && _selected.TryGetValue(game.Directory, out var item)
                        && item.AddOnHint is not null
            ? item.AddOnHint
            : null;

        return new ImportGameResultItem(
            UiText.GameName(game.Title, game.Directory),
            game.Directory,
            game.Status,
            UiText.GameImportStatusLabel(game.Status),
            explanation,
            game.FailedStep,
            game.RejectionKind,
            undone,
            game.Status == GameImportStatus.Failed && !undone,
            addOnHint,
            GameDetails(game));
    }

    private static string GameDetails(GameImportResult game)
    {
        var lines = new List<string> { UiText.TechnicalLine(UiText.DetailFolder, game.Directory) };
        if (!string.IsNullOrWhiteSpace(game.Reason))
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailReason, game.Reason));
        }

        if (game.InstallationId is { } id)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailInstallationId, id));
        }

        if (game.FailedStep is { } step)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailFailedStep, step.ToString()));
        }

        lines.AddRange(game.CreatedFiles.Select(f => UiText.TechnicalLine(UiText.DetailCreated, f)));
        lines.AddRange(game.RecycledFiles.Select(f => UiText.TechnicalLine(UiText.DetailRecycled, f)));
        lines.AddRange(game.RollbackProblems.Select(p => UiText.TechnicalLine(UiText.DetailNotUndone, p)));
        lines.AddRange(game.Warnings.Select(w => UiText.TechnicalLine(UiText.DetailNote, w)));
        return string.Join(Environment.NewLine, lines);
    }

    private static string? ResultDetails(ImportResult result)
    {
        var lines = new List<string>();
        if (result.Refusal is { } refusal)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailReason, refusal.Message));
            lines.AddRange(refusal.Processes.Select(p => UiText.TechnicalLine(UiText.DetailRunningProcess, UiText.DetailProcess(p))));
        }

        if (result.BackupPath is { } backup)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailBackup, backup));
        }

        lines.AddRange(result.RecycledTempFiles.Select(f => UiText.TechnicalLine(UiText.DetailRecycledTempFile, f)));
        lines.AddRange(result.UnreadableRegistryEntries.Select(f => UiText.TechnicalLine(UiText.DetailUnreadableEntry, f)));
        lines.AddRange(result.IncompleteBackupIds.Select(f => UiText.TechnicalLine(UiText.DetailUnfinishedImport, f)));
        lines.AddRange(result.PossiblyInterruptedBackupIds.Select(f => UiText.TechnicalLine(UiText.DetailBackupWithoutRecord, f)));
        lines.AddRange(result.Warnings.Select(w => UiText.TechnicalLine(UiText.DetailNote, w)));
        return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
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
        _plan = null;
        _planScan = null;
        PlannedGames = [];
        RejectedGames = [];
        ProgressText = null;
        ProgressNote = null;
        ProgressFraction = 0;
        Result = null;
        RefusalText = null;
        GameResults = [];
        Leftovers = [];
        LauncherHint = null;
        AddOnHint = null;
        UndoBackupId = null;
        CleanupBackupId = null;
        StatusTitle = null;
        StatusText = null;
        StatusDetails = null;
        StatusSeverity = NotificationSeverity.Info;
    }
}
