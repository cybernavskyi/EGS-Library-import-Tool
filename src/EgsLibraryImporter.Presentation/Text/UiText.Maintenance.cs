using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Presentation.Cleanup;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Verification;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>
/// Texts of the recovery of an unfinished import, the removal of a backup folder without a readable record, the
/// cleanup of old folders and the full check of a game's files.
/// </summary>
public static partial class UiText
{
    // ---------------------------------------------------------------- Activities

    public static string ActivityCheckingRecovery => "Checking the unfinished import…";

    public static string ActivityRecovering => "Recovering the unfinished import…";

    public static string ActivityCheckingBackupFolder => "Checking the backup folder…";

    public static string ActivityRemovingBackupFolder => "Moving the backup folder to the Recycle Bin…";

    public static string ActivityCheckingLeftovers => "Checking the old folders…";

    public static string ActivityCleaningLeftovers => "Moving old folders to the Recycle Bin…";

    public static string ActivityCheckingFiles(string gameName) => $"Checking the files of {gameName}…";

    // ---------------------------------------------------------------- Shared

    public static string CheckAgainButton => "Check again";

    /// <summary>The button of an entry in the list of unfinished imports.</summary>
    public static string InterruptedActionButton(InterruptedImportKind kind) => kind switch
    {
        InterruptedImportKind.Interrupted => "Recover…",
        InterruptedImportKind.UnreadableRecord => "Move to the Recycle Bin…",
        _ => kind.ToString(),
    };

    // ---------------------------------------------------------------- Recovery of an unfinished import

    public static string RecoveryCheckingTitle => "Checking the unfinished import…";

    public static string RecoveryCheckingText =>
        "The program compares its record of the import with the launcher's current list of installed games. Nothing "
        + "is changed yet.";

    public static string RecoveryRefusedTitle => "The unfinished import can't be recovered right now";

    public static string RecoveryCheckUnexpectedText =>
        "The program ran into an unexpected problem while checking the unfinished import. Nothing was changed. Try "
        + "again; if it happens again, the technical details will help find the cause.";

    public static string RecoveryRefusalText(RollbackRefusalKind kind) => kind switch
    {
        RollbackRefusalKind.InvalidBackupId =>
            "This entry isn't a backup made by this program, so nothing can be recovered with it.",
        RollbackRefusalKind.BackupNotFound =>
            "The backup of this import no longer exists, so the program can't recover the import. Check for "
            + "unfinished imports again.",
        RollbackRefusalKind.JournalInvalid =>
            "The program's record of this import can't be read, so it can't tell what the import changed.",
        RollbackRefusalKind.BackupCorrupt =>
            "The backup of this import is damaged: the saved copy doesn't match what was recorded. To be safe, the "
            + "recovery doesn't change anything.",
        RollbackRefusalKind.RegistryMismatch =>
            "This import was made for another installation of the launcher (another list of installed games), so it "
            + "can't be recovered here.",
        RollbackRefusalKind.RegistryUnavailable =>
            "The launcher's list of installed games can't be read right now, so the recovery can't check it. Make sure "
            + "the Epic Games Launcher is installed, then try again.",
        RollbackRefusalKind.LauncherRunning =>
            "The Epic Games Launcher is running. While it is open it can change its list at any moment, so the "
            + "recovery doesn't change it. Close the launcher with the Close launcher button at the top, then try again.",
        RollbackRefusalKind.OperationInProgress =>
            "Another import, undo or recovery is running right now, maybe in another window of this program. Wait "
            + "until it has finished, then try the recovery again.",
        RollbackRefusalKind.SnapshotFailed =>
            "The program couldn't save a copy of the current state before the recovery. Check that there is free "
            + "disk space, then try again.",
        RollbackRefusalKind.RegistryChanged =>
            "The launcher's list of installed games changed while the recovery was being prepared. Make sure the "
            + "launcher is closed, then try again.",
        RollbackRefusalKind.NotIncomplete =>
            "This import has already been finished or recovered, so there is nothing left to recover. Check for "
            + "unfinished imports again.",
        RollbackRefusalKind.LockUnavailable =>
            "The program couldn't make sure that no other import, undo or recovery runs at the same time, so the "
            + "recovery didn't start. Close other windows of this program and try again.",
        RollbackRefusalKind.RevisionRepairImpossible =>
            "A small file that the launcher uses to notice changes in its list is damaged in a way the recovery can't "
            + "repair. The technical details describe the problem.",
        _ => kind.ToString(),
    };

    public static string RecoveryConfirmTitle(string timeText) => $"Recover the unfinished import of {timeText}?";

