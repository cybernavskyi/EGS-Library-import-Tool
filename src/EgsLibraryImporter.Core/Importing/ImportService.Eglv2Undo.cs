using System.Globalization;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>
/// Rollback and recovery of an import for the new launcher, game by game. While the launcher has not imported an
/// <c>.item</c>, the <c>.item</c> (and the <c>.mancpn</c> the import created) goes to the Recycle Bin. A game whose
/// <c>.item</c> the launcher took (the file is gone from the <c>Manifests</c> folder and the game is in
/// <c>installations.jsonl</c>) is kept and reported: the program never writes the launcher's list, and removing the game
/// in the launcher would delete its files. When the launcher took every game, the rollback is refused.
/// </summary>
public sealed partial class ImportService
{
    private RollbackResult UndoEglv2Locked(string backupId, ImportJournal journal, bool dryRun, UndoMode mode, IProgress<RollbackProgress>? progress)
    {
        RollbackResult Refuse(RollbackRefusalKind kind, string message, IReadOnlyList<EpicProcessInfo>? processes = null) =>
            UndoRefused(backupId, mode, kind, message, processes) with { Launcher = LauncherKind.Eglv2 };

        if (ManifestsDir is not { } manifests || !PathComparison.AreEqual(journal.RegistryDirectory, manifests))
        {
            return Refuse(RollbackRefusalKind.RegistryMismatch, $"The backup belongs to another launcher folder: {journal.RegistryDirectory}");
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
            try
            {
                var bytes = BoundedFile.ReadAllBytes(Path.Combine(copyDir, file.FileName), Eglv2InstallationsReader.MaxFileSize);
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

        // Whether the launcher took an .item is decided by its list: without a readable list nothing is undone.
        if (CurrentLauncher != LauncherKind.Eglv2)
        {
            return Refuse(RollbackRefusalKind.RegistryUnavailable, "The new launcher's data folder was not found.");
        }

        var snapshot = Eglv2SnapshotReader.Read(_settings.Paths);
        if (!snapshot.IsReadable)
        {
            return Refuse(RollbackRefusalKind.RegistryUnavailable, snapshot.Error ?? "The new launcher's state cannot be read.");
        }

        var laterOwned = LaterImportOwners(backupId, manifests);
        var plans = new List<GameUndoPlan>();
        var taken = new List<GameRollbackResult>();
        var removedItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var game in Enumerable.Reverse(journal.Games))
        {
            if (game.Status is JournalGameStatus.Planned or JournalGameStatus.NotStarted)
            {
                continue; // nothing of it was written
            }

            if (game.Status == JournalGameStatus.Failed && (game.RollbackProblems.Count == 0 || game.UndoneAt is not null))
            {
                continue; // undone during the import or by an earlier rollback; nothing is restored for the new launcher
            }

            var item = ClassifyItem(game, snapshot);
            string? skip = null;
            if (game.UndoneAt is not null)
            {
                skip = "This game was already undone by an earlier rollback or recovery of this journal.";
            }
            else if (laterOwned.Contains(game.InstallationId))
            {
                skip = "A later import owns this launcher file; it is left in place.";
            }
            else if (item == ItemState.InLauncher)
            {
                // The launcher has the game: it is kept, the other games are still undone.
                skip = "The launcher already imported this game; it is kept (the program does not remove games from the launcher).";
                if (mode == UndoMode.Rollback)
                {
                    taken.Add(new GameRollbackResult(
                        game.Directory,
                        game.Title,
                        game.InstallationId,
                        [new RollbackAction(RollbackActionKind.SkipGame, game.Directory, RollbackActionStatus.Skipped, skip)]));
                }
            }
            else if (mode == UndoMode.Recovery && game.Status == JournalGameStatus.Imported && item is ItemState.Ours or ItemState.Gone)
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
                switch (item)
                {
                    case ItemState.Ours:
                        actions.Add(new RollbackAction(RollbackActionKind.RecycleEntry, game.EgiPath, RollbackActionStatus.Planned));
                        removedItems.Add(game.EgiPath);
                        break;
                    case ItemState.Foreign:
                        actions.Add(new RollbackAction(RollbackActionKind.RecycleEntry, game.EgiPath, RollbackActionStatus.Skipped, "The launcher file now holds another folder or game; it is left in place."));
                        break;
                    case ItemState.Unopenable:
                        actions.Add(new RollbackAction(RollbackActionKind.RecycleEntry, game.EgiPath, RollbackActionStatus.Skipped, "The launcher file cannot be opened; it is left in place."));
                        break;
                    default:
                        actions.Add(new RollbackAction(RollbackActionKind.RecycleEntry, game.EgiPath, RollbackActionStatus.Skipped, "The launcher file no longer exists."));
                        break;
                }
            }

            if (Reached(game, ImportStep.WriteEgiTemp))
            {
                AddTempAction(actions, game.EgiPath + DurableFile.TempSuffix, bytes => ItemBytesAreOurs(bytes, game));
            }

            plans.Add(new GameUndoPlan(game, actions, true));
        }

        // .mancpn and temporary .mancpn files, judged against the launcher's list and the .item files that remain.
        foreach (var (game, actions, undoes, _) in plans)
        {
            if (!undoes)
            {
                continue;
            }

            var mancpnOurs = game.Status == JournalGameStatus.Imported ? game.MancpnCreated : game.MancpnPlanned && Reached(game, ImportStep.RenameMancpn);
            if (mancpnOurs)
            {
                actions.Add(PlanMancpnRemovalEglv2(game, snapshot, removedItems));
            }

            if (game.MancpnPlanned && Reached(game, ImportStep.WriteMancpnTemp))
            {
                AddTempAction(actions, game.MancpnPath + DurableFile.TempSuffix, bytes => MancpnMatches(MancpnSerializer.Parse(bytes), game));
            }
        }

        // The launcher took some games and nothing of the others is left to undo: refused, not "completed" with no action.
        var anyPlanned = plans.Any(p => p.Actions.Any(a => a.Status == RollbackActionStatus.Planned));
        if (taken.Count > 0 && !anyPlanned)
        {
            var message = $"The launcher already imported {string.Join(", ", taken.Select(t => t.Title ?? t.Directory))}; the program does not undo that. Removing the game in the launcher would delete its files."
                          + (plans.Any(p => p.Undoes) ? " Nothing else of this import is left to undo." : string.Empty);
            return Refuse(RollbackRefusalKind.AlreadyInLauncher, message) with
            {
                Refusal = new RollbackRefusal(RollbackRefusalKind.AlreadyInLauncher, message) { GamesInLauncher = taken },
            };
        }

        var unreadable = snapshot.PendingItems
            .Where(i => !i.IsReadable && !removedItems.Contains(i.FilePath))
            .Select(i => Path.GetFileName(i.FilePath))
            .ToList();
        var warnings = unreadable.Select(n => $"The launcher file {n} cannot be read and does not belong to this import; it is left untouched.").ToList();

        if (dryRun)
        {
            return new RollbackResult
            {
                BackupId = backupId,
                IsRecovery = mode == UndoMode.Recovery,
                Launcher = LauncherKind.Eglv2,
                Outcome = RollbackOutcome.DryRun,
                Games = plans.Select(p => new GameRollbackResult(p.Game.Directory, p.Game.Title, p.Game.InstallationId, p.Actions)).ToList(),
                GamesInLauncher = taken,
                UnreadableRegistryEntries = unreadable,
                Warnings = warnings,
            };
        }

        var reports = new UndoReports(progress, plans);
        if (anyPlanned)
        {
            // The first report of the work goes before the last checks: no observer runs between them and the first change.
            reports.SendFirst();
            BeforeUndoApply?.Invoke(_backups.FolderOf(backupId));
            if (_services.Launcher.GetRegistryProcesses() is { Count: > 0 } started)
            {
                return Refuse(RollbackRefusalKind.LauncherRunning, "Epic Games Launcher started meanwhile; close it completely first.", started);
            }

            if (Eglv2Fingerprint.FromSnapshot(snapshot).DescribeDifference(Eglv2Fingerprint.Capture(_settings.Paths)) is { } difference)
            {
                return Refuse(RollbackRefusalKind.RegistryChanged, $"The new launcher's state changed while the rollback was prepared ({difference}); nothing was changed.");
            }
        }

        var anyFailure = false;
        var results = new List<GameRollbackResult>();
        var now = _services.Time.GetLocalNow();
        foreach (var plan in plans)
        {
            var (game, actions, undoes, _) = plan;
            reports.Send(plan);
            var done = new List<RollbackAction>();
            var itemFailed = false;
            foreach (var action in actions)
            {
                if (action.Status != RollbackActionStatus.Planned)
                {
                    done.Add(action);
                    continue;
                }

                if (itemFailed)
                {
                    done.Add(action with { Status = RollbackActionStatus.Skipped, Reason = "Skipped because removing the launcher file failed." });
                    continue;
                }

                reports.Send(action);
                try
                {
                    if (action.Kind == RollbackActionKind.RecycleMancpn && IsMancpnPathReparsePoint(game.Directory, action.Path))
                    {
                        done.Add(action with
                        {
                            Status = RollbackActionStatus.Skipped,
                            Reason = "The game folder, .egstore, or .mancpn is a junction or symbolic link; the .mancpn is left in place.",
                        });
                        continue;
                    }

                    _services.RecycleBin.Recycle(action.Path);
                    done.Add(action with { Status = RollbackActionStatus.Done });
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    var reason = ex.Message;
                    if (ex is RecycleBinException rb && IsUncertain(rb))
                    {
                        var gone = !File.Exists(action.Path) && !Directory.Exists(action.Path);
                        if (gone)
                        {
                            done.Add(action with { Status = RollbackActionStatus.Done, Reason = "Not confirmed: " + UncertainNote(rb, gone: true) });
                            continue;
                        }

                        reason += " Note: " + UncertainNote(rb, gone: false);
                    }

                    anyFailure = true;
                    itemFailed |= action.Kind == RollbackActionKind.RecycleEntry;
                    done.Add(action with { Status = RollbackActionStatus.Failed, Reason = reason });
                }
            }

            if (undoes && done.All(a => a.Status != RollbackActionStatus.Failed))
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
        (mode == UndoMode.Recovery ? journal.Recoveries : journal.Rollbacks).Add(new JournalRollback
        {
            At = now,
            Outcome = outcome.ToString(),
            Actions = results
                .SelectMany(r => r.Actions.Select(a => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{r.InstallationId}: {a.Kind} {a.Status} {a.Path}{(a.Reason is null ? string.Empty : " - " + a.Reason)}")))
                .ToList(),
        });
        var journalWarnings = new List<string>();
        TryWriteJournal(backupId, journal, journalWarnings);

        return new RollbackResult
        {
            BackupId = backupId,
            IsRecovery = mode == UndoMode.Recovery,
            Launcher = LauncherKind.Eglv2,
            Outcome = outcome,
            Games = results,
            GamesInLauncher = taken,
            UnreadableRegistryEntries = unreadable,
            Warnings = warnings,
            Error = journalWarnings.Count > 0 ? journalWarnings[0] : null,
        };
    }

    private enum ItemState
    {
        /// <summary>The <c>.item</c> is in the <c>Manifests</c> folder with exactly the bytes this import wrote.</summary>
        Ours,

        /// <summary>A file with this name holds something else.</summary>
        Foreign,

        /// <summary>A file with this name exists but cannot be read.</summary>
        Unopenable,

        /// <summary>The file is gone and the launcher lists this game in this folder: the launcher imported it.</summary>
        InLauncher,

        /// <summary>The file is gone and the launcher does not list this game in this folder.</summary>
        Gone,
    }

    private static ItemState ClassifyItem(JournalGame game, Eglv2Snapshot snapshot)
    {
        if (File.Exists(game.EgiPath))
        {
            try
            {
                var bytes = BoundedFile.ReadAllBytes(game.EgiPath, ItemSerializer.MaxFileSize);
                return string.Equals(BackupStore.Sha256(bytes), game.ItemSha256, StringComparison.OrdinalIgnoreCase) ? ItemState.Ours : ItemState.Foreign;
            }
            catch (FileTooLargeException)
            {
                return ItemState.Foreign;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ItemState.Unopenable;
            }
        }

        return snapshot.Installations.Find(game.InstallationId) is { } live
               && PathComparison.AreEqual(live.Dir, game.Directory)
               && Same(live.Namespace, game.SandboxId)
               && Same(live.ItemId, game.ItemId)
               && Same(live.ArtifactId, game.ArtifactId)
            ? ItemState.InLauncher
            : ItemState.Gone;
    }

    /// <summary>A temporary <c>.item</c> of this import: its exact bytes, or a file that does not parse (cut short by a crash).</summary>
    private static bool ItemBytesAreOurs(byte[] bytes, JournalGame game) =>
        string.Equals(BackupStore.Sha256(bytes), game.ItemSha256, StringComparison.OrdinalIgnoreCase)
        || ItemMatches(ItemSerializer.Parse(bytes), game);

    /// <summary>The created <c>.mancpn</c> is kept while the launcher lists the folder or another <c>.item</c> names it.</summary>
    private static RollbackAction PlanMancpnRemovalEglv2(JournalGame game, Eglv2Snapshot snapshot, IReadOnlySet<string> removedItems)
    {
        if (snapshot.Installations.Installations.Any(i => PathComparison.AreEqual(i.Dir, game.Directory)))
        {
            return new RollbackAction(RollbackActionKind.RecycleMancpn, game.MancpnPath, RollbackActionStatus.Skipped, "The launcher lists this folder; the .mancpn is kept.");
        }

        if (snapshot.PendingItems.Any(i => !removedItems.Contains(i.FilePath) && (i.Item is null || PathComparison.AreEqual(i.Item.InstallLocation, game.Directory))))
        {
            return new RollbackAction(
                RollbackActionKind.RecycleMancpn,
                game.MancpnPath,
                RollbackActionStatus.Skipped,
                "Another launcher file in the Manifests folder names this folder or cannot be read; the .mancpn is kept.");
        }

        return PlanMancpnRemoval(game, []);
    }
}
