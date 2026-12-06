namespace EgsLibraryImporter.Core.Importing;

// Rules for every progress report of import, rollback, recovery and cleanup:
// - a report is sent synchronously on the calling thread right before its stage starts, and only observes (an exception
//   the observer throws is ignored; a nested writing operation of the same registry started from the observer is
//   refused as "operation in progress");
// - a stage that is guarded by a last check is reported before that check, never between the check and the change it
//   guards; so a report can be followed by a refusal of that check instead of the change.

/// <summary>Stage of an import, reported right before it starts.</summary>
public enum ImportPhase
{
    /// <summary>
    /// Checks before anything is written: the operation lock, Epic processes, interrupted imports, the registry
    /// unchanged since the scan, write access and the checks of every game. The only stage of an import that the first
    /// checks refuse or that has nothing to import; refusals while making the backup (<see cref="ImportRefusalKind.BackupFailed"/>,
    /// <see cref="ImportRefusalKind.RegistryChanged"/> during the copy) come after <see cref="CreatingBackup"/>, and
    /// <see cref="ImportRefusalKind.TempCleanupFailed"/> and <see cref="ImportRefusalKind.JournalWriteFailed"/> after
    /// <see cref="RecyclingTempFiles"/>.
    /// </summary>
    Checking,

    /// <summary>The backup folder, the journal and the copy of the registry are made and verified.</summary>
    CreatingBackup,

    /// <summary>Temporary files of an earlier failed run go to the Recycle Bin; then the journal is marked as applying.</summary>
    RecyclingTempFiles,

    /// <summary>
    /// One game is written (<see cref="ImportProgress.GameNumber"/> of <see cref="ImportProgress.GameCount"/>).
    /// Reported once without <see cref="ImportProgress.Step"/> before the checks right before the game (a game that
    /// those checks stop gets only this report), then before every write step with the step and its file. Games not
    /// started because an earlier game failed are not reported.
    /// </summary>
    WritingGame,

    /// <summary>A game failed; its partial changes are being undone (files may go to the Recycle Bin).</summary>
    UndoingGame,

    /// <summary><c>Revision.json</c> is read and the final result is written to the journal.</summary>
    Finishing,

    /// <summary>Older backups beyond the number to keep go to the Recycle Bin (only after an import without failure).</summary>
    RotatingBackups,
}

/// <summary>What an import is about to do.</summary>
public sealed record ImportProgress(ImportPhase Phase)
{
    /// <summary>Number of the game (from 1) for <see cref="ImportPhase.WritingGame"/> and <see cref="ImportPhase.UndoingGame"/>; otherwise 0.</summary>
    public int GameNumber { get; init; }

    /// <summary>Number of games to write (after the checks); 0 outside the game phases.</summary>
    public int GameCount { get; init; }

    /// <summary>Folder of the game.</summary>
    public string? Directory { get; init; }

    public string? Title { get; init; }

    /// <summary>
    /// The write step about to run (<see cref="ImportPhase.WritingGame"/> only); null for the report before the checks
    /// of the game. <see cref="ImportStep.ReplaceRevision"/> is reported before the last check that the registry and
    /// <c>Revision.json</c> did not change.
    /// </summary>
    public ImportStep? Step { get; init; }

    /// <summary>
    /// The file of the step: the file it creates, renames to, replaces or moves to the Recycle Bin; for
    /// <see cref="ImportStep.Verify"/> the new <c>.egi</c> that is checked, for <see cref="ImportStep.RecordResult"/>
    /// the journal file. Null outside the steps.
    /// </summary>
    public string? Path { get; init; }
}

/// <summary>Stage of a rollback or recovery, reported right before it starts.</summary>
public enum RollbackPhase
{
    /// <summary>
    /// The operation lock, the journal, Epic processes, the checksums of the backup copy, the registry and the plan of
    /// what is undone. The only stage of a dry run, of an undo with nothing to do besides the journal record (then
    /// <see cref="Finishing"/> follows), and of a refusal by these checks. Refusals by the checks after the copy
    /// (<see cref="RollbackRefusalKind.SnapshotFailed"/>, <see cref="RollbackRefusalKind.LauncherRunning"/>,
    /// <see cref="RollbackRefusalKind.RegistryChanged"/>) come after <see cref="CopyingRegistry"/>.
    /// </summary>
    Checking,

