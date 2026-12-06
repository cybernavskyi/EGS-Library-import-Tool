namespace EgsLibraryImporter.Core.Importing;

public sealed partial class ImportService
{
    /// <summary>
    /// Moves a possibly interrupted backup folder (<see cref="FindPossiblyInterruptedImports"/>) to the Recycle Bin as a
    /// whole, so that it no longer blocks imports. Only on explicit request, after the user checked the registry. Only
    /// a folder directly in the backup root, with a backup-id name, not a junction, with a <c>registry</c> sub-folder
    /// (not a junction) and without a readable journal is moved. With <paramref name="dryRun"/> only the checks run.
    /// </summary>
    public DismissResult DismissBackup(string backupId, bool dryRun = false)
    {
        DismissResult Refuse(DismissRefusalKind kind, string message, string? path = null) =>
            new() { BackupId = backupId, Outcome = DismissOutcome.Refused, RefusalKind = kind, Error = message, Path = path };

        if (!BackupStore.IsValidId(backupId))
        {
            return Refuse(DismissRefusalKind.InvalidBackupId, $"'{backupId}' is not a backup id.");
        }

        var folder = _backups.FolderOf(backupId);
        if (!Directory.Exists(folder))
        {
            return Refuse(DismissRefusalKind.BackupNotFound, $"Backup {backupId} does not exist in {_backups.Root}.");
        }

        OperationLock? operationLock = null;
        if (!dryRun)
        {
            // An import of this registry that is creating its backup right now has no journal yet: never race it.
            operationLock = AcquireLock(out var lockStatus);
            if (operationLock is null)
            {
                return Refuse(
                    lockStatus == OperationLockStatus.Unavailable ? DismissRefusalKind.LockUnavailable : DismissRefusalKind.OperationInProgress,
                    OperationLock.Describe(lockStatus),
                    folder);
            }
        }

        try
        {
            return DismissLocked(backupId, folder, dryRun, Refuse);
        }
        finally
        {
            operationLock?.Dispose();
        }
    }

    private DismissResult DismissLocked(string backupId, string folder, bool dryRun, Func<DismissRefusalKind, string, string?, DismissResult> refuse)
    {
        string? check = CheckDismissible(backupId, folder, out var kind, out var journalError);
        if (check is not null)
        {
            return refuse(kind, check, folder);
        }

        if (dryRun)
        {
            return new DismissResult { BackupId = backupId, Outcome = DismissOutcome.DryRun, Path = folder, JournalError = journalError };
        }

        try
        {
            _services.RecycleBin.Recycle(folder);
            return new DismissResult { BackupId = backupId, Outcome = DismissOutcome.Recycled, Path = folder, JournalError = journalError };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var gone = !Directory.Exists(folder);
            if (ex is RecycleBinException rb && IsUncertain(rb))
            {
                var note = UncertainNote(rb, gone);
                return gone
                    ? new DismissResult { BackupId = backupId, Outcome = DismissOutcome.Recycled, Path = folder, JournalError = journalError, Warnings = [note] }
                    : new DismissResult { BackupId = backupId, Outcome = DismissOutcome.Failed, Path = folder, JournalError = journalError, Error = ex.Message, Warnings = [note] };
            }

            return new DismissResult { BackupId = backupId, Outcome = DismissOutcome.Failed, Path = folder, JournalError = journalError, Error = ex.Message };
        }
    }

    /// <summary>Returns null when the folder may be dismissed, otherwise the reason.</summary>
    private string? CheckDismissible(string backupId, string folder, out DismissRefusalKind kind, out string? journalError)
    {
        journalError = null;
        kind = default;
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder));
        if (!PathComparison.AreEqual(parent, _backups.Root))
        {
            kind = DismissRefusalKind.BackupNotFound;
            return "The folder is not directly inside the backup root.";
        }

        if (NativePath.IsReparsePoint(folder) || NativePath.IsReparsePoint(_backups.RegistryCopyOf(backupId)))
        {
            kind = DismissRefusalKind.ReparsePoint;
            return "The backup folder or its registry sub-folder is a junction or symbolic link; it is never moved.";
        }

        if (!Directory.Exists(_backups.RegistryCopyOf(backupId)))
        {
            kind = DismissRefusalKind.NotABackupFolder;
            return "The folder has no registry sub-folder; it is not a backup of this tool and is never moved.";
        }

        if (_backups.TryReadJournal(backupId, out journalError) is not null)
        {
            kind = DismissRefusalKind.JournalReadable;
            return "The journal of this backup is readable: it is a normal backup (it can be rolled back or recovered), not a possibly interrupted one.";
        }

        return null;
    }
}
