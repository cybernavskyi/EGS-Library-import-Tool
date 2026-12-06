using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Recovery;

/// <summary>
/// Moving a backup folder without a readable record to the Recycle Bin, so that it no longer blocks imports: a trial
/// run checks the folder, the user confirms (after checking the launcher's list), the folder is moved and the result is
/// shown. The result is always read from the <see cref="DismissResult"/>. The launcher's list is not touched, so the
/// launcher does not have to be closed; only one operation runs at a time.
/// </summary>
public sealed class DismissBackupFlowViewModel : OperationFlowViewModel
{
    private readonly Func<ImportService> _createService;

    private string? _timeText;
    private string? _folderPath;
    private DismissRefusalKind? _refusalKind;
    private string? _refusalText;
    private DismissResult? _result;
    private bool _isUnconfirmed;

    internal DismissBackupFlowViewModel(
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

    /// <summary>When the backup folder was made (from its name), as text.</summary>
    public string? TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
    }

    /// <summary>The folder that is (or was) moved to the Recycle Bin.</summary>
    public string? FolderPath
    {
        get => _folderPath;
        private set => SetProperty(ref _folderPath, value);
    }

    public DismissRefusalKind? RefusalKind
    {
        get => _refusalKind;
        private set => SetProperty(ref _refusalKind, value);
    }

    public string? RefusalText
    {
        get => _refusalText;
        private set => SetProperty(ref _refusalText, value);
    }

    /// <summary>What the user should know before confirming.</summary>
    public IReadOnlyList<string> ConfirmationNotes { get; } = [UiText.DismissCheckLauncherNote, UiText.DismissRecycleBinNote];

    /// <summary>The result of the move; null before it finished or when it failed unexpectedly.</summary>
    public DismissResult? Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    /// <summary>Windows did not confirm what happened to the folder (see the result text).</summary>
    public bool IsUnconfirmed
    {
        get => _isUnconfirmed;
        private set => SetProperty(ref _isUnconfirmed, value);
    }

    public override string ConfirmButtonText => UiText.DismissConfirmButton;

    public override string RunningNote => UiText.DismissRunningNote;

    private protected override string CheckingActivity => UiText.ActivityCheckingBackupFolder;

    private protected override string RunningActivity => UiText.ActivityRemovingBackupFolder;

    private protected override string CheckingTitle => UiText.DismissCheckingTitle;

    private protected override string CheckingText => UiText.DismissCheckingText;

    private protected override string RefusedTitle => UiText.DismissRefusedTitle;

    private protected override string CheckUnexpectedText => UiText.DismissCheckUnexpectedText;

    private protected override string RunningTitle => UiText.DismissRunningTitle;

    private protected override string StartingText => UiText.DismissStarting;

    private protected override string UnexpectedTitle => UiText.DismissUnexpectedTitle;

    private protected override string UnexpectedText => UiText.DismissUnexpectedText;

    private protected override void OnStarting(string targetId) =>
        TimeText = InterruptedImportsViewModel.TimeFromId(targetId) is { } time ? UiText.FormatTime(time) : UiText.UnknownTime;

    private protected override async Task CheckCoreAsync(string targetId)
    {
        var result = await Task.Run(() => _createService().DismissBackup(targetId, dryRun: true));
        FolderPath = result.Path;
        switch (result.Outcome)
        {
            case DismissOutcome.Refused:
                RefusalKind = result.RefusalKind;
                RefusalText = result.RefusalKind is { } kind ? UiText.DismissRefusalText(kind) : null;
                ShowRefusal(RefusalText ?? UiText.DismissCheckUnexpectedText, Details(result));
                break;
            case DismissOutcome.DryRun when result.Path is not null:
                ShowConfirmation(
                    hasWork: true,
                    UiText.DismissConfirmTitle,
                    UiText.DismissConfirmText(TimeText ?? UiText.UnknownTime),
                    Details(result),
                    NotificationSeverity.Warning);
                break;
            default:
                ShowCheckFailed(UiText.DetailUnexpectedDismissTrialOutcome(result.Outcome));
                break;
        }
    }

    private protected override async Task RunCoreAsync(string targetId, int run)
    {
        if (IsCurrentRun(run))
        {
            SetProgress(UiText.DismissProgressText, UiText.RecycleBinMayTakeTime, 0);
        }

        var result = await Task.Run(() => _createService().DismissBackup(targetId, dryRun: false));
        Result = result;
        FolderPath = result.Path ?? FolderPath;
        RefusalKind = result.RefusalKind;
        RefusalText = result.RefusalKind is { } kind ? UiText.DismissRefusalText(kind) : null;
        IsUnconfirmed = (result.Outcome is DismissOutcome.Recycled or DismissOutcome.Failed) && result.Warnings.Count > 0;
        var text = UiText.DismissOutcomeText(result.Outcome, IsUnconfirmed);
        ShowResult(
            UiText.DismissOutcomeTitle(result.Outcome, IsUnconfirmed),
            RefusalText is { } reason ? UiText.Sentences(text, reason) : text,
            Details(result),
            UiText.DismissOutcomeSeverity(result.Outcome, IsUnconfirmed));
    }

    private protected override void OnUnexpected()
    {
        Result = null;
        IsUnconfirmed = false;
    }

    private protected override void ResetDetails()
    {
        TimeText = null;
        FolderPath = null;
        RefusalKind = null;
        RefusalText = null;
        Result = null;
        IsUnconfirmed = false;
    }

    private static string Details(DismissResult result)
    {
        var lines = new List<string> { UiText.TechnicalLine(UiText.DetailBackup, result.BackupId) };
        if (result.Path is { } path)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailBackupFolder, path));
        }

        if (!string.IsNullOrWhiteSpace(result.JournalError))
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailRecordProblem, result.JournalError));
        }

        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailError, result.Error));
        }

        lines.AddRange(result.Warnings.Select(w => UiText.TechnicalLine(UiText.DetailNote, w)));
        return string.Join(Environment.NewLine, lines);
    }
}