    public static string RecoveryConfirmText =>
        "This import didn't reach its end, for example because the computer turned off or the program was closed, so "
        + "the Epic Games Launcher's list of installed games may be half-changed. The recovery brings the list back "
        + "into a consistent state: the changes made for a game that wasn't added completely are undone, and games "
        + "that were added completely before the interruption stay in the launcher. The list below shows what happens "
        + "to each game. The games' own files are not copied, moved or changed: only an unfinished launcher entry, "
        + "temporary files of the import and the small file that the import added to a game's hidden .egstore folder "
        + "are moved to the Recycle Bin, and can be restored from there. Old launcher entries that the import replaced are put back when that is "
        + "safe. Before changing anything, the program saves another copy of the launcher's current list. Afterwards, "
        + "new games can be imported again.";

    public static string RecoveryConfirmNoChangesText =>
        "This import didn't reach its end, for example because the computer turned off or the program was closed. "
        + "The check found nothing in the Epic Games Launcher's list of installed games that needs to change: the "
        + "import stopped before it changed anything, or what it changed is already in order. The recovery only "
        + "records that this import is finished, so that new games can be imported again. Nothing is moved to the "
        + "Recycle Bin, and the games' own files are not touched.";

    public static string RecoveryKeepLauncherClosedNote =>
        "Keep the Epic Games Launcher closed until the recovery has finished. It takes a few seconds and can't be "
        + "stopped once it has started.";

    public static string RecoveryRevisionRepairNote =>
        "A small file that the launcher uses to notice changes in its list is damaged; it will be repaired as well.";

    public static string RecoveryConfirmButton => "Recover";

    /// <summary>One line for a game of a recovery: what happens or happened to it as a whole.</summary>
    public static string RecoveryGameSummary(RecoveryGameRole role, IReadOnlyCollection<RollbackActionStatus> statuses, bool isPlan)
    {
        switch (role)
        {
            case RecoveryGameRole.KeptImported:
                return "Added completely before the interruption: stays in the launcher";
            case RecoveryGameRole.LeftAsIs:
                return isPlan ? "Left as it is (the details say why)" : "Left as it is";
        }

        if (statuses.Any(s => s == RollbackActionStatus.Failed))
        {
            return "Its unfinished changes were only partly undone";
        }

        if (statuses.Any(s => s == RollbackActionStatus.Planned))
        {
            return "Its unfinished changes will be undone";
        }

        if (statuses.Any(s => s == RollbackActionStatus.Done))
        {
            return "Its unfinished changes were undone";
        }

        return isPlan ? "Nothing to undo for this game" : "Left as it is";
    }

    public static string RecoveryRunningTitle => "Recovering the unfinished import…";

    public static string RecoveryRunningNote =>
        "Please wait and don't close the program. The recovery takes a few seconds and can't be stopped halfway.";

    public static string RecoveryStarting => "Starting the recovery…";

    public static string RecoveryPhaseText(RollbackPhase phase) => phase switch
    {
        RollbackPhase.Checking => "Checking the backup and the launcher's list…",
        RollbackPhase.CopyingRegistry => "Saving a copy of the launcher's current list…",
        RollbackPhase.UndoingGame => "Undoing the unfinished changes of a game…",
        RollbackPhase.UpdatingRevision => "Updating the launcher's change counter…",
        RollbackPhase.Finishing => "Recording that the import is finished…",
        _ => phase.ToString(),
    };

    public static string RecoveryProgressText(RollbackProgress progress)
    {
        if (progress.Phase != RollbackPhase.UndoingGame)
        {
            return RecoveryPhaseText(progress.Phase);
        }

        var text = $"Undoing the unfinished changes of {GameName(progress.Title, progress.Directory)} "
                   + $"({FormatCount(progress.GameNumber)} of {FormatCount(progress.GameCount)})";
        return progress.Action is { } action
            ? text + ": " + LowerFirst(RollbackActionText(action)) + "…"
            : text + "…";
    }

    public static string RecoveryOutcomeTitle(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed => "The unfinished import was recovered",
        RollbackOutcome.Failed => "The unfinished import was only partly recovered",
        RollbackOutcome.Refused => "Nothing was recovered",
        RollbackOutcome.DryRun => "Nothing was changed yet",
        _ => outcome.ToString(),
    };

    public static string RecoveryOutcomeText(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed =>
            "The launcher's list of installed games is consistent again: whatever was left unfinished was undone, and "
            + "games that were added completely stay in the launcher. The games' own files weren't changed. New games "
            + "can be imported again. Start the launcher to see the current state.",
        RollbackOutcome.Failed =>
            "Some changes couldn't be made; see the list below. Sort out the problem (for example, close a program "
            + "that uses the file), then recover the import again: only what is still left will be done. Until then, "
            + "new games can't be imported.",
        RollbackOutcome.Refused =>
            "A last check stopped the recovery. The launcher's list of installed games wasn't changed. The reason is "
            + "below.",
        RollbackOutcome.DryRun =>
            "The recovery was only checked; nothing was changed.",
        _ => outcome.ToString(),
    };

