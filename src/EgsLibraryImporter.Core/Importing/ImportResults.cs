using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>Write steps of one game, in execution order.</summary>
public enum ImportStep
{
    /// <summary>An unreadable <c>.mancpn</c> found at the target goes to the Recycle Bin.</summary>
    RecycleUnreadableMancpn,
    WriteMancpnTemp,
    RenameMancpn,
    WriteEgiTemp,

    /// <summary>Replaced entries go to the Recycle Bin (before the rename: one may have the target name).</summary>
    RecycleReplacedEntry,
    RenameEgi,
    WriteRevisionTemp,
    ReplaceRevision,
    Verify,

    /// <summary>The result of the game is written to the journal.</summary>
    RecordResult,
}

public enum ImportOutcome
{
    /// <summary>Every accepted game was imported.</summary>
    Completed,

    /// <summary>A game failed; its partial changes were rolled back; later games were not started.</summary>
    Failed,

    /// <summary>A check before writing failed; nothing was written.</summary>
    Refused,

    /// <summary>No game is left to import; nothing was written.</summary>
    NothingToImport,
}

public enum ImportRefusalKind
{
    LauncherRunning,

    /// <summary>The registry changed since the scan; rescan.</summary>
    RegistryChanged,

    /// <summary>The registry or the backup folder cannot be written.</summary>
    NotWritable,

    /// <summary>The backup could not be created or did not verify.</summary>
    BackupFailed,

    /// <summary>Temporary files of an earlier run could not be moved to the Recycle Bin.</summary>
    TempCleanupFailed,

    /// <summary>Another import, rollback, recovery or cleanup on this registry is running.</summary>
    OperationInProgress,

    /// <summary>An earlier import was interrupted and must be recovered first (<c>Recover</c>).</summary>
    IncompleteImportPending,

    /// <summary>The journal could not be written before the first change; nothing was written to the registry.</summary>
    JournalWriteFailed,

    /// <summary>
    /// A backup folder of this tool has a <c>registry</c> copy but no readable journal: an import may have been
    /// interrupted there. Inspect it; <c>DismissBackup</c> moves it to the Recycle Bin.
    /// </summary>
    PossiblyInterruptedImport,

    /// <summary>The operation lock cannot be taken (an operation runs in another session, or access to the lock is denied).</summary>
    LockUnavailable,
}

public sealed record ImportRefusal(ImportRefusalKind Kind, string Message)
{
    /// <summary>Processes found for <see cref="ImportRefusalKind.LauncherRunning"/>.</summary>
    public IReadOnlyList<EpicProcessInfo> Processes { get; init; } = [];
}

public enum GameImportStatus
{
    Imported,
    Failed,
    NotStarted,
    Rejected,
}

/// <summary>Folder of a replaced installation that still exists: a suggestion for <c>CleanupLeftovers</c>.</summary>
public sealed record LeftoverFolder(string Path, int FileCount, long TotalBytes)
{
    /// <summary>Counting stopped at the limit: the numbers are lower bounds ("at least").</summary>
    public bool IsTruncated { get; init; }
}

public sealed record GameImportResult
{
    public required string Directory { get; init; }

    public string? Title { get; init; }

    public string? InstallationId { get; init; }

    public required GameImportStatus Status { get; init; }

    public ImportRejectionKind? RejectionKind { get; init; }

    public ImportStep? FailedStep { get; init; }

    public string? Reason { get; init; }

    public long? RevisionNumber { get; init; }

    public IReadOnlyList<string> CreatedFiles { get; init; } = [];

    /// <summary>Replaced entries moved to the Recycle Bin (copies are in the backup).</summary>
    public IReadOnlyList<string> RecycledFiles { get; init; } = [];

    public IReadOnlyList<LeftoverFolder> Leftovers { get; init; } = [];

    /// <summary>Problems while undoing a failed game's partial changes.</summary>
    public IReadOnlyList<string> RollbackProblems { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public string? BackupId { get; init; }
}

public sealed record ImportResult
{
    public required ImportOutcome Outcome { get; init; }

    /// <summary>The launcher the import wrote for (<see cref="LauncherKind.Eglv2"/>: <c>.item</c> files the launcher imports when it starts).</summary>
    public LauncherKind Launcher { get; init; } = LauncherKind.Eosh;

    public ImportRefusal? Refusal { get; init; }

    public string? BackupId { get; init; }

    public string? BackupPath { get; init; }

    public EoshRevision? RevisionBefore { get; init; }

    public EoshRevision? RevisionAfter { get; init; }

