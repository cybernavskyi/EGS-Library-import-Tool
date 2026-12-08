using System.Globalization;
using System.Security;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>Verification of a written game found a difference to the plan.</summary>
public sealed class ImportVerificationException(string message) : Exception(message);

/// <summary>An Epic process started or the registry changed while a game was being written; that game is undone.</summary>
public sealed class ImportInterruptedException(string message) : Exception(message);

/// <summary>
/// Writes the EOSH registry: import (with backup), rollback of an import, recovery of an interrupted import and
/// cleanup of replaced installations. Every removal goes to the Recycle Bin; nothing is deleted permanently.
/// Writing operations hold an inter-process lock per registry folder.
/// </summary>
public sealed partial class ImportService
{
    /// <summary>Largest number of file system entries counted when a leftover folder is measured.</summary>
    public const int MaxLeftoverEntries = 200_000;

    private readonly ImportSettings _settings;
    private readonly ImportServices _services;
    private readonly BackupStore _backups;

    public ImportService(ImportSettings settings, ImportServices services)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings.Paths);
        if (settings.BackupsToKeep < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "BackupsToKeep must be at least 1.");
        }

        _settings = settings;
        _services = services;
        _backups = new BackupStore(settings.BackupRoot);
    }

    /// <summary>Test hook: called before every write step (after the intent is in the journal); may throw to simulate a failure.</summary>
    internal Action<ImportStep, string>? FaultInjection { get; set; }

    /// <summary>Test hook: called right after the I/O of every write step; may throw to simulate a failure after the change.</summary>
    internal Action<ImportStep, string>? FaultInjectionAfter { get; set; }

    /// <summary>Test seam: creates or opens the named operation mutex (default: the real global mutex).</summary>
    internal Func<string, Mutex>? MutexFactory { get; set; }

    private OperationLock? AcquireLock(out OperationLockStatus status) => OperationLock.TryAcquire(RegistryDir, out status, MutexFactory);

    public string BackupRoot => _backups.Root;

    private string RegistryDir => _settings.Paths.EoshInstalledItemsDir;

    private string RevisionPath => _settings.Paths.EoshRevisionFilePath;

    /// <summary>Backups, newest first, with a short summary of each journal.</summary>
    public IReadOnlyList<BackupInfo> ListBackups() => _backups.List();

    /// <summary>
    /// Imports of this registry that did not reach a final state (the process ended during the backup or while
    /// writing): candidates for <see cref="Recover"/>. Only backups made by this tool are considered.
    /// </summary>
    public IReadOnlyList<BackupInfo> FindIncompleteImports()
    {
        // With the new launcher its Manifests folder is the registry folder of the journals.
        var registry = CurrentRegistryDir;
        var ids = _backups.ListOwn()
            .Where(o => o.Journal.IsIncomplete && PathComparison.AreEqual(o.Journal.RegistryDirectory, registry))
            .Select(o => o.Id)
            .ToHashSet(StringComparer.Ordinal);
        return _backups.List().Where(b => ids.Contains(b.Id)).ToList();
    }

    /// <summary>
    /// Backup folders of this tool's shape (not a junction, with a <c>registry</c> copy) whose journal is missing,
    /// unreadable or invalid: an import may have been interrupted there, but which registry it changed is unknown.
    /// They block imports until the user inspects them and dismisses them (<see cref="DismissBackup"/>); they are never
    /// repaired or rotated automatically.
    /// </summary>
    public IReadOnlyList<BackupInfo> FindPossiblyInterruptedImports()
    {
        var ids = _backups.ListPossiblyInterrupted().Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
        return _backups.List().Where(b => ids.Contains(b.Id)).ToList();
    }

    /// <summary>
    /// Runs the checks, makes the backup and writes the games of <paramref name="plan"/> one by one.
    /// Stops at the first failing game after undoing that game's partial changes. <paramref name="progress"/> is told
    /// each stage right before it starts, on the calling thread; it only observes (an exception it throws is ignored).
    /// </summary>
    public ImportResult Import(ImportPlan plan, IProgress<ImportProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Launcher == LauncherKind.Eglv2)
        {
            return ImportEglv2(plan, progress);
        }

        if (!PathComparison.AreEqual(plan.RegistryDirectory, RegistryDir))
        {
            throw new ArgumentException("The plan was built for another registry folder.", nameof(plan));
        }

        Report(progress, new ImportProgress(ImportPhase.Checking));
        var results = plan.Rejected
            .Select(r => new GameImportResult
            {
                Directory = r.Directory,
                Title = r.Title,
                Status = GameImportStatus.Rejected,
                RejectionKind = r.Kind,
                Reason = r.Reason,
            })
            .ToList();

        var operationLock = AcquireLock(out var lockStatus);
        if (operationLock is null)
        {
            return Refuse(
                plan,
                results,
                lockStatus == OperationLockStatus.Unavailable ? ImportRefusalKind.LockUnavailable : ImportRefusalKind.OperationInProgress,
                OperationLock.Describe(lockStatus),
                plan.Games);
        }

        try
        {
            return ImportLocked(plan, results, progress);
        }
        finally
        {
            operationLock.Dispose();
        }
    }

    private ImportResult Refuse(
        ImportPlan plan,
        List<GameImportResult> results,
        ImportRefusalKind kind,
        string message,
        IReadOnlyList<PlannedGame> games,
        IReadOnlyList<EpicProcessInfo>? processes = null,
        string? backupId = null) => new()
    {
        Outcome = ImportOutcome.Refused,
        Refusal = new ImportRefusal(kind, message) { Processes = processes ?? [] },
        BackupId = backupId,
        BackupPath = backupId is null ? null : _backups.FolderOf(backupId),
        RevisionBefore = plan.BaseRevision,
        Games = results.Concat(games.Select(g => NotStarted(g, "Import refused: " + message, backupId))).ToList(),
    };

    private ImportResult ImportLocked(ImportPlan plan, List<GameImportResult> results, IProgress<ImportProgress>? progress)
    {
        // Checks right before writing.
        var processes = _services.Launcher.GetRegistryProcesses();
        if (processes.Count > 0)
        {
            return Refuse(
                plan,
                results,
                ImportRefusalKind.LauncherRunning,
                "Epic Games Launcher is running (" + string.Join(", ", processes.Select(p => p.Name)) + "); close it completely first.",
                plan.Games,
                processes);
        }

        if (RefuseForEarlierImports(plan, results) is { } earlier)
        {
            return earlier;
        }

        if (plan.Fingerprint.DescribeDifference(RegistryFingerprint.Capture(RegistryDir)) is { } difference)
        {
            return Refuse(plan, results, ImportRefusalKind.RegistryChanged, $"The EOSH registry changed since the scan ({difference}); rescan.", plan.Games);
        }

        var accessError = WriteAccessProbe.CanCreateFiles(RegistryDir)
                          ?? WriteAccessProbe.CanReplaceFile(RevisionPath)
                          ?? WriteAccessProbe.CanCreateSubdirectories(_backups.Root);
        if (accessError is not null)
        {
            return Refuse(plan, results, ImportRefusalKind.NotWritable, accessError, plan.Games);
        }

        var warnings = new List<string>();
        var unreadable = UnreadableEntryNames(EoshRegistryReader.Read(RegistryDir));
        warnings.AddRange(unreadable.Select(n => $"Registry entry {n} cannot be read; it is left untouched."));

        var accepted = new List<PlannedGame>();
        foreach (var game in plan.Games)
        {
            var (checkedGame, kind, reason) = CheckGame(game);
            if (checkedGame is null)
            {
                results.Add(new GameImportResult
                {
                    Directory = game.Directory,
                    Title = game.Title,
                    InstallationId = game.InstallationId,
                    Status = GameImportStatus.Rejected,
                    RejectionKind = kind,
                    Reason = reason,
                });
            }
            else
            {
                accepted.Add(checkedGame);
            }
        }

        if (accepted.Count == 0)
        {
            return new ImportResult
            {
                Outcome = ImportOutcome.NothingToImport,
                RevisionBefore = plan.BaseRevision,
                Games = results,
                UnreadableRegistryEntries = unreadable,
                Warnings = warnings,
            };
        }

        var games = ImportPlanner.Renumber(accepted, plan.BaseRevision);

        // Backup before any write.
        string backupId;
        ImportJournal journal;
        Report(progress, new ImportProgress(ImportPhase.CreatingBackup));
        try
        {
            (backupId, journal) = CreateBackup(plan, games);
        }
        catch (BackupFailedException ex)
        {
            return Refuse(plan, results, ex.Kind, ex.Message, games, backupId: ex.BackupId) with { UnreadableRegistryEntries = unreadable, Warnings = warnings };
        }

        var recycledTemps = new List<string>();
        Report(progress, new ImportProgress(ImportPhase.RecyclingTempFiles));
        try
        {
            RecycleTempFiles(games, recycledTemps, warnings);
        }
        catch (IOException ex)
        {
            journal.RecycledTempFiles = recycledTemps;
            journal.Outcome = JournalOutcome.Failed;
            journal.Warnings.Add("Temporary files of an earlier run could not be moved to the Recycle Bin: " + ex.Message);
            foreach (var jg in journal.Games)
            {
                jg.Status = JournalGameStatus.NotStarted;
            }

            TryWriteJournal(backupId, journal, warnings);
            var refused = Refuse(plan, results, ImportRefusalKind.TempCleanupFailed, "Temporary files of an earlier run could not be moved to the Recycle Bin: " + ex.Message, games, backupId: backupId);
            return refused with { RecycledTempFiles = recycledTemps, Warnings = warnings, UnreadableRegistryEntries = unreadable };
        }

        journal.RecycledTempFiles = recycledTemps;
        journal.Outcome = JournalOutcome.Applying;
        try
        {
            _backups.WriteJournal(backupId, journal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing is written to the registry without a journal that says so.
            journal.Outcome = JournalOutcome.Failed;
            foreach (var jg in journal.Games)
            {
                jg.Status = JournalGameStatus.NotStarted;
            }

            TryWriteJournal(backupId, journal, warnings);
            var refused = Refuse(plan, results, ImportRefusalKind.JournalWriteFailed, "The journal could not be written: " + ex.Message, games, backupId: backupId);
            return refused with { RecycledTempFiles = recycledTemps, Warnings = warnings, UnreadableRegistryEntries = unreadable };
        }

        var expected = plan.Fingerprint;
        var failed = false;
        for (var i = 0; i < games.Count; i++)
        {
            var game = games[i];
            var journalGame = journal.Games[i];
            if (failed)
            {
                journalGame.Status = JournalGameStatus.NotStarted;
                results.Add(NotStarted(game, "Not started because an earlier game failed.", backupId));
                continue;
            }

            var gameProgress = new ImportProgress(ImportPhase.WritingGame)
            {
                GameNumber = i + 1,
                GameCount = games.Count,
                Directory = game.Directory,
                Title = game.Title,
            };
            Report(progress, gameProgress);

            // Right before each game: the launcher must still be closed and the registry unchanged.
            var running = _services.Launcher.GetRegistryProcesses();
            var changed = running.Count > 0
                ? "An Epic process started during the import (" + string.Join(", ", running.Select(p => p.Name)) + ")."
                : expected.DescribeDifference(RegistryFingerprint.Capture(RegistryDir)) is { } diff
                    ? $"The EOSH registry changed during the import ({diff})."
                    : null;
            if (changed is not null)
            {
                journalGame.Status = JournalGameStatus.NotStarted;
                journalGame.Error = changed;
                results.Add(NotStarted(game, changed + " Nothing of this game was written.", backupId));
                warnings.Add(changed);
                failed = true;
                continue;
            }

            var result = ApplyGame(game, backupId, journal, journalGame, warnings, progress, gameProgress);
            results.Add(result);
            failed = result.Status == GameImportStatus.Failed;
            if (!failed)
            {
                expected = RegistryFingerprint.Capture(RegistryDir);
            }
        }

        EoshRevision? after = null;
        Report(progress, new ImportProgress(ImportPhase.Finishing));
        try
        {
            after = EoshRegistryReader.ReadRevisionFile(RevisionPath);
            journal.RevisionAfter = JournalRevision.From(after.Value);
        }
        catch (EoshFormatException ex)
        {
            warnings.Add("Revision.json could not be read after the import: " + ex.Message);
        }

        journal.Outcome = failed ? JournalOutcome.Failed : JournalOutcome.Completed;
        journal.Warnings.AddRange(warnings);
        TryWriteJournal(backupId, journal, warnings);
        if (!failed)
        {
            Report(progress, new ImportProgress(ImportPhase.RotatingBackups));
            var retention = ApplyRetention(backupId).ToList();
            if (retention.Count > 0)
            {
                warnings.AddRange(retention);
                journal.Warnings.AddRange(retention);
                TryWriteJournal(backupId, journal, warnings);
            }
        }

        return new ImportResult
        {
            Outcome = failed ? ImportOutcome.Failed : ImportOutcome.Completed,
            BackupId = backupId,
            BackupPath = _backups.FolderOf(backupId),
            RevisionBefore = plan.BaseRevision,
            RevisionAfter = after,
            Games = results,
            RecycledTempFiles = recycledTemps,
            UnreadableRegistryEntries = unreadable,
            Warnings = warnings,
        };
    }

    /// <summary>An interrupted import, or a backup folder without a usable journal, blocks every new import.</summary>
    private ImportResult? RefuseForEarlierImports(ImportPlan plan, List<GameImportResult> results)
    {
        var incomplete = FindIncompleteImports();
        if (incomplete.Count > 0)
        {
            var ids = incomplete.Select(b => b.Id).ToList();
            return Refuse(
                    plan,
                    results,
                    ImportRefusalKind.IncompleteImportPending,
                    $"An earlier import was interrupted ({string.Join(", ", ids)}); recover it first.",
                    plan.Games)
                with { IncompleteBackupIds = ids };
        }

        var possiblyInterrupted = _backups.ListPossiblyInterrupted();
        if (possiblyInterrupted.Count > 0)
        {
            var ids = possiblyInterrupted.Select(b => b.Id).ToList();
            var first = possiblyInterrupted[0];
            return Refuse(
                    plan,
                    results,
                    ImportRefusalKind.PossiblyInterruptedImport,
                    $"Backup folder {_backups.FolderOf(first.Id)} has a registry copy but no usable journal ({first.Error}); an earlier import may have been interrupted there"
                    + (ids.Count > 1 ? $" (also: {string.Join(", ", ids.Skip(1))})" : string.Empty)
                    + $". Check the registry and that folder; if nothing is left to undo, dismiss that backup folder (it is moved to the Recycle Bin).",
                    plan.Games)
                with { PossiblyInterruptedBackupIds = ids };
        }

        return null;
    }

    private static IReadOnlyList<string> UnreadableEntryNames(EoshRegistrySnapshot snapshot) =>
        snapshot.Entries.Where(e => !e.IsValid).Select(e => Path.GetFileName(e.FilePath)).ToList();

    private static GameImportResult NotStarted(PlannedGame game, string reason, string? backupId) => new()
    {
        Directory = game.Directory,
        Title = game.Title,
        InstallationId = game.InstallationId,
        Status = GameImportStatus.NotStarted,
        Reason = reason,
        BackupId = backupId,
    };

    /// <summary>Per-game checks right before writing. Returns the game (with the final <c>.mancpn</c> action) or the rejection.</summary>
    private (PlannedGame? Game, ImportRejectionKind Kind, string Reason) CheckGame(PlannedGame game, bool eglv2 = false)
    {
        var draft = game.Draft;
        if (!Identifiers.IsInstallationId(game.InstallationId)
            || !Identifiers.IsCatalogId(draft.SandboxId)
            || !Identifiers.IsCatalogId(draft.ItemId)
            || !Identifiers.IsCatalogId(draft.ArtifactId)
            || !MancpnSerializer.CanSerialize(draft.ToMancpnData()))
        {
            return (null, ImportRejectionKind.InvalidIdentifier, "The installation id or a catalog id has an unsupported format.");
        }

        try
        {
            var manifest = new FileInfo(game.ManifestPath);
            if (!manifest.Exists)
            {
                return (null, ImportRejectionKind.ManifestMissing, $"The manifest no longer exists: {game.ManifestPath}");
            }

            if (manifest.Length != game.ManifestLength || manifest.LastWriteTimeUtc != game.ManifestLastWriteTimeUtc)
            {
                return (null, ImportRejectionKind.ManifestChanged, $"The manifest changed since the scan; rescan: {game.ManifestPath}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return (null, ImportRejectionKind.ManifestMissing, $"The manifest cannot be read: {ex.Message}");
        }

        var egstore = Path.GetDirectoryName(game.MancpnPath)!;
        if (NativePath.IsReparsePoint(game.Directory) || NativePath.IsReparsePoint(egstore))
        {
            return (null, ImportRejectionKind.ReparsePoint, "The game folder or its .egstore is a junction or symbolic link.");
        }

        if (eglv2 && File.Exists(game.EgiPath))
        {
            // Never overwritten: an .item with this name waits for the launcher (ours from an earlier run, or another one).
            return (null, ImportRejectionKind.TargetEntryExists, $"The launcher's Manifests folder already has {Path.GetFileName(game.EgiPath)}.");
        }

        if (!eglv2 && File.Exists(game.EgiPath) && !game.Replaces.Any(r => PathComparison.AreEqual(r.EgiFilePath, game.EgiPath)))
        {
            return EoshRegistryReader.ReadEntry(game.EgiPath).IsValid
                ? (null, ImportRejectionKind.TargetEntryExists, $"The registry already has {Path.GetFileName(game.EgiPath)}.")
                : (null, ImportRejectionKind.TargetEntryUnreadable, $"The registry has an unreadable {Path.GetFileName(game.EgiPath)}; if an interrupted import left it, run the recovery of that import.");
        }

        if (WriteAccessProbe.CanCreateFiles(egstore) is { } noCreate)
        {
            return (null, ImportRejectionKind.NotWritable, noCreate);
        }

        if (!File.Exists(game.MancpnPath))
        {
            return (game with { MancpnBytes = game.MancpnBytes ?? MancpnSerializer.Serialize(draft.ToMancpnData()), RecyclesUnreadableMancpn = false }, default, string.Empty);
        }

        MancpnData? existing = null;
        try
        {
            existing = MancpnSerializer.ReadFile(game.MancpnPath);
        }
        catch (EoshFormatException)
        {
            existing = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return (null, ImportRejectionKind.UnreadableMancpn, $"The existing .mancpn cannot be read: {ex.Message}");
        }

        if (existing is not null)
        {
            var matches = Same(existing.CatalogNamespace, draft.SandboxId) && Same(existing.CatalogItemId, draft.ItemId) && Same(existing.AppName, draft.ArtifactId);
            if (existing.IsComplete && matches)
            {
                return (game with { MancpnBytes = null, RecyclesUnreadableMancpn = false }, default, string.Empty);
            }

            var agrees = (string.IsNullOrWhiteSpace(existing.CatalogNamespace) || Same(existing.CatalogNamespace, draft.SandboxId))
                         && (string.IsNullOrWhiteSpace(existing.CatalogItemId) || Same(existing.CatalogItemId, draft.ItemId))
                         && (string.IsNullOrWhiteSpace(existing.AppName) || Same(existing.AppName, draft.ArtifactId));
            if (existing.IsComplete || !agrees)
            {
                return (null, ImportRejectionKind.ForeignMancpn, $"The existing .mancpn names another catalog item ({existing.AppName}); it is never overwritten.");
            }
        }

        // Unreadable (garbage, zeros, truncated) or empty: it goes to the Recycle Bin and a new one is written.
        if (WriteAccessProbe.CanDeleteFile(game.MancpnPath) is { } noDelete)
        {
            return (null, ImportRejectionKind.NotWritable, "The unreadable .mancpn cannot be moved to the Recycle Bin: " + noDelete);
        }

        return (game with { MancpnBytes = MancpnSerializer.Serialize(draft.ToMancpnData()), RecyclesUnreadableMancpn = true }, default, string.Empty);
    }

    private (string BackupId, ImportJournal Journal) CreateBackup(ImportPlan plan, IReadOnlyList<PlannedGame> games)
    {
        var now = _services.Time.GetLocalNow();
        string id;
        try
        {
            id = _backups.CreateFolder(now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BackupFailedException(ImportRefusalKind.BackupFailed, null, "The backup folder cannot be created: " + ex.Message);
        }

        var journal = new ImportJournal
        {
            BackupId = id,
            CreatedAt = now,
            AppVersion = _settings.AppVersion,
            RegistryDirectory = RegistryDir,
            RevisionBefore = JournalRevision.From(plan.BaseRevision),
            Outcome = JournalOutcome.BackingUp,
            Games = games.Select(ToJournalGame).ToList(),
        };

        try
        {
            _backups.WriteJournal(id, journal);
            journal.BackupFiles = CopyRegistry(_backups.RegistryCopyOf(id));

            if (plan.Fingerprint.DescribeDifference(RegistryFingerprint.Capture(RegistryDir)) is { } difference)
            {
                throw new BackupFailedException(ImportRefusalKind.RegistryChanged, id, $"The EOSH registry changed during the backup ({difference}); rescan.");
            }

            _backups.WriteJournal(id, journal);
            return (id, journal);
        }
        catch (Exception ex) when (ex is BackupFailedException or IOException or UnauthorizedAccessException)
        {
            var failure = ex as BackupFailedException
                          ?? new BackupFailedException(ImportRefusalKind.BackupFailed, id, "The backup failed: " + ex.Message);
            failure = failure.BackupId is null ? new BackupFailedException(failure.Kind, id, failure.Message) : failure;
            journal.Outcome = JournalOutcome.BackupFailed;
            foreach (var jg in journal.Games)
            {
                jg.Status = JournalGameStatus.NotStarted;
            }

            journal.Warnings.Add(failure.Message);
            TryWriteJournal(id, journal, []);
            throw failure;
        }
    }

    /// <summary>
    /// Copies every <c>*.egi</c> and <c>Revision.json</c> of the registry into <paramref name="copyDir"/> (new files,
    /// flushed), then re-reads the copies and compares them byte by byte with the originals.
    /// </summary>
    /// <exception cref="BackupFailedException">A copy does not match.</exception>
    private List<JournalBackupFile> CopyRegistry(string copyDir, bool allowMissingOrOversizedRevision = false)
    {
        var sources = Directory.EnumerateFiles(RegistryDir, "*.egi", SearchOption.TopDirectoryOnly)
            .Where(f => string.Equals(Path.GetExtension(f), ".egi", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Append(RevisionPath)
            .ToList();
        var files = new List<JournalBackupFile>();
        var copied = new List<(string Source, int Limit)>();
        foreach (var source in sources)
        {
            var isRevision = source == RevisionPath;
            var limit = isRevision ? EoshRegistryReader.MaxRevisionFileSize : EoshRegistryReader.MaxEgiFileSize;
            byte[] bytes;
            try
            {
                bytes = BoundedFile.ReadAllBytes(source, limit);
            }
            catch (Exception ex) when (isRevision && allowMissingOrOversizedRevision && ex is FileNotFoundException or FileTooLargeException)
            {
                continue;
            }

            var name = Path.GetFileName(source);
            DurableFile.WriteNew(Path.Combine(copyDir, name), bytes);
            files.Add(new JournalBackupFile { FileName = name, Length = bytes.Length, Sha256 = BackupStore.Sha256(bytes) });
            copied.Add((source, limit));
        }

        foreach (var (source, limit) in copied)
        {
            var copy = BoundedFile.ReadAllBytes(Path.Combine(copyDir, Path.GetFileName(source)), limit);
            var original = BoundedFile.ReadAllBytes(source, limit);
            if (!copy.AsSpan().SequenceEqual(original))
            {
                throw new BackupFailedException(ImportRefusalKind.BackupFailed, null, $"The backup copy of {Path.GetFileName(source)} does not match the original.");
            }
        }

        return files;
    }

    private static JournalGame ToJournalGame(PlannedGame game) => new()
    {
        Directory = game.Directory,
        Title = game.Title,
        InstallationId = game.InstallationId,
        SandboxId = game.Draft.SandboxId,
        ItemId = game.Draft.ItemId,
        ArtifactId = game.Draft.ArtifactId,
        EgiPath = game.EgiPath,
        RevisionNumber = game.Revision.Number,
        MancpnPath = game.MancpnPath,
        MancpnPlanned = game.WritesMancpn,
        Replaces = game.Replaces.Select(r => new JournalReplacedEntry
        {
            EgiFileName = Path.GetFileName(r.EgiFilePath),
            InstallationId = r.InstallationId,
            Dir = r.Dir,
            State = r.State,
            DirExisted = r.DirExists,
        }).ToList(),
    };

    /// <summary>Moves <c>*.egsli-tmp</c> left by an earlier failed run (registry folder and the games' <c>.egstore</c>) to the Recycle Bin.</summary>
    private void RecycleTempFiles(IReadOnlyList<PlannedGame> games, List<string> recycled, List<string> warnings, string? registryFolder = null)
    {
        var folders = new List<string> { registryFolder ?? RegistryDir };
        folders.AddRange(games.Select(g => Path.GetDirectoryName(g.MancpnPath)!).Distinct(StringComparer.OrdinalIgnoreCase));
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(folder, "*" + DurableFile.TempSuffix, SearchOption.TopDirectoryOnly)
                         .Where(f => f.EndsWith(DurableFile.TempSuffix, StringComparison.OrdinalIgnoreCase))
                         .ToList())
            {
                try
                {
                    _services.RecycleBin.Recycle(file);
                }
                catch (RecycleBinException ex) when (IsUncertain(ex) && !File.Exists(file))
                {
                    // The temporary file is gone, but not with a confirmed Recycle Bin item.
                    warnings.Add($"{file}: {UncertainNote(ex, gone: true)}");
                }
                catch (RecycleBinException ex) when (IsUncertain(ex))
                {
                    // Still there, but the operation may complete later: the import is refused with that note.
                    throw new IOException($"{file}: {UncertainNote(ex, gone: false)}", ex);
                }

                recycled.Add(file);
            }
        }
    }

    private sealed class GameProgress
    {
        public bool RecycledUnreadableMancpn { get; set; }

        public string? MancpnTemp { get; set; }

        public bool MancpnCreated { get; set; }

        public string? EgiTemp { get; set; }

        public bool EgiCreated { get; set; }

        public List<ReplacedEntry> Recycled { get; } = [];

        /// <summary>The first replaced entry was about to go to the Recycle Bin: from here on replaced entries may be missing.</summary>
        public bool RecycleStarted { get; set; }

        /// <summary>Problems found while writing (before the undo), reported with the undo problems.</summary>
        public List<string> Problems { get; } = [];

        /// <summary>Notes found while writing (before the undo), reported with the undo warnings.</summary>
        public List<string> Warnings { get; } = [];

        public string? RevisionTemp { get; set; }

        public bool RevisionReplaced { get; set; }
    }

    private GameImportResult ApplyGame(
        PlannedGame game,
        string backupId,
        ImportJournal journal,
        JournalGame journalGame,
        List<string> warnings,
        IProgress<ImportProgress>? reporter,
        ImportProgress gameProgress)
    {
        GameImportResult Failed(ImportStep? step, string error, IReadOnlyList<string> problems, IReadOnlyList<string>? undoWarnings = null)
        {
            journalGame.Status = JournalGameStatus.Failed;
            journalGame.FailedStep = step;
            journalGame.Error = error;
            journalGame.RollbackProblems = problems.ToList();
            journalGame.Warnings = undoWarnings?.ToList() ?? [];
            journalGame.MancpnCreated = false;
            journalGame.CreatedFiles = [];
            journalGame.RecycledFiles = [];
            journalGame.Leftovers = [];
            TryWriteJournal(backupId, journal, warnings);
            return new GameImportResult
            {
                Directory = game.Directory,
                Title = game.Title,
                InstallationId = game.InstallationId,
                Status = GameImportStatus.Failed,
                FailedStep = step,
                Reason = error,
                RevisionNumber = game.Revision.Number,
                RollbackProblems = problems,
                Warnings = undoWarnings ?? [],
                BackupId = backupId,
            };
        }

        byte[] revisionBefore;
        try
        {
            revisionBefore = BoundedFile.ReadAllBytes(RevisionPath, EoshRegistryReader.MaxRevisionFileSize);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Failed(null, "Revision.json cannot be read: " + ex.Message, []);
        }

        var start = RegistryFingerprint.Capture(RegistryDir);
        var touched = game.Replaces.Select(r => Path.GetFileName(r.EgiFilePath)).Append(Path.GetFileName(game.EgiPath)).ToList();
        var gameWarnings = new List<string>();

        void Announce(ImportStep step, string path) => Report(reporter, gameProgress with { Step = step, Path = path });

        // The step is announced first, unless the caller announced it already before the checks that guard it.
        void Begin(ImportStep step, string path, bool announced = false)
        {
            if (!announced)
            {
                Announce(step, path);
            }

            journalGame.Intent = new JournalIntent { Step = step, Path = path };
            _backups.WriteJournal(backupId, journal);
            Hook(step, path);
        }

        void Done(ImportStep step, string path) => FaultInjectionAfter?.Invoke(step, path);

        var progress = new GameProgress();
        ImportStep step = ImportStep.WriteEgiTemp;
        journalGame.Status = JournalGameStatus.Applying;
        try
        {
            if (game.RecyclesUnreadableMancpn && File.Exists(game.MancpnPath))
            {
                step = ImportStep.RecycleUnreadableMancpn;
                Begin(step, game.MancpnPath);
                try
                {
                    _services.RecycleBin.Recycle(game.MancpnPath);
                }
                catch (RecycleBinException ex) when (IsUncertain(ex))
                {
                    // Not "nothing happened": the file may be gone already or may go later.
                    var gone = !File.Exists(game.MancpnPath);
                    progress.RecycledUnreadableMancpn = gone;
                    journalGame.RecycledUnreadableMancpn = gone;
                    progress.Warnings.Add($"The unreadable {Path.GetFileName(game.MancpnPath)}: {UncertainNote(ex, gone)}");
                    throw;
                }

                progress.RecycledUnreadableMancpn = true;
                journalGame.RecycledUnreadableMancpn = true;
                gameWarnings.Add($"The unreadable {Path.GetFileName(game.MancpnPath)} was moved to the Recycle Bin and a new one was written.");
                Done(step, game.MancpnPath);
            }

            if (game.MancpnBytes is { } mancpn)
            {
                var temp = game.MancpnPath + DurableFile.TempSuffix;
                step = ImportStep.WriteMancpnTemp;
                Begin(step, temp);
                progress.MancpnTemp = temp;
                DurableFile.WriteNew(temp, mancpn);
                Done(step, temp);

                step = ImportStep.RenameMancpn;
                Begin(step, game.MancpnPath);
                DurableFile.MoveNoOverwrite(temp, game.MancpnPath);
                progress.MancpnTemp = null;
                progress.MancpnCreated = true;
                Done(step, game.MancpnPath);
            }

            var egiTemp = game.EgiPath + DurableFile.TempSuffix;
            step = ImportStep.WriteEgiTemp;
            Begin(step, egiTemp);
            progress.EgiTemp = egiTemp;
            DurableFile.WriteNew(egiTemp, game.EgiBytes);
            Done(step, egiTemp);

            // Replaced entries go first: one of them may have the target name (same installation id, moved folder).
            foreach (var replaced in game.Replaces)
            {
                step = ImportStep.RecycleReplacedEntry;
                Begin(step, replaced.EgiFilePath);
                progress.RecycleStarted = true;
                try
                {
                    _services.RecycleBin.Recycle(replaced.EgiFilePath);
                }
                catch (Exception ex) when (IsHandled(ex))
                {
                    // Whatever the Recycle Bin reported, the undo below decides by the disk whether the entry is back.
                    var name = Path.GetFileName(replaced.EgiFilePath);
                    progress.Problems.Add($"Moving the replaced entry {name} to the Recycle Bin failed ({KindOf(ex)}): {ex.Message}");
                    if (ex is RecycleBinException rb && IsUncertain(rb))
                    {
                        progress.Warnings.Add($"The replaced entry {name}: {UncertainNote(rb, !File.Exists(replaced.EgiFilePath))}");
                    }

                    throw;
                }

                progress.Recycled.Add(replaced);
                Done(step, replaced.EgiFilePath);
            }

            step = ImportStep.RenameEgi;
            Begin(step, game.EgiPath);
            DurableFile.MoveNoOverwrite(egiTemp, game.EgiPath);
            progress.EgiTemp = null;
            progress.EgiCreated = true;
            Done(step, game.EgiPath);

            var revisionTemp = RevisionPath + DurableFile.TempSuffix;
            step = ImportStep.WriteRevisionTemp;
            Begin(step, revisionTemp);
            progress.RevisionTemp = revisionTemp;
            DurableFile.WriteNew(revisionTemp, game.Revision.ToRevisionFileBytes());
            Done(step, revisionTemp);

            step = ImportStep.ReplaceRevision;

            // Announced before the last check: no observer runs between that check and the replacement.
            Announce(step, RevisionPath);
            EnsureUnchanged(start, touched, revisionBefore);
            Begin(step, RevisionPath, announced: true);
            DurableFile.MoveReplace(revisionTemp, RevisionPath);
            progress.RevisionTemp = null;
            progress.RevisionReplaced = true;
            Done(step, RevisionPath);

            step = ImportStep.Verify;
            Begin(step, game.EgiPath);
            Verify(game);
            Done(step, game.EgiPath);

            var created = new List<string>();
            if (progress.MancpnCreated)
            {
                created.Add(game.MancpnPath);
            }

            created.Add(game.EgiPath);
            var leftovers = game.Replaces
                .Where(r => NativePath.IsLocalDrivePath(r.Dir) && DirectoryExistsSafe(r.Dir))
                .Select(r => MeasureFolder(r.Dir))
                .ToList();

            journalGame.Status = JournalGameStatus.Imported;
            journalGame.Intent = null;
            journalGame.MancpnCreated = progress.MancpnCreated;
            journalGame.CreatedFiles = created;
            journalGame.RecycledFiles = progress.Recycled.Select(r => r.EgiFilePath).ToList();
            journalGame.Leftovers = leftovers
                .Select(l => new JournalLeftover { Path = l.Path, FileCount = l.FileCount, TotalBytes = l.TotalBytes, IsLowerBound = l.IsTruncated })
                .ToList();

            // The game counts as imported only once the journal says so.
            step = ImportStep.RecordResult;
            Announce(step, _backups.JournalOf(backupId));
            Hook(step, _backups.JournalOf(backupId));
            _backups.WriteJournal(backupId, journal);

            return new GameImportResult
            {
                Directory = game.Directory,
                Title = game.Title,
                InstallationId = game.InstallationId,
                Status = GameImportStatus.Imported,
                RevisionNumber = game.Revision.Number,
                CreatedFiles = created,
                RecycledFiles = journalGame.RecycledFiles,
                Leftovers = leftovers,
                BackupId = backupId,
                Warnings = gameWarnings,
            };
        }
        catch (Exception ex) when (IsHandled(ex))
        {
            Report(reporter, gameProgress with { Phase = ImportPhase.UndoingGame });
            var (problems, undoWarnings) = UndoGame(backupId, progress, game, revisionBefore);
            return Failed(step, ex.Message, problems, undoWarnings);
        }
    }

    /// <summary>Right before <c>Revision.json</c> is replaced: no Epic process and no foreign change of the registry.</summary>
    private void EnsureUnchanged(RegistryFingerprint start, IReadOnlyCollection<string> touched, byte[] revisionBefore)
    {
        var running = _services.Launcher.GetRegistryProcesses();
        if (running.Count > 0)
        {
            throw new ImportInterruptedException("An Epic process started during the import (" + string.Join(", ", running.Select(p => p.Name)) + ").");
        }

        var current = RegistryFingerprint.Capture(RegistryDir);
        if (current.RevisionBytes is null || !current.RevisionBytes.AsSpan().SequenceEqual(revisionBefore))
        {
            throw new ImportInterruptedException("Revision.json changed during the import.");
        }

        if (start.DescribeDifference(current, touched) is { } difference)
        {
            throw new ImportInterruptedException($"The EOSH registry changed during the import ({difference}).");
        }
    }

    private void Verify(PlannedGame game)
    {
        var egi = BoundedFile.ReadAllBytes(game.EgiPath, EoshRegistryReader.MaxEgiFileSize);
        if (!egi.AsSpan().SequenceEqual(game.EgiBytes))
        {
            throw new ImportVerificationException($"{Path.GetFileName(game.EgiPath)} on disk differs from the planned entry.");
        }

        var record = EgiSerializer.Parse(egi);
        if (!Same(record.InstallationId, game.InstallationId) || record.Revision != game.Revision.ToRevisionString())
        {
            throw new ImportVerificationException($"{Path.GetFileName(game.EgiPath)} does not parse to the planned entry.");
        }

        var revision = EoshRegistryReader.ReadRevisionFile(RevisionPath);
        if (revision != game.Revision)
        {
            throw new ImportVerificationException(string.Create(
                CultureInfo.InvariantCulture,
                $"Revision.json holds number {revision.Number}, expected {game.Revision.Number}."));
        }

        var mancpn = MancpnSerializer.ReadFile(game.MancpnPath);
        if (!Same(mancpn.CatalogNamespace, game.Draft.SandboxId) || !Same(mancpn.CatalogItemId, game.Draft.ItemId) || !Same(mancpn.AppName, game.Draft.ArtifactId))
        {
            throw new ImportVerificationException(".mancpn does not name the imported game.");
        }

        foreach (var replaced in game.Replaces)
        {
            if (!PathComparison.AreEqual(replaced.EgiFilePath, game.EgiPath) && File.Exists(replaced.EgiFilePath))
            {
                throw new ImportVerificationException($"The replaced entry {Path.GetFileName(replaced.EgiFilePath)} is still present.");
            }
        }
    }

    /// <summary>
    /// Undoes the partial changes of one failed game, newest change first; the created entry is removed before the
    /// replaced entries are restored (one of them may have the same name). Replaced entries are judged by the disk, not
    /// by what the Recycle Bin reported: once their recycling started, every replaced entry that is not in the registry
    /// is written back from the backup (new file, never overwriting). Returns problems and notes, if any.
    /// </summary>
    private (List<string> Problems, List<string> Warnings) UndoGame(string backupId, GameProgress progress, PlannedGame game, byte[] revisionBefore)
    {
        var problems = new List<string>(progress.Problems);
        var warnings = new List<string>(progress.Warnings);

        if (progress.RevisionTemp is { } revisionTemp)
        {
            TryRecycleIfExists(revisionTemp, problems, warnings);
        }

        if (progress.RevisionReplaced)
        {
            try
            {
                var temp = RevisionPath + DurableFile.TempSuffix;
                TryRecycleIfExists(temp, problems, warnings);
                DurableFile.WriteNew(temp, revisionBefore);
                DurableFile.MoveReplace(temp, RevisionPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add("Revision.json could not be restored: " + ex.Message);
            }
        }

        if (progress.EgiTemp is { } egiTemp)
        {
            TryRecycleIfExists(egiTemp, problems, warnings);
        }

        if (progress.EgiCreated)
        {
            TryRecycleIfExists(game.EgiPath, problems, warnings);
        }

        if (progress.RecycleStarted)
        {
            for (var i = game.Replaces.Count - 1; i >= 0; i--)
            {
                var replaced = game.Replaces[i];
                var name = Path.GetFileName(replaced.EgiFilePath);
                if (File.Exists(replaced.EgiFilePath))
                {
                    continue; // still in place (or the created entry with this name could not be removed)
                }

                try
                {
                    RestoreFromBackup(backupId, name);
                    if (!progress.Recycled.Contains(replaced))
                    {
                        warnings.Add($"The replaced entry {name} was not in the registry after the failure; it was restored from the backup.");
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"The replaced entry {name} could not be restored from the backup: {ex.Message}");
                }
            }
        }

        if (progress.MancpnTemp is { } mancpnTemp)
        {
            TryRecycleIfExists(mancpnTemp, problems, warnings);
        }

        if (progress.MancpnCreated)
        {
            TryRecycleIfExists(game.MancpnPath, problems, warnings);
        }

        if (progress.RecycledUnreadableMancpn)
        {
            // A note, not a problem: the game itself is fully undone.
            warnings.Add($"The unreadable {Path.GetFileName(game.MancpnPath)} that was replaced stays in the Recycle Bin.");
        }

        return (problems, warnings);
    }

    /// <summary>Writes the backup copy of a registry file back (new file only, never overwriting).</summary>
    private void RestoreFromBackup(string backupId, string fileName)
    {
        var bytes = BoundedFile.ReadAllBytes(Path.Combine(_backups.RegistryCopyOf(backupId), fileName), EoshRegistryReader.MaxEgiFileSize);
        var target = Path.Combine(RegistryDir, fileName);
        var temp = target + DurableFile.TempSuffix;
        if (File.Exists(temp))
        {
            RecycleTempFile(temp);
        }

        DurableFile.WriteNew(temp, bytes);
        try
        {
            DurableFile.MoveNoOverwrite(temp, target);
        }
        catch (IOException)
        {
            if (File.Exists(temp))
            {
                try
                {
                    RecycleTempFile(temp);
                }
                catch (IOException)
                {
                    // The original failure is the one reported.
                }
            }

            throw;
        }
    }

    /// <summary>
    /// Moves a temporary file of this tool to the Recycle Bin. When the Recycle Bin reports an uncertain outcome
    /// (<see cref="RecycleBinErrorKind.Timeout"/>, <see cref="RecycleBinErrorKind.DeletedUnconfirmed"/>), the disk decides:
    /// a file that is gone counts as removed; one that is still there is an error.
    /// </summary>
    private void RecycleTempFile(string path)
    {
        try
        {
            _services.RecycleBin.Recycle(path);
        }
        catch (RecycleBinException ex) when (IsUncertain(ex) && !File.Exists(path) && !Directory.Exists(path))
        {
            // Gone: our own temporary file, nothing to restore.
        }
    }

    private void TryRecycleIfExists(string path, List<string> problems, List<string> warnings)
    {
        try
        {
            if (File.Exists(path) || Directory.Exists(path))
            {
                _services.RecycleBin.Recycle(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var gone = !File.Exists(path) && !Directory.Exists(path);
            if (ex is RecycleBinException rb && IsUncertain(rb))
            {
                // The disk decides: a file of this import that is gone is removed (maybe permanently); one still there may go later.
                warnings.Add($"{path}: {UncertainNote(rb, gone)}");
                if (gone)
                {
                    return;
                }
            }

            problems.Add($"{path} could not be moved to the Recycle Bin ({KindOf(ex)}): {ex.Message}");
        }
    }

    /// <summary>The Recycle Bin outcome is not known: the object may be gone already or may go later.</summary>
    internal static bool IsUncertain(RecycleBinException ex) =>
        ex.Kind is RecycleBinErrorKind.Timeout or RecycleBinErrorKind.DeletedUnconfirmed;

    internal static string UncertainNote(RecycleBinException ex, bool gone) => ex.Kind == RecycleBinErrorKind.Timeout
        ? gone
            ? "the Recycle Bin operation timed out and the object is gone now; it was possibly moved to the Recycle Bin (or deleted without confirmation)."
            : "the Recycle Bin operation timed out; the object is still in place but may still be moved to the Recycle Bin later."
        : "the object was removed without a confirmed Recycle Bin item; it was possibly moved to the Recycle Bin or deleted permanently.";

    private static string KindOf(Exception ex) => ex is RecycleBinException rb ? rb.Kind.ToString() : ex.GetType().Name;

    /// <summary>
    /// Keeps the newest <see cref="ImportSettings.BackupsToKeep"/> finished backups of this tool and moves older ones to
    /// the Recycle Bin. Folders that are not backups of this tool, and interrupted imports, are never counted or moved.
    /// </summary>
    private IEnumerable<string> ApplyRetention(string currentId)
    {
        var warnings = new List<string>();
        IReadOnlyList<(string Id, ImportJournal Journal)> own;
        try
        {
            own = _backups.ListOwn();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add("Old backups could not be listed: " + ex.Message);
            return warnings;
        }

        foreach (var (id, _) in own.Where(o => o.Id != currentId && !o.Journal.IsIncomplete).Skip(_settings.BackupsToKeep - 1))
        {
            try
            {
                _services.RecycleBin.Recycle(_backups.FolderOf(id));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add(ex is RecycleBinException rb && IsUncertain(rb)
                    ? $"Old backup {id}: {UncertainNote(rb, !Directory.Exists(_backups.FolderOf(id)))}"
                    : $"Old backup {id} could not be moved to the Recycle Bin: {ex.Message}");
            }
        }

        return warnings;
    }

    private void TryWriteJournal(string backupId, ImportJournal journal, List<string> warnings)
    {
        try
        {
            _backups.WriteJournal(backupId, journal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add("The journal could not be updated: " + ex.Message);
        }
    }

    private void Hook(ImportStep step, string path) => FaultInjection?.Invoke(step, path);

    /// <summary>
    /// Tells <paramref name="progress"/> what is about to happen. Progress only observes: whatever it throws is ignored,
    /// so the operation runs exactly as without it.
    /// </summary>
    private static void Report<T>(IProgress<T>? progress, T value)
    {
        if (progress is null)
        {
            return;
        }

        try
        {
            progress.Report(value);
        }
        catch (Exception)
        {
            // An observer's failure never changes the operation.
        }
    }

    private static bool IsHandled(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or EoshFormatException or ImportVerificationException
            or ImportInterruptedException or SecurityException;

    /// <summary>
    /// Counts files and bytes of a local folder, without following junctions, and stops after
    /// <paramref name="maxEntries"/> entries (then the numbers are lower bounds). Never throws.
    /// </summary>
    internal static LeftoverFolder MeasureFolder(string path, int maxEntries = MaxLeftoverEntries)
    {
        if (!NativePath.IsLocalDrivePath(path))
        {
            return new LeftoverFolder(path, 0, 0) { IsTruncated = true };
        }

        var count = 0;
        var entries = 0;
        long bytes = 0;
        var truncated = false;
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };
            foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
            {
                if (++entries > maxEntries)
                {
                    truncated = true;
                    break;
                }

                if (info is FileInfo file)
                {
                    count++;
                    bytes += file.Length;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Partial numbers are still useful as a suggestion.
            truncated = true;
        }

        return new LeftoverFolder(path, count, bytes) { IsTruncated = truncated };
    }

    internal static bool DirectoryExistsSafe(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return Directory.Exists(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private sealed class BackupFailedException(ImportRefusalKind kind, string? backupId, string message) : Exception(message)
    {
        public ImportRefusalKind Kind { get; } = kind;

        public string? BackupId { get; } = backupId;
    }
}
