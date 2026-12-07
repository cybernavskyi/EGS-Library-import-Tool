using System.Globalization;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Scanning;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>
/// Every text the window shows to the user, in one place (ready for translation). Texts of the core (reasons,
/// warnings, errors) are never used as the main text; they only go into the technical details.
/// </summary>
public static partial class UiText
{
    private static CultureInfo Culture => CultureInfo.CurrentCulture;

    // ---------------------------------------------------------------- General

    public static string UnexpectedErrorTitle => "Something went wrong";

    public static string UnexpectedErrorMessage =>
        "The program ran into an unexpected problem and stopped this step. You can try again. "
        + "If it happens again, the technical details will help find the cause.";

    public static Notification UnexpectedError(Exception exception) =>
        new(NotificationSeverity.Error, UnexpectedErrorTitle, UnexpectedErrorMessage, exception.ToString());

    public static string ActivityStarting => "Getting ready…";

    public static string ActivityLoadingSettings => "Loading your folder list…";

    public static string ActivityCheckingLauncher => "Checking the Epic Games Launcher…";

    public static string ActivityCheckingInterrupted => "Checking for unfinished imports…";

    public static string ActivityScanning => "Searching for games…";

    public static string ActivityClosingLauncher => "Closing the Epic Games Launcher…";

    // ---------------------------------------------------------------- Formatting

    /// <summary>Size in binary units (1 KB = 1024 bytes, as Windows Explorer shows it).</summary>
    public static string FormatSize(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        if (bytes < 1024)
        {
            return string.Format(Culture, "{0:N0} bytes", bytes);
        }

        string[] units = ["KB", "MB", "GB", "TB", "PB"];
        double value = bytes;
        var unit = -1;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return string.Format(Culture, value >= 100 ? "{0:N0} {1}" : "{0:N1} {1}", value, units[unit]);
    }

    public static string FormatCount(int count) => count.ToString("N0", Culture);

    public static string FormatTime(DateTime localTime) => localTime.ToString("g", Culture);

    public static string UnknownTime => "an unknown time";

    private static string Count(int count, string one, string many) =>
        FormatCount(count) + " " + (count == 1 ? one : many);

    private static string Lines(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines);

    public static string TechnicalLine(string label, string value) => label + ": " + value;

    // ---------------------------------------------------------------- Launcher

    public static string LauncherBannerTitle(LauncherState state) => state switch
    {
        LauncherState.NotRunning => "The Epic Games Launcher is closed",
        LauncherState.Running or LauncherState.ConfirmingClose => "The Epic Games Launcher is running",
        LauncherState.CheckFailed => "Can't check the Epic Games Launcher",
        LauncherState.Closing => "Closing the Epic Games Launcher…",
        _ => "Checking the Epic Games Launcher…",
    };

    public static string LauncherBannerText(LauncherState state) => state switch
    {
        LauncherState.NotRunning => LauncherClosedText,
        LauncherState.Running or LauncherState.ConfirmingClose =>
            "While the launcher is open, it can change its list of installed games at any moment, so the program "
            + "can't safely add games to it. To import games, close the launcher: use the Close launcher button here, "
            + "or close it yourself, including its icon next to the clock.",
        LauncherState.CheckFailed =>
            "The program couldn't find out whether the launcher is running. To be safe, importing is unavailable "
            + "until this check works. Try checking again in a moment.",
        LauncherState.Closing => "Please wait. This usually takes a few seconds.",
        _ => "The program is checking whether the Epic Games Launcher is running.",
    };

    public static NotificationSeverity LauncherBannerSeverity(LauncherState state) => state switch
    {
        LauncherState.NotRunning => NotificationSeverity.Success,
        LauncherState.Running or LauncherState.ConfirmingClose => NotificationSeverity.Warning,
        LauncherState.CheckFailed => NotificationSeverity.Error,
        _ => NotificationSeverity.Info,
    };

