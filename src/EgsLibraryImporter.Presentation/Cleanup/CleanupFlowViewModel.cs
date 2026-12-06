using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Cleanup;

/// <summary>
/// How a finished cleanup went as a whole, judged folder by folder against the folders that the trial run showed as
/// movable (read from the <see cref="CleanupResult"/>).
/// </summary>
public enum CleanupSummaryKind
{
    /// <summary>
    /// Every folder shown as movable was moved and the Recycle Bin confirmed each move (anything else that happened is
    /// said in the notes of the result).
    /// </summary>
    AllMoved,

    /// <summary>
    /// Every folder shown as movable is gone from its place, but for at least one the Recycle Bin did not confirm the
    /// move (it may have been deleted without the Recycle Bin).
    /// </summary>
    MovedUnconfirmed,

    /// <summary>Some folders shown as movable are gone from their place, others are still there.</summary>
    PartlyMoved,

    /// <summary>No folder was moved; every folder is still in place.</summary>
    NothingMoved,

    /// <summary>The cleanup was refused as a whole; nothing was moved.</summary>
    Refused,
}

/// <summary>One old folder of a cleanup: where it is, how big it is and what happens (or happened) to it.</summary>
/// <param name="SizeText">Number of files and size (with "at least" when counting stopped); null when the folder was not measured.</param>
/// <param name="ReasonText">Why it is (or was) left in place, or what an unconfirmed outcome means; null when none.</param>
/// <param name="IsUnconfirmed">The folder is gone, but the Recycle Bin did not confirm that it went there.</param>
public sealed record CleanupFolderItem(
    string Path,
    CleanupItemStatus Status,
    CleanupRefusalKind? RefusalKind,
    string StatusText,
    string? ReasonText,
    string? SizeText,
    int FileCount,
    long TotalBytes,
    bool IsLowerBound,
    bool IsUnconfirmed,
    string Details)
{
    public bool WillBeMoved => Status == CleanupItemStatus.Planned;

    /// <summary>The folder is gone from its place (confirmed in the Recycle Bin or not, see <see cref="IsUnconfirmed"/>).</summary>
    public bool WasMoved => Status == CleanupItemStatus.Recycled;

    /// <summary>
    /// The move did not finish or was not confirmed, but the folder is still in place: Windows may still move it later.
    /// </summary>
    public bool IsMovePending { get; init; }

    /// <summary>In a result: the trial run before the confirmation showed this folder as movable.</summary>
    public bool WasShownAsMovable { get; init; }
}

/// <summary>
/// Moving the old folders of replaced installations (recorded by an import) to the Recycle Bin: a trial run checks
/// every folder and shows what would be moved, the user confirms, the folders are moved one by one and the result of
/// each is shown. The result is always read from the <see cref="CleanupResult"/>.
/// </summary>
public sealed class CleanupFlowViewModel : OperationFlowViewModel
{
    private readonly Func<ImportService> _createService;

    private string? _timeText;
    private CleanupRefusalKind? _refusalKind;
    private string? _refusalText;
    private IReadOnlyList<CleanupFolderItem> _plannedFolders = [];
    private int _movableCount;
    private CleanupResult? _result;
    private IReadOnlyList<CleanupFolderItem> _folderResults = [];
    private CleanupSummaryKind? _summaryKind;
    private IReadOnlyList<string> _resultNotes = [];
    private List<string> _movablePaths = [];

    internal CleanupFlowViewModel(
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

    /// <summary>When the import that left the folders was made, as text.</summary>
    public string? TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
    }

    /// <summary>Why the whole cleanup was refused; null otherwise.</summary>
    public CleanupRefusalKind? RefusalKind
    {
        get => _refusalKind;
        private set => SetProperty(ref _refusalKind, value);
    }

    public string? RefusalText
    {
        get => _refusalText;
        private set => SetProperty(ref _refusalText, value);
    }

    /// <summary>Every recorded folder with what would happen to it (from the trial run).</summary>
    public IReadOnlyList<CleanupFolderItem> PlannedFolders
    {
        get => _plannedFolders;
        private set => SetProperty(ref _plannedFolders, value);
    }

    /// <summary>How many folders the trial run found movable.</summary>
    public int MovableCount
    {
        get => _movableCount;
        private set => SetProperty(ref _movableCount, value);
    }

    /// <summary>What the user should know before confirming.</summary>
    public IReadOnlyList<string> ConfirmationNotes { get; } =
        [UiText.CleanupRecycleBinNote, UiText.CleanupLargeFolderNote, UiText.CleanupKeepLauncherClosedNote];

    /// <summary>The result of the cleanup; null before it finished or when it failed unexpectedly.</summary>
    public CleanupResult? Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    /// <summary>What happened to every folder.</summary>
    public IReadOnlyList<CleanupFolderItem> FolderResults
    {
        get => _folderResults;
        private set => SetProperty(ref _folderResults, value);
    }

