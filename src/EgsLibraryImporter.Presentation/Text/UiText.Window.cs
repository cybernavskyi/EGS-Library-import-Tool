using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>
/// Texts that only the window itself shows: section titles, labels, button captions, tooltips (what a button does),
/// the start-up and test-mode messages and the message shown when the window can't be closed yet.
/// </summary>
public static partial class UiText
{
    // ---------------------------------------------------------------- Window and start-up

    public static string AppTitle => "EGS Library Importer";

    public static string VersionText(string version) => $"Version {version}";

    /// <summary>The status line while nothing runs.</summary>
    public static string StatusReady => "Ready";

    /// <summary>Accessible name of the busy indicator in the status line.</summary>
    public static string BusyIndicatorName => "The program is working";

    public static string SectionsName => "Sections";

    public static string GamesSectionTitle => "Games";

    /// <summary>Lead-in of the test-mode line (followed by <see cref="TestModeText"/>).</summary>
    public static string TestModeTitle => "Test mode:";

    public static string TestModeText(string epicDataFolder, string dataFolder) =>
        "Only test data is read and changed, not your real list of installed games. The real Epic Games Launcher is "
        + "neither checked nor closed: in this mode it always counts as closed. "
        + $"Epic data folder: {epicDataFolder}. Program data folder (settings and backups): {dataFolder}.";

    public static string StartupErrorTitle => "The program can't start with these settings";

    /// <summary>The start-up settings were not understood; nothing was read or changed.</summary>
    public static string StartupErrorText(string problem) =>
        problem + " Nothing was read or changed. Close the program and start it again without these settings, or "
        + "correct them.";

    public static string StartupFailedTitle => "The program couldn't start";

    public static string StartupFailedText =>
        "The program ran into an unexpected problem while starting. Nothing was changed. Close it and start it again; "
        + "if it happens again, the technical details will help find the cause.";

    public static string ArgumentUnknown(string argument) =>
        $"\"{argument}\" isn't a setting the program knows. It only understands --epic-data <folder> and "
        + "--data-dir <folder>, given together, and --theme light or --theme dark.";

    public static string ArgumentMissingValue(string option) => $"{option} must be followed by a folder.";

    public static string ArgumentMissingTheme => "--theme must be followed by light or dark.";

    public static string ArgumentThemeInvalid(string value) =>
        $"\"{value}\" given for --theme isn't a theme the program knows. Use --theme light or --theme dark, or leave "
        + "it out to follow the Windows setting.";

    public static string ArgumentRepeated(string option) => $"{option} is given more than once.";

    public static string ArgumentNotFullPath(string option, string value) =>
        $"\"{value}\" given for {option} isn't a full folder path. It must start with a drive letter, for example "
        + "D:\\Test.";

    public static string ArgumentFolderMissing(string option, string value) =>
        $"The folder {value} given for {option} doesn't exist.";

    public static string ArgumentOverlapsRealDataFolder(string value, string realFolder) =>
        $"The folder {value} given for --data-dir is, contains or lies inside the program's real data folder "
        + $"{realFolder}, where your settings and backups are kept. Choose a separate test folder.";

    public static string ArgumentOverlapsRealEpicData(string value, string realFolder) =>
        $"The folder {value} given for --epic-data is, contains or lies inside the real Epic Games Launcher data "
        + $"folder {realFolder}. Choose a separate test folder.";

    public static string ArgumentsNotTogether =>
        "--epic-data and --data-dir must be given together, so that test data never mixes with your real data and "
        + "backups.";

    // ---------------------------------------------------------------- Closing the window

    public static string CloseBlockedTitle => "The window can't be closed right now";

    public static string CloseBlockedText =>
        "An operation that changes the launcher's list or moves files is running. Stopping it halfway could leave "
        + "things half-changed. It usually takes a few seconds; you can close the window once it has finished.";

    // ---------------------------------------------------------------- Banners

    public static string CloseLauncherTip =>
        "Asks for your confirmation first. Then the Epic Games Launcher is closed, so that games can be imported.";