    /// <summary>The launcher is closed; it says nothing about other reasons that may still block an import.</summary>
    public static string LauncherClosedText =>
        "The launcher no longer stands in the way of an import. After importing, start it again to see the imported games.";

    public static string LauncherRunningProcesses(IEnumerable<string> names) =>
        "Running now: " + JoinNames(names);

    public static string CloseLauncherButton => "Close launcher";

    public static string CheckLauncherAgainButton => "Check again";

    public static string LauncherConfirmTitle => "Close the Epic Games Launcher?";

    public static string LauncherConfirmText =>
        "Any downloads and game updates in progress will stop; you can resume them in the launcher later. "
        + "If a game started from the launcher is running, the launcher won't be closed: close the game first.";

    public static string LauncherConfirmButton => "Close the launcher";

    public static string LauncherCancelButton => "Keep it open";

    public static Notification LauncherCloseOutcome(LauncherCloseResult result)
    {
        var details = LauncherCloseDetails(result);
        return result.Status switch
        {
            LauncherCloseStatus.Closed => new Notification(
                NotificationSeverity.Success,
                "The Epic Games Launcher is closed",
                LauncherClosedText,
                details),
            LauncherCloseStatus.OtherProcessesRunning => new Notification(
                NotificationSeverity.Warning,
                "The launcher was not closed",
                "Another program started from the launcher is running, probably a game: "
                + JoinNames((result.OtherProcesses.Count > 0 ? result.OtherProcesses : result.Remaining).Select(p => p.Name))
                + ". Nothing was closed. Close that program, then try again.",
                details),
            LauncherCloseStatus.Timeout => new Notification(
                NotificationSeverity.Warning,
                "The launcher didn't close in time",
                "These launcher programs are still running: " + JoinNames(result.Remaining.Select(p => p.Name))
                + ". Wait a moment and check again. If they stay, close the launcher yourself using its icon next to the clock.",
                details),
            LauncherCloseStatus.AccessDenied => new Notification(
                NotificationSeverity.Error,
                "Windows didn't allow closing the launcher",
                "The launcher may be running with administrator rights. Close it yourself using its icon next to the "
                + "clock, then check again.",
                details),
            _ => LauncherCloseFailed(details),
        };
    }

    public static Notification LauncherCloseFailed(string? details) => new(
        NotificationSeverity.Error,
        "The launcher couldn't be closed",
        "Something went wrong while closing the launcher. Close it yourself using its icon next to the clock, then "
        + "check again. The technical details describe what happened.",
        details);

