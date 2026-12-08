using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Recovery;

/// <summary>What the recovery of an unfinished import does with one game.</summary>
public enum RecoveryGameRole
{
    /// <summary>Its unfinished changes are undone (the game that was being added, or a damaged entry of this import).</summary>
    Undone,

    /// <summary>It was added completely before the interruption and stays in the launcher.</summary>
    KeptImported,

    /// <summary>It is left as it is for another reason (already undone, a later import owns it, ...).</summary>
    LeftAsIs,
}

/// <summary>One game of a recovery: what happens (or happened) to it, in plain words, and its actions.</summary>
public sealed record RecoveryGameItem(
    string Title,
    string Folder,
    RecoveryGameRole Role,
    string Summary,
    bool HasFailure,
    IReadOnlyList<RollbackActionItem> Actions,
    string Details);

/// <summary>
/// Recovering an import that did not finish: a trial run shows which game is undone and which games stay, the user
/// confirms, the recovery runs and its result is shown. The result is always read from the <see cref="RollbackResult"/>.
/// </summary>
public sealed class RecoveryFlowViewModel : OperationFlowViewModel
{
    private readonly Func<ImportService> _createService;

    private HashSet<string> _completedGames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The launcher of the import being recovered (from the trial run).</summary>
    private LauncherKind _launcher = LauncherKind.Eosh;
    private string? _timeText;
    private RollbackRefusalKind? _refusalKind;
    private string? _refusalText;
    private IReadOnlyList<RecoveryGameItem> _plannedGames = [];
    private bool _changesLauncherList;
    private bool _repairsRevision;
    private IReadOnlyList<string> _confirmationNotes = [UiText.RecoveryKeepLauncherClosedNote];
    private RollbackResult? _result;
    private IReadOnlyList<RecoveryGameItem> _gameResults = [];

    internal RecoveryFlowViewModel(
        Func<ImportService> createService,
        BusyTracker busy,
        NotificationCenter notifications,
        Func<bool> canStart,
        Func<ImportBlocker> confirmationBlocker,
        Func<Task> afterOperation)
        : base(busy, notifications, canStart, confirmationBlocker, afterOperation)
    {
        ArgumentNullException.ThrowIfNull(createService);
        _createService = createService;
    }

