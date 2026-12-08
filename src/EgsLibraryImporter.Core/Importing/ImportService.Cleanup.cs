using System.Security;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Manifests;

namespace EgsLibraryImporter.Core.Importing;

public sealed partial class ImportService
{
    private const int MaxEvidenceFiles = 64;

    /// <summary>Test hook: called after the checks of a leftover folder and right before it is checked again and moved.</summary>
    internal Action<string>? BeforeCleanupMove { get; set; }

    /// <summary>
    /// Moves folders of replaced installations recorded in the journal of <paramref name="backupId"/> to the Recycle Bin.
    /// Only on explicit request. <paramref name="directory"/> selects one recorded folder; null means all of them.
    /// Each folder is moved only when every check passes: a local drive path at least two levels below the root; the
    /// folder of a replaced entry both in the journal and in the backup copy of that entry; no junction in any path
    /// component; no overlap with any folder registered in EOSH now (compared lexically and by the real path on disk);
    /// launcher not running; the folder exists and holds an <c>.egstore</c> whose manifest or <c>.mancpn</c> names this
    /// game. Otherwise the folder is refused with the reason and left for the user. <paramref name="progress"/> is told
    /// each stage right before it starts, on the calling thread; it only observes (an exception it throws is ignored).
    /// </summary>
    public CleanupResult CleanupLeftovers(string backupId, string? directory = null, bool dryRun = false, IProgress<CleanupProgress>? progress = null)
    {
        Report(progress, new CleanupProgress(CleanupPhase.Checking));
        if (!BackupStore.IsValidId(backupId))
        {
            return new CleanupResult { BackupId = backupId, RefusalKind = CleanupRefusalKind.InvalidBackupId, Error = $"'{backupId}' is not a backup id." };
        }

        if (!Directory.Exists(_backups.FolderOf(backupId)))
        {
            return new CleanupResult { BackupId = backupId, RefusalKind = CleanupRefusalKind.BackupNotFound, Error = $"Backup {backupId} does not exist in {_backups.Root}." };
        }

        OperationLock? operationLock = null;
        if (!dryRun)
        {
            operationLock = AcquireLock(out var lockStatus);
            if (operationLock is null)
            {
                return new CleanupResult
                {
                    BackupId = backupId,
                    RefusalKind = lockStatus == OperationLockStatus.Unavailable ? CleanupRefusalKind.LockUnavailable : CleanupRefusalKind.OperationInProgress,
                    Error = OperationLock.Describe(lockStatus),
                };
            }
        }

        try
        {
            return CleanupLocked(backupId, directory, dryRun, progress);
        }
        finally
        {
            operationLock?.Dispose();
        }
    }