    private static string? LauncherCloseDetails(LauncherCloseResult result)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            lines.Add(TechnicalLine("Error", result.Error));
        }

        foreach (var process in result.OtherProcesses)
        {
            lines.Add(TechnicalLine("Other program", ProcessText(process)));
        }

        foreach (var process in result.Remaining)
        {
            lines.Add(TechnicalLine("Still running", ProcessText(process)));
        }

        return lines.Count == 0 ? null : Lines(lines);
    }

    private static string ProcessText(EpicProcessInfo process) =>
        string.Format(Culture, "{0} (process {1})", process.Name, process.ProcessId);

    private static string JoinNames(IEnumerable<string> names)
    {
        var distinct = names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return distinct.Count == 0 ? "unknown programs" : string.Join(", ", distinct);
    }

    // ---------------------------------------------------------------- Folders

    public static string FoldersTitle => "Folders to search";

    public static string FoldersText =>
        "Add the folders where your Epic games are stored. Each folder is searched together with its subfolders. "
        + "Nothing in these folders is changed by searching.";

    public static string FolderAddMessage(FolderAddOutcome outcome, string? path, string? coveringFolder, IReadOnlyList<string> removed) => outcome switch
    {
        FolderAddOutcome.Empty => "Enter or choose a folder first.",
        FolderAddOutcome.NotFullPath =>
            "Enter the full path of the folder, starting with the drive letter, for example D:\\Epic Games.",
        FolderAddOutcome.InvalidPath => "This doesn't look like a folder path. Check it for typing mistakes.",
        FolderAddOutcome.NotFound => $"The folder {path} doesn't exist. Check the path, or connect the drive it is on.",
        FolderAddOutcome.NotAFolder => $"{path} is a file, not a folder. Choose the folder that contains your games.",
        FolderAddOutcome.AlreadyAdded => $"{path} is already in the list.",
        FolderAddOutcome.CoveredByExisting =>
            $"{path} doesn't need to be added: it is inside {coveringFolder}, which is already in the list and is "
            + "searched together with its subfolders.",
        FolderAddOutcome.AddedReplacingNested =>
            $"Added {path}. It contains {Count(removed.Count, "folder", "folders")} that "
            + (removed.Count == 1 ? "was" : "were") + " already in the list, so "
            + (removed.Count == 1 ? "it was" : "they were") + " removed from the list: " + string.Join(", ", removed)
            + ". " + (removed.Count == 1 ? "It is" : "They are") + " still searched as part of the new folder.",
        FolderAddOutcome.CheckFailed => $"The program couldn't check {path}. Try again.",
        _ => $"Added {path}.",
    };

    public static string FolderRemoved(string path) => $"Removed {path} from the list. Nothing was deleted from your disk.";

    public static Notification SettingsLoadProblem(string? error) => new(
        NotificationSeverity.Warning,
        "Your folder list couldn't be loaded",
        "The saved list of folders is damaged or can't be read, so the program starts with an empty list. "
        + "The saved file is left as it is until the list changes; then it is replaced.",
        error);

    public static Notification SettingsSaveFailed(string? error) => new(
        NotificationSeverity.Warning,
        "Your folder list couldn't be saved",
        "The folders work for now, but the program may not remember them next time. Check that there is free disk "
        + "space, then change the list again to retry.",
        error);

    public static string SuggestionsTitle => "Suggested folders";

    public static string SuggestionsText =>
        "These folders hold games that the Epic Games Launcher already knows about; other games are often stored "
        + "next to them. Add the ones you want to search.";

    public static string AddAllSuggestionsButton => "Add all";

    // ---------------------------------------------------------------- Scan

    public static string ScanButton => "Search for games";

    public static string CancelScanButton => "Stop";

    public static string ScanStateTitle(ScanState state, bool hasFolders) => state switch
    {
        ScanState.Running => "Searching for games…",
        ScanState.Completed => "Search finished",
        ScanState.Cancelled => "Search stopped",
        ScanState.Failed => "The search failed",
        _ => hasFolders ? "Ready to search" : "Add a folder to search",
    };

    public static string ScanStateText(ScanState state, bool hasFolders) => state switch
    {
        ScanState.Running => "The program is looking through the folders. Nothing on your disk is changed.",
        ScanState.Completed => "Here is what was found.",
        ScanState.Cancelled =>
            "The search was stopped before it finished, so no results are shown. Start it again when you're ready.",
        ScanState.Failed =>
            "Something went wrong while searching. Nothing was changed. Try again; if it keeps happening, "
            + "the technical details will help find the cause.",
        _ => hasFolders
            ? "Click Search for games to look for games in the folders above."
            : "Add the folder where your Epic games are stored (for example D:\\Epic Games). The program will look "
              + "for games in it and in its subfolders.",
    };

    public static string ScanStarting => "Starting the search…";

    public static string ScanProgressText(ScanProgress progress) => progress.Phase switch
    {
        ScanPhase.Analyzing =>
            $"Checking games… {FormatCount(progress.GamesAnalyzed)} of {FormatCount(progress.GamesFound)} done.",
        _ => $"Looking through folders… {Count(progress.DirectoriesVisited, "folder", "folders")} checked, "
             + $"{Count(progress.GamesFound, "game", "games")} found.",
    };

    public static string ScanSummary(int total, int importable, int registered, int needAttention) =>
        total == 0
            ? "No games were found."
            : $"Found {Count(total, "game", "games")}: {FormatCount(importable)} can be imported, "
              + $"{FormatCount(registered)} already in the launcher, {FormatCount(needAttention)} need attention.";

    public static string ScanResultOutdated =>
        "The folder list has changed since the last search. Search again to include all folders.";

    public static Notification ScanFailed(string details) => new(
        NotificationSeverity.Error,
        "The search failed",
        "Something went wrong while searching for games. Nothing was changed. Try again; if it keeps happening, "
        + "the technical details will help find the cause.",
        details);

    public static Notification RootIssueNotice(PathIssue issue) => new(
        NotificationSeverity.Warning,
        "A folder couldn't be searched",
        $"The folder {issue.Path} from your list couldn't be searched. It may have been moved, renamed or deleted, "
        + "or it is on a drive that isn't connected. Check the folder, or remove it from the list.",
        TechnicalLine(issue.Path, issue.Reason));

    public static Notification InaccessibleNotice(IReadOnlyList<PathIssue> issues) => new(
        NotificationSeverity.Warning,
        "Some folders couldn't be opened",
        $"Windows didn't let the program look inside {Count(issues.Count, "folder", "folders")}, so games stored "
        + "there may be missing from the list. If a game is missing, check that you can open its folder, or add the "
        + "game's own folder to the list.",
        Lines(issues.Select(i => TechnicalLine(i.Path, i.Reason))));

    public static Notification SkippedNotice(int total, int depthLimitCount, IReadOnlyList<PathIssue> listed) => new(
        NotificationSeverity.Info,
        "Some folders were skipped",
        $"{Count(total, "folder was", "folders were")} not searched on purpose: links to other places (junctions "
        + "and symbolic links) and hidden system folders"
        + (depthLimitCount > 0 ? ", and folders nested too deep" : string.Empty)
        + ". If a game is missing from the list, add its folder (or the folder right above it) to the list.",
        Lines(listed.Select(i => TechnicalLine(i.Path, i.Reason))));

    public static Notification CatalogNotice(CatalogState state, string? error, string path) => new(
        NotificationSeverity.Warning,
        "The launcher's game list couldn't be read",
        (state == CatalogState.NotFound
            ? "The program didn't find the list of games that the Epic Games Launcher keeps on this computer. "
            : "The list of games that the Epic Games Launcher keeps on this computer can't be read. ")
        + "Because of this, game names may be missing, add-ons aren't recognized, and the program can't check "
        + "whether a game belongs to your account; some games may show as not recognized. To fix it, open the Epic "
        + "Games Launcher signed in to your account, wait until your library has loaded, close it and search again.",
        Lines(new[] { TechnicalLine("Game list file", path), TechnicalLine("Reason", error ?? state.ToString()) }));

    public static Notification RegistryUnavailableNotice(string directory) => new(
        NotificationSeverity.Error,
        "The launcher's list of installed games can't be read",
        "The Epic Games Launcher keeps a list of the games it considers installed. The program couldn't read it, so "
        + "it can't tell which games are already installed, and importing is not possible. Make sure the Epic Games "
        + "Launcher is installed and has been started at least once, then search again.",
        TechnicalLine("Installed games list folder", directory));

    public static Notification UnreadableEntriesNotice(IReadOnlyList<string> fileNames) => new(
        NotificationSeverity.Warning,
        "Some installed-game entries can't be read",
        $"{Count(fileNames.Count, "entry", "entries")} in the launcher's list of installed games "
        + (fileNames.Count == 1 ? "is" : "are") + " damaged or unreadable. The program never changes or removes "
        + "them. A game whose entry is damaged may appear here with a problem instead of as already installed. "
        + "Other games can still be imported.",
        Lines(fileNames));

    public static Notification ScanWarningsNotice(IReadOnlyList<string> warnings) => new(
        NotificationSeverity.Info,
        "Notes from the search",
        $"The search recorded {Count(warnings.Count, "technical note", "technical notes")}. They usually don't need "
        + "any action; the details are for troubleshooting.",
        Lines(warnings));

    public static Notification NoGamesNotice => new(
        NotificationSeverity.Info,
        "No games found",
        "No Epic games were found in the folders in your list. A game folder is recognized by the hidden folder of "
        + "game information that the Epic Games Launcher creates in it. If your games are stored elsewhere, add that "
        + "folder to the list.");

    // ---------------------------------------------------------------- Games

    public static string StatusLabel(GameStatus status) => status switch
    {
        GameStatus.Ready => "Ready to import",
        GameStatus.ConflictReplaceable => "Can replace an old entry",
        GameStatus.ConflictBlocked => "Registered elsewhere",
        GameStatus.IncompleteFiles => "Files missing",
        GameStatus.NotInLibrary => "Not in your library",
        GameStatus.Unidentified => "Not recognized",
        GameStatus.UnsupportedManifest => "Can't be read",
        GameStatus.MancpnConflict => "Conflicting game info",
        GameStatus.AlreadyRegistered => "Already in the launcher",
        _ => status.ToString(),
    };

    public static string StatusLabel(GameStatus status, MancpnState mancpnState) =>
        status == GameStatus.MancpnConflict && mancpnState == MancpnState.Unreadable
            ? "Game info can't be read"
            : StatusLabel(status);

    public static string StatusExplanation(GameStatus status) => status switch
    {
        GameStatus.Ready =>
            "The game was recognized and all its files are in place. The launcher doesn't know about this folder yet.",
        GameStatus.ConflictReplaceable =>
            "The launcher already lists this game, but for another folder where the installation was never finished "
            + "or which no longer exists (for example an interrupted download or a deleted copy). Importing replaces "
            + "that old entry with this folder.",
        GameStatus.ConflictBlocked =>
            "The launcher already lists this game in a way the program won't change on its own: for example, it is "
            + "installed in another folder that still exists, or its entry is damaged or unusual.",
        GameStatus.IncompleteFiles =>
            "Some of the game's files are missing, so the launcher would see a broken game. This is usually an "
            + "unfinished download or an incomplete copy.",
        GameStatus.NotInLibrary =>
            "The game was recognized, but it isn't in the launcher's list of games for the signed-in account. It may "
            + "belong to another account, or the launcher hasn't loaded your library yet.",
        GameStatus.Unidentified =>
            "The program can't tell which game this folder contains: the game's information files don't say it, and "
            + "the launcher's game list doesn't help either.",
        GameStatus.UnsupportedManifest =>
            "The game's information files in this folder are missing, damaged or in a format the program doesn't "
            + "know, so it can't use them.",
        GameStatus.MancpnConflict =>
            "A small file in this folder that names the game points to a different game than the one found here. "
            + "The program never overwrites it, in case it is right.",
        GameStatus.AlreadyRegistered =>
            "The launcher already knows this game in this folder.",
        _ => status.ToString(),
    };

    public static string StatusExplanation(GameStatus status, MancpnState mancpnState) =>
        status == GameStatus.MancpnConflict && mancpnState == MancpnState.Unreadable
            ? "A small file in this folder that names the game couldn't be read: it may be in use by another program "
              + "or not accessible right now. The program never overwrites or moves it, because it might belong to a "
              + "different game."
            : StatusExplanation(status);

    public static string StatusAction(GameStatus status) => status switch
    {
        GameStatus.Ready =>
            "Select it and import. The launcher will then show it as installed, without downloading it again.",
        GameStatus.ConflictReplaceable =>
            "Tick the box if this folder is the copy you want to use. A backup of the launcher's list is made first. "
            + "After the import, leftovers of the old, unfinished copy can be moved to the Recycle Bin.",
        GameStatus.ConflictBlocked =>
            "See the details below for what was found. If the other copy is the one you use, nothing needs to be "
            + "done. If you want to use this folder instead, uninstall the other copy in the Epic Games Launcher, "
            + "then search again.",
        GameStatus.IncompleteFiles =>
            "Finish copying the game, or install it with the Epic Games Launcher and let it download the missing "
            + "files. Then search again.",
        GameStatus.NotInLibrary =>
            "Sign in to the Epic Games Launcher with the account that owns the game, wait until the library has "
            + "loaded, close the launcher and search again.",
        GameStatus.Unidentified =>
            "Open the Epic Games Launcher signed in to the account that owns the game so its game list is up to date, "
            + "close it and search again. If the game still isn't recognized, install it with the launcher.",
        GameStatus.UnsupportedManifest =>
            "This folder can't be imported. Install or repair the game with the Epic Games Launcher.",
        GameStatus.MancpnConflict =>
            "If this folder really holds this game, move the conflicting file (named in the details below) out of "
            + "the folder, then search again. If you're not sure, install the game with the Epic Games Launcher.",
        GameStatus.AlreadyRegistered =>
            "Nothing to do. If the launcher doesn't show the game, restart the launcher.",
        _ => status.ToString(),
    };

    public static string StatusAction(GameStatus status, MancpnState mancpnState) =>
        status == GameStatus.MancpnConflict && mancpnState == MancpnState.Unreadable
            ? "Close any program that may be using this file (named in the details below), check that you're allowed "
              + "to read it, then search again."
            : StatusAction(status);

    public static string FilesSummary(FileCheckResult files)
    {
        if (files.IsComplete)
        {
            return $"All {Count(files.TotalFiles, "file is", "files are")} in place.";
        }

        var text = string.Empty;
        if (files.MissingCount > 0)
        {
            text = $"{FormatCount(files.MissingCount)} of {Count(files.TotalFiles, "file", "files")} "
                   + (files.MissingCount == 1 ? "is" : "are") + $" missing ({FormatSize(files.MissingBytes)}).";
        }

        if (files.SizeMismatchCount > 0)
        {
            text += (text.Length > 0 ? " " : string.Empty)
                    + $"{FormatCount(files.SizeMismatchCount)} of {Count(files.TotalFiles, "file", "files")} "
                    + (files.SizeMismatchCount == 1 ? "has" : "have")
                    + " a different size than expected (for example a file you replaced yourself).";
        }

        return text;
    }

    public static string RegistryEntryState(string state) =>
        string.Equals(state, EgiStates.Installed, StringComparison.OrdinalIgnoreCase) ? "Installed"
        : string.Equals(state, EgiStates.Incomplete, StringComparison.OrdinalIgnoreCase) ? "Not finished (the download or installation was interrupted)"
        : state;

    public static string RegistryEntryFolder(RegistryMatch match) =>
        match.DirIsUntrusted ? "Not checked (not a folder on this computer's drives)"
        : match.DirExists ? "The folder exists"
        : "The folder no longer exists";

    public static string ReplacementNote(IReadOnlyList<string> replacedFolders) =>
        "Importing replaces the launcher's entry for " + string.Join(", ", replacedFolders) + " with this folder. "
        + "The old entry is kept in a backup. Files left in the old folder are not touched by the import; afterwards "
        + "you can move them to the Recycle Bin.";

    public static string AddOnUnknownName => "Add-on (name unknown)";

    public static string AddOnRegistered => "Turned on in the launcher";

    public static string AddOnNotRegistered => "Not turned on yet";

    /// <summary>What to do about add-ons that are not registered.</summary>
    public static string AddOnHint =>
        "The program doesn't register add-ons. After the game is imported, open the Epic Games Launcher, install the "
        + "game update if one is offered, then turn the add-on on in the game's add-ons list: the launcher checks the "
        + "add-on files already on the disk and doesn't download them again. If the add-ons list is missing, the "
        + "switch does nothing, or the Update button stays after the update has finished, restart the launcher and "
        + "try again.";

    public static string DetailFolder => "Folder";

    public static string DetailReason => "Reason";

    public static string DetailCatalogIds => "Catalog IDs (namespace / item / app)";

    public static string DetailIdentifiedBy => "Identified by";

    public static string DetailInstallationId => "Installation ID";

    public static string DetailInformationFile => "Game information file (manifest)";

    public static string DetailConflictingInfoFile => "Conflicting game info file";

    public static string DetailUnreadableInfoFile => "Unreadable game info file";

    public static string DetailRegisteredEntry => "Launcher entry for this folder";

    public static string DetailOtherEntry => "Launcher entry for another folder";

    public static string DetailAddOn => "Add-on";

    // ---------------------------------------------------------------- Import availability

    public static string? ImportBlockedReason(ImportBlocker blocker) => blocker switch
    {
        ImportBlocker.None => null,
        ImportBlocker.Busy => "Please wait until the current task has finished.",
        ImportBlocker.OtherOperationPending =>
            "Another task in the operation panel is waiting for your decision. Confirm or cancel it first.",
        ImportBlocker.NotScanned => "Search for games first: add a folder and click Search for games.",
        ImportBlocker.RegistryUnavailable =>
            "The launcher's list of installed games can't be read, so games can't be imported. See the message about it above.",
        ImportBlocker.InterruptedImport =>
            "An earlier import didn't finish. It has to be sorted out before new games can be imported.",
        ImportBlocker.InterruptedImportsNotChecked =>
            "The program couldn't make sure that no earlier import was left unfinished. Check for unfinished imports again.",
        ImportBlocker.LauncherRunning => "Close the Epic Games Launcher first.",
        ImportBlocker.LauncherCheckPending =>
            "The program is still checking whether the Epic Games Launcher is running. Please wait a moment.",
        ImportBlocker.LauncherCheckFailed =>
            "The program couldn't check whether the Epic Games Launcher is running. Check the launcher again.",
        ImportBlocker.NothingSelected => "Select at least one game to import.",
        _ => blocker.ToString(),
    };

    public static string SelectionSummary(int selected, int importable) =>
        $"{FormatCount(selected)} of {Count(importable, "game", "games")} selected for import.";

    // ---------------------------------------------------------------- Interrupted imports

    public static string InterruptedTitle(InterruptedImportKind kind) => kind switch
    {
        InterruptedImportKind.Interrupted => "An import didn't finish",
        _ => "A backup needs checking",
    };

    public static string InterruptedText(InterruptedImportKind kind, string timeText) => kind switch
    {
        InterruptedImportKind.Interrupted =>
            $"An import started at {timeText} didn't finish, for example because the computer turned off or the "
            + "program was closed. A game may have been added only partly. The program kept a backup of the "
            + "launcher's list from before that import. Recovering the import undoes the changes made for a game that "
            + "wasn't added completely and keeps the games that were added completely. New games can't be imported "
            + "until the import is recovered.",
        _ =>
            $"The program found a backup from {timeText} whose record of what was done can't be read. An import may "
            + "have been interrupted there, but it isn't known what it changed. New games can't be imported until "
            + "this backup is checked and moved to the Recycle Bin.",
    };

    public static string InterruptedDetails(string folder, string? error) =>
        error is null
            ? TechnicalLine("Backup folder", folder)
            : Lines(new[] { TechnicalLine("Backup folder", folder), TechnicalLine("Reason", error) });

    public static Notification InterruptedCheckFailed(Exception exception) => new(
        NotificationSeverity.Warning,
        "Couldn't check for unfinished imports",
        "The program couldn't look at its backups, so it can't tell whether an earlier import was left unfinished. "
        + "Importing stays unavailable until this check works. Try checking again.",
        exception.ToString());
}