    public required IReadOnlyList<GameImportResult> Games { get; init; }

    /// <summary>Temporary files of an earlier failed run moved to the Recycle Bin.</summary>
    public IReadOnlyList<string> RecycledTempFiles { get; init; } = [];

    /// <summary>File names of registry entries that cannot be read; they are never touched.</summary>
    public IReadOnlyList<string> UnreadableRegistryEntries { get; init; } = [];

    /// <summary>Ids of interrupted imports (for <see cref="ImportRefusalKind.IncompleteImportPending"/>).</summary>
    public IReadOnlyList<string> IncompleteBackupIds { get; init; } = [];

    /// <summary>Ids of backup folders without a readable journal (for <see cref="ImportRefusalKind.PossiblyInterruptedImport"/>).</summary>
    public IReadOnlyList<string> PossiblyInterruptedBackupIds { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];
}

public sealed record BackupInfo
{
    public required string Id { get; init; }

    public required string Path { get; init; }

    /// <summary>The launcher the import wrote for; <see cref="LauncherKind.Eosh"/> also when the journal cannot be read.</summary>
    public LauncherKind Launcher { get; init; } = LauncherKind.Eosh;

    public DateTimeOffset? CreatedAt { get; init; }

    public string? AppVersion { get; init; }

    public long? RevisionNumberBefore { get; init; }

    public JournalOutcome? Outcome { get; init; }

    public int GameCount { get; init; }

    public int ImportedCount { get; init; }

    public IReadOnlyList<string> Games { get; init; } = [];

    /// <summary>The games of the journal as data, in journal order; empty when the journal cannot be read.</summary>
    public IReadOnlyList<BackupGameInfo> GameEntries { get; init; } = [];

    public int LeftoverCount { get; init; }

    public int RollbackCount { get; init; }

    public int RecoveryCount { get; init; }

    /// <summary>The import did not reach a final state (interrupted); see <c>Recover</c>.</summary>
    public bool IsIncomplete { get; init; }

    /// <summary>
    /// The folder (not a junction) has a <c>registry</c> copy but its journal is missing, unreadable or invalid: an
    /// import may have been interrupted there. It blocks imports until it is dismissed.
    /// </summary>
    public bool IsPossiblyInterrupted { get; init; }

    /// <summary>Set when the journal cannot be read.</summary>
    public string? Error { get; init; }
}

/// <summary>One game of a backup's journal.</summary>
public sealed record BackupGameInfo
{
    /// <summary>Folder of the game.</summary>
    public required string Directory { get; init; }

    public string? Title { get; init; }

    /// <summary>Catalog app name (artifact id) of the game.</summary>
    public required string ArtifactId { get; init; }

    public required string InstallationId { get; init; }

    /// <summary>Status of the game in the journal.</summary>
    public required JournalGameStatus Status { get; init; }

    /// <summary>When a rollback or recovery fully undid this game; null when it was not undone.</summary>
    public DateTimeOffset? UndoneAt { get; init; }

    public bool IsUndone => UndoneAt is not null;

    /// <summary>True when a failed import left partial changes of this game that could not be undone automatically.</summary>
    public bool HasRollbackProblems { get; init; }

    /// <summary>Folders of replaced installations that still existed after the import, as recorded in the journal.</summary>
    public IReadOnlyList<BackupLeftoverInfo> Leftovers { get; init; } = [];
}

/// <summary>A leftover folder recorded in a backup's journal and whether a cleanup moved it to the Recycle Bin.</summary>
public sealed record BackupLeftoverInfo(string Path, int FileCount, long TotalBytes)
{
    /// <summary>Counting stopped at the limit when the import measured the folder: the numbers are lower bounds ("at least").</summary>
    public bool IsLowerBound { get; init; }

    /// <summary>When a cleanup recorded the folder as moved to the Recycle Bin (the first such record); null when it did not.</summary>
    public DateTimeOffset? CleanedUpAt { get; init; }

    public bool IsCleanedUp => CleanedUpAt is not null;
}

public enum RollbackOutcome
{
    Completed,

    /// <summary>A change failed; see the actions.</summary>
    Failed,

    /// <summary>A check failed; nothing was changed.</summary>
    Refused,

    /// <summary>Dry run: nothing was changed.</summary>
    DryRun,
}

public enum RollbackRefusalKind
{
    InvalidBackupId,
    BackupNotFound,
    JournalInvalid,
    BackupCorrupt,