    public CleanupSummaryKind? SummaryKind
    {
        get => _summaryKind;
        private set => SetProperty(ref _summaryKind, value);
    }

    /// <summary>
    /// What else the user has to know about the result (unconfirmed or unfinished moves, a result that differs from
    /// what was shown before the confirmation, a record that could not be saved); also part of the status text.
    /// </summary>
    public IReadOnlyList<string> ResultNotes
    {
        get => _resultNotes;
        private set => SetProperty(ref _resultNotes, value);
    }

    public override string ConfirmButtonText => UiText.CleanupConfirmButton;

    public override string RunningNote => UiText.CleanupRunningNote;

    private protected override string CheckingActivity => UiText.ActivityCheckingLeftovers;

    private protected override string RunningActivity => UiText.ActivityCleaningLeftovers;

    private protected override string CheckingTitle => UiText.CleanupCheckingTitle;

    private protected override string CheckingText => UiText.CleanupCheckingText;

    private protected override string RefusedTitle => UiText.CleanupRefusedTitle;

    private protected override string CheckUnexpectedText => UiText.CleanupCheckUnexpectedText;

    private protected override string RunningTitle => UiText.CleanupRunningTitle;

    private protected override string StartingText => UiText.CleanupStarting;

    private protected override string UnexpectedTitle => UiText.CleanupUnexpectedTitle;

    private protected override string UnexpectedText => UiText.CleanupUnexpectedText;

    private protected override void OnStarting(string targetId) =>
        TimeText = InterruptedImportsViewModel.TimeFromId(targetId) is { } time ? UiText.FormatTime(time) : UiText.UnknownTime;

    private protected override async Task CheckCoreAsync(string targetId)
    {
        var result = await Task.Run(() => _createService().CleanupLeftovers(targetId, directory: null, dryRun: true));
        if (result.RefusalKind is { } kind)
        {
            RefusalKind = kind;
            RefusalText = UiText.CleanupRefusalText(kind);
            ShowRefusal(RefusalText, Details(result));
            return;
        }

        PlannedFolders = result.Items.Select(i => ToItem(i, wasShownAsMovable: false)).ToList();
        MovableCount = PlannedFolders.Count(f => f.WillBeMoved);
        _movablePaths = PlannedFolders.Where(f => f.WillBeMoved).Select(f => f.Path).ToList();
        if (PlannedFolders.Count == 0)
        {
            ShowConfirmation(false, UiText.CleanupNothingRecordedTitle, UiText.CleanupNothingRecordedText, Details(result), NotificationSeverity.Info);
        }
        else if (MovableCount == 0)
        {
            ShowConfirmation(false, UiText.CleanupNothingMovableTitle, UiText.CleanupNothingMovableText, Details(result), NotificationSeverity.Warning);
        }
        else
        {
            ShowConfirmation(true, UiText.CleanupConfirmTitle(MovableCount), UiText.CleanupConfirmText, Details(result), NotificationSeverity.Info);
        }
    }

    private protected override async Task RunCoreAsync(string targetId, int run)
    {
        var progress = new UiProgress<CleanupProgress>(
            p =>
            {
                if (IsCurrentRun(run))
                {
                    ApplyProgress(p);
                }
            },
            Notifications.ReportUnexpected);

        var result = await Task.Run(() => _createService().CleanupLeftovers(targetId, directory: null, dryRun: false, progress));
        ApplyResult(result);
    }

    private protected override void OnUnexpected()
    {
        Result = null;
        SummaryKind = null;
        ResultNotes = [];
    }

    private protected override void ResetDetails()
    {
        TimeText = null;
        RefusalKind = null;
        RefusalText = null;
        PlannedFolders = [];
        MovableCount = 0;
        Result = null;
        FolderResults = [];
        SummaryKind = null;
        ResultNotes = [];
        _movablePaths = [];
    }

    private void ApplyProgress(CleanupProgress progress)
    {
        var fraction = (progress.Phase is CleanupPhase.CheckingFolder or CleanupPhase.MovingFolderToRecycleBin) && progress.FolderCount > 0
            ? (progress.FolderNumber - 1) / (double)progress.FolderCount
            : ProgressFraction;
        SetProgress(UiText.CleanupProgressText(progress), UiText.CleanupProgressNote(progress), fraction);
    }