    /// <summary>
    /// The current registry is copied into the backup (<c>pre-rollback-*</c>). Then the first report of the work
    /// (<see cref="UndoingGame"/> of the first game with its first action, or <see cref="UpdatingRevision"/> when no
    /// action runs) is sent, and only then the last checks run (launcher, registry unchanged); a refusal by them can
    /// therefore follow that report.
    /// </summary>
    CopyingRegistry,

    /// <summary>
    /// One game that has actions to run (<see cref="RollbackProgress.GameNumber"/> of <see cref="RollbackProgress.GameCount"/>,
    /// counted over such games only; games that are only skipped are not reported). Reported once without
    /// <see cref="RollbackProgress.Action"/>, then before every action that is carried out, with the action and its
    /// file; actions skipped after a failed entry removal are not reported. The first game and its first action are
    /// reported before the last checks (see <see cref="CopyingRegistry"/>), not again.
    /// </summary>
    UndoingGame,

    /// <summary>
    /// <c>Revision.json</c> gets the next number (or is repaired). When it is the only change (repair), it is reported
    /// before the last checks (see <see cref="CopyingRegistry"/>), not again.
    /// </summary>
    UpdatingRevision,

    /// <summary>The result is written to the journal.</summary>
    Finishing,
}

/// <summary>What a rollback or recovery is about to do.</summary>
public sealed record RollbackProgress(RollbackPhase Phase)
{
    /// <summary>Number of the game (from 1) among the games with actions to run, for <see cref="RollbackPhase.UndoingGame"/>; otherwise 0.</summary>
    public int GameNumber { get; init; }

    /// <summary>Number of games with actions to run; 0 outside <see cref="RollbackPhase.UndoingGame"/>.</summary>
    public int GameCount { get; init; }

    public string? Directory { get; init; }

    public string? Title { get; init; }

    public string? InstallationId { get; init; }

    /// <summary>The action about to run; null for the report at the start of the game.</summary>
    public RollbackActionKind? Action { get; init; }

    /// <summary>The file of the action (the file moved to the Recycle Bin or the entry restored).</summary>
    public string? Path { get; init; }
}

/// <summary>Stage of a cleanup of leftover folders, reported right before it starts.</summary>
public enum CleanupPhase
{
    /// <summary>
    /// The operation lock, the journal and the selection of the recorded folders. The only stage of a refusal of the
    /// whole cleanup and of a cleanup without recorded folders.
    /// </summary>
    Checking,

    /// <summary>One folder is checked and measured (<see cref="CleanupProgress.FolderNumber"/> of <see cref="CleanupProgress.FolderCount"/>).</summary>
    CheckingFolder,

    /// <summary>
    /// One folder that passed every check is about to go to the Recycle Bin (not reported for a dry run). Reported
    /// before the last check of the path, so the folder can still be refused afterwards
    /// (<see cref="CleanupRefusalKind.ChangedBeforeMove"/>).
    /// </summary>
    MovingFolderToRecycleBin,
}

/// <summary>What a cleanup of leftover folders is about to do.</summary>
public sealed record CleanupProgress(CleanupPhase Phase)
{
    /// <summary>Number of the folder (from 1); 0 for <see cref="CleanupPhase.Checking"/>.</summary>
    public int FolderNumber { get; init; }

    /// <summary>Number of folders selected for the cleanup; 0 for <see cref="CleanupPhase.Checking"/>.</summary>
    public int FolderCount { get; init; }

    /// <summary>The folder: as recorded in the journal for <see cref="CleanupPhase.CheckingFolder"/>, the full checked path for <see cref="CleanupPhase.MovingFolderToRecycleBin"/>.</summary>
    public string? Path { get; init; }
}