    private CleanupResult CleanupLocked(string backupId, string? directory, bool dryRun, IProgress<CleanupProgress>? progress)
    {
        var journal = _backups.TryReadJournal(backupId, out var journalError);
        if (journal is null)
        {
            return new CleanupResult { BackupId = backupId, RefusalKind = CleanupRefusalKind.JournalInvalid, Error = journalError };
        }

        if (!PathComparison.AreEqual(journal.RegistryDirectory, journal.IsEglv2 ? ManifestsDir : RegistryDir))
        {
            return new CleanupResult { BackupId = backupId, RefusalKind = CleanupRefusalKind.RegistryMismatch, Error = $"The backup belongs to another registry folder: {journal.RegistryDirectory}" };
        }

        var recorded = journal.Games
            .Where(g => g.Status == JournalGameStatus.Imported)
            .SelectMany(g => g.Leftovers.Select(l => (Game: g, l.Path)))
            .Where(l => !string.IsNullOrWhiteSpace(l.Path))
            .DistinctBy(l => PathComparison.Normalize(l.Path), StringComparer.OrdinalIgnoreCase)
            .ToList();

        List<(JournalGame Game, string Path)> targets;
        if (directory is not null)
        {
            var match = recorded.FirstOrDefault(l => PathComparison.AreEqual(l.Path, directory));
            if (match.Game is null)
            {
                return new CleanupResult
                {
                    BackupId = backupId,
                    Items = [new CleanupItem(directory, CleanupItemStatus.Refused, CleanupRefusalKind.NotInJournal, "The folder is not a leftover recorded in this backup's journal.")],
                };
            }

            targets = [match];
        }
        else
        {
            targets = recorded;
        }

        if (targets.Count == 0)
        {
            return new CleanupResult { BackupId = backupId };
        }

        var processes = _services.Launcher.GetRegistryProcesses();
        string? registryProblem = null;
        List<string> registeredDirs;
        if (CurrentLauncher == LauncherKind.Eglv2)
        {
            // The new launcher: folders it lists now, and folders of .item files waiting for it.
            var launcher = Eglv2SnapshotReader.Read(_settings.Paths);
            if (!launcher.IsReadable)
            {
                registryProblem = launcher.Error ?? "The new launcher's state cannot be read.";
            }
            else if (launcher.PendingItems.Any(i => !i.IsReadable))
            {
                registryProblem = "The launcher's Manifests folder has unreadable files ("
                                  + string.Join(", ", launcher.PendingItems.Where(i => !i.IsReadable).Select(i => Path.GetFileName(i.FilePath)))
                                  + "); their folders are unknown.";
            }

            registeredDirs = RegisteredFolderForms(
                launcher.Installations.Installations.Select(i => i.Dir)
                    .Concat(launcher.PendingItems.Where(i => i.Item is not null).Select(i => i.Item!.InstallLocation)));
        }
        else
        {
            var snapshot = EoshRegistryReader.Read(RegistryDir);
            if (!snapshot.DirectoryExists || snapshot.DirectoryError is not null)
            {
                registryProblem = snapshot.DirectoryError ?? "The EOSH registry folder was not found.";
            }
            else if (snapshot.Entries.Any(e => !e.IsValid))
            {
                registryProblem = "The EOSH registry has unreadable entries ("
                                  + string.Join(", ", snapshot.Entries.Where(e => !e.IsValid).Select(e => Path.GetFileName(e.FilePath)))
                                  + "); their folders are unknown.";
            }

            registeredDirs = RegisteredFolderForms(snapshot.ValidEntries.Select(e => e.Record!.Dir));
        }

        var warnings = new List<string>();
        var items = new List<CleanupItem>();
        var folderNumber = 0;
        foreach (var (game, target) in targets)
        {
            var folderProgress = new CleanupProgress(CleanupPhase.CheckingFolder) { FolderNumber = ++folderNumber, FolderCount = targets.Count, Path = target };
            Report(progress, folderProgress);
            CleanupItem item;
            string? realPath = null;
            try
            {
                item = CheckLeftover(target, game, journal, backupId, registryProblem, registeredDirs, processes, out realPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
            {
                item = new CleanupItem(target, CleanupItemStatus.Refused, CleanupRefusalKind.CheckFailed, "A check could not be completed: " + ex.Message);
            }

            if (item.Status == CleanupItemStatus.Planned && !dryRun)
            {
                // Announced before the last check of the path: no observer runs between that check and the move.
                Report(progress, folderProgress with { Phase = CleanupPhase.MovingFolderToRecycleBin, Path = item.Path });
                BeforeCleanupMove?.Invoke(item.Path);
                if (ChangedSinceCheck(item.Path, realPath) is { } change)
                {
                    item = item with { Status = CleanupItemStatus.Refused, RefusalKind = CleanupRefusalKind.ChangedBeforeMove, Reason = change };
                }
                else
                {
                    try
                    {
                        _services.RecycleBin.Recycle(item.Path);
                        item = item with { Status = CleanupItemStatus.Recycled };
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        item = item with { Status = CleanupItemStatus.Failed, Reason = ex.Message };
                        if (ex is RecycleBinException rb && IsUncertain(rb))
                        {
                            // Never "nothing happened": the disk decides.
                            var gone = !Directory.Exists(item.Path) && !File.Exists(item.Path);
                            item = gone
                                ? item with { Status = CleanupItemStatus.Recycled, Reason = "Not confirmed: " + UncertainNote(rb, gone: true), IsUncertain = true }
                                : item with { Reason = ex.Message + " Note: " + UncertainNote(rb, gone: false), IsUncertain = true };
                        }
                    }
                }
            }

            items.Add(item);
            if (!dryRun)
            {
                // Recorded at once: a move that happened is never lost because a later folder fails.
                journal.Cleanups.Add(new JournalCleanup
                {
                    At = _services.Time.GetLocalNow(),
                    Path = item.Path,
                    Status = item.Status.ToString(),
                    Reason = item.Reason,
                });
                TryWriteJournal(backupId, journal, warnings);
            }
        }

        return new CleanupResult
        {
            BackupId = backupId,
            Items = items,
            RunningProcesses = processes,
            Error = warnings.Count > 0 ? warnings[0] : null,
        };
    }

    /// <summary>Every registered folder in its lexical form, plus its real path on disk when it is a local folder that exists.</summary>
    private static List<string> RegisteredFolderForms(IEnumerable<string?> dirs)
    {
        var forms = new List<string>();
        foreach (var dir in dirs)
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                continue;
            }

            forms.Add(PathComparison.Normalize(dir));
            try
            {
                if (NativePath.IsLocalDrivePath(dir) && DirectoryExistsSafe(dir) && NativePath.TryGetFinalPath(dir, out _) is { } real)
                {
                    forms.Add(PathComparison.Normalize(real));
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
            {
                // The lexical form is still compared.
            }
        }

        return forms;
    }

    /// <summary>
    /// Right before the move: the path must still have no junction or symbolic link in any component and still resolve
    /// to the real path found by the checks. Returns the change, or null when nothing changed.
    /// </summary>
    private static string? ChangedSinceCheck(string path, string? realPathAtCheck)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return "The folder no longer exists.";
            }

            if (NativePath.FindReparseComponent(path) is { } reparse)
            {
                return $"A junction or symbolic link appeared in the path after the checks: {reparse}";
            }

            var real = NativePath.TryGetFinalPath(path, out var error);
            if (real is null)
            {
                return "The real path of the folder cannot be determined any more: " + error;
            }

            if (realPathAtCheck is null || !string.Equals(PathComparison.Normalize(real), PathComparison.Normalize(realPathAtCheck), StringComparison.OrdinalIgnoreCase))
            {
                return $"The real path of the folder changed after the checks ({realPathAtCheck} -> {real}).";
            }

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
        {
            return "The path could not be checked again right before the move: " + ex.Message;
        }
    }

