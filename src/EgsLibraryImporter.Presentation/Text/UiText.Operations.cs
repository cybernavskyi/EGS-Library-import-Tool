using EgsLibraryImporter.Core.Importing;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>Texts of the import, the undo of an import (rollback) and the import history.</summary>
public static partial class UiText
{
    // ---------------------------------------------------------------- Activities

    public static string ActivityPreparingImport => "Preparing the import…";

    public static string ActivityImporting => "Importing games…";

    public static string ActivityCheckingUndo => "Checking what can be undone…";

    public static string ActivityUndoing => "Undoing the import…";

    public static string ActivityLoadingHistory => "Loading the import history…";

    public static string ActivityUpdatingAfterOperation => "Updating the game list…";

    // ---------------------------------------------------------------- Shared

    /// <summary>The game's name; the folder name when the launcher's game list did not name it.</summary>
    public static string GameName(string? title, string? directory)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            return title;
        }

        if (string.IsNullOrWhiteSpace(directory))
        {
            return "Unknown game";
        }

        var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
        return string.IsNullOrWhiteSpace(folder) ? directory : folder;
    }

    public static string CancelButton => "Cancel";

    public static string CloseButton => "Close";

    public static string NothingChangedNote => "Nothing was changed.";

    public static string RecycleBinMayTakeTime => "Moving files to the Recycle Bin can take a little while.";

    // ---------------------------------------------------------------- Import: plan and confirmation

    public static string ImportPlanningTitle => "Preparing the import…";

    public static string ImportPlanningText => "The program is working out exactly what will be added. Nothing is changed yet.";

    public static string ImportPlanFailedTitle => "The import couldn't be prepared";

    public static string ImportPlanningErrorText(ImportPlanningErrorKind kind) => kind switch
    {
        ImportPlanningErrorKind.RegistryUnavailable =>
            "The launcher's list of installed games can't be read right now, so the import can't be prepared. Search "
            + "again; if it keeps happening, make sure the Epic Games Launcher is installed and has been started at least once.",
        ImportPlanningErrorKind.RevisionUnavailable =>
            "A small file that the launcher uses to notice changes in its list of installed games can't be read. Start "
            + "the Epic Games Launcher once, close it again, then search again.",
        ImportPlanningErrorKind.DuplicateGame =>
            "Two of the selected folders hold the same game. Select only one copy of each game, then try again.",
        ImportPlanningErrorKind.ReplacedEntryNotInSnapshot =>
            "The launcher's list of installed games has changed since the search, or an old entry that would be "
            + "replaced looks unusual and is never changed by the program. Search again, then try once more.",
        _ => kind.ToString(),
    };

    public static string ImportPlanUnexpectedText =>
        "The program ran into an unexpected problem while preparing the import. Nothing was changed. Try again; if it "
        + "happens again, the technical details will help find the cause.";

    public static string ImportConfirmTitle(int count) =>
        count == 1 ? "Import 1 game?" : $"Import {FormatCount(count)} games?";

    public static string ImportConfirmText =>
        "These games will be added to the Epic Games Launcher's list of installed games, and nothing is downloaded. "
        + "The games' own files are not copied, moved or changed. In each game folder the program adds one small file "
        + "that names the game, in the game's hidden .egstore folder, unless a matching one is already there; if such "
        + "a file is there but damaged, it is moved to the Recycle Bin and written anew.";

    /// <summary>Why the plan shown is no longer valid: the list of games changed while it waited for the confirmation.</summary>
    public static Notification ImportPlanOutdated => new(
        NotificationSeverity.Info,
        "The import was cancelled",
        "The list of games changed while the import was waiting for your confirmation, so the plan shown was out of "
        + "date. Nothing was changed. Start the import again.");

    /// <summary>What happens to the launcher's old entry that a game replaces.</summary>
    public static string ImportReplacementText(string oldFolder, bool oldFolderExists) =>
        oldFolderExists
            ? $"Replaces the launcher's old entry for {oldFolder}. That folder isn't touched and stays on the disk as a "
              + "leftover; after the import it can be moved to the Recycle Bin."
            : $"Replaces the launcher's old entry for {oldFolder}, a folder that no longer exists.";

    public static string ImportRejectedHeader => "These selected games won't be imported:";

    public static string RejectionText(ImportRejectionKind kind) => kind switch
    {
        ImportRejectionKind.StatusNotImportable =>
            "This game can't be imported in its current state. Search again to see what it needs.",
        ImportRejectionKind.NoDraft =>
            "The search didn't collect enough information to add this game. Search again.",
        ImportRejectionKind.UnreadableMancpn =>
            "A small file in the game's folder that names the game changed after the search and can no longer be "
            + "read. Search again.",
        ImportRejectionKind.ManifestMissing =>
            "The game's information file (in its hidden .egstore folder) is gone or can't be read. Check the game "
            + "folder, then search again.",
        ImportRejectionKind.ManifestChanged =>
            "The game's information file changed after the search, for example because the game was updated. "
            + "Search again.",
        ImportRejectionKind.TargetEntryExists =>
            "The launcher already has an entry with this game's installation ID. Search again: the game may already "
            + "be in the launcher.",
        ImportRejectionKind.ForeignMancpn =>
            "A small file in the game's folder names a different game. The program never overwrites it. Search again "
            + "and see the game's details.",
        ImportRejectionKind.InvalidIdentifier =>
            "The game's information contains identifiers or text in a form the program can't write safely, so the "
            + "game isn't added.",
        ImportRejectionKind.ReparsePoint =>
            "The game folder, or its hidden .egstore folder, is a link to another place. For safety, games aren't "
            + "added through links: add the real folder to the list instead.",
        ImportRejectionKind.NotWritable =>
            "The program can't create files in the game's hidden .egstore folder. Check that the drive isn't "
            + "read-only and that you're allowed to change that folder.",
        ImportRejectionKind.TargetEntryUnreadable =>
            "The launcher has a damaged entry with this game's installation ID. An interrupted import may have left "
            + "it: check for unfinished imports.",
        _ => kind.ToString(),
    };

    /// <param name="backupsToKeep">How many backups of the latest imports the program keeps.</param>
    public static string ImportBackupNote(int backupsToKeep) =>
        "Before anything is written, the program saves a backup of the launcher's list of installed games, so this "
        + "import can be undone later from the import history. The program keeps "
        + (backupsToKeep == 1 ? "the backup of the latest import only." : $"the backups of the latest {FormatCount(backupsToKeep)} imports.");

    public static string ImportKeepLauncherClosedNote =>
        "Keep the Epic Games Launcher closed until the import has finished.";

    public static string ImportNoInterruptNote =>
        "The import takes a few seconds and can't be stopped once it has started: stopping it halfway would leave "
        + "the launcher's list half-changed.";

    public static string ImportConfirmButton => "Import";

    public static string NothingToImportTitle => "Nothing can be imported";

    public static string NothingToImportText =>
        "None of the selected games can be imported, so nothing will be changed. The reasons are listed below; "
        + "search again after sorting them out.";

    // ---------------------------------------------------------------- Import: progress

    public static string ImportRunningTitle => "Importing…";

    public static string ImportRunningNote =>
        "Please wait and don't close the program. The import takes a few seconds and can't be stopped halfway: "
        + "stopping it in the middle would leave the launcher's list half-changed.";

    public static string ImportStarting => "Starting the import…";

    /// <summary>The stage in plain words, without the game.</summary>
    public static string ImportPhaseText(ImportPhase phase) => phase switch
    {
        ImportPhase.Checking => "Checking that everything is ready…",
        ImportPhase.CreatingBackup => "Making a backup of the launcher's list of installed games…",
        ImportPhase.RecyclingTempFiles => "Moving temporary files of an earlier attempt to the Recycle Bin…",
        ImportPhase.WritingGame => "Adding a game…",
        ImportPhase.UndoingGame => "Something went wrong; undoing the changes made for a game…",
        ImportPhase.Finishing => "Finishing and saving the record of the import…",
        ImportPhase.RotatingBackups => "Moving old backups to the Recycle Bin…",
        _ => phase.ToString(),
    };

    /// <summary>A write step of one game, in plain words (lower case, used inside a sentence).</summary>
    public static string ImportStepText(ImportStep step) => step switch
    {
        ImportStep.RecycleUnreadableMancpn => "moving a damaged game-name file to the Recycle Bin",
        ImportStep.WriteMancpnTemp => "writing the game-name file",
        ImportStep.RenameMancpn => "saving the game-name file",
        ImportStep.WriteEgiTemp => "writing the launcher entry",
        ImportStep.RecycleReplacedEntry => "moving the old launcher entry to the Recycle Bin",
        ImportStep.RenameEgi => "saving the launcher entry",
        ImportStep.WriteRevisionTemp => "preparing the launcher's change counter",
        ImportStep.ReplaceRevision => "updating the launcher's change counter",
        ImportStep.Verify => "checking what was written",
        ImportStep.RecordResult => "saving the record of the import",
        _ => step.ToString(),
    };

    public static string ImportProgressText(ImportProgress progress)
    {
        var name = GameName(progress.Title, progress.Directory);
        var counter = $"{FormatCount(progress.GameNumber)} of {FormatCount(progress.GameCount)}";
        return progress.Phase switch
        {
            ImportPhase.WritingGame when progress.Step is { } step => $"Adding {name} ({counter}): {ImportStepText(step)}…",
            ImportPhase.WritingGame => $"Adding {name} ({counter}): last checks…",
            ImportPhase.UndoingGame => $"Something went wrong with {name} ({counter}); undoing its changes…",
            _ => ImportPhaseText(progress.Phase),
        };
    }

    /// <summary>A note for stages that move files to the Recycle Bin; null otherwise.</summary>
    public static string? ImportProgressNote(ImportProgress progress) =>
        progress.Phase is ImportPhase.RecyclingTempFiles or ImportPhase.UndoingGame or ImportPhase.RotatingBackups
        || progress.Step is ImportStep.RecycleUnreadableMancpn or ImportStep.RecycleReplacedEntry
            ? RecycleBinMayTakeTime
            : null;

    // ---------------------------------------------------------------- Import: result

    public static string ImportOutcomeTitle(ImportOutcome outcome) => outcome switch
    {
        ImportOutcome.Completed => "Import finished",
        ImportOutcome.Failed => "The import stopped because of a problem",
        ImportOutcome.Refused => "The import didn't start",
        ImportOutcome.NothingToImport => "Nothing was imported",
        _ => outcome.ToString(),
    };

    /// <param name="canUndo">The import changed something and can be undone (the undo button is offered).</param>
    /// <param name="anyImported">At least one game was added before the import stopped.</param>
    public static string ImportOutcomeText(ImportOutcome outcome, bool canUndo, bool anyImported = true) => outcome switch
    {
        ImportOutcome.Completed =>
            "Every game that could be imported was added to the launcher's list of installed games.",
        ImportOutcome.Failed when canUndo && anyImported =>
            "A game couldn't be added. The program stopped there and didn't start the games after it. Games added "
            + "before it stay in the launcher. You can undo the whole import with the button below.",
        ImportOutcome.Failed when canUndo =>
            "The import stopped because of a problem, and no game was added. Some changes made for the game that "
            + "failed couldn't be undone automatically, so the launcher's list of installed games may be partly "
            + "changed. You can undo this import with the button below.",
        ImportOutcome.Failed =>
            "The import stopped because of a problem, and no game was added. What was changed for the game that "
            + "failed was undone, so the launcher's list of installed games is as it was before. The list below says "
            + "what happened to each game.",
        ImportOutcome.Refused =>
            "A last check before writing stopped the import. The launcher's list of installed games wasn't changed. "
            + "The reason is below.",
        ImportOutcome.NothingToImport =>
            "None of the selected games could be imported after the last checks, so nothing was changed. The "
            + "reasons are listed below.",
        _ => outcome.ToString(),
    };

    public static NotificationSeverity ImportOutcomeSeverity(ImportOutcome outcome) => outcome switch
    {
        ImportOutcome.Completed => NotificationSeverity.Success,
        ImportOutcome.Failed => NotificationSeverity.Error,
        _ => NotificationSeverity.Warning,
    };

    public static string ImportRefusalText(ImportRefusalKind kind) => kind switch
    {
        ImportRefusalKind.LauncherRunning =>
            "The Epic Games Launcher is running: it was started after the program last checked. Close it with the "
            + "Close launcher button at the top, then import again.",
        ImportRefusalKind.RegistryChanged =>
            "The launcher's list of installed games changed after the search, probably because the launcher was "
            + "running. Search again, then import.",
        ImportRefusalKind.NotWritable =>
            "The program can't write to the launcher's list of installed games or to its backup folder. Check that "
            + "there is free disk space and that the folders aren't read-only, then try again.",
        ImportRefusalKind.BackupFailed =>
            "The backup of the launcher's list couldn't be made or checked, so the import didn't start. Check that "
            + "there is free disk space, then try again.",
        ImportRefusalKind.TempCleanupFailed =>
            "Temporary files left by an earlier attempt couldn't be moved to the Recycle Bin, so the import didn't "
            + "start. Try again; if it keeps happening, the technical details name the files.",
        ImportRefusalKind.OperationInProgress =>
            "Another import or undo is running right now, maybe in another window of this program. Wait until it "
            + "has finished, then try again.",
        ImportRefusalKind.IncompleteImportPending =>
            "An earlier import didn't finish. It has to be sorted out first; see the message about unfinished imports.",
        ImportRefusalKind.JournalWriteFailed =>
            "The program couldn't write its record of the import, so it didn't change the launcher's list of games. "
            + "Check that there is free disk space, then try again.",
        ImportRefusalKind.PossiblyInterruptedImport =>
            "The program found a backup whose record can't be read; an earlier import may have been interrupted "
            + "there. It has to be checked first; see the message about unfinished imports.",
        ImportRefusalKind.LockUnavailable =>
            "The program couldn't make sure that no other import or undo runs at the same time, so it didn't start. "
            + "Close other windows of this program and try again.",
        _ => kind.ToString(),
    };

    public static string GameImportStatusLabel(GameImportStatus status) => status switch
    {
        GameImportStatus.Imported => "Added to the launcher",
        GameImportStatus.Failed => "Not added: something went wrong",
        GameImportStatus.NotStarted => "Not started",
        GameImportStatus.Rejected => "Skipped",
        _ => status.ToString(),
    };

    public static string GameImportedText =>
        "The launcher will show this game as installed. The game's own files weren't changed; the program only added "
        + "the small file that names the game to its hidden .egstore folder, if a matching one wasn't there already.";

    /// <summary>A failed game: where it stopped and what became of its changes.</summary>
    public static string GameFailedText(ImportStep? step, bool fullyUndone)
    {
        var where = step is { } s
            ? $"The program stopped while {ImportStepText(s)}."
            : "A check right before writing this game failed.";
        return where + " " + (fullyUndone
            ? "Its changes were undone, so for this game the launcher's list is as it was before."
            : "Some of its changes couldn't be undone automatically, so the launcher's list may be partly changed. "
              + "This needs fixing: undo this import with the button below.");
    }

    public static string GameNotStartedText(ImportOutcome outcome) => outcome == ImportOutcome.Refused
        ? "Nothing was written for this game, because the import didn't start."
        : "Nothing was written for this game, because the import stopped before reaching it. You can import it again later.";

    public static string ImportUnexpectedTitle => "Something went wrong during the import";

    public static string ImportUnexpectedText =>
        "The program ran into an unexpected problem while importing, so it isn't known exactly what was changed. The "
        + "program now checks the state again. If the import was left unfinished, this is shown at the top of the "
        + "window, and the unfinished import will have to be recovered before anything else is imported.";

    public static string LauncherStartHint =>
        "Start the Epic Games Launcher to see the added games. If an added game shows as installed but doesn't start, "
        + "close the launcher completely, including its icon next to the clock, and start it again.";

    public static string LeftoversTitle => "Old folders left over";

    public static string LeftoversText =>
        "The launcher no longer uses these old, unfinished copies, but they are still on the disk and take up space. "
        + "The import didn't delete or change them. You can move them to the Recycle Bin with the button below, now or "
        + "later from the import history: first you see exactly which folders would be moved, and nothing happens "
        + "until you confirm.";

    public static string LeftoverText(string path, int fileCount, long totalBytes, bool isLowerBound)
    {
        var atLeast = isLowerBound ? "at least " : string.Empty;
        return $"{path}: {atLeast}{Count(fileCount, "file", "files")}, {atLeast}{FormatSize(totalBytes)}";
    }

    public static string UndoThisImportButton => "Undo this import";

    public static string UndoThisImportText =>
        "If you change your mind, this import can be undone: the games will show as not installed in the launcher "
        + "again. The games' own files stay on the disk unchanged; the small file that the import added to each "
        + "game's hidden .egstore folder is moved to the Recycle Bin.";

    // ---------------------------------------------------------------- Rollback (undo of an import)

    public static string RollbackCheckingTitle => "Checking what can be undone…";

    public static string RollbackCheckingText =>
        "The program compares its backup with the launcher's current list. Nothing is changed yet.";

    public static string RollbackRefusedTitle => "This import can't be undone right now";

    public static string RollbackRefusalText(RollbackRefusalKind kind) => kind switch
    {
        RollbackRefusalKind.InvalidBackupId =>
            "This entry of the import history isn't a backup made by this program, so nothing can be undone with it.",
        RollbackRefusalKind.BackupNotFound =>
            "The backup of this import no longer exists (old backups are moved to the Recycle Bin after a while), so "
            + "it can't be undone.",
        RollbackRefusalKind.JournalInvalid =>
            "The program's record of this import can't be read, so it can't tell what to undo.",
        RollbackRefusalKind.BackupCorrupt =>
            "The backup of this import is damaged: the saved copy doesn't match what was recorded. To be safe, "
            + "nothing is changed.",
        RollbackRefusalKind.RegistryMismatch =>
            "This import was made for another installation of the launcher (another list of installed games), so it "
            + "can't be undone here.",
        RollbackRefusalKind.RegistryUnavailable =>
            "The launcher's list of installed games can't be read right now. Make sure the Epic Games Launcher is "
            + "installed, then try again.",
        RollbackRefusalKind.LauncherRunning =>
            "The Epic Games Launcher is running. While it is open it can change its list at any moment, so the "
            + "program doesn't change it. Close the launcher with the Close launcher button at the top, then try again.",
        RollbackRefusalKind.OperationInProgress =>
            "Another import or undo is running right now, maybe in another window of this program. Wait until it "
            + "has finished, then try again.",
        RollbackRefusalKind.SnapshotFailed =>
            "The program couldn't save a copy of the current state before changing it. Check that there is free disk "
            + "space, then try again.",
        RollbackRefusalKind.RegistryChanged =>
            "The launcher's list of installed games changed while the undo was being prepared. Make sure the "
            + "launcher is closed, then try again.",
        RollbackRefusalKind.NotIncomplete =>
            "This import finished normally, so it isn't treated as an unfinished one.",
        RollbackRefusalKind.LockUnavailable =>
            "The program couldn't make sure that no other import or undo runs at the same time. Close other windows "
            + "of this program and try again.",
        RollbackRefusalKind.RevisionRepairImpossible =>
            "A small file that the launcher uses to notice changes is damaged in a way the program can't repair. The "
            + "technical details describe the problem.",
        _ => kind.ToString(),
    };

    public static string RollbackConfirmTitle(string timeText) => $"Undo the import of {timeText}?";

    public static string RollbackConfirmText =>
        "The games of this import will show as not installed in the Epic Games Launcher again. The games' own files "
        + "stay on the disk unchanged, so you can import them again at any time; the small file that the import "
        + "added to each game's hidden .egstore folder is moved to the Recycle Bin. Old launcher entries that this "
        + "import replaced are put back when that is safe. Before changing anything, the program saves another copy "
        + "of the launcher's current list.";

    public static string RollbackKeepLauncherClosedNote =>
        "Keep the Epic Games Launcher closed until the undo has finished. It takes a few seconds and can't be "
        + "stopped once it has started.";

    public static string RollbackRevisionRepairNote =>
        "A small file that the launcher uses to notice changes is damaged; it will be repaired as well.";

    public static string RollbackConfirmButton => "Undo import";

    public static string NothingToUndoTitle => "Nothing left to undo";

    public static string NothingToUndoText =>
        "Everything this import changed has already been undone or was changed since, so nothing will be changed. "
        + "The list below shows what was found.";

    public static string RollbackActionText(RollbackActionKind kind) => kind switch
    {
        RollbackActionKind.RecycleEntry => "Remove the game from the launcher's list (its entry goes to the Recycle Bin)",
        RollbackActionKind.RecycleMancpn => "Move the small game-name file this import created to the Recycle Bin",
        RollbackActionKind.RestoreReplacedEntry => "Put back the launcher's old entry that this import replaced",
        RollbackActionKind.RecycleTempFile => "Move a temporary file left by the import to the Recycle Bin",
        RollbackActionKind.SkipGame => "Leave this game as it is",
        _ => kind.ToString(),
    };

    public static string RollbackActionStatusText(RollbackActionStatus status) => status switch
    {
        RollbackActionStatus.Planned => "Will be done",
        RollbackActionStatus.Done => "Completed",
        RollbackActionStatus.Skipped => "Not done (not needed or not safe; see the details)",
        RollbackActionStatus.Failed => "Couldn't be done",
        _ => status.ToString(),
    };

    /// <summary>
    /// The status line of one action of an undo or recovery. Leaving a game as it is (for example a game that was added
    /// completely and stays in the launcher) is not a problem, so it gets its own calm text instead of "not done".
    /// </summary>
    public static string RollbackActionStatusText(RollbackActionKind kind, RollbackActionStatus status) =>
        kind == RollbackActionKind.SkipGame && status == RollbackActionStatus.Skipped
            ? GameLeftAsItIsStatus
            : RollbackActionStatusText(status);

    public static string GameLeftAsItIsStatus => "Nothing is changed for this game; the technical details say why.";

    /// <summary>One line for a game of an undo: what happens or happened to it as a whole.</summary>
    public static string RollbackGameSummary(IReadOnlyCollection<RollbackActionStatus> statuses, bool isPlan)
    {
        if (statuses.Any(s => s == RollbackActionStatus.Failed))
        {
            return "Only partly undone";
        }

        if (statuses.Any(s => s == RollbackActionStatus.Planned))
        {
            return "Will be undone";
        }

        if (statuses.Any(s => s == RollbackActionStatus.Done))
        {
            return "Undone";
        }

        return isPlan ? "Nothing to do for this game" : "Left as it is";
    }

    public static string RollbackRunningTitle => "Undoing the import…";

    public static string RollbackRunningNote =>
        "Please wait and don't close the program. The undo takes a few seconds and can't be stopped halfway.";

    public static string RollbackStarting => "Starting the undo…";

    public static string RollbackPhaseText(RollbackPhase phase) => phase switch
    {
        RollbackPhase.Checking => "Checking the backup and the launcher's list…",
        RollbackPhase.CopyingRegistry => "Saving a copy of the launcher's current list…",
        RollbackPhase.UndoingGame => "Undoing a game…",
        RollbackPhase.UpdatingRevision => "Updating the launcher's change counter…",
        RollbackPhase.Finishing => "Saving the record of the undo…",
        _ => phase.ToString(),
    };

    public static string RollbackProgressText(RollbackProgress progress)
    {
        if (progress.Phase != RollbackPhase.UndoingGame)
        {
            return RollbackPhaseText(progress.Phase);
        }

        var text = $"Undoing {GameName(progress.Title, progress.Directory)} "
                   + $"({FormatCount(progress.GameNumber)} of {FormatCount(progress.GameCount)})";
        return progress.Action is { } action
            ? text + ": " + LowerFirst(RollbackActionText(action)) + "…"
            : text + "…";
    }

    /// <summary>A note for actions that move files to the Recycle Bin; null otherwise.</summary>
    public static string? RollbackProgressNote(RollbackProgress progress) =>
        progress.Action is RollbackActionKind.RecycleEntry or RollbackActionKind.RecycleMancpn or RollbackActionKind.RecycleTempFile
            ? RecycleBinMayTakeTime
            : null;

    public static string RollbackOutcomeTitle(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed => "The import was undone",
        RollbackOutcome.Failed => "The import was only partly undone",
        RollbackOutcome.Refused => "Nothing was undone",
        RollbackOutcome.DryRun => "Nothing was changed yet",
        _ => outcome.ToString(),
    };

    public static string RollbackOutcomeText(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed =>
            "The games of this import are no longer in the launcher's list of installed games. The games' own files "
            + "are still on the disk, unchanged. Start the launcher to see the change.",
        RollbackOutcome.Failed =>
            "Some changes couldn't be undone; see the list below. Sort out the problem (for example, close a program "
            + "that uses the file), then undo the import again: only what is still left will be done.",
        RollbackOutcome.Refused =>
            "A last check stopped the undo. The launcher's list of installed games wasn't changed. The reason is below.",
        RollbackOutcome.DryRun =>
            "The undo was only checked; nothing was changed.",
        _ => outcome.ToString(),
    };

    public static NotificationSeverity RollbackOutcomeSeverity(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed => NotificationSeverity.Success,
        RollbackOutcome.Failed => NotificationSeverity.Error,
        RollbackOutcome.Refused => NotificationSeverity.Warning,
        _ => NotificationSeverity.Info,
    };

    public static string RollbackUnexpectedTitle => "Something went wrong during the undo";

    public static string RollbackUnexpectedText =>
        "The program ran into an unexpected problem during the undo, so it isn't known exactly what was changed. The "
        + "program now checks the state again and updates the game list and the import history. If the import can "
        + "still be undone, the import history shows it.";

    public static string RollbackCheckUnexpectedText =>
        "The program ran into an unexpected problem while checking what can be undone. Nothing was changed. Try "
        + "again; if it happens again, the technical details will help find the cause.";

    // ---------------------------------------------------------------- Import history

    public static string HistoryTitle => "Import history";

    public static string HistoryEmptyText => "No imports yet.";

    public static string HistoryItemTitle(string timeText) => $"Import of {timeText}";

    public static string JournalOutcomeText(JournalOutcome outcome) => outcome switch
    {
        JournalOutcome.BackingUp => "Didn't finish (stopped while making the backup)",
        JournalOutcome.BackupFailed => "Didn't start: the backup failed, the launcher's list wasn't changed",
        JournalOutcome.Applying => "Didn't finish (stopped while adding games)",
        JournalOutcome.Completed => "Finished",
        JournalOutcome.Failed => "Stopped because of a problem",
        _ => outcome.ToString(),
    };

    public static string JournalGameStatusText(JournalGameStatus status) => status switch
    {
        JournalGameStatus.Planned => "Not started",
        JournalGameStatus.Imported => "Added to the launcher",
        JournalGameStatus.Failed => "Not added (something went wrong)",
        JournalGameStatus.NotStarted => "Not started",
        JournalGameStatus.Applying => "Was being added when the import stopped",
        _ => status.ToString(),
    };

    public static string HistoryUndoneText(string timeText) => $"Undone on {timeText}";

    public static string HistoryUnreadableTitle => "Unreadable record";

    public static string HistoryUnreadableText =>
        "The program's record of this import can't be read, so it isn't known what it changed and it can't be "
        + "undone from here.";

    public static string HistoryInterruptedText =>
        "This import didn't finish. See the message about unfinished imports for what to do.";

    public static string HistoryGamesSummary(int added, int total, int undone, int failedNeedsUndo = 0)
    {
        if (added == 0)
        {
            return failedNeedsUndo > 0
                ? "No games added; partial changes still need to be undone."
                : "No games added.";
        }

        return $"{FormatCount(added)} of {Count(total, "game", "games")} added"
               + (undone > 0 ? $", {FormatCount(undone)} undone since" : string.Empty)
               + (failedNeedsUndo > 0 ? "; partial changes still need to be undone." : ".");
    }

    public static string? HistoryLeftoversText(int total, int cleanedUp) =>
        total == 0
            ? null
            : $"{Count(total, "old folder", "old folders")} left over"
              + (cleanedUp == 0 ? ", still on the disk."
                  : cleanedUp == total ? ", all moved to the Recycle Bin."
                  : $", {FormatCount(cleanedUp)} moved to the Recycle Bin.");

    public static string UndoButton => "Undo";

    public static string UndoLastImportButton => "Undo last import";

    public static string LatestUndoableText(string timeText, int gameCount, int partialChangeCount = 0) =>
        gameCount > 0
            ? partialChangeCount > 0
                ? $"Last import that can be undone: {timeText} ({Count(gameCount, "game", "games")}, plus partial changes)."
                : $"Last import that can be undone: {timeText} ({Count(gameCount, "game", "games")})."
            : $"Last import that can be undone: {timeText} (partial changes left).";

    public static Notification HistoryLoadFailed(Exception exception) => new(
        NotificationSeverity.Warning,
        "Couldn't load the import history",
        "The program couldn't read its records of earlier imports, so they aren't shown and undoing them from the "
        + "list is unavailable for now. Try loading the history again.",
        exception.ToString());

    // ---------------------------------------------------------------- Technical details (labels; values come from the core)

    public static string DetailFailedStep => "Failed step";

    public static string DetailCreated => "Created";

    public static string DetailRecycled => "Moved to the Recycle Bin";

    public static string DetailNotUndone => "Not undone";

    public static string DetailNote => "Note";

    public static string DetailRunningProcess => "Running";

    public static string DetailError => "Error";

    public static string DetailBackup => "Backup";

    public static string DetailBackupFolder => "Backup folder";

    public static string DetailRecycledTempFile => "Temporary file moved to the Recycle Bin";

    public static string DetailUnreadableEntry => "Unreadable entry (left untouched)";

    public static string DetailUnfinishedImport => "Unfinished import";

    public static string DetailBackupWithoutRecord => "Backup without a readable record";

    public static string DetailPreUndoCopy => "Copy made before the undo";

    public static string DetailProcess(EpicProcessInfo process) => ProcessText(process);

    public static string DetailUnexpectedTrialOutcome(RollbackOutcome outcome) =>
        TechnicalLine("Unexpected outcome of the trial run", outcome.ToString());

    /// <summary>One action of an undo as a technical line: kind, status, file and the core's reason.</summary>
    public static string DetailRollbackAction(RollbackAction action) =>
        TechnicalLine($"{action.Kind} {action.Status}", action.Reason is null ? action.Path : $"{action.Path} - {action.Reason}");

    /// <summary>One game of a backup's record as a technical line.</summary>
    public static string DetailHistoryGame(BackupGameInfo game) =>
        TechnicalLine(game.IsUndone ? $"{game.Status}, undone" : game.Status.ToString(), $"{game.InstallationId} {game.Directory}");

    /// <summary>Joins sentences of a message with a space.</summary>
    public static string Sentences(params string[] sentences) =>
        string.Join(" ", sentences.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static string LowerFirst(string text) =>
        text.Length == 0 ? text : char.ToLower(text[0], Culture) + text[1..];
}
