using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>
/// Import for the new launcher (eglv2): every game gets an <c>.item</c> file in the launcher's <c>Manifests</c> folder
/// (plus the <c>.mancpn</c>, as for EOSH); the launcher imports the files when it starts. The launcher's
/// <c>installations.jsonl</c> is only read and copied into the backup, never written.
/// </summary>
public sealed partial class ImportService
{
    private string? ManifestsDir => _settings.Paths.LauncherManifestsDir;

    /// <summary>Test hook: called with the path of the backup copy of <c>installations.jsonl</c> right after it is written.</summary>
    internal Action<string>? AfterInstallationsCopy { get; set; }

    /// <summary>The launcher found now (it may change between operations: the new launcher removes EOSH when it migrates).</summary>
    private LauncherKind CurrentLauncher => _settings.Paths.DetectLauncher();

    /// <summary>The registry folder of the journals of the launcher found now: EOSH, or the new launcher's <c>Manifests</c> folder.</summary>
    private string CurrentRegistryDir => CurrentLauncher == LauncherKind.Eglv2 && ManifestsDir is { } manifests ? manifests : RegistryDir;

    private ImportResult ImportEglv2(ImportPlan plan, IProgress<ImportProgress>? progress)
    {
        if (ManifestsDir is not { } manifests || !PathComparison.AreEqual(plan.RegistryDirectory, manifests) || plan.Eglv2Fingerprint is null)
        {
            throw new ArgumentException("The plan was built for another launcher folder.", nameof(plan));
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

        // One lock per Epic installation, whichever launcher is used.
        var operationLock = AcquireLock(out var lockStatus);
        if (operationLock is null)
        {
            return Refuse(
                plan,
                results,
                lockStatus == OperationLockStatus.Unavailable ? ImportRefusalKind.LockUnavailable : ImportRefusalKind.OperationInProgress,
                OperationLock.Describe(lockStatus),
                plan.Games) with { Launcher = LauncherKind.Eglv2, RevisionBefore = null };
        }

        try
        {
            // The new launcher has no Revision.json.
            return ImportEglv2Locked(plan, manifests, results, progress) with { Launcher = LauncherKind.Eglv2, RevisionBefore = null };
        }
        finally
        {
            operationLock.Dispose();
        }
    }

    private ImportResult ImportEglv2Locked(ImportPlan plan, string manifests, List<GameImportResult> results, IProgress<ImportProgress>? progress)
    {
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

        if (CurrentLauncher != LauncherKind.Eglv2)
        {
            return Refuse(plan, results, ImportRefusalKind.RegistryChanged, "The new launcher's data folder is no longer found; rescan.", plan.Games);
        }

        if (RefuseForEarlierImports(plan, results) is { } earlier)
        {
            return earlier;
        }

        var snapshot = Eglv2SnapshotReader.Read(_settings.Paths);
        if (!snapshot.IsReadable)
        {
            return Refuse(plan, results, ImportRefusalKind.RegistryChanged, $"The new launcher's state cannot be read now ({snapshot.Error}); rescan.", plan.Games);
        }

        if (plan.Eglv2Fingerprint!.DescribeDifference(Eglv2Fingerprint.FromSnapshot(snapshot)) is { } difference)
        {
            return Refuse(plan, results, ImportRefusalKind.RegistryChanged, $"The new launcher's state changed since the scan ({difference}); rescan.", plan.Games);
        }

        var accessError = (DirectoryExistsSafe(manifests)
                              ? WriteAccessProbe.CanCreateFiles(manifests)
                              : NearestExistingFolder(manifests) is { } parent
                                  ? WriteAccessProbe.CanCreateSubdirectories(parent)
                                  : $"No folder of {manifests} exists.")
                          ?? WriteAccessProbe.CanCreateSubdirectories(_backups.Root);
        if (accessError is not null)
        {
            return Refuse(plan, results, ImportRefusalKind.NotWritable, accessError, plan.Games);
        }

        var warnings = new List<string>();
        var unreadable = snapshot.PendingItems.Where(i => !i.IsReadable).Select(i => Path.GetFileName(i.FilePath)).ToList();
        warnings.AddRange(unreadable.Select(n => $"The launcher file {n} in the Manifests folder cannot be read; it is left untouched."));

        var accepted = new List<PlannedGame>();
        foreach (var game in plan.Games)
        {
            var (checkedGame, kind, reason) = CheckGame(game, eglv2: true);
            if (checkedGame is not null && snapshot.Installations.Find(game.InstallationId) is not null)
            {
                (checkedGame, kind, reason) = (null, ImportRejectionKind.TargetEntryExists, "The launcher already lists this installation id.");
            }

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

        string backupId;
        ImportJournal journal;
        Report(progress, new ImportProgress(ImportPhase.CreatingBackup));
        try
        {
            (backupId, journal) = CreateBackupEglv2(plan, manifests, accepted, snapshot);
        }
        catch (BackupFailedException ex)
        {
            return Refuse(plan, results, ex.Kind, ex.Message, accepted, backupId: ex.BackupId) with { UnreadableRegistryEntries = unreadable, Warnings = warnings };
        }

        var recycledTemps = new List<string>();
        Report(progress, new ImportProgress(ImportPhase.RecyclingTempFiles));
        try
        {
            RecycleTempFiles(accepted, recycledTemps, warnings, manifests);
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
            var refused = Refuse(plan, results, ImportRefusalKind.TempCleanupFailed, "Temporary files of an earlier run could not be moved to the Recycle Bin: " + ex.Message, accepted, backupId: backupId);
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
            journal.Outcome = JournalOutcome.Failed;
            foreach (var jg in journal.Games)
            {
                jg.Status = JournalGameStatus.NotStarted;
            }

            TryWriteJournal(backupId, journal, warnings);
            var refused = Refuse(plan, results, ImportRefusalKind.JournalWriteFailed, "The journal could not be written: " + ex.Message, accepted, backupId: backupId);
            return refused with { RecycledTempFiles = recycledTemps, Warnings = warnings, UnreadableRegistryEntries = unreadable };
        }

        var expected = plan.Eglv2Fingerprint!;
        var written = new List<string>();
        var failed = false;
        for (var i = 0; i < accepted.Count; i++)
        {
            var game = accepted[i];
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
                GameCount = accepted.Count,
                Directory = game.Directory,
                Title = game.Title,
            };
            Report(progress, gameProgress);

            if (Eglv2Change(expected, written) is { } changed)
            {
                journalGame.Status = JournalGameStatus.NotStarted;
                journalGame.Error = changed;
                results.Add(NotStarted(game, changed + " Nothing of this game was written.", backupId));
                warnings.Add(changed);
                failed = true;
                continue;
            }

            var result = ApplyGameEglv2(game, manifests, backupId, journal, journalGame, warnings, progress, gameProgress, expected, written);
            results.Add(result);
            failed = result.Status == GameImportStatus.Failed;
            if (!failed)
            {
                written.Add(Path.GetFileName(game.EgiPath));
            }
        }

        Report(progress, new ImportProgress(ImportPhase.Finishing));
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
            Games = results,
            RecycledTempFiles = recycledTemps,
            UnreadableRegistryEntries = unreadable,
            Warnings = warnings,
        };
    }