    public static string RecoveryUnexpectedTitle => "Something went wrong during the recovery";

    public static string RecoveryUnexpectedText =>
        "The program ran into an unexpected problem during the recovery, so it isn't known exactly what was changed. "
        + "The program now checks the state again. If the import still counts as unfinished, it is shown at the top of "
        + "the window and can be recovered again.";

    // ---------------------------------------------------------------- Backup folder without a readable record

    public static string DismissCheckingTitle => "Checking the backup folder…";

    public static string DismissCheckingText =>
        "The program checks that this is one of its own backup folders and that its record really can't be read. "
        + "Nothing is changed yet.";

    public static string DismissRefusedTitle => "This backup folder can't be moved right now";

    public static string DismissCheckUnexpectedText =>
        "The program ran into an unexpected problem while checking the backup folder. Nothing was changed. Try again; "
        + "if it happens again, the technical details will help find the cause.";

    public static string DismissRefusalText(DismissRefusalKind kind) => kind switch
    {
        DismissRefusalKind.InvalidBackupId =>
            "This isn't the name of a backup folder made by this program, so it isn't moved.",
        DismissRefusalKind.BackupNotFound =>
            "There is no such backup folder directly in the program's folder of backups: it may have been moved or "
            + "removed already, or it lies somewhere else, where the program never moves anything. Check for "
            + "unfinished imports again.",
        DismissRefusalKind.ReparsePoint =>
            "The backup folder, or the folder in it that holds the copy of the launcher's list, is a link to another "
            + "place. For safety, the program never moves links.",
        DismissRefusalKind.NotABackupFolder =>
            "The folder doesn't hold a copy of the launcher's list, so it isn't a backup made by this program, and the "
            + "program doesn't move it.",
        DismissRefusalKind.JournalReadable =>
            "The record in this backup folder can be read now, so it is a normal backup and doesn't block imports. "
            + "Nothing needs to be moved. Check for unfinished imports again.",
        DismissRefusalKind.OperationInProgress =>
            "Another import, undo or recovery is running right now, maybe in another window of this program. Wait "
            + "until it has finished, then try again.",
        DismissRefusalKind.LockUnavailable =>
            "The program couldn't make sure that no import, undo or recovery runs at the same time, so the folder "
            + "wasn't moved. Close other windows of this program and try again.",
        _ => kind.ToString(),
    };

    public static string DismissConfirmTitle => "Move this backup folder to the Recycle Bin?";

    public static string DismissConfirmText(string timeText) =>
        $"This backup folder, made at {timeText}, has no record of what was done that the program can read. So the "
        + "program can't tell whether an import was interrupted there, and to be safe it doesn't allow new imports "
        + "while the folder is in place. Moving the folder to the Recycle Bin removes this block. It doesn't change the "
        + "launcher's list of installed games or any game files: if an import really stopped halfway there, what it "
        + "changed stays as it is.";

    public static string DismissCheckLauncherNote =>
        "Before you continue, open the Epic Games Launcher and check that your games look right: the games you "
        + "imported show as installed and none looks half-added or broken. If something looks wrong, cancel here and "
        + "keep the folder: it holds a copy of the launcher's list of installed games from before that import.";

    public static string DismissRecycleBinNote =>
        "The folder is moved to the Recycle Bin as a whole and can be restored from there. If Windows can't put it in "
        + "the Recycle Bin, the program leaves it in place, doesn't delete it, and tells you.";

    public static string DismissConfirmButton => "Move to the Recycle Bin";

    public static string DismissRunningTitle => "Moving the backup folder to the Recycle Bin…";

    public static string DismissRunningNote => "Please wait. Moving the folder to the Recycle Bin can take a little while.";

    public static string DismissStarting => "Starting…";

    public static string DismissProgressText => "Moving the backup folder to the Recycle Bin…";

    public static string DismissOutcomeTitle(DismissOutcome outcome, bool unconfirmed) => outcome switch
    {
        DismissOutcome.Recycled when unconfirmed => "The backup folder is gone",
        DismissOutcome.Recycled => "The backup folder was moved to the Recycle Bin",
        DismissOutcome.Failed when unconfirmed => "Windows hasn't finished moving the backup folder",
        DismissOutcome.Failed => "The backup folder couldn't be moved to the Recycle Bin",
        DismissOutcome.Refused => "The backup folder wasn't moved",
        DismissOutcome.DryRun => "Nothing was changed yet",
        _ => outcome.ToString(),
    };