    /// <summary>The backup belongs to another registry folder.</summary>
    RegistryMismatch,
    RegistryUnavailable,
    LauncherRunning,

    /// <summary>Another import, rollback, recovery or cleanup on this registry is running.</summary>
    OperationInProgress,

    /// <summary>The copy of the current registry state could not be made or verified; nothing was changed.</summary>
    SnapshotFailed,

    /// <summary>The registry changed while the rollback was being prepared; nothing was changed.</summary>
    RegistryChanged,

    /// <summary>Recovery only: the import of this backup is not interrupted; use a rollback instead.</summary>
    NotIncomplete,

    /// <summary>The operation lock cannot be taken (an operation runs in another session, or access to the lock is denied).</summary>
    LockUnavailable,

    /// <summary>An unreadable <c>Revision.json</c> cannot be repaired: the next number would exceed the largest possible value.</summary>
    RevisionRepairImpossible,

    /// <summary>
    /// New launcher only: it already imported the <c>.item</c> of a game of this import (the game is in its list now).
    /// The program does not undo that; removing the game in the launcher would delete its files.
    /// </summary>
    AlreadyInLauncher,
}

public sealed record RollbackRefusal(RollbackRefusalKind Kind, string Message)
{
    public IReadOnlyList<EpicProcessInfo> Processes { get; init; } = [];

    /// <summary>For <see cref="RollbackRefusalKind.AlreadyInLauncher"/>: the games the launcher already took.</summary>
    public IReadOnlyList<GameRollbackResult> GamesInLauncher { get; init; } = [];
}

public enum RollbackActionKind
{
    RecycleEntry,
    RecycleMancpn,
    RestoreReplacedEntry,

    /// <summary>A temporary file (<c>*.egsli-tmp</c>) this import created.</summary>
    RecycleTempFile,

    /// <summary>The game is not undone (already undone, owned by a later import, ...); see the reason.</summary>
    SkipGame,
}

public enum RollbackActionStatus
{
    /// <summary>Dry run: would be done.</summary>
    Planned,
    Done,
    Skipped,
    Failed,
}

public sealed record RollbackAction(RollbackActionKind Kind, string Path, RollbackActionStatus Status, string? Reason = null);

public sealed record GameRollbackResult(string Directory, string? Title, string InstallationId, IReadOnlyList<RollbackAction> Actions);

public sealed record RollbackResult
{
    public required string BackupId { get; init; }

    /// <summary>True for a recovery of an interrupted import, false for a rollback.</summary>
    public bool IsRecovery { get; init; }

    /// <summary>
    /// The launcher of the import (<see cref="LauncherKind.Eglv2"/>: <see cref="RollbackActionKind.RecycleEntry"/> moves an
    /// <c>.item</c> the launcher has not imported yet). <see cref="LauncherKind.Eosh"/> when the journal could not be read.
    /// </summary>
    public LauncherKind Launcher { get; init; } = LauncherKind.Eosh;

    public required RollbackOutcome Outcome { get; init; }

    public RollbackRefusal? Refusal { get; init; }

    public IReadOnlyList<GameRollbackResult> Games { get; init; } = [];

    public EoshRevision? RevisionBefore { get; init; }

    /// <summary>New <c>Revision.json</c> value (current + 1), or null when nothing was changed.</summary>
    public EoshRevision? RevisionAfter { get; init; }

    /// <summary>
    /// <c>Revision.json</c> was unreadable and was rewritten: timestamp of the backup copy, number = the largest known
    /// number + 1.
    /// </summary>
    public bool RevisionRepaired { get; init; }

    /// <summary>Folder (inside the backup) with the copy of the registry made right before the changes.</summary>
    public string? PreRollbackCopyPath { get; init; }

    /// <summary>File names of registry entries that cannot be read and do not belong to this journal; never touched.</summary>
    public IReadOnlyList<string> UnreadableRegistryEntries { get; init; } = [];

    /// <summary>
    /// New launcher only: games of the backup that the launcher already imported. A rollback does not undo them (it
    /// undoes the others); they are also listed in <see cref="Games"/> as skipped.
    /// </summary>
    public IReadOnlyList<GameRollbackResult> GamesInLauncher { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public string? Error { get; init; }
}

public enum CleanupRefusalKind
{
    InvalidBackupId,
    BackupNotFound,
    JournalInvalid,

    /// <summary>The path is not a leftover recorded in the journal.</summary>
    NotInJournal,

    /// <summary>A drive root or a folder less than two levels below the root.</summary>
    TooShallow,