    /// <summary>
    /// Why the leftovers of <paramref name="game"/> must not be cleaned: the game was undone by a rollback or recovery,
    /// or a rollback or recovery of it failed, or the restore of its replaced entry failed or was skipped (its old
    /// folder may be needed again). Null when none of this is recorded.
    /// </summary>
    private static string? GameUndoneReason(ImportJournal journal, JournalGame game)
    {
        if (game.UndoneAt is not null)
        {
            return "This game was undone by a rollback or recovery; its old folder may be registered again, so it is not cleaned.";
        }

        var prefix = game.InstallationId + ": ";
        foreach (var record in journal.Rollbacks.Concat(journal.Recoveries))
        {
            // Actions on this game; a skipped game (a later import owns it, ...) was not touched by that run.
            var mine = record.Actions
                .Where(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                            && !a.StartsWith(prefix + nameof(RollbackActionKind.SkipGame) + " ", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (mine.Count == 0)
            {
                continue;
            }

            var failedRun = !string.Equals(record.Outcome, nameof(RollbackOutcome.Completed), StringComparison.Ordinal);
            var failedAction = mine.Any(a => a.Contains(" " + nameof(RollbackActionStatus.Failed) + " ", StringComparison.Ordinal));
            var restoreNotDone = mine.Any(a =>
                a.Contains(nameof(RollbackActionKind.RestoreReplacedEntry) + " " + nameof(RollbackActionStatus.Skipped), StringComparison.Ordinal)
                || a.Contains(nameof(RollbackActionKind.RestoreReplacedEntry) + " " + nameof(RollbackActionStatus.Failed), StringComparison.Ordinal));
            if (failedRun || failedAction || restoreNotDone)
            {
                return "A rollback or recovery of this game failed or did not restore its replaced entry; its old folder may be needed again, so it is not cleaned.";
            }
        }

        return null;
    }

    private CleanupItem CheckLeftover(
        string path,
        JournalGame game,
        ImportJournal journal,
        string backupId,
        string? registryProblem,
        IReadOnlyList<string> registeredDirs,
        IReadOnlyList<EpicProcessInfo> processes,
        out string? realPath)
    {
        realPath = null;
        CleanupItem Refuse(CleanupRefusalKind kind, string reason) => new(path, CleanupItemStatus.Refused, kind, reason);

        if (GameUndoneReason(journal, game) is { } undone)
        {
            return Refuse(CleanupRefusalKind.GameUndone, undone);
        }

        if (!NativePath.IsLocalDrivePath(path))
        {
            return Refuse(CleanupRefusalKind.NotLocalPath, "The path is not a local drive path (UNC, device or relative paths are never touched).");
        }

        var full = PathComparison.Normalize(path);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
        {
            return Refuse(CleanupRefusalKind.TooShallow, "The path has no root.");
        }

        var depth = full[root.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).Length;
        if (depth < 2)
        {
            return Refuse(CleanupRefusalKind.TooShallow, depth == 0
                ? "The path is a drive root."
                : "The folder is less than two levels below the drive root.");
        }

        // The path must be the folder of a replaced entry in the journal AND in the byte copy of that entry.
        var confirmed = false;
        var copyDir = _backups.RegistryCopyOf(backupId);
        foreach (var replaced in game.Replaces.Where(r => PathComparison.AreEqual(r.Dir, full)))
        {
            try
            {
                var record = EgiSerializer.ReadFile(Path.Combine(copyDir, replaced.EgiFileName));
                if (PathComparison.AreEqual(record.Dir, full)
                    && Same(record.SandboxId, game.SandboxId)
                    && Same(record.ItemId, game.ItemId)
                    && Same(record.ArtifactId, game.ArtifactId))
                {
                    confirmed = true;
                    break;
                }
            }
            catch (Exception ex) when (ex is EoshFormatException or IOException or UnauthorizedAccessException)
            {
                // Not confirmed by this copy.
            }
        }

        if (!confirmed)
        {
            return Refuse(CleanupRefusalKind.NotConfirmedByBackup, "The folder is not the folder of a replaced entry of this game in both the journal and the backup copy of that entry.");
        }

        if (registryProblem is not null)
        {
            return Refuse(CleanupRefusalKind.RegistryUnavailable, registryProblem);
        }

        if (processes.Count > 0)
        {
            return Refuse(
                CleanupRefusalKind.LauncherRunning,
                "Epic Games Launcher is running (" + string.Join(", ", processes.Select(p => p.Name)) + "); close it completely first.");
        }

        if (!Directory.Exists(full))
        {
            return Refuse(CleanupRefusalKind.DoesNotExist, "The folder does not exist.");
        }

        if (NativePath.FindReparseComponent(full) is { } reparse)
        {
            return Refuse(CleanupRefusalKind.ReparsePoint, $"The path goes through a junction or symbolic link: {reparse}");
        }

        var real = NativePath.TryGetFinalPath(full, out var finalError);
        if (real is null)
        {
            return Refuse(CleanupRefusalKind.CheckFailed, "The real path of the folder cannot be determined: " + finalError);
        }

        foreach (var form in new[] { full, PathComparison.Normalize(real) }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var registered in registeredDirs)
            {
                if (string.Equals(registered, form, StringComparison.OrdinalIgnoreCase)
                    || IsInside(registered, form)
                    || IsInside(form, registered))
                {
                    return Refuse(
                        CleanupRefusalKind.OverlapsRegisteredInstall,
                        CurrentLauncher == LauncherKind.Eglv2
                            ? $"The folder overlaps a folder registered in the launcher's list (or named by a launcher file waiting in Manifests): {registered}"
                            : $"The folder overlaps a folder registered in EOSH: {registered}");
                }
            }
        }

        if (!LooksLikeInstallationOf(full, game))
        {
            return Refuse(
                CleanupRefusalKind.NotConfirmedInstallation,
                "Cannot confirm this folder is the old installation of this game (no readable manifest or .mancpn of it in .egstore); delete it by hand if you are sure.");
        }

        var size = MeasureFolder(full);
        realPath = real;
        return new CleanupItem(full, CleanupItemStatus.Planned) { FileCount = size.FileCount, TotalBytes = size.TotalBytes, CountIsLowerBound = size.IsTruncated };
    }

    /// <summary>
    /// True when <paramref name="folder"/> has an <c>.egstore</c> (not a junction) where a <c>.manifest</c> or
    /// <c>.mancpn</c> (also in <c>.egstore\Pending</c>) can be read and names the game of <paramref name="game"/>.
    /// </summary>
    private static bool LooksLikeInstallationOf(string folder, JournalGame game)
    {
        var egstore = Path.Combine(folder, ".egstore");
        if (!Directory.Exists(egstore) || NativePath.IsReparsePoint(egstore))
        {
            return false;
        }

        var places = new List<string> { egstore };
        var pending = Path.Combine(egstore, "Pending");
        if (Directory.Exists(pending) && !NativePath.IsReparsePoint(pending))
        {
            places.Add(pending);
        }

        var options = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var files = places
            .SelectMany(p => new DirectoryInfo(p).EnumerateFiles("*", options))
            .Where(f => f.Extension.Equals(".mancpn", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".manifest", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.Extension.Equals(".mancpn", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .Take(MaxEvidenceFiles)
            .ToList();
        foreach (var file in files)
        {
            try
            {
                if (file.Extension.Equals(".mancpn", StringComparison.OrdinalIgnoreCase))
                {
                    var mancpn = MancpnSerializer.ReadFile(file.FullName);
                    if (Same(mancpn.AppName, game.ArtifactId)
                        && (string.IsNullOrWhiteSpace(mancpn.CatalogNamespace) || Same(mancpn.CatalogNamespace, game.SandboxId))
                        && (string.IsNullOrWhiteSpace(mancpn.CatalogItemId) || Same(mancpn.CatalogItemId, game.ItemId)))
                    {
                        return true;
                    }
                }
                else
                {
                    var manifest = ManifestReader.ReadFile(file.FullName);
                    if (Same(manifest.CatalogAssetName, game.ArtifactId) || Same(manifest.MetaAppName, game.ArtifactId))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is EoshFormatException or ManifestFormatException or IOException or UnauthorizedAccessException)
            {
                // This file does not confirm anything.
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="inner"/> lies strictly inside <paramref name="outer"/> (both normalized).</summary>
    private static bool IsInside(string inner, string outer)
    {
        var prefix = outer.EndsWith('\\') ? outer : outer + "\\";
        return inner.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
