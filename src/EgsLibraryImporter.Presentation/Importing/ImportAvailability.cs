using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Scanning;

namespace EgsLibraryImporter.Presentation.Importing;

/// <summary>Why the import button is unavailable; the declared order is the priority (first that applies wins).</summary>
public enum ImportBlocker
{
    None,

    /// <summary>Another operation runs.</summary>
    Busy,

    /// <summary>
    /// Another operation (undo, recovery, removal of a backup folder, cleanup) is shown in the operation panel and waits
    /// for the user's decision. A shown result of another operation does not block: starting the import closes it.
    /// </summary>
    OtherOperationPending,

    /// <summary>No search has finished (never ran, runs, was stopped or failed).</summary>
    NotScanned,

    /// <summary>The launcher's list of installed games could not be read in the last search.</summary>
    RegistryUnavailable,

    /// <summary>An earlier import was interrupted, or a backup without a readable record exists.</summary>
    InterruptedImport,

    /// <summary>
    /// It is not known whether an earlier import was interrupted: the check has not run yet or it failed.
    /// </summary>
    InterruptedImportsNotChecked,

    LauncherRunning,

    /// <summary>The launcher has not been checked yet (the first check is still running).</summary>
    LauncherCheckPending,

    /// <summary>The last check of the launcher failed.</summary>
    LauncherCheckFailed,

    NothingSelected,
}

public static class ImportAvailability
{
    /// <param name="otherOperationPending">Another operation than the import waits for the user's decision.</param>
    public static ImportBlocker Evaluate(
        bool isBusy,
        ScanState scanState,
        ScanResult? scanResult,
        bool hasInterruptedImports,
        InterruptedCheckStatus interruptedCheck,
        LauncherState launcherState,
        int selectedCount,
        bool otherOperationPending = false)
    {
        if (isBusy)
        {
            return ImportBlocker.Busy;
        }

        if (otherOperationPending)
        {
            return ImportBlocker.OtherOperationPending;
        }

        if (scanState != ScanState.Completed || scanResult is null)
        {
            return ImportBlocker.NotScanned;
        }

        if (!scanResult.RegistryAvailable)
        {
            return ImportBlocker.RegistryUnavailable;
        }

        if (hasInterruptedImports)
        {
            return ImportBlocker.InterruptedImport;
        }

        if (interruptedCheck != InterruptedCheckStatus.Succeeded)
        {
            return ImportBlocker.InterruptedImportsNotChecked;
        }

        switch (launcherState)
        {
            case LauncherState.Running or LauncherState.ConfirmingClose or LauncherState.Closing:
                return ImportBlocker.LauncherRunning;
            case LauncherState.CheckFailed:
                return ImportBlocker.LauncherCheckFailed;
            case not LauncherState.NotRunning:
                return ImportBlocker.LauncherCheckPending;
        }

        return selectedCount > 0 ? ImportBlocker.None : ImportBlocker.NothingSelected;
    }

    /// <summary>
    /// Whether a shown import plan can be confirmed: the conditions of <see cref="Evaluate"/> that can change while the
    /// plan waits (another operation, unfinished imports, the launcher), in the same priority. The search and the
    /// selection are not checked here: a plan whose search changed is closed instead.
    /// </summary>
    public static ImportBlocker EvaluateConfirmation(
        bool isBusy,
        bool hasInterruptedImports,
        InterruptedCheckStatus interruptedCheck,
        LauncherState launcherState)
    {
        if (isBusy)
        {
            return ImportBlocker.Busy;
        }

        if (hasInterruptedImports)
        {
            return ImportBlocker.InterruptedImport;
        }

        if (interruptedCheck != InterruptedCheckStatus.Succeeded)
        {
            return ImportBlocker.InterruptedImportsNotChecked;
        }

        return LauncherBlocker(launcherState);
    }

    /// <summary>Whether a shown undo can be confirmed: no other operation runs and the launcher is known to be closed.</summary>
    public static ImportBlocker EvaluateUndoConfirmation(bool isBusy, LauncherState launcherState) =>
        isBusy ? ImportBlocker.Busy : LauncherBlocker(launcherState);

    /// <summary>
    /// Whether moving a backup folder without a readable record to the Recycle Bin can be confirmed: only no other
    /// operation may run (the launcher's list is not touched, so the launcher may be open).
    /// </summary>
    public static ImportBlocker EvaluateDismissConfirmation(bool isBusy) => isBusy ? ImportBlocker.Busy : ImportBlocker.None;

    private static ImportBlocker LauncherBlocker(LauncherState launcherState) => launcherState switch
    {
        LauncherState.Running or LauncherState.ConfirmingClose or LauncherState.Closing => ImportBlocker.LauncherRunning,
        LauncherState.CheckFailed => ImportBlocker.LauncherCheckFailed,
        LauncherState.NotRunning => ImportBlocker.None,
        _ => ImportBlocker.LauncherCheckPending,
    };
}