    /// <summary>The folder equals, contains or lies inside a folder registered in EOSH now.</summary>
    OverlapsRegisteredInstall,
    RegistryUnavailable,
    LauncherRunning,
    DoesNotExist,

    /// <summary>The folder or one of its parent folders is a junction or symbolic link.</summary>
    ReparsePoint,

    /// <summary>The backup belongs to another registry folder.</summary>
    RegistryMismatch,

    /// <summary>Another import, rollback, recovery or cleanup on this registry is running.</summary>
    OperationInProgress,

    /// <summary>The path is not a local drive path (UNC, <c>\\?\</c>, <c>\\.\</c>, relative).</summary>
    NotLocalPath,

    /// <summary>The path is not the folder of a replaced entry in both the journal and the backup copy of that entry.</summary>
    NotConfirmedByBackup,

    /// <summary>The folder does not look like the old installation of this game (no matching manifest or <c>.mancpn</c>).</summary>
    NotConfirmedInstallation,

    /// <summary>A check could not be completed (I/O error); nothing was done.</summary>
    CheckFailed,

    /// <summary>The operation lock cannot be taken (an operation runs in another session, or access to the lock is denied).</summary>
    LockUnavailable,

    /// <summary>
    /// The game was undone by a rollback or recovery, or a rollback or recovery of it failed or did not restore the
    /// replaced entry: its old folder may be needed again, so it is never cleaned.
    /// </summary>
    GameUndone,

    /// <summary>The path changed (a junction appeared or the real path differs) between the checks and the move; nothing was moved.</summary>
    ChangedBeforeMove,
}

public enum CleanupItemStatus
{
    /// <summary>Dry run: all checks passed.</summary>
    Planned,
    Recycled,
    Refused,
    Failed,
}

public sealed record CleanupItem(string Path, CleanupItemStatus Status, CleanupRefusalKind? RefusalKind = null, string? Reason = null)
{
    public int FileCount { get; init; }

    public long TotalBytes { get; init; }

    /// <summary>Counting stopped at the limit: the numbers are lower bounds.</summary>
    public bool CountIsLowerBound { get; init; }

    /// <summary>
    /// The Recycle Bin did not confirm the outcome of the move: <see cref="CleanupItemStatus.Recycled"/> means the folder
    /// is gone (maybe deleted without the Recycle Bin), <see cref="CleanupItemStatus.Failed"/> means it is still in place
    /// but Windows may still move it later.
    /// </summary>
    public bool IsUncertain { get; init; }
}

public sealed record CleanupResult
{
    public required string BackupId { get; init; }

    /// <summary>Set when the whole operation was refused (bad id, missing or invalid journal).</summary>
    public CleanupRefusalKind? RefusalKind { get; init; }

    public string? Error { get; init; }

    public IReadOnlyList<CleanupItem> Items { get; init; } = [];

    public IReadOnlyList<EpicProcessInfo> RunningProcesses { get; init; } = [];
}

public enum DismissOutcome
{
    /// <summary>Dry run: every check passed; the folder would go to the Recycle Bin.</summary>
    DryRun,
    Recycled,

    /// <summary>A check failed; nothing was moved.</summary>
    Refused,

    /// <summary>The move to the Recycle Bin failed; see the error.</summary>
    Failed,
}

public enum DismissRefusalKind
{
    InvalidBackupId,
    BackupNotFound,

    /// <summary>The backup folder or its <c>registry</c> sub-folder is a junction or symbolic link.</summary>
    ReparsePoint,

    /// <summary>The folder has no <c>registry</c> sub-folder: it is not a backup of this tool.</summary>
    NotABackupFolder,

    /// <summary>The journal is readable: the folder is a normal backup (use rollback or recover), not a possibly interrupted one.</summary>
    JournalReadable,

    /// <summary>Another import, rollback, recovery or cleanup on this registry is running.</summary>
    OperationInProgress,

    /// <summary>The operation lock cannot be taken (an operation runs in another session, or access to the lock is denied).</summary>
    LockUnavailable,
}

/// <summary>Result of dismissing a possibly interrupted backup folder (one without a readable journal).</summary>
public sealed record DismissResult
{
    public required string BackupId { get; init; }

    public required DismissOutcome Outcome { get; init; }

    public string? Path { get; init; }

    public DismissRefusalKind? RefusalKind { get; init; }

    /// <summary>Why the journal cannot be used (for a folder that can be dismissed).</summary>
    public string? JournalError { get; init; }

    public string? Error { get; init; }

    public IReadOnlyList<string> Warnings { get; init; } = [];
}