    /// <param name="unconfirmed">Windows did not confirm the outcome of the move (the result carries a note about it).</param>
    public static string DismissOutcomeText(DismissOutcome outcome, bool unconfirmed) => outcome switch
    {
        DismissOutcome.Recycled when unconfirmed =>
            "The folder is no longer in its place, but Windows didn't confirm that it went to the Recycle Bin. Look "
            + "for it in the Recycle Bin; if it isn't there, Windows removed it without keeping it. It no longer blocks "
            + "imports.",
        DismissOutcome.Recycled =>
            "The folder is in the Recycle Bin and can be restored from there. It no longer blocks imports.",
        DismissOutcome.Failed when unconfirmed =>
            "Windows didn't finish moving the folder to the Recycle Bin in time. The folder is still in place for now, "
            + "but Windows may still move it later. Check for unfinished imports again in a moment.",
        DismissOutcome.Failed =>
            "Windows couldn't move the folder to the Recycle Bin, for example because a file in it is in use. The "
            + "program didn't delete it: the folder is still in place, and new imports stay blocked. The technical "
            + "details describe the problem.",
        DismissOutcome.Refused =>
            "A last check stopped the move. Nothing was moved.",
        DismissOutcome.DryRun =>
            "The folder was only checked; nothing was moved.",
        _ => outcome.ToString(),
    };

    public static NotificationSeverity DismissOutcomeSeverity(DismissOutcome outcome, bool unconfirmed) => outcome switch
    {
        DismissOutcome.Recycled => unconfirmed ? NotificationSeverity.Warning : NotificationSeverity.Success,
        DismissOutcome.Failed => unconfirmed ? NotificationSeverity.Warning : NotificationSeverity.Error,
        DismissOutcome.Refused => NotificationSeverity.Warning,
        _ => NotificationSeverity.Info,
    };

    public static string DismissUnexpectedTitle => "Something went wrong while moving the backup folder";

    public static string DismissUnexpectedText =>
        "The program ran into an unexpected problem, so it isn't known whether the folder was moved. The program now "
        + "checks the state again; if the folder is still in place, it is shown at the top of the window again.";

    // ---------------------------------------------------------------- Cleanup of old folders

    public static string CleanUpLeftoversButton => "Move old folders to the Recycle Bin…";

    public static string CleanupCheckingTitle => "Checking the old folders…";

    public static string CleanupCheckingText =>
        "The program checks every old folder that the import recorded and measures it. Nothing is changed yet.";

    public static string CleanupRefusedTitle => "The old folders can't be moved right now";

    public static string CleanupCheckUnexpectedText =>
        "The program ran into an unexpected problem while checking the old folders. Nothing was changed. Try again; if "
        + "it happens again, the technical details will help find the cause.";

    /// <summary>Why the whole cleanup, or one folder of it, is refused.</summary>
    public static string CleanupRefusalText(CleanupRefusalKind kind) => kind switch
    {
        CleanupRefusalKind.InvalidBackupId =>
            "This isn't a backup made by this program, so the program can't tell which old folders the import left.",
        CleanupRefusalKind.BackupNotFound =>
            "The backup of this import no longer exists (old backups are moved to the Recycle Bin after a while), so "
            + "the program can't confirm which folders are old copies.",
        CleanupRefusalKind.JournalInvalid =>
            "The program's record of this import can't be read, so it can't confirm which folders are old copies.",
        CleanupRefusalKind.NotInJournal =>
            "This folder isn't one that the import recorded as left over, so the program doesn't move it.",
        CleanupRefusalKind.TooShallow =>
            "The folder is a whole drive or lies right at the top of a drive. For safety, the program never moves "
            + "such folders.",
        CleanupRefusalKind.OverlapsRegisteredInstall =>
            "The folder is, contains or lies inside a folder that the launcher lists as an installed game now, so it "
            + "may be in use. It stays where it is.",
        CleanupRefusalKind.RegistryUnavailable =>
            "The launcher's list of installed games can't be read completely right now, so the program can't make sure "
            + "that the folder isn't in use. Make sure the Epic Games Launcher is installed, then check again.",
        CleanupRefusalKind.LauncherRunning =>
            "The Epic Games Launcher is running. While it is open it may start using the folder, so nothing is moved. "
            + "Close the launcher with the Close launcher button at the top, then check again.",
        CleanupRefusalKind.DoesNotExist =>
            "The folder no longer exists, for example because it was already moved to the Recycle Bin. Nothing to do.",
        CleanupRefusalKind.ReparsePoint =>
            "The folder, or a folder on its path, is a link to another place. For safety, the program never moves "
            + "anything through links.",
        CleanupRefusalKind.RegistryMismatch =>
            "This import was made for another installation of the launcher, so its old folders aren't moved here.",
        CleanupRefusalKind.OperationInProgress =>
            "Another import, undo, recovery or cleanup is running right now, maybe in another window of this program. "
            + "Wait until it has finished, then try again.",
        CleanupRefusalKind.NotLocalPath =>
            "The folder isn't on a drive of this computer (for example it is a network folder). The program only moves "
            + "folders on local drives.",
        CleanupRefusalKind.NotConfirmedByBackup =>
            "The backup of this import doesn't confirm that this folder belonged to the launcher entry that the import "
            + "replaced, so the program doesn't move it.",
        CleanupRefusalKind.NotConfirmedInstallation =>
            "The folder no longer looks like an old copy of this game (its hidden .egstore folder doesn't name the "
            + "game), so the program doesn't move it. If you are sure it isn't needed, you can remove it yourself in "
            + "File Explorer.",
        CleanupRefusalKind.CheckFailed =>
            "The program couldn't finish checking the folder (for example, Windows denied access), so it doesn't move "
            + "it. The technical details name the problem.",
        CleanupRefusalKind.LockUnavailable =>
            "The program couldn't make sure that no import, undo or recovery runs at the same time, so nothing was "
            + "moved. Close other windows of this program and try again.",
        CleanupRefusalKind.GameUndone =>
            "The import of this game was undone, or an attempt to undo it didn't finish, so the launcher may need the "
            + "old folder again. It is kept.",
        CleanupRefusalKind.ChangedBeforeMove =>
            "The folder changed right before it was going to be moved (for example, a link appeared on its path), so "
            + "the program didn't move it.",
        _ => kind.ToString(),
    };