    public static string CheckLauncherAgainTip =>
        "Checks again whether the Epic Games Launcher is running. Nothing is changed.";

    public static string ConfirmCloseLauncherTip =>
        "Closes the Epic Games Launcher now. Downloads and updates in progress stop; you can resume them later.";

    public static string KeepLauncherOpenTip => "Leaves the Epic Games Launcher running. Nothing is closed.";

    public static string RecoverTip =>
        "Shows what the recovery would do. Nothing is changed until you confirm.";

    public static string DismissBackupTip =>
        "Checks the backup folder and shows what would happen. Nothing is moved until you confirm.";

    public static string InterruptedCheckFailedTitle => "Unfinished imports weren't checked";

    public static string InterruptedCheckFailedText =>
        "The program couldn't look at its backups, so importing stays unavailable until this check works.";

    public static string CheckInterruptedAgainButton => "Check for unfinished imports again";

    public static string CheckInterruptedAgainTip => "Looks at the program's backups again. Nothing is changed.";

    public static string ClearMessagesButton => "Clear all messages";

    public static string ClearMessagesTip => "Removes all messages from this list. Nothing else is changed.";

    public static string TechnicalDetailsHeader => "Technical details";

    // In an operation panel the details of one game, folder or step come before those of the whole operation: each
    // header says what its details belong to, so that the two never look like the same block twice.

    public static string GameTechnicalDetailsHeader => "Technical details of this game";

    public static string FolderTechnicalDetailsHeader => "Technical details of this folder";

    public static string StepTechnicalDetailsHeader => "Technical details of this step";

    public static string OperationTechnicalDetailsHeader => "Technical details of the whole operation";

    public static string TechnicalDetailsTip =>
        "Shows technical details (paths, identifiers, error texts) that help find the cause of a problem.";

    public static string OperationWaitingTitle => "Waiting for your decision";

    public static string OperationWaitingText =>
        "Read the operation panel, then confirm or cancel. Nothing is changed until you confirm.";

    public static string OperationRunningTitle => "Please wait";

    public static string OperationRunningText =>
        "An operation is running; the operation panel shows its progress. Most other actions are unavailable until "
        + "it has finished.";

    // ---------------------------------------------------------------- Folders

    public static string AddFolderButton => "Add folder…";

    public static string AddFolderTip =>
        "Opens a window to choose a folder to search. Nothing on your disk is changed.";

    public static string FolderPathPlaceholder => "Or type or paste a folder path, for example D:\\Epic Games";

    public static string FolderPathName => "Folder path to add";

    public static string AddTypedFolderButton => "Add";

    public static string AddTypedFolderTip =>
        "Adds the folder typed in the box to the list. Nothing on your disk is changed.";

    public static string RemoveFolderButton => "Remove";

    public static string RemoveFolderTip => "Removes this folder from the list. Nothing is deleted from your disk.";

    public static string AddSuggestionButton => "Add";

    public static string AddSuggestionTip => "Adds this folder to the list of folders to search.";

    public static string AddAllSuggestionsTip => "Adds all suggested folders to the list of folders to search.";

    public static string NoFoldersText => "No folders added yet.";

    /// <summary>The folder list in one line: how many folders and which.</summary>
    public static string FoldersSummary(IReadOnlyCollection<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        return folders.Count == 0
            ? NoFoldersText
            : Count(folders.Count, "folder", "folders") + ": " + string.Join(", ", folders);
    }

    public static string FoldersExpanderTip =>
        "Shows the list of folders to search, to add or remove folders. Nothing on your disk is changed.";

    // ---------------------------------------------------------------- Search and games

    public static string ScanTip =>
        "Looks for Epic games in the folders of the list. It only reads; nothing is changed.";

    public static string CancelScanTip => "Stops the search. A stopped search shows no results.";

    public static string ScanProgressName => "Search progress";

    /// <summary>Header of the collapsed messages about the last search.</summary>
    public static string SearchMessagesHeader(int count) => $"Messages from the search ({FormatCount(count)})";

    public static string SearchMessagesTip => "Shows what the search noticed: folders it couldn't open, notes and problems.";

