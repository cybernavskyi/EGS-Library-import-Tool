using System.Globalization;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Importing;

public sealed partial class ImportService
{
    /// <summary>Test hook: called after the pre-change copy is made and before the last checks of a rollback or recovery.</summary>
    internal Action<string>? BeforeUndoApply { get; set; }

    private enum UndoMode
    {
        Rollback,
        Recovery,
    }

    /// <summary>
    /// Undoes what the import <paramref name="backupId"/> wrote, by its journal and the actual state of the disk (the
    /// registry is not overwritten from the backup): entries and <c>.mancpn</c> this import created go to the Recycle
    /// Bin when they are unreadable or still name the planned folder and game; replaced entries are restored when no
    /// other entry of the same game exists; <c>Revision.json</c> gets current number + 1 (or is repaired when it is
    /// unreadable). Works for finished, failed and interrupted imports. Entries of other games, entries a later import
    /// owns and games already undone are never touched. Before any change the current registry is copied into the
    /// backup (<c>pre-rollback-*</c>). With <paramref name="dryRun"/> only the checks and the plan are produced.
    /// <paramref name="progress"/> is told each stage right before it starts, on the calling thread; it only observes
    /// (an exception it throws is ignored).
    /// </summary>
    public RollbackResult Rollback(string backupId, bool dryRun = false, IProgress<RollbackProgress>? progress = null) =>
        Undo(backupId, dryRun, UndoMode.Rollback, progress);

    /// <summary>
    /// Recovers an interrupted import (<see cref="FindIncompleteImports"/>): undoes the game that was being written
    /// (and any game whose entry is unreadable), keeps the games that were imported completely, repairs an unreadable
    /// <c>Revision.json</c>, and marks the journal as finished. Refused for imports that finished normally.
    /// <paramref name="progress"/> is told each stage right before it starts, on the calling thread; it only observes
    /// (an exception it throws is ignored).
    /// </summary>
    public RollbackResult Recover(string backupId, bool dryRun = false, IProgress<RollbackProgress>? progress = null) =>
        Undo(backupId, dryRun, UndoMode.Recovery, progress);

    private RollbackResult Undo(string backupId, bool dryRun, UndoMode mode, IProgress<RollbackProgress>? progress)
    {
        Report(progress, new RollbackProgress(RollbackPhase.Checking));
        if (!BackupStore.IsValidId(backupId))
        {
            return UndoRefused(backupId, mode, RollbackRefusalKind.InvalidBackupId, $"'{backupId}' is not a backup id.");
        }

        if (!Directory.Exists(_backups.FolderOf(backupId)))
        {
            return UndoRefused(backupId, mode, RollbackRefusalKind.BackupNotFound, $"Backup {backupId} does not exist in {_backups.Root}.");
        }

        OperationLock? operationLock = null;
        if (!dryRun)
        {
            operationLock = AcquireLock(out var lockStatus);
            if (operationLock is null)
            {
                return UndoRefused(
                    backupId,
                    mode,
                    lockStatus == OperationLockStatus.Unavailable ? RollbackRefusalKind.LockUnavailable : RollbackRefusalKind.OperationInProgress,
                    OperationLock.Describe(lockStatus));
            }
        }

        try
        {
            return UndoLocked(backupId, dryRun, mode, progress);
        }
        finally
        {
            operationLock?.Dispose();
        }
    }

    private static RollbackResult UndoRefused(string backupId, UndoMode mode, RollbackRefusalKind kind, string message, IReadOnlyList<EpicProcessInfo>? processes = null) => new()
    {
        BackupId = backupId,
        IsRecovery = mode == UndoMode.Recovery,
        Outcome = RollbackOutcome.Refused,
        Refusal = new RollbackRefusal(kind, message) { Processes = processes ?? [] },
    };

    /// <param name="RestoreOnly">A failed game whose changes were undone already: only missing replaced entries are written back.</param>
    private sealed record GameUndoPlan(JournalGame Game, List<RollbackAction> Actions, bool Undoes, bool RestoreOnly = false);

    /// <summary>
    /// A revision number of a readable entry that is more than this above the number in the backup copy is not used
    /// when an unreadable <c>Revision.json</c> is repaired.
    /// </summary>
    internal const long MaxRevisionJump = 1_000_000;