    public static string CleanupConfirmTitle(int count) =>
        count == 1 ? "Move 1 old folder to the Recycle Bin?" : $"Move {FormatCount(count)} old folders to the Recycle Bin?";

    public static string CleanupConfirmText =>
        "These folders hold old, unfinished copies of games. The import replaced their entries in the Epic Games "
        + "Launcher's list with the folders you imported, so the launcher no longer uses them; they only take up "
        + "space. Every folder marked below is moved to the Recycle Bin as a whole and can be restored from there. "
        + "Nothing else is touched: the games you imported and their files stay as they are. Folders that can't be "
        + "moved safely stay where they are; the reason is given for each.";

    public static string CleanupRecycleBinNote =>
        "Everything that is moved goes to the Recycle Bin and can be restored from there. Nothing is deleted.";

    public static string CleanupLargeFolderNote =>
        "A very large folder may not fit in the Recycle Bin. Then Windows can't move it: the program leaves it in "
        + "place instead of deleting it, and tells you.";

    public static string CleanupKeepLauncherClosedNote =>
        "Keep the Epic Games Launcher closed until this has finished. Moving large folders can take a while, and it "
        + "can't be stopped halfway.";

    public static string CleanupConfirmButton => "Move to the Recycle Bin";

    public static string CleanupNothingRecordedTitle => "No old folders to move";

    public static string CleanupNothingRecordedText =>
        "The record of this import lists no old folders, so there is nothing to move. Nothing was changed.";

    public static string CleanupNothingMovableTitle => "No folder can be moved right now";

    public static string CleanupNothingMovableText =>
        "None of the old folders of this import can be moved to the Recycle Bin right now, so nothing will be "
        + "changed. The reason is given for each folder; once it is sorted out (for example, the launcher is closed), "
        + "check again.";

    public static string CleanupItemStatusText(CleanupItemStatus status) => status switch
    {
        CleanupItemStatus.Planned => "Will be moved to the Recycle Bin",
        CleanupItemStatus.Recycled => "Moved to the Recycle Bin",
        CleanupItemStatus.Refused => "Stays where it is",
        CleanupItemStatus.Failed => "Couldn't be moved; still in place",
        _ => status.ToString(),
    };

    public static string CleanupUnconfirmedStatusText => "Gone from its place (not confirmed by the Recycle Bin)";

    public static string CleanupPendingStatusText => "Still in place; Windows may still move it";

    public static string CleanupPendingText =>
        "Windows didn't finish or didn't confirm moving this folder to the Recycle Bin. The folder is still in place "
        + "for now, but the move may still complete later. Check again later and, if the folder is still there, move "
        + "it again.";

    public static string CleanupUnconfirmedText =>
        "The folder is no longer in its place, but Windows didn't confirm that it went to the Recycle Bin. Look for it "
        + "in the Recycle Bin; if it isn't there, Windows removed it without keeping it.";

    public static string CleanupFailedText =>
        "Windows couldn't move this folder to the Recycle Bin, for example because it is too large for the Recycle "
        + "Bin or a file in it is in use. The program didn't delete it; it is still in place. The technical details "
        + "describe the problem.";

    /// <summary>Number of files and size of a folder; "at least" when counting stopped at the limit.</summary>
    public static string CleanupSizeText(int fileCount, long totalBytes, bool isLowerBound)
    {
        var atLeast = isLowerBound ? "at least " : string.Empty;
        return $"{atLeast}{Count(fileCount, "file", "files")}, {atLeast}{FormatSize(totalBytes)}";
    }

    public static string CleanupRunningTitle => "Moving old folders to the Recycle Bin…";