    public static string FoundGamesTitle => "Found games";

    public static string NoGamesListedText => "Games found by the search are listed here.";

    public static string SelectGameTip =>
        "Tick to include this game in the import. Nothing happens until you confirm the import.";

    public static string CannotSelectGameTip =>
        "This game can't be imported in its current state. Select its row to see why and what you can do.";

    public static string SelectGameName(string title) => $"Import {title}";

    public static string NoGameSelectedText => "Select a game in the list to see its details.";

    public static string StatusMeaningLabel => "What this means";

    public static string WhatYouCanDoLabel => "What you can do";

    public static string VersionLabel => "Version";

    public static string SizeLabel => "Size";

    public static string FilesLabel => "Files";

    public static string OtherEntriesLabel => "The launcher's other entries for this game";

    public static string AddOnsLabel => "Add-ons";

    public static string WarningsLabel => "Notes from the search";

    public static string TitleFromFolderNote =>
        "The launcher's game list doesn't name this game, so the folder name is shown.";

    public static string CheckFilesTip =>
        "Reads every file of the game and compares it with the game's information file. It only reads; you can stop "
        + "it at any time.";

    public static string CheckFilesUnavailableText =>
        "The game's information file couldn't be read, so its files can't be checked.";

    /// <summary>Accessible name of a game's status label.</summary>
    public static string StatusBadgeName(GameStatus status) => $"Status: {StatusLabel(status)}";

    /// <summary>Accessible name of a game's status label, taking the game-name file state into account.</summary>
    public static string StatusBadgeName(GameStatus status, MancpnState mancpnState) => $"Status: {StatusLabel(status, mancpnState)}";

    // ---------------------------------------------------------------- Import and undo on the main screen

    public static string ImportSelectedButton => "Import selected games…";

    public static string ImportSelectedTip =>
        "Shows exactly what will be added and asks for your confirmation. Nothing is changed until you confirm.";

    public static string UndoImportTip =>
        "Shows what undoing this import would change and asks for your confirmation. Nothing is changed until you "
        + "confirm.";

    public static string CleanUpLeftoversTip =>
        "Shows which old folders would be moved to the Recycle Bin and asks for your confirmation. Nothing is moved "
        + "until you confirm.";

    // ---------------------------------------------------------------- Import history

    public static string RefreshHistoryButton => "Refresh";

    public static string RefreshHistoryTip => "Reads the import history again. Nothing is changed.";

    public static string HistoryLoadFailedText => "The import history couldn't be loaded. Click Refresh to try again.";

    public static string HistoryNothingToUndoText => "Nothing of this import is left to undo.";

    // ---------------------------------------------------------------- Operation panel

    public static string OperationPanelName => "Operation panel";

    public static string PlannedGamesLabel => "Games that will be added";

    public static string ConfirmNotesLabel => "Before you confirm";

    public static string WhatWillBeDoneLabel => "What will be done";

    public static string WhatHappenedLabel => "What happened";

    public static string FoldersLabel => "Folders";

    public static string ProblemFilesLabel => "Files that differ";

    public static string CannotStopNote => "This can't be stopped once it has started.";

    public static string ProgressName => "Progress";

    public static string CurrentFileLabel => "Now reading";

    public static string ConfirmImportTip => "Starts the import. It takes a few seconds and can't be stopped halfway.";

    public static string ConfirmUndoTip => "Starts the undo. It takes a few seconds and can't be stopped halfway.";

    public static string ConfirmRecoveryTip =>
        "Starts the recovery. It takes a few seconds and can't be stopped halfway.";

    public static string ConfirmDismissTip => "Moves the backup folder to the Recycle Bin.";

    public static string ConfirmCleanupTip =>
        "Moves the folders marked as movable to the Recycle Bin. It can't be stopped halfway.";

    public static string CancelOperationTip => "Closes this panel without changing anything.";

    public static string ClosePanelTip => "Closes this panel.";

    public static string CheckAgainTip => "Checks again whether this can be done now. Nothing is changed.";

    public static string StopFileCheckTip => "Stops the check. It only reads, so nothing has to be undone.";
}