    private RollbackResult UndoLocked(string backupId, bool dryRun, UndoMode mode, IProgress<RollbackProgress>? progress)
    {
        RollbackResult Refuse(RollbackRefusalKind kind, string message, IReadOnlyList<EpicProcessInfo>? processes = null) =>
            UndoRefused(backupId, mode, kind, message, processes);

        var journal = _backups.TryReadJournal(backupId, out var journalError);
        if (journal is null)
        {
            return Refuse(RollbackRefusalKind.JournalInvalid, journalError ?? "The journal cannot be read.");
        }

        if (journal.IsEglv2)
        {
            return UndoEglv2Locked(backupId, journal, dryRun, mode, progress);
        }

        if (!PathComparison.AreEqual(journal.RegistryDirectory, RegistryDir))
        {
            return Refuse(RollbackRefusalKind.RegistryMismatch, $"The backup belongs to another registry folder: {journal.RegistryDirectory}");
        }

        if (mode == UndoMode.Recovery && !journal.IsIncomplete)
        {
            return Refuse(RollbackRefusalKind.NotIncomplete, $"The import of this backup was not interrupted (outcome {journal.Outcome}); use a rollback to undo it.");
        }

        var processes = _services.Launcher.GetRegistryProcesses();
        if (processes.Count > 0)
        {
            return Refuse(
                RollbackRefusalKind.LauncherRunning,
                "Epic Games Launcher is running (" + string.Join(", ", processes.Select(p => p.Name)) + "); close it completely first.",
                processes);
        }

        var copyDir = _backups.RegistryCopyOf(backupId);
        foreach (var file in journal.BackupFiles)
        {
            var path = Path.Combine(copyDir, file.FileName);
            try
            {
                var bytes = BoundedFile.ReadAllBytes(path, EoshRegistryReader.MaxEgiFileSize);
                if (bytes.Length != file.Length || BackupStore.Sha256(bytes) != file.Sha256)
                {
                    return Refuse(RollbackRefusalKind.BackupCorrupt, $"The backup copy of {file.FileName} does not match its checksum.");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Refuse(RollbackRefusalKind.BackupCorrupt, $"The backup copy of {file.FileName} cannot be read: {ex.Message}");
            }
        }

        var snapshot = EoshRegistryReader.Read(RegistryDir);
        if (!snapshot.DirectoryExists || snapshot.DirectoryError is not null)
        {
            return Refuse(RollbackRefusalKind.RegistryUnavailable, snapshot.DirectoryError ?? "The EOSH registry folder was not found.");
        }

        // An unreadable Revision.json (zeros after a crash) is repaired: timestamp of the backup copy,
        // number = the largest known number + 1 (backup copy, readable entries, journals of this tool for this registry).
        EoshRevision? revisionRepair = null;
        var repairWarnings = new List<string>();
        if (snapshot.Revision is null)
        {
            EoshRevision backupRevision;
            try
            {
                backupRevision = EoshRegistryReader.ReadRevisionFile(Path.Combine(copyDir, EpicPaths.RevisionFileName));
            }
            catch (EoshFormatException ex)
            {
                return Refuse(RollbackRefusalKind.RegistryUnavailable, "Revision.json is unreadable and the backup has no readable copy of it: " + ex.Message);
            }

            var max = backupRevision.Number;

            // A number far above the backup copy is not trusted (a forged or broken entry would push the registry to the limit).
            var ceiling = backupRevision.Number > long.MaxValue - MaxRevisionJump ? long.MaxValue : backupRevision.Number + MaxRevisionJump;
            foreach (var entry in snapshot.ValidEntries)
            {
                if (EoshRevision.TryParse(entry.Record!.Revision, out var entryRevision))
                {
                    if (entryRevision.Number > ceiling)
                    {
                        repairWarnings.Add(string.Create(
                            CultureInfo.InvariantCulture,
                            $"Registry entry {Path.GetFileName(entry.FilePath)} has revision number {entryRevision.Number}, more than {MaxRevisionJump} above the backup copy ({backupRevision.Number}); it is not used to repair Revision.json."));
                        continue;
                    }

                    max = Math.Max(max, entryRevision.Number);
                }
            }

            foreach (var number in JournalRevisionNumbers())
            {
                max = Math.Max(max, number);
            }

            if (max == long.MaxValue)
            {
                return Refuse(
                    RollbackRefusalKind.RevisionRepairImpossible,
                    "Revision.json is unreadable and cannot be repaired: the largest known revision number is already the largest possible value.");
            }

            revisionRepair = new EoshRevision(backupRevision.Timestamp, max + 1);
        }

        var laterOwned = LaterImportOwners(backupId, RegistryDir);
        var plans = new List<GameUndoPlan>();
        var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var ownNames = journal.Games.Select(g => g.InstallationId + ".egi").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unreadable = snapshot.Entries
            .Where(e => !e.IsValid && !ownNames.Contains(Path.GetFileName(e.FilePath)))
            .Select(e => Path.GetFileName(e.FilePath))
            .ToList();

        // Pass 1: which games are undone, and which current entries and temporary files are theirs.
        foreach (var game in Enumerable.Reverse(journal.Games))
        {
            var egiPath = Path.Combine(RegistryDir, game.InstallationId + ".egi");
            var entry = snapshot.Entries.FirstOrDefault(e => PathComparison.AreEqual(e.FilePath, egiPath));
            string? skip = null;
            if (game.Status is JournalGameStatus.Planned or JournalGameStatus.NotStarted)
            {
                continue; // nothing of it was written
            }

            if (game.Status == JournalGameStatus.Failed && (game.RollbackProblems.Count == 0 || game.UndoneAt is not null))
            {
                // Its partial changes were undone during the import or by an earlier rollback. The disk is still
                // checked: a replaced entry that is missing now (a Recycle Bin operation that completed late, an undo
                // that reported no problem) is written back in pass 2 when no entry of the game exists.
                if (!laterOwned.Contains(game.InstallationId) && game.Replaces.Count > 0 && Reached(game, ImportStep.RecycleReplacedEntry))
                {
                    plans.Add(new GameUndoPlan(game, [], true, RestoreOnly: true));
                }

                continue;
            }

            if (game.UndoneAt is not null)
            {
                skip = "This game was already undone by an earlier rollback or recovery of this journal.";
            }
            else if (laterOwned.Contains(game.InstallationId))
            {
                skip = "A later import owns this entry; it is left in place.";
            }
            else if (mode == UndoMode.Recovery
                     && game.Status == JournalGameStatus.Imported
                     && (entry is null || (entry.Record is { } r && MatchesPlan(r, game))))
            {
                skip = "This game was imported completely before the interruption; it is kept (a rollback undoes it).";
            }

            if (skip is not null)
            {
                plans.Add(new GameUndoPlan(game, [new RollbackAction(RollbackActionKind.SkipGame, game.Directory, RollbackActionStatus.Skipped, skip)], false));
                continue;
            }

            var actions = new List<RollbackAction>();
            if (Reached(game, ImportStep.RenameEgi))
            {
                if (entry is null)
                {
                    actions.Add(new RollbackAction(RollbackActionKind.RecycleEntry, egiPath, RollbackActionStatus.Skipped, "The entry no longer exists."));
                }
                else if (entry.Record is null)
                {
                    actions.Add(new RollbackAction(RollbackActionKind.RecycleEntry, entry.FilePath, RollbackActionStatus.Planned, "The entry cannot be read; this import created it."));
                    removed.Add(entry.FilePath);
                }
                else if (MatchesPlan(entry.Record, game))
                {
                    actions.Add(new RollbackAction(RollbackActionKind.RecycleEntry, entry.FilePath, RollbackActionStatus.Planned));
                    removed.Add(entry.FilePath);
                }
                else
                {
                    actions.Add(new RollbackAction(RollbackActionKind.RecycleEntry, entry.FilePath, RollbackActionStatus.Skipped, "The file now holds another folder or game; it is left in place."));
                }
            }

            if (Reached(game, ImportStep.WriteEgiTemp))
            {
                AddTempAction(actions, egiPath + DurableFile.TempSuffix, bytes => MatchesPlan(EgiSerializer.Parse(bytes), game));
            }

            plans.Add(new GameUndoPlan(game, actions, true));
        }

        var remaining = snapshot.Entries.Where(e => !removed.Contains(e.FilePath)).ToList();

        // Pass 2: .mancpn and replaced entries, judged against what remains after the removals.
        foreach (var (game, actions, undoes, restoreOnly) in plans)
        {
            if (!undoes)
            {
                continue;
            }

            if (restoreOnly)
            {
                foreach (var replaced in game.Replaces.Where(r => !File.Exists(Path.Combine(RegistryDir, r.EgiFileName))))
                {
                    actions.Add(PlanRestore(game, replaced, copyDir, remaining, removed, unreadable));
                }

                continue;
            }

            var mancpnOurs = game.Status == JournalGameStatus.Imported ? game.MancpnCreated : game.MancpnPlanned && Reached(game, ImportStep.RenameMancpn);
            if (mancpnOurs)
            {
                actions.Add(PlanMancpnRemoval(game, remaining));
            }

            if (game.MancpnPlanned && Reached(game, ImportStep.WriteMancpnTemp))
            {
                AddTempAction(actions, game.MancpnPath + DurableFile.TempSuffix, bytes => MancpnMatches(MancpnSerializer.Parse(bytes), game));
            }

            if (Reached(game, ImportStep.RecycleReplacedEntry))
            {
                foreach (var replaced in game.Replaces)
                {
                    actions.Add(PlanRestore(game, replaced, copyDir, remaining, removed, unreadable));
                }
            }

            if (game.Status != JournalGameStatus.Imported && Reached(game, ImportStep.WriteRevisionTemp))
            {
                var revisionTemp = RevisionPath + DurableFile.TempSuffix;
                if (File.Exists(revisionTemp))
                {
                    actions.Add(new RollbackAction(RollbackActionKind.RecycleTempFile, revisionTemp, RollbackActionStatus.Planned));
                }
            }
        }

        // A game that only gets its disk checked is shown only when a replaced entry is missing.
        plans.RemoveAll(p => p.RestoreOnly && p.Actions.Count == 0);

        var warnings = unreadable.Select(n => $"Registry entry {n} cannot be read and does not belong to this import; it is left untouched.").ToList();
        warnings.AddRange(repairWarnings);

        var anyPlanned = plans.Any(p => p.Actions.Any(a => a.Status == RollbackActionStatus.Planned));
        if (anyPlanned && snapshot.Revision?.Number == long.MaxValue)
        {
            return Refuse(
                RollbackRefusalKind.RevisionRepairImpossible,
                "Revision.json cannot be incremented: the current revision number is already the largest possible value.");
        }

        if (dryRun)
        {
            return new RollbackResult
            {
                BackupId = backupId,
                IsRecovery = mode == UndoMode.Recovery,
                Outcome = RollbackOutcome.DryRun,
                RevisionBefore = snapshot.Revision,
                RevisionAfter = revisionRepair,
                RevisionRepaired = revisionRepair is not null,
                Games = plans.Select(p => new GameRollbackResult(p.Game.Directory, p.Game.Title, p.Game.InstallationId, p.Actions)).ToList(),
                UnreadableRegistryEntries = unreadable,
                Warnings = warnings,
            };
        }

        // Copy of the current registry state, then a last check that nothing changed meanwhile.
        var reports = new UndoReports(progress, plans);
        string? preCopy = null;
        if (anyPlanned || revisionRepair is not null)
        {
            Report(progress, new RollbackProgress(RollbackPhase.CopyingRegistry));
            try
            {
                preCopy = CreatePreChangeCopy(backupId, mode, allowMissingOrOversizedRevision: revisionRepair is not null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BackupFailedException)
            {
                return Refuse(RollbackRefusalKind.SnapshotFailed, "The current registry could not be copied before the changes: " + ex.Message);
            }

            // The first report of the work goes before the last checks: no observer runs between them and the first change.
            reports.SendFirst();
            BeforeUndoApply?.Invoke(preCopy);
            if (_services.Launcher.GetRegistryProcesses() is { Count: > 0 } started)
            {
                return Refuse(RollbackRefusalKind.LauncherRunning, "Epic Games Launcher started meanwhile; close it completely first.", started);
            }

            if (RegistryFingerprint.FromSnapshot(snapshot).DescribeDifference(RegistryFingerprint.Capture(RegistryDir)) is { } difference)
            {
                return Refuse(RollbackRefusalKind.RegistryChanged, $"The EOSH registry changed while the rollback was prepared ({difference}); nothing was changed.");
            }
        }

        // Execute.
        var anyChange = false;
        var anyFailure = false;
        var results = new List<GameRollbackResult>();
        var now = _services.Time.GetLocalNow();
        foreach (var plan in plans)
        {
            var (game, actions, undoes, restoreOnly) = plan;
            reports.Send(plan);
            var done = new List<RollbackAction>();
            var entryFailed = false;
            foreach (var action in actions)
            {
                if (action.Status != RollbackActionStatus.Planned)
                {
                    done.Add(action);
                    continue;
                }

                if (entryFailed)
                {
                    done.Add(action with { Status = RollbackActionStatus.Skipped, Reason = "Skipped because removing the entry failed." });
                    continue;
                }

                reports.Send(action);
                try
                {
                    switch (action.Kind)
                    {
                        case RollbackActionKind.RecycleEntry:
                        case RollbackActionKind.RecycleTempFile:
                            _services.RecycleBin.Recycle(action.Path);
                            break;
                        case RollbackActionKind.RecycleMancpn:
                            if (IsMancpnPathReparsePoint(game.Directory, action.Path))
                            {
                                done.Add(action with
                                {
                                    Status = RollbackActionStatus.Skipped,
                                    Reason = "The game folder, .egstore, or .mancpn is a junction or symbolic link; the .mancpn is left in place.",
                                });
                                continue;
                            }

                            _services.RecycleBin.Recycle(action.Path);
                            break;
                        case RollbackActionKind.RestoreReplacedEntry:
                            RestoreFromBackup(backupId, Path.GetFileName(action.Path));
                            break;
                    }

                    // Temporary files are not seen by EOSH; entries and .mancpn are.
                    anyChange |= action.Kind != RollbackActionKind.RecycleTempFile;
                    done.Add(action with { Status = RollbackActionStatus.Done });
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    var reason = ex.Message;
                    if (ex is RecycleBinException rb && IsUncertain(rb) && action.Kind != RollbackActionKind.RestoreReplacedEntry)
                    {
                        // Never "nothing happened": the disk decides. Gone counts as removed (maybe permanently).
                        var gone = !File.Exists(action.Path) && !Directory.Exists(action.Path);
                        if (gone)
                        {
                            anyChange |= action.Kind != RollbackActionKind.RecycleTempFile;
                            done.Add(action with { Status = RollbackActionStatus.Done, Reason = "Not confirmed: " + UncertainNote(rb, gone: true) });
                            continue;
                        }

                        reason += " Note: " + UncertainNote(rb, gone: false);
                    }

                    anyFailure = true;
                    entryFailed |= action.Kind == RollbackActionKind.RecycleEntry;
                    done.Add(action with { Status = RollbackActionStatus.Failed, Reason = reason });
                }
            }

            // A restore-only game with a replaced entry still missing is not fully undone.
            var fullyUndone = undoes
                              && done.All(a => a.Status != RollbackActionStatus.Failed)
                              && (!restoreOnly || done.All(a => a.Status == RollbackActionStatus.Done));
            if (fullyUndone)
            {
                game.UndoneAt ??= now;
                if (game.Status == JournalGameStatus.Applying)
                {
                    game.Status = JournalGameStatus.Failed;
                    game.Error ??= "The import was interrupted; its changes were undone by a " + (mode == UndoMode.Recovery ? "recovery." : "rollback.");
                }
            }

            results.Add(new GameRollbackResult(game.Directory, game.Title, game.InstallationId, done));
        }

        EoshRevision? revisionAfter = null;
        string? error = null;
        if (revisionRepair is not null || anyChange)
        {
            reports.SendRevision();
            try
            {
                // Current + 1, never the old number: EGS may have changed the registry since the import.
                var next = revisionRepair ?? EoshRegistryReader.ReadRevisionFile(RevisionPath).Next();
                var temp = RevisionPath + DurableFile.TempSuffix;
                if (File.Exists(temp))
                {
                    RecycleTempFile(temp);
                }

                DurableFile.WriteNew(temp, next.ToRevisionFileBytes());
                DurableFile.MoveReplace(temp, RevisionPath);
                revisionAfter = next;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EoshFormatException or OverflowException)
            {
                anyFailure = true;
                error = "Revision.json could not be updated: " + ex.Message;
            }
        }

        Report(progress, new RollbackProgress(RollbackPhase.Finishing));
        if (!anyFailure && journal.IsIncomplete)
        {
            journal.Outcome = journal.Outcome == JournalOutcome.BackingUp ? JournalOutcome.BackupFailed : JournalOutcome.Failed;
            foreach (var game in journal.Games.Where(g => g.Status is JournalGameStatus.Planned))
            {
                game.Status = JournalGameStatus.NotStarted;
            }
        }

        var outcome = anyFailure ? RollbackOutcome.Failed : RollbackOutcome.Completed;
        var record = new JournalRollback
        {
            At = now,
            Outcome = outcome.ToString(),
            Actions = results
                .SelectMany(r => r.Actions.Select(a => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{r.InstallationId}: {a.Kind} {a.Status} {a.Path}{(a.Reason is null ? string.Empty : " - " + a.Reason)}")))
                .Concat(revisionRepair is null ? [] : [string.Create(CultureInfo.InvariantCulture, $"Revision.json repaired: number {revisionRepair.Value.Number}")])
                .ToList(),
            RevisionAfter = revisionAfter.HasValue ? JournalRevision.From(revisionAfter.Value) : null,
        };
        (mode == UndoMode.Recovery ? journal.Recoveries : journal.Rollbacks).Add(record);
        var journalWarnings = new List<string>();
        TryWriteJournal(backupId, journal, journalWarnings);
        if (journalWarnings.Count > 0)
        {
            error = error is null ? journalWarnings[0] : error + " " + journalWarnings[0];
        }

        return new RollbackResult
        {
            BackupId = backupId,
            IsRecovery = mode == UndoMode.Recovery,
            Outcome = outcome,
            RevisionBefore = snapshot.Revision,
            RevisionAfter = revisionAfter,
            RevisionRepaired = revisionRepair is not null && revisionAfter is not null,
            PreRollbackCopyPath = preCopy,
            Games = results,
            UnreadableRegistryEntries = unreadable,
            Warnings = warnings,
            Error = error,
        };
    }

    /// <summary>
    /// Progress reports of the execution of an undo, built in advance in execution order: for every game with at least
    /// one action to run (numbered among themselves; games with nothing to run are not reported) one report, then one
    /// per action to run. <see cref="SendFirst"/> sends the first report of the work ahead of the last checks; every
    /// report is sent at most once.
    /// </summary>
    private sealed class UndoReports
    {
        private readonly IProgress<RollbackProgress>? _progress;
        private readonly List<(object Key, RollbackProgress Report)> _sequence = [];
        private readonly HashSet<object> _sent = new(ReferenceEqualityComparer.Instance);
        private bool _revisionSent;

        public UndoReports(IProgress<RollbackProgress>? progress, IReadOnlyList<GameUndoPlan> plans)
        {
            _progress = progress;
            var working = plans.Where(p => p.Actions.Any(a => a.Status == RollbackActionStatus.Planned)).ToList();
            for (var i = 0; i < working.Count; i++)
            {
                var plan = working[i];
                var game = new RollbackProgress(RollbackPhase.UndoingGame)
                {
                    GameNumber = i + 1,
                    GameCount = working.Count,
                    Directory = plan.Game.Directory,
                    Title = plan.Game.Title,
                    InstallationId = plan.Game.InstallationId,
                };
                _sequence.Add((plan, game));
                foreach (var action in plan.Actions.Where(a => a.Status == RollbackActionStatus.Planned))
                {
                    _sequence.Add((action, game with { Action = action.Kind, Path = action.Path }));
                }
            }
        }

        /// <summary>
        /// The first report of the work: the first game with actions and its first action, or
        /// <see cref="RollbackPhase.UpdatingRevision"/> when no action runs.
        /// </summary>
        public void SendFirst()
        {
            foreach (var (key, _) in _sequence)
            {
                Send(key);
                if (key is RollbackAction)
                {
                    return;
                }
            }

            SendRevision();
        }

        /// <summary>Sends the report of a game plan or an action, unless it has none or was sent already.</summary>
        public void Send(object key)
        {
            foreach (var (k, report) in _sequence)
            {
                if (ReferenceEquals(k, key))
                {
                    if (_sent.Add(key))
                    {
                        Report(_progress, report);
                    }

                    return;
                }
            }
        }

        public void SendRevision()
        {
            if (!_revisionSent)
            {
                _revisionSent = true;
                Report(_progress, new RollbackProgress(RollbackPhase.UpdatingRevision));
            }
        }
    }

    /// <summary>True when the import of <paramref name="game"/> got to <paramref name="step"/> (so its files may exist).</summary>
    private static bool Reached(JournalGame game, ImportStep step) => game.Status switch
    {
        JournalGameStatus.Imported => true,
        JournalGameStatus.Applying => game.Intent is null || game.Intent.Step >= step,
        JournalGameStatus.Failed => game.FailedStep is null || game.FailedStep >= step,
        _ => false,
    };

    private static bool MatchesPlan(EgiRecord record, JournalGame game) =>
        Same(record.InstallationId, game.InstallationId)
        && PathComparison.AreEqual(record.Dir, game.Directory)
        && Same(record.SandboxId, game.SandboxId)
        && Same(record.ItemId, game.ItemId)
        && Same(record.ArtifactId, game.ArtifactId);

    private static bool MancpnMatches(MancpnData data, JournalGame game) =>
        Same(data.CatalogNamespace, game.SandboxId) && Same(data.CatalogItemId, game.ItemId) && Same(data.AppName, game.ArtifactId);

    /// <summary>A temporary file this import may have written: recycled when unreadable or matching the plan.</summary>
    private static void AddTempAction(List<RollbackAction> actions, string path, Func<byte[], bool> matches)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            var bytes = BoundedFile.ReadAllBytes(path, EoshRegistryReader.MaxEgiFileSize);
            bool ours;
            try
            {
                ours = matches(bytes);
            }
            catch (EoshFormatException)
            {
                ours = true; // unreadable (zeros, truncated): written by this import
            }

            actions.Add(ours
                ? new RollbackAction(RollbackActionKind.RecycleTempFile, path, RollbackActionStatus.Planned)
                : new RollbackAction(RollbackActionKind.RecycleTempFile, path, RollbackActionStatus.Skipped, "The temporary file holds another folder or game; it is left in place."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            actions.Add(new RollbackAction(RollbackActionKind.RecycleTempFile, path, RollbackActionStatus.Skipped, "The temporary file cannot be read: " + ex.Message));
        }
    }

    /// <summary>
    /// Revision numbers recorded in the readable journals of this tool for this registry: numbers before and after each
    /// import, numbers of the games that were written, and numbers after each rollback or recovery.
    /// </summary>
    private IEnumerable<long> JournalRevisionNumbers()
    {
        foreach (var (_, journal) in _backups.ListOwn())
        {
            if (!PathComparison.AreEqual(journal.RegistryDirectory, RegistryDir))
            {
                continue;
            }

            if (journal.RevisionBefore is { } before)
            {
                yield return before.Number;
            }

            if (journal.RevisionAfter is { } after)
            {
                yield return after.Number;
            }

            foreach (var game in journal.Games.Where(g => g.Status is not (JournalGameStatus.Planned or JournalGameStatus.NotStarted)))
            {
                yield return game.RevisionNumber;
            }

            foreach (var undo in journal.Rollbacks.Concat(journal.Recoveries))
            {
                if (undo.RevisionAfter is { } undone)
                {
                    yield return undone.Number;
                }
            }
        }
    }

    /// <summary>Installation ids that a later, not undone import of the registry folder <paramref name="registryDirectory"/> wrote.</summary>
    private HashSet<string> LaterImportOwners(string backupId, string registryDirectory)
    {
        var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, other) in _backups.ListOwn())
        {
            if (!BackupStore.IsNewer(id, backupId) || !PathComparison.AreEqual(other.RegistryDirectory, registryDirectory))
            {
                continue;
            }

            foreach (var game in other.Games)
            {
                var wrote = game.Status is JournalGameStatus.Imported or JournalGameStatus.Applying
                            || (game.Status == JournalGameStatus.Failed && game.RollbackProblems.Count > 0);
                if (wrote && game.UndoneAt is null)
                {
                    owned.Add(game.InstallationId);
                }
            }
        }

        return owned;
    }

    /// <summary>
    /// Copies every <c>*.egi</c> and <c>Revision.json</c> into <c>&lt;backup&gt;\pre-rollback-&lt;time&gt;\registry\</c>
    /// (or <c>pre-recovery-</c>), flushed and verified byte by byte. Returns the folder.
    /// </summary>
    private string CreatePreChangeCopy(string backupId, UndoMode mode, bool allowMissingOrOversizedRevision = false)
    {
        var prefix = mode == UndoMode.Recovery ? "pre-recovery-" : "pre-rollback-";
        var stamp = _services.Time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var folder = Path.Combine(_backups.FolderOf(backupId), prefix + stamp);
        for (var n = 2; ; n++)
        {
            try
            {
                DurableFile.CreateNewDirectory(folder);
                break;
            }
            catch (IOException) when ((Directory.Exists(folder) || File.Exists(folder)) && n < 1000)
            {
                folder = Path.Combine(_backups.FolderOf(backupId), string.Create(CultureInfo.InvariantCulture, $"{prefix}{stamp}-{n}"));
            }
        }

        var registryCopy = Path.Combine(folder, BackupStore.RegistryFolderName);
        DurableFile.CreateNewDirectory(registryCopy);
        CopyRegistry(registryCopy, allowMissingOrOversizedRevision);
        return folder;
    }

    private static bool IsMancpnPathReparsePoint(string gameDirectory, string mancpnPath)
    {
        var egstore = Path.GetDirectoryName(mancpnPath);
        return NativePath.IsReparsePoint(gameDirectory)
               || (egstore is not null && NativePath.IsReparsePoint(egstore))
               || NativePath.IsReparsePoint(mancpnPath);
    }

    private static RollbackAction PlanMancpnRemoval(JournalGame game, IReadOnlyList<EgiEntry> remaining)
    {
        var path = game.MancpnPath;
        if (IsMancpnPathReparsePoint(game.Directory, path))
        {
            return new RollbackAction(
                RollbackActionKind.RecycleMancpn,
                path,
                RollbackActionStatus.Skipped,
                "The game folder, .egstore, or .mancpn is a junction or symbolic link; the .mancpn is left in place.");
        }

        if (!File.Exists(path))
        {
            return new RollbackAction(RollbackActionKind.RecycleMancpn, path, RollbackActionStatus.Skipped, "The .mancpn no longer exists.");
        }

        if (remaining.Any(e => e.Record is { } r && PathComparison.AreEqual(r.Dir, game.Directory)))
        {
            return new RollbackAction(RollbackActionKind.RecycleMancpn, path, RollbackActionStatus.Skipped, "A registry entry still uses this folder; the .mancpn is kept.");
        }

        try
        {
            var data = MancpnSerializer.ReadFile(path);
            if (!MancpnMatches(data, game))
            {
                return new RollbackAction(RollbackActionKind.RecycleMancpn, path, RollbackActionStatus.Skipped, "The .mancpn now names another catalog item; it is kept.");
            }
        }
        catch (EoshFormatException)
        {
            return new RollbackAction(RollbackActionKind.RecycleMancpn, path, RollbackActionStatus.Planned, "The .mancpn cannot be read; this import created it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RollbackAction(RollbackActionKind.RecycleMancpn, path, RollbackActionStatus.Skipped, "The .mancpn cannot be opened; it is kept: " + ex.Message);
        }

        return new RollbackAction(RollbackActionKind.RecycleMancpn, path, RollbackActionStatus.Planned);
    }

    private RollbackAction PlanRestore(
        JournalGame game,
        JournalReplacedEntry replaced,
        string copyDir,
        IReadOnlyList<EgiEntry> remaining,
        IReadOnlySet<string> removed,
        IReadOnlyList<string> foreignUnreadable)
    {
        var target = Path.Combine(RegistryDir, replaced.EgiFileName);
        if (!File.Exists(Path.Combine(copyDir, replaced.EgiFileName)))
        {
            return new RollbackAction(RollbackActionKind.RestoreReplacedEntry, target, RollbackActionStatus.Skipped, "The backup has no copy of this entry.");
        }

        if (remaining.Any(e => PathComparison.AreEqual(e.FilePath, target)) || (File.Exists(target) && !removed.Contains(target)))
        {
            return new RollbackAction(RollbackActionKind.RestoreReplacedEntry, target, RollbackActionStatus.Skipped, "An entry with this name exists now.");
        }

        if (foreignUnreadable.Count > 0)
        {
            return new RollbackAction(
                RollbackActionKind.RestoreReplacedEntry,
                target,
                RollbackActionStatus.Skipped,
                $"The registry has unreadable entries that do not belong to this import ({string.Join(", ", foreignUnreadable)}); one of them may be another entry of this game, so the old entry is not restored.");
        }

        if (remaining.Any(e => e.Record is { } r && Same(r.SandboxId, game.SandboxId) && Same(r.ItemId, game.ItemId) && Same(r.ArtifactId, game.ArtifactId)))
        {
            return new RollbackAction(RollbackActionKind.RestoreReplacedEntry, target, RollbackActionStatus.Skipped, "Another entry of the same game is registered now; the old entry is not restored.");
        }

        return new RollbackAction(RollbackActionKind.RestoreReplacedEntry, target, RollbackActionStatus.Planned);
    }
}