    public static string CleanupRunningNote =>
        "Please wait and don't close the program. Large folders can take a while; the move can't be stopped halfway.";

    public static string CleanupStarting => "Starting…";

    public static string CleanupPhaseText(CleanupPhase phase) => phase switch
    {
        CleanupPhase.Checking => "Checking the record of the import…",
        CleanupPhase.CheckingFolder => "Checking an old folder…",
        CleanupPhase.MovingFolderToRecycleBin => "Moving an old folder to the Recycle Bin…",
        _ => phase.ToString(),
    };

    /// <summary>"Folder N of M" with the folder, for the stages of one folder; the stage otherwise.</summary>
    public static string CleanupProgressText(CleanupProgress progress)
    {
        var counter = $"{FormatCount(progress.FolderNumber)} of {FormatCount(progress.FolderCount)}";
        return progress.Phase switch
        {
            CleanupPhase.CheckingFolder => $"Checking folder {counter}: {progress.Path}",
            CleanupPhase.MovingFolderToRecycleBin => $"Moving folder {counter} to the Recycle Bin: {progress.Path}",
            _ => CleanupPhaseText(progress.Phase),
        };
    }

    public static string? CleanupProgressNote(CleanupProgress progress) =>
        progress.Phase == CleanupPhase.MovingFolderToRecycleBin ? RecycleBinMayTakeTime : null;

    public static string CleanupSummaryTitle(CleanupSummaryKind kind) => kind switch
    {
        CleanupSummaryKind.AllMoved => "Old folders moved to the Recycle Bin",
        CleanupSummaryKind.MovedUnconfirmed => "The old folders are gone, but not every move was confirmed",
        CleanupSummaryKind.PartlyMoved => "Some old folders were moved to the Recycle Bin",
        CleanupSummaryKind.NothingMoved => "No folder was moved",
        CleanupSummaryKind.Refused => "Nothing was moved",
        _ => kind.ToString(),
    };

    public static string CleanupSummaryText(CleanupSummaryKind kind) => kind switch
    {
        CleanupSummaryKind.AllMoved =>
            "Every folder shown before your confirmation is now in the Recycle Bin and can be restored from there. The "
            + "list below shows each folder.",
        CleanupSummaryKind.MovedUnconfirmed =>
            "Every folder shown before your confirmation is no longer in its place, but the Recycle Bin didn't confirm "
            + "every move. The list below shows each folder.",
        CleanupSummaryKind.PartlyMoved =>
            "Some folders were moved to the Recycle Bin; the others are still in place. The list below says what "
            + "happened to each folder and why.",
        CleanupSummaryKind.NothingMoved =>
            "No folder was moved to the Recycle Bin; every folder is still in place. The list below gives the reason "
            + "for each.",
        CleanupSummaryKind.Refused =>
            "A last check stopped the cleanup before any folder was moved.",
        _ => kind.ToString(),
    };

    public static NotificationSeverity CleanupSummarySeverity(CleanupSummaryKind kind) => kind switch
    {
        CleanupSummaryKind.AllMoved => NotificationSeverity.Success,
        _ => NotificationSeverity.Warning,
    };

    /// <summary>Folders that are gone, but whose move the Recycle Bin did not confirm.</summary>
    public static string CleanupUnconfirmedNote(int count) =>
        (count == 1
            ? "1 folder is no longer in its place, but Windows didn't confirm that it went to the Recycle Bin"
            : $"{FormatCount(count)} folders are no longer in their place, but Windows didn't confirm that they went to the Recycle Bin")
        + ": the deletion may have bypassed the Recycle Bin. Look in the Recycle Bin to check.";

    /// <summary>Folders still in place whose move Windows did not finish or confirm.</summary>
    public static string CleanupPendingNote(int count) =>
        (count == 1
            ? "Windows didn't finish or didn't confirm moving 1 folder: it is still in place"
            : $"Windows didn't finish or didn't confirm moving {FormatCount(count)} folders: they are still in place")
        + " for now, but the move may still complete later. Check again later and, if needed, repeat the move.";

    /// <summary>Folders shown as movable before the confirmation that were not moved.</summary>
    public static string CleanupShownButNotMovedNote(int count) =>
        "The result differs from what was shown before your confirmation: "
        + (count == 1 ? "1 folder that was shown as movable wasn't moved." : $"{FormatCount(count)} folders that were shown as movable weren't moved.")
        + " The list below gives the reason for each.";

    /// <summary>Folders not shown as movable before the confirmation that the program tried to move anyway.</summary>
    public static string CleanupNotShownButHandledNote(int count) =>
        "The result differs from what was shown before your confirmation: "
        + (count == 1
            ? "1 folder that wasn't shown as movable passed the checks this time, so the program tried to move it as well."
            : $"{FormatCount(count)} folders that weren't shown as movable passed the checks this time, so the program tried to move them as well.")
        + " The list below shows what happened to each.";