    /// <summary>When the unfinished import started, as text.</summary>
    public string? TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
    }

    /// <summary>Why the check or the recovery was refused; null otherwise.</summary>
    public RollbackRefusalKind? RefusalKind
    {
        get => _refusalKind;
        private set => SetProperty(ref _refusalKind, value);
    }

    /// <summary>Why the check or the recovery was refused, in plain words; null otherwise.</summary>
    public string? RefusalText
    {
        get => _refusalText;
        private set => SetProperty(ref _refusalText, value);
    }

    /// <summary>What the recovery would do for each game (from the trial run).</summary>
    public IReadOnlyList<RecoveryGameItem> PlannedGames
    {
        get => _plannedGames;
        private set => SetProperty(ref _plannedGames, value);
    }

    /// <summary>
    /// The trial run found changes to the launcher's list; otherwise the recovery only records that the import is
    /// finished (which is still needed: until then new imports are blocked).
    /// </summary>
    public bool ChangesLauncherList
    {
        get => _changesLauncherList;
        private set => SetProperty(ref _changesLauncherList, value);
    }

    /// <summary>The damaged change counter file of the launcher will be repaired as well.</summary>
    public bool RepairsRevision
    {
        get => _repairsRevision;
        private set => SetProperty(ref _repairsRevision, value);
    }

    /// <summary>What the user should know before confirming.</summary>
    public IReadOnlyList<string> ConfirmationNotes
    {
        get => _confirmationNotes;
        private set => SetProperty(ref _confirmationNotes, value);
    }

    /// <summary>The result of the recovery; null before it finished or when it failed unexpectedly.</summary>
    public RollbackResult? Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    public IReadOnlyList<RecoveryGameItem> GameResults
    {
        get => _gameResults;
        private set => SetProperty(ref _gameResults, value);
    }

    /// <summary>
    /// Reads the backups for the wording of kept games (test seam: a failure here must not stop the check).
    /// </summary>
    internal Func<ImportService, IReadOnlyList<BackupInfo>> ReadBackups { get; set; } = service => service.ListBackups();

    public override string ConfirmButtonText => UiText.RecoveryConfirmButton;

    public override string RunningNote => UiText.RecoveryRunningNote;

    private protected override string CheckingActivity => UiText.ActivityCheckingRecovery;

    private protected override string RunningActivity => UiText.ActivityRecovering;

    private protected override string CheckingTitle => UiText.RecoveryCheckingTitle;

    private protected override string CheckingText => UiText.RecoveryCheckingText;

    private protected override string RefusedTitle => UiText.RecoveryRefusedTitle;

    private protected override string CheckUnexpectedText => UiText.RecoveryCheckUnexpectedText;

    private protected override string RunningTitle => UiText.RecoveryRunningTitle;

    private protected override string StartingText => UiText.RecoveryStarting;

    private protected override string UnexpectedTitle => UiText.RecoveryUnexpectedTitle;

    private protected override string UnexpectedText => UiText.RecoveryUnexpectedText;

    private protected override void OnStarting(string targetId) =>
        TimeText = InterruptedImportsViewModel.TimeFromId(targetId) is { } time ? UiText.FormatTime(time) : UiText.UnknownTime;

    private protected override async Task CheckCoreAsync(string targetId)
    {
        var (result, completed) = await Task.Run(() =>
        {
            var service = _createService();
            var trial = service.Recover(targetId, dryRun: true);
            return (trial, trial.Outcome == RollbackOutcome.DryRun ? CompletedGames(service, targetId, ReadBackups) : []);
        });

        if (result.Outcome == RollbackOutcome.Refused)
        {
            var kind = result.Refusal?.Kind;
            RefusalKind = kind;
            RefusalText = kind is { } k ? UiText.RecoveryRefusalText(k) : null;
            ShowRefusal(RefusalText ?? UiText.RecoveryCheckUnexpectedText, ResultDetails(result));
            return;
        }

        if (result.Outcome != RollbackOutcome.DryRun)
        {
            ShowCheckFailed(UiText.DetailUnexpectedTrialOutcome(result.Outcome));
            return;
        }

        _completedGames = completed;
        _launcher = result.Launcher;
        PlannedGames = result.Games.Select(g => ToItem(g, isPlan: true)).ToList();
        RepairsRevision = result.RevisionRepaired;
        ChangesLauncherList = result.RevisionRepaired || result.Games.Any(g => g.Actions.Any(a => a.Status == RollbackActionStatus.Planned));
        ConfirmationNotes = result.RevisionRepaired
            ? [UiText.RecoveryKeepLauncherClosedNote, UiText.RecoveryRevisionRepairNote]
            : [UiText.RecoveryKeepLauncherClosedNote];

        // Even without changes the recovery is needed: it records that the import is finished, which unblocks imports.
        ShowConfirmation(
            hasWork: true,
            UiText.RecoveryConfirmTitle(TimeText ?? UiText.UnknownTime),
            ChangesLauncherList ? UiText.RecoveryConfirmTextFor(_launcher) : UiText.RecoveryConfirmNoChangesText,
            ResultDetails(result),
            NotificationSeverity.Info);
    }

    private protected override async Task RunCoreAsync(string targetId, int run)
    {
        var progress = new UiProgress<RollbackProgress>(
            p =>
            {
                if (IsCurrentRun(run))
                {
                    ApplyProgress(p);
                }
            },
            Notifications.ReportUnexpected);

        var result = await Task.Run(() => _createService().Recover(targetId, dryRun: false, progress));
        ApplyResult(result);
    }

    private protected override void OnUnexpected() => Result = null;

    private protected override void ResetDetails()
    {
        _completedGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _launcher = LauncherKind.Eosh;
        TimeText = null;
        RefusalKind = null;
        RefusalText = null;
        PlannedGames = [];
        ChangesLauncherList = false;
        RepairsRevision = false;
        ConfirmationNotes = [UiText.RecoveryKeepLauncherClosedNote];
        Result = null;
        GameResults = [];
    }

    /// <summary>Installation ids of the games the journal records as added completely and not undone.</summary>
    private static HashSet<string> CompletedGames(ImportService service, string backupId, Func<ImportService, IReadOnlyList<BackupInfo>> readBackups)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var backup = readBackups(service).FirstOrDefault(b => string.Equals(b.Id, backupId, StringComparison.Ordinal));
            foreach (var game in backup?.GameEntries ?? [])
            {
                if (game.Status == JournalGameStatus.Imported && !game.IsUndone)
                {
                    ids.Add(game.InstallationId);
                }
            }
        }
        catch (Exception)
        {
            // Only the wording of kept games depends on it: any failure here must not stop the check. Kept games are
            // then shown as left as they are.
            ids.Clear();
        }

        return ids;
    }

    private void ApplyProgress(RollbackProgress progress)
    {
        var fraction = progress.Phase switch
        {
            RollbackPhase.UndoingGame when progress.GameCount > 0 => (progress.GameNumber - 1) / (double)progress.GameCount,
            RollbackPhase.UpdatingRevision or RollbackPhase.Finishing => 1,
            _ => ProgressFraction,
        };
        SetProgress(UiText.RecoveryProgressText(progress, _launcher), UiText.RollbackProgressNote(progress), fraction);
    }

    private void ApplyResult(RollbackResult result)
    {
        Result = result;
        _launcher = result.Launcher;
        GameResults = result.Games.Select(g => ToItem(g, isPlan: false)).ToList();
        RefusalKind = result.Refusal?.Kind;
        RefusalText = result.Refusal is { } refusal ? UiText.RecoveryRefusalText(refusal.Kind) : null;
        var text = UiText.RecoveryOutcomeText(result.Outcome);
        ShowResult(
            UiText.RecoveryOutcomeTitle(result.Outcome),
            RefusalText is { } reason ? UiText.Sentences(text, reason) : text,
            ResultDetails(result),
            UiText.RollbackOutcomeSeverity(result.Outcome));
    }

    private RecoveryGameItem ToItem(GameRollbackResult game, bool isPlan)
    {
        var role = game.Actions.Any(a => a.Kind != RollbackActionKind.SkipGame) ? RecoveryGameRole.Undone
            : _completedGames.Contains(game.InstallationId) ? RecoveryGameRole.KeptImported
            : RecoveryGameRole.LeftAsIs;
        var actions = game.Actions
            .Select(a => new RollbackActionItem(
                a.Kind,
                a.Status,
                UiText.RollbackActionText(a.Kind, _launcher),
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
        return new RecoveryGameItem(
            UiText.GameName(game.Title, game.Directory),
            game.Directory,
            role,
            UiText.RecoveryGameSummary(role, game.Actions.Select(a => a.Status).ToList(), isPlan),
            game.Actions.Any(a => a.Status == RollbackActionStatus.Failed),
            actions,
            string.Join(Environment.NewLine, details));
    }

    private static string ResultDetails(RollbackResult result)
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
            lines.Add(UiText.TechnicalLine(UiText.DetailPreRecoveryCopy, copy));
        }

        lines.AddRange(result.UnreadableRegistryEntries.Select(f => UiText.TechnicalLine(UiText.DetailUnreadableEntry, f)));
        lines.AddRange(result.Warnings.Select(w => UiText.TechnicalLine(UiText.DetailNote, w)));
        return string.Join(Environment.NewLine, lines);
    }
}