    /// <summary>
    /// An Epic process runs, the new launcher is gone, or its state differs from <paramref name="expected"/> (apart from
    /// the <c>.item</c> files of this import): the change, or null.
    /// </summary>
    private string? Eglv2Change(Eglv2Fingerprint expected, IReadOnlyCollection<string> ownItems)
    {
        var running = _services.Launcher.GetRegistryProcesses();
        if (running.Count > 0)
        {
            return "An Epic process started during the import (" + string.Join(", ", running.Select(p => p.Name)) + ").";
        }

        if (CurrentLauncher != LauncherKind.Eglv2)
        {
            return "The new launcher's data folder disappeared during the import.";
        }

        return expected.DescribeDifference(Eglv2Fingerprint.Capture(_settings.Paths), ownItems) is { } difference
            ? $"The new launcher's state changed during the import ({difference})."
            : null;
    }

    private static string? NearestExistingFolder(string path)
    {
        for (var folder = Path.GetDirectoryName(path); !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            if (DirectoryExistsSafe(folder))
            {
                return folder;
            }
        }

        return null;
    }

    private (string BackupId, ImportJournal Journal) CreateBackupEglv2(ImportPlan plan, string manifests, IReadOnlyList<PlannedGame> games, Eglv2Snapshot snapshot)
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
            RegistryDirectory = manifests,
            Launcher = LauncherKind.Eglv2,
            Outcome = JournalOutcome.BackingUp,
            Games = games.Select(g =>
            {
                var journalGame = ToJournalGame(g);
                journalGame.ItemSha256 = BackupStore.Sha256(g.EgiBytes);
                return journalGame;
            }).ToList(),
        };

        try
        {
            _backups.WriteJournal(id, journal);
            journal.BackupFiles = snapshot.Installations.FileExists
                ? [CopyInstallationsList(_backups.RegistryCopyOf(id), snapshot.Installations)]
                : [];

            if (plan.Eglv2Fingerprint!.DescribeDifference(Eglv2Fingerprint.Capture(_settings.Paths)) is { } difference)
            {
                throw new BackupFailedException(ImportRefusalKind.RegistryChanged, id, $"The new launcher's state changed during the backup ({difference}); rescan.");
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
    /// Copies <c>installations.jsonl</c> into <paramref name="copyDir"/> (new file, flushed) and compares the copy byte by
    /// byte with the original. The copied bytes must be the list that was read (<paramref name="read"/>).
    /// </summary>
    /// <exception cref="BackupFailedException">The list changed, or the copy does not match.</exception>
    private JournalBackupFile CopyInstallationsList(string copyDir, Eglv2InstallationsSnapshot read)
    {
        var bytes = BoundedFile.ReadAllBytes(read.FilePath, Eglv2InstallationsReader.MaxFileSize);
        var sha = BackupStore.Sha256(bytes);
        if (!string.Equals(sha, read.Sha256, StringComparison.Ordinal))
        {
            throw new BackupFailedException(ImportRefusalKind.RegistryChanged, null, "The new launcher's installations list changed during the backup; rescan.");
        }

        var copy = Path.Combine(copyDir, EpicPaths.Eglv2InstallationsFileName);
        DurableFile.WriteNew(copy, bytes);
        AfterInstallationsCopy?.Invoke(copy);
        var reread = BoundedFile.ReadAllBytes(copy, Eglv2InstallationsReader.MaxFileSize);
        if (!reread.AsSpan().SequenceEqual(bytes))
        {
            throw new BackupFailedException(ImportRefusalKind.BackupFailed, null, $"The backup copy of {EpicPaths.Eglv2InstallationsFileName} does not match the original.");
        }

        return new JournalBackupFile { FileName = EpicPaths.Eglv2InstallationsFileName, Length = bytes.Length, Sha256 = sha };
    }

    private GameImportResult ApplyGameEglv2(
        PlannedGame game,
        string manifests,
        string backupId,
        ImportJournal journal,
        JournalGame journalGame,
        List<string> warnings,
        IProgress<ImportProgress>? reporter,
        ImportProgress gameProgress,
        Eglv2Fingerprint expected,
        IReadOnlyCollection<string> ownItems)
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
                RollbackProblems = problems,
                Warnings = undoWarnings ?? [],
                BackupId = backupId,
            };
        }

        // Our .item is gone from the Manifests folder and the launcher's list cannot be read: whether the launcher took
        // the game is unknown, so nothing is undone (its .mancpn may be needed by the launcher). The game is recorded as
        // failed with a problem left to undo: a rollback decides by the launcher's list once it can be read.
        GameImportResult UnknownWhetherTaken(ImportStep failedStep, string? listError, string? interruption = null)
        {
            var name = Path.GetFileName(game.EgiPath);
            var error = $"{name} disappeared from the Manifests folder right after it was written, and the launcher's list cannot be read now ({listError}); "
                        + "it is unknown whether the launcher imported this game."
                        + (interruption is null ? string.Empty : $" The import was also interrupted: {interruption}");
            var problem = "Nothing of this game was undone and its .mancpn is left in place, because the launcher may already have the game. "
                          + "Roll back this backup once the launcher's list can be read: a game the launcher lists is kept, otherwise its files are moved to the Recycle Bin.";
            return Failed(failedStep, error, [problem]);
        }

        var gameWarnings = new List<string>();
        var ignored = ownItems.Append(Path.GetFileName(game.EgiPath)).ToList();

        void Announce(ImportStep step, string path) => Report(reporter, gameProgress with { Step = step, Path = path });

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
        var step = ImportStep.WriteEgiTemp;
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

            var itemTemp = game.EgiPath + DurableFile.TempSuffix;
            step = ImportStep.WriteEgiTemp;
            Begin(step, itemTemp);

            // The new launcher does not create its Manifests folder; it is left in place by any undo.
            Directory.CreateDirectory(manifests);
            progress.EgiTemp = itemTemp;
            DurableFile.WriteNew(itemTemp, game.EgiBytes);
            Done(step, itemTemp);

            step = ImportStep.RenameEgi;

            // Announced before the last check: no observer runs between that check and the rename.
            Announce(step, game.EgiPath);
            if (Eglv2Change(expected, ignored) is { } changed)
            {
                throw new ImportInterruptedException(changed);
            }

            Begin(step, game.EgiPath, announced: true);
            DurableFile.MoveNoOverwrite(itemTemp, game.EgiPath);
            progress.EgiTemp = null;
            progress.EgiCreated = true;
            Done(step, game.EgiPath);

            step = ImportStep.Verify;
            Begin(step, game.EgiPath);
            if (!File.Exists(game.EgiPath))
            {
                switch (LauncherTookItemOrUnknown(game, out var listError))
                {
                    case true:
                        // The launcher started and imported the file right after the last check: the game is in the launcher.
                        gameWarnings.Add(LauncherTookItemNote);
                        break;
                    case null:
                        return UnknownWhetherTaken(step, listError);
                    default:
                        VerifyEglv2(game);
                        break;
                }
            }
            else
            {
                VerifyEglv2(game);
            }

            Done(step, game.EgiPath);

            RecordImported();

            step = ImportStep.RecordResult;
            Announce(step, _backups.JournalOf(backupId));
            Hook(step, _backups.JournalOf(backupId));
            _backups.WriteJournal(backupId, journal);

            return Imported();
        }
        catch (Exception ex) when (IsHandled(ex))
        {
            bool? took = null;
            string? listError = null;
            if (progress.EgiCreated && !File.Exists(game.EgiPath))
            {
                took = LauncherTookItemOrUnknown(game, out listError);
                if (took is null)
                {
                    return UnknownWhetherTaken(step, listError, ex.Message);
                }
            }

            if (took == true)
            {
                // Nothing is undone: the launcher has the game, and its .mancpn is needed for it.
                if (!gameWarnings.Contains(LauncherTookItemNote))
                {
                    gameWarnings.Add(LauncherTookItemNote);
                }

                gameWarnings.Add($"The import of this game was then interrupted ({ex.Message}); it is kept because the launcher already has it.");
                RecordImported();
                TryWriteJournal(backupId, journal, warnings);
                return Imported();
            }

            Report(reporter, gameProgress with { Phase = ImportPhase.UndoingGame });
            var (problems, undoWarnings) = UndoGame(backupId, progress, game, []);
            return Failed(step, ex.Message, problems, undoWarnings);
        }

        List<string> CreatedFiles()
        {
            var created = new List<string>();
            if (progress.MancpnCreated)
            {
                created.Add(game.MancpnPath);
            }

            created.Add(game.EgiPath);
            return created;
        }

        void RecordImported()
        {
            journalGame.Status = JournalGameStatus.Imported;
            journalGame.Intent = null;
            journalGame.MancpnCreated = progress.MancpnCreated;
            journalGame.CreatedFiles = CreatedFiles();
            journalGame.Warnings = gameWarnings.ToList();
        }

        GameImportResult Imported() => new()
        {
            Directory = game.Directory,
            Title = game.Title,
            InstallationId = game.InstallationId,
            Status = GameImportStatus.Imported,
            CreatedFiles = CreatedFiles(),
            BackupId = backupId,
            Warnings = gameWarnings,
        };
    }

    private const string LauncherTookItemNote =
        "The launcher imported this game's launcher file right after it was written (it is gone from the Manifests folder and the game is in the launcher's list); the game is kept as imported.";

    /// <summary>
    /// The new launcher took the <c>.item</c> of this game: its list (read again now) has a live installation with this
    /// id, folder and catalog ids.
    /// </summary>
    private bool LauncherTookItem(PlannedGame game) => LauncherTookItemOrUnknown(game, out _) == true;

    /// <summary>
    /// As <see cref="LauncherTookItem"/>, but null when the launcher's list cannot be read now: then it is unknown
    /// whether the launcher took the <c>.item</c>, and <paramref name="error"/> says why.
    /// </summary>
    private bool? LauncherTookItemOrUnknown(PlannedGame game, out string? error)
    {
        error = null;
        if (_settings.Paths.Eglv2InstallationsPath is not { } path)
        {
            return false;
        }

        var list = Eglv2InstallationsReader.Read(path);
        if (!list.IsReadable)
        {
            error = list.Error ?? "The new launcher's list cannot be read.";
            return null;
        }

        return list.Find(game.InstallationId) is { } live
               && PathComparison.AreEqual(live.Dir, game.Directory)
               && Same(live.Namespace, game.Draft.SandboxId)
               && Same(live.ItemId, game.Draft.ItemId)
               && Same(live.ArtifactId, game.Draft.ArtifactId);
    }

    private static void VerifyEglv2(PlannedGame game)
    {
        var item = BoundedFile.ReadAllBytes(game.EgiPath, ItemSerializer.MaxFileSize);
        if (!item.AsSpan().SequenceEqual(game.EgiBytes))
        {
            throw new ImportVerificationException($"{Path.GetFileName(game.EgiPath)} on disk differs from the planned launcher file.");
        }

        var summary = ItemSerializer.Parse(item);
        if (!Same(summary.InstallationGuid, game.InstallationId) || !PathComparison.AreEqual(summary.InstallLocation, game.Directory))
        {
            throw new ImportVerificationException($"{Path.GetFileName(game.EgiPath)} does not parse to the planned launcher file.");
        }

        var mancpn = MancpnSerializer.ReadFile(game.MancpnPath);
        if (!Same(mancpn.CatalogNamespace, game.Draft.SandboxId) || !Same(mancpn.CatalogItemId, game.Draft.ItemId) || !Same(mancpn.AppName, game.Draft.ArtifactId))
        {
            throw new ImportVerificationException(".mancpn does not name the imported game.");
        }
    }

    /// <summary>True when the <c>.item</c> names the journal game (id, folder and catalog ids).</summary>
    private static bool ItemMatches(ItemSummary item, JournalGame game) =>
        Same(item.InstallationGuid, game.InstallationId)
        && PathComparison.AreEqual(item.InstallLocation, game.Directory)
        && Same(item.CatalogNamespace, game.SandboxId)
        && Same(item.CatalogItemId, game.ItemId)
        && Same(item.AppName, game.ArtifactId);
}