    public static string CleanupRecordNotSavedNote =>
        "The program couldn't save its record of this cleanup. The folders that were moved stay moved, but the import "
        + "history may still show them as not moved.";

    public static string CleanupUnexpectedTitle => "Something went wrong while moving the old folders";

    public static string CleanupUnexpectedText =>
        "The program ran into an unexpected problem, so it isn't known which folders were moved. The program never "
        + "deletes folders itself; it only asks Windows to move them to the Recycle Bin. It now updates the import history, which shows which "
        + "old folders are still in place.";

    // ---------------------------------------------------------------- Full check of a game's files

    public static string FileCheckButton => "Check all files";

    public static string FileCheckStopButton => "Stop";

    public static string FileCheckStartNote =>
        "The full check reads every file of the game and compares it with the game's information file. It only "
        + "reads: nothing is changed, moved or deleted. For a large game it can take a long time, from minutes to "
        + "hours depending on the drive. You can stop it at any time.";

    public static string FileCheckReadingManifest => "Reading the game's information file…";

    public static string FileCheckRunningTitle(string gameName) => $"Checking the files of {gameName}…";

    public static string FileCheckRunningText =>
        "Every file is read and compared with the game's information file. Nothing is changed. You can stop the check "
        + "at any time.";

    /// <param name="processed">Files done so far (the file being read is the next one).</param>
    public static string FileCheckProgressText(int processed, int total) =>
        processed >= total
            ? $"All {Count(total, "file", "files")} checked"
            : $"File {FormatCount(processed + 1)} of {FormatCount(total)}";

    public static string FileCheckProcessedText(long processedBytes, long totalBytes) =>
        $"{FormatSize(processedBytes)} of {FormatSize(totalBytes)} checked";

    public static string FileCheckAllGoodTitle => "All files are in order";

    public static string FileCheckAllGoodText(int fileCount, long totalBytes) =>
        $"All {Count(fileCount, "file", "files")} ({FormatSize(totalBytes)}) are in place and match the game's "
        + "information file exactly. Nothing was changed.";

    public static string FileCheckProblemsTitle => "Some files differ from the game's information";

    public static string FileCheckProblemsText(int total, int missing, int differentSize, int differentContent, int unreadable)
    {
        var parts = new List<string>();
        if (missing > 0)
        {
            parts.Add($"{FormatCount(missing)} missing");
        }

        if (differentSize > 0)
        {
            parts.Add($"{FormatCount(differentSize)} with a different size");
        }

        if (differentContent > 0)
        {
            parts.Add($"{FormatCount(differentContent)} with different content");
        }

        if (unreadable > 0)
        {
            parts.Add($"{FormatCount(unreadable)} couldn't be read");
        }

        return $"Of {Count(total, "file", "files")} checked: {string.Join(", ", parts)}. Nothing was changed.";
    }

    public static string FileProblemTitle(FileProblemKind kind, int count) => kind switch
    {
        FileProblemKind.Missing => $"{Count(count, "file is", "files are")} missing",
        FileProblemKind.DifferentSize => $"{Count(count, "file has", "files have")} a different size",
        FileProblemKind.DifferentContent => $"{Count(count, "file has", "files have")} different content",
        FileProblemKind.Unreadable => $"{Count(count, "file", "files")} couldn't be read",
        _ => kind.ToString(),
    };

    public static string FileProblemExplanation(FileProblemKind kind) => kind switch
    {
        FileProblemKind.Missing =>
            "These files should be in the game folder, but they aren't there.",
        FileProblemKind.DifferentSize =>
            "These files are there, but their size differs from what the game's information file says, so their "
            + "content differs too. This happens when a file was replaced (for example by a mod or a newer library) "
            + "or when copying stopped halfway.",
        FileProblemKind.DifferentContent =>
            "These files have the expected size, but their content differs from what the game's information file "
            + "says. A file may have been changed (for example by a mod) or damaged.",
        FileProblemKind.Unreadable =>
            "These files are there, but they couldn't be read, for example because another program (perhaps the game "
            + "itself) is using them, or Windows denied access. Close the game and other programs that may use them, "
            + "then check again.",
        _ => kind.ToString(),
    };

    public static string FileCheckMoreFiles(int notListed) => $"…and {FormatCount(notListed)} more, not listed here.";

    public static string FileCheckSizeLine(string relativePath, long expectedBytes, long actualBytes) =>
        $"{relativePath} ({FormatSize(actualBytes)} instead of {FormatSize(expectedBytes)})";