    private void ApplyResult(CleanupResult result)
    {
        Result = result;
        RefusalKind = result.RefusalKind;
        RefusalText = result.RefusalKind is { } kind ? UiText.CleanupRefusalText(kind) : null;
        FolderResults = result.Items.Select(i => ToItem(i, IsMovable(i.Path))).ToList();

        // Judged folder by folder against what the confirmation showed, never by counts alone.
        var shown = _movablePaths
            .Select(path => FolderResults.FirstOrDefault(f => PathComparison.AreEqual(f.Path, path)))
            .ToList();
        var shownConfirmed = shown.Count(f => f is { WasMoved: true, IsUnconfirmed: false });
        var shownGone = shown.Count(f => f is { WasMoved: true });
        var shownNotGone = shown.Count - shownGone;
        var unconfirmed = FolderResults.Count(f => f.WasMoved && f.IsUnconfirmed);
        var pending = FolderResults.Count(f => f.IsMovePending);
        var notShownHandled = FolderResults.Count(f => !f.WasShownAsMovable && f.Status is CleanupItemStatus.Recycled or CleanupItemStatus.Failed);

        var summary = result.RefusalKind is not null ? CleanupSummaryKind.Refused
            : shown.Count > 0 && shownConfirmed == shown.Count ? CleanupSummaryKind.AllMoved
            : shown.Count > 0 && shownGone == shown.Count ? CleanupSummaryKind.MovedUnconfirmed
            : FolderResults.Any(f => f.WasMoved) ? CleanupSummaryKind.PartlyMoved
            : CleanupSummaryKind.NothingMoved;
        SummaryKind = summary;

        var notes = new List<string>();
        if (unconfirmed > 0)
        {
            notes.Add(UiText.CleanupUnconfirmedNote(unconfirmed));
        }

        if (pending > 0)
        {
            notes.Add(UiText.CleanupPendingNote(pending));
        }

        if (result.RefusalKind is null && shownNotGone > 0)
        {
            notes.Add(UiText.CleanupShownButNotMovedNote(shownNotGone));
        }

        if (notShownHandled > 0)
        {
            notes.Add(UiText.CleanupNotShownButHandledNote(notShownHandled));
        }

        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            notes.Add(UiText.CleanupRecordNotSavedNote);
        }

        ResultNotes = notes;
        var texts = new List<string> { UiText.CleanupSummaryText(summary) };
        if (RefusalText is { } reason)
        {
            texts.Add(reason);
        }

        texts.AddRange(notes);
        ShowResult(
            UiText.CleanupSummaryTitle(summary),
            UiText.Sentences([.. texts]),
            Details(result),
            notes.Count == 0 ? UiText.CleanupSummarySeverity(summary) : NotificationSeverity.Warning);
    }

    private bool IsMovable(string path) => _movablePaths.Any(p => PathComparison.AreEqual(p, path));

    private static CleanupFolderItem ToItem(CleanupItem item, bool wasShownAsMovable)
    {
        // The core marks a move whose outcome the Recycle Bin did not confirm (gone, or still in place).
        var unconfirmed = item.Status == CleanupItemStatus.Recycled && item.IsUncertain;
        var pending = item.Status == CleanupItemStatus.Failed && item.IsUncertain;
        var statusText = unconfirmed ? UiText.CleanupUnconfirmedStatusText
            : pending ? UiText.CleanupPendingStatusText
            : UiText.CleanupItemStatusText(item.Status);
        var reason = item.Status switch
        {
            CleanupItemStatus.Refused => UiText.CleanupRefusalText(item.RefusalKind ?? CleanupRefusalKind.CheckFailed),
            CleanupItemStatus.Failed when pending => UiText.CleanupPendingText,
            CleanupItemStatus.Failed => UiText.CleanupFailedText,
            CleanupItemStatus.Recycled when unconfirmed => UiText.CleanupUnconfirmedText,
            _ => null,
        };
        var measured = item.Status == CleanupItemStatus.Planned || item.FileCount > 0 || item.TotalBytes > 0;
        var lines = new List<string> { UiText.TechnicalLine(UiText.DetailFolder, item.Path) };
        if (item.RefusalKind is { } kind)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailRefusal, kind.ToString()));
        }

        if (!string.IsNullOrWhiteSpace(item.Reason))
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailReason, item.Reason));
        }

        return new CleanupFolderItem(
            item.Path,
            item.Status,
            item.RefusalKind,
            statusText,
            reason,
            measured ? UiText.CleanupSizeText(item.FileCount, item.TotalBytes, item.CountIsLowerBound) : null,
            item.FileCount,
            item.TotalBytes,
            item.CountIsLowerBound,
            unconfirmed,
            string.Join(Environment.NewLine, lines))
        {
            IsMovePending = pending,
            WasShownAsMovable = wasShownAsMovable,
        };
    }

    private static string Details(CleanupResult result)
    {
        var lines = new List<string> { UiText.TechnicalLine(UiText.DetailBackup, result.BackupId) };
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailError, result.Error));
        }

        lines.AddRange(result.RunningProcesses.Select(p => UiText.TechnicalLine(UiText.DetailRunningProcess, UiText.DetailProcess(p))));
        lines.AddRange(result.Items.Select(UiText.DetailCleanupItem));
        return string.Join(Environment.NewLine, lines);
    }
}