    /// <summary>What the problems mean for the game and what can be done.</summary>
    /// <param name="isRegistered">The game is already in the launcher's list of installed games.</param>
    /// <param name="hasMissingFiles">Some files are missing.</param>
    /// <param name="hasSizeMismatches">Some files have a different size.</param>
    /// <param name="sizeMismatchBlocksImport">With the current settings, files of a different size block the import as well.</param>
    public static string FileCheckAdvice(bool isRegistered, bool hasMissingFiles, bool hasSizeMismatches, bool sizeMismatchBlocksImport)
    {
        if (isRegistered)
        {
            return "The Epic Games Launcher already lists this game. If it doesn't start or behaves oddly, let the "
                   + "launcher repair it with its own check of this game's files: the launcher checks the files itself "
                   + "and downloads only what is missing or different. This also puts back the original of any file you "
                   + "changed on purpose, for example for a mod.";
        }

        var sizesBlock = hasSizeMismatches && sizeMismatchBlocksImport;
        var blockers = hasMissingFiles && sizesBlock ? "Missing files and files with a different size block the import"
            : hasMissingFiles ? "Missing files block the import"
            : sizesBlock ? "Files with a different size block the import with the current settings"
            : null;
        var others = (sizeMismatchBlocksImport
                         ? "Files with different content, and files that couldn't be read, don't block the import; they "
                           + "are only a warning."
                         : "Files with a different size or content, and files that couldn't be read, don't block the "
                           + "import; they are only a warning, for example for a file you replaced yourself.")
                     + " After the import, the launcher's own check of this game's files can repair them if the game "
                     + "doesn't work.";
        return blockers is null
            ? others
            : blockers + ": the program doesn't add a game whose files are incomplete, because the launcher would see "
              + "a broken game. Finish copying the game (or install it with the launcher), then search again. " + others;
    }

    public static string FileCheckCancelledTitle => "File check stopped";

    public static string FileCheckCancelledText =>
        "The check was stopped before every file was read, so there is no result. Nothing was changed. You can start "
        + "it again at any time.";

    public static string FileCheckFailedTitle => "The files couldn't be checked";

    public static string FileCheckManifestErrorText(ManifestErrorKind kind)
    {
        var problem = kind switch
        {
            ManifestErrorKind.NotAManifest => "The game's information file isn't in the expected format",
            ManifestErrorKind.JsonManifestUnsupported => "The game's information file is in an old format that the program can't read",
            ManifestErrorKind.EncryptedUnsupported => "The game's information file is encrypted, so the program can't read it",
            ManifestErrorKind.HashMismatch => "The game's information file is damaged: its content doesn't match its own checksum",
            ManifestErrorKind.TooLarge => "The game's information file is larger than the program accepts",
            ManifestErrorKind.Corrupt => "The game's information file is damaged or incomplete",
            ManifestErrorKind.UnsafeFilePath => "The game's information file names a file in a way that the program doesn't accept, for safety",
            ManifestErrorKind.InvalidFileName => "The name of the game's information file isn't in the expected form",
            _ => kind.ToString(),
        };
        return problem + ", so the files can't be checked. Nothing was changed. The file may have changed since the "
               + "search: search again to see the game's current state.";
    }

    public static string FileCheckManifestUnreadableText =>
        "The game's information file can't be opened now; it may have been moved or deleted since the search. Nothing "
        + "was changed. Search again, then try once more.";

    public static string FileCheckUnexpectedText =>
        "The program ran into an unexpected problem while checking the files. Nothing was changed. Try again; if it "
        + "happens again, the technical details will help find the cause.";

    // ---------------------------------------------------------------- Technical details (labels; values come from the core)

    public static string DetailPreRecoveryCopy => "Copy made before the recovery";

    public static string DetailRecordProblem => "Why the record can't be used";

    public static string DetailRefusal => "Refused because";

    public static string DetailMissingFile => "Missing";

    public static string DetailDifferentSize => "Different size";

    public static string DetailDifferentContent => "Different content";

    public static string DetailUnreadableFile => "Unreadable";

    public static string DetailUnexpectedDismissTrialOutcome(DismissOutcome outcome) =>
        TechnicalLine("Unexpected outcome of the check", outcome.ToString());

    public static string DetailPathAndReason(string path, string reason) => path + " - " + reason;

    public static string DetailSizes(string path, long expectedBytes, long actualBytes) =>
        string.Format(Culture, "{0}: {1:N0} bytes expected, {2:N0} bytes found", path, expectedBytes, actualBytes);

    public static string DetailChecksums(string path, string expectedSha1, string actualSha1) =>
        $"{path}: SHA-1 {expectedSha1} expected, {actualSha1} found";

    /// <summary>One folder of a cleanup as a technical line: status, refusal, folder and the core's reason.</summary>
    public static string DetailCleanupItem(CleanupItem item) =>
        TechnicalLine(
            item.RefusalKind is { } kind ? $"{item.Status} ({kind})" : item.Status.ToString(),
            item.Reason is null ? item.Path : DetailPathAndReason(item.Path, item.Reason));
}
