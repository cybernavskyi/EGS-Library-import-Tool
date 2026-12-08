using System.Globalization;
using System.Security;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Manifests;

namespace EgsLibraryImporter.Core.Scanning;

/// <summary>State of a single scan run. Not thread-safe; used from one background thread.</summary>
internal sealed class ScanSession
{
    private const string EgstoreFolderName = ".egstore";

    private readonly EpicPaths _paths;
    private readonly ScanOptions _options;
    private readonly IProgress<ScanProgress>? _progress;
    private readonly CancellationToken _cancellationToken;

    private readonly EnumerationOptions _directoryEnumeration = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = 0,
    };

    private readonly EnumerationOptions _fileEnumeration = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = 0,
    };

    private readonly List<PathIssue> _rootIssues = [];
    private readonly List<PathIssue> _inaccessible = [];
    private readonly List<string> _warnings = [];
    private readonly List<PathIssue> _skipped = [];
    private int _skippedCount;
    private int _depthLimitSkippedCount;
    private int _directoriesVisited;
    private int _gamesFound;
    private int _gamesAnalyzed;

    public ScanSession(
        EpicPaths paths,
        ScanOptions options,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        _paths = paths;
        _options = options;
        _progress = progress;
        _cancellationToken = cancellationToken;
    }

    public ScanResult Run(IReadOnlyList<string> roots)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        var catalog = CatalogReader.Load(_paths.CatalogCachePath);
        if (!catalog.IsAvailable)
        {
            _warnings.Add(
                $"Game catalog is unavailable ({catalog.Error}): titles are unknown and the library check is skipped.");
        }

        _cancellationToken.ThrowIfCancellationRequested();
        var launcher = _paths.DetectLauncher();
        EoshRegistrySnapshot registry;
        Eglv2Snapshot? eglv2 = null;
        if (launcher == LauncherKind.Eglv2)
        {
            // The new launcher: the EOSH registry (removed by its migration, or a stale leftover) is not used.
            eglv2 = Eglv2SnapshotReader.Read(_paths);
            AddEglv2Warnings(eglv2);
            registry = new EoshRegistrySnapshot { DirectoryPath = _paths.EoshInstalledItemsDir, DirectoryExists = false, Entries = [] };
        }
        else
        {
            registry = EoshRegistryReader.Read(_paths.EoshInstalledItemsDir, _cancellationToken);
            AddRegistryWarnings(registry);
        }

        var resolvedRoots = new List<string>();
        var gameDirs = new List<string>();
        var seenGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            var resolved = ResolveRoot(root);
            if (resolved is not null)
            {
                resolvedRoots.Add(resolved);
                Walk(resolved, gameDirs, seenGames);
            }
        }

        var games = new List<ScannedGame>(gameDirs.Count);
        foreach (var dir in gameDirs)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            Report(ScanPhase.Analyzing, dir);
            games.Add(Analyze(dir, catalog, registry, eglv2));
            _gamesAnalyzed++;
        }

        if (eglv2 is not null)
        {
            return new ScanResult
            {
                Roots = resolvedRoots,
                Games = games,
                RootIssues = _rootIssues,
                InaccessiblePaths = _inaccessible,
                Warnings = _warnings,
                CatalogPath = catalog.SourcePath,
                CatalogState = catalog.State,
                CatalogError = catalog.Error,
                CatalogItemCount = catalog.Items.Count,
                RegistryDirectory = eglv2.Installations.FilePath,
                RegistryAvailable = eglv2.IsReadable,
                RegistryEntryCount = eglv2.Installations.Installations.Count,
                RegistryInvalidEntryCount = eglv2.PendingItems.Count(i => !i.IsReadable),
                Launcher = LauncherKind.Eglv2,
                Eglv2 = eglv2,
                SkippedFolders = _skipped,
                SkippedFolderCount = _skippedCount,
                DepthLimitSkippedCount = _depthLimitSkippedCount,
                UnreadableRegistryEntries = eglv2.PendingItems.Where(i => !i.IsReadable).Select(i => Path.GetFileName(i.FilePath)).ToList(),
            };
        }

        return new ScanResult
        {
            Roots = resolvedRoots,
            Games = games,
            RootIssues = _rootIssues,
            InaccessiblePaths = _inaccessible,
            Warnings = _warnings,
            CatalogPath = catalog.SourcePath,
            CatalogState = catalog.State,
            CatalogError = catalog.Error,
            CatalogItemCount = catalog.Items.Count,
            Launcher = launcher,
            RegistryDirectory = registry.DirectoryPath,
            RegistryAvailable = registry.DirectoryExists && registry.DirectoryError is null,
            RegistryRevision = registry.Revision,
            RegistryEntryCount = registry.Entries.Count,
            RegistryInvalidEntryCount = registry.Entries.Count(e => !e.IsValid),
            Registry = registry,
            SkippedFolders = _skipped,
            SkippedFolderCount = _skippedCount,
            DepthLimitSkippedCount = _depthLimitSkippedCount,
            UnreadableRegistryEntries = registry.Entries.Where(e => !e.IsValid).Select(e => Path.GetFileName(e.FilePath)).ToList(),
        };
    }

    private enum DirectoryKind
    {
        NotGame,
        Game,

        /// <summary>A game folder that is deliberately not used (junction); not searched deeper either.</summary>
        Skipped,
    }

    private void Skip(string path, string reason)
    {
        _skippedCount++;
        if (_skipped.Count < ScanResult.MaxListedSkippedFolders)
        {
            _skipped.Add(new PathIssue(path, reason));
        }
    }

    private void AddRegistryWarnings(EoshRegistrySnapshot registry)
    {
        if (!registry.DirectoryExists)
        {
            _warnings.Add($"EOSH registry folder was not found ({registry.DirectoryPath}); registry checks were skipped.");
            return;
        }

        if (registry.DirectoryError is not null)
        {
            _warnings.Add(registry.DirectoryError + " Registry checks were skipped.");
        }

        if (registry.RevisionError is not null)
        {
            _warnings.Add("Registry revision is unavailable: " + registry.RevisionError);
        }

        foreach (var entry in registry.Entries.Where(e => !e.IsValid))
        {
            _warnings.Add(
                $"Registry entry {Path.GetFileName(entry.FilePath)} was skipped ({entry.ErrorKind}): {entry.Error}");
        }
    }

    private void AddEglv2Warnings(Eglv2Snapshot eglv2)
    {
        if (eglv2.Installations.Error is { } listError)
        {
            _warnings.Add($"The new launcher's installations list ({eglv2.Installations.FilePath}) cannot be used: {listError} Importing is blocked.");
        }

        if (eglv2.ManifestsDirectoryError is { } folderError)
        {
            _warnings.Add(folderError + " Importing is blocked.");
        }

        foreach (var item in eglv2.PendingItems.Where(i => !i.IsReadable))
        {
            _warnings.Add($"The waiting launcher file {Path.GetFileName(item.FilePath)} cannot be read: {item.Error}");
        }
    }

    private string? ResolveRoot(string? root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            _rootIssues.Add(new PathIssue(root ?? string.Empty, "Path is empty."));
            return null;
        }

        string full;
        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root.Trim()));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            _rootIssues.Add(new PathIssue(root, "Invalid path: " + ex.Message));
            return null;
        }

        if (File.Exists(full))
        {
            _rootIssues.Add(new PathIssue(full, "Path is a file, not a folder."));
            return null;
        }

        if (!Directory.Exists(full))
        {
            _rootIssues.Add(new PathIssue(full, "Folder was not found."));
            return null;
        }

        // Real case and long names from the disk: they end up in the registry entry.
        try
        {
            return NativePath.Canonicalize(full);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException)
        {
            return full;
        }
    }

    private void Walk(string root, List<string> gameDirs, HashSet<string> seenGames)
    {
        var stack = new Stack<(string Path, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var (dir, depth) = stack.Pop();
            _directoriesVisited++;
            Report(ScanPhase.Discovering, dir);

            var kind = ClassifyDirectory(dir);
            if (kind == DirectoryKind.Game)
            {
                if (seenGames.Add(PathComparison.Normalize(dir)))
                {
                    gameDirs.Add(dir);
                    _gamesFound++;
                }

                // A game folder is never searched deeper.
                continue;
            }

            if (kind == DirectoryKind.Skipped)
            {
                continue;
            }

            if (depth >= _options.MaxDepth)
            {
                if (HasSubdirectories(dir))
                {
                    _depthLimitSkippedCount++;
                    Skip(dir, ScanResult.DepthLimitReason(_options.MaxDepth));
                }

                continue;
            }

            var children = new List<string>();
            try
            {
                foreach (var child in new DirectoryInfo(dir).EnumerateDirectories("*", _directoryEnumeration))
                {
                    if (child.Name.Equals(EgstoreFolderName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        Skip(child.FullName, "Junction or symbolic link; not followed.");
                    }
                    else if (IsHiddenSystem(child))
                    {
                        Skip(child.FullName, "Hidden system folder; not searched.");
                    }
                    else
                    {
                        children.Add(child.FullName);
                    }
                }
            }
            catch (Exception ex) when (IsAccessError(ex))
            {
                _inaccessible.Add(new PathIssue(dir, ex.Message));
                continue;
            }

            children.Sort(StringComparer.OrdinalIgnoreCase);
            for (var i = children.Count - 1; i >= 0; i--)
            {
                stack.Push((children[i], depth + 1));
            }
        }
    }

    private DirectoryKind ClassifyDirectory(string dir)
    {
        var egstore = Path.Combine(dir, EgstoreFolderName);
        if (!Directory.Exists(egstore))
        {
            return DirectoryKind.NotGame;
        }

        if (NativePath.IsReparsePoint(dir))
        {
            Skip(dir, "The game folder is a junction or symbolic link; it is not treated as a game.");
            return DirectoryKind.Skipped;
        }

        if (NativePath.IsReparsePoint(egstore))
        {
            Skip(dir, ".egstore is a junction or symbolic link; the folder is not treated as a game.");
            return DirectoryKind.Skipped;
        }

        try
        {
            return ListManifestFiles(egstore).Count > 0 ? DirectoryKind.Game : DirectoryKind.NotGame;
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            _inaccessible.Add(new PathIssue(egstore, ex.Message));
            return DirectoryKind.NotGame;
        }
    }

    private bool HasSubdirectories(string dir)
    {
        try
        {
            return new DirectoryInfo(dir)
                .EnumerateDirectories("*", _directoryEnumeration)
                .Any(d => !d.Name.Equals(EgstoreFolderName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            return false;
        }
    }

    private List<FileInfo> ListManifestFiles(string egstore) =>
        new DirectoryInfo(egstore)
            .EnumerateFiles("*.manifest", _fileEnumeration)
            .Where(f => f.Extension.Equals(".manifest", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private ScannedGame Analyze(string dir, GameCatalog catalog, EoshRegistrySnapshot registry, Eglv2Snapshot? eglv2)
    {
        var warnings = new List<string>();
        var egstore = Path.Combine(dir, EgstoreFolderName);

        List<FileInfo> manifestFiles;
        try
        {
            manifestFiles = ListManifestFiles(egstore);
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            return new ScannedGame
            {
                Directory = dir,
                Status = GameStatus.UnsupportedManifest,
                Reason = ".egstore cannot be listed: " + ex.Message,
                OtherManifests = [],
            };
        }

        var loaded = new List<LoadedManifest>(manifestFiles.Count);
        foreach (var file in manifestFiles)
        {
            var guid = Path.GetFileNameWithoutExtension(file.Name);
            loaded.Add(Identifiers.IsInstallationId(guid)
                ? Load(file)
                : new LoadedManifest(
                    file,
                    guid,
                    null,
                    ManifestErrorKind.InvalidFileName,
                    "The file name is not a 32-character hexadecimal installation id; this manifest is ignored."));
        }

        // Main manifest: has a valid launch exe; fewest missing/mismatched files; then newest manifest file.
        var candidates = loaded
            .Where(l => l.Manifest is not null
                        && !string.IsNullOrWhiteSpace(l.Manifest.LaunchExe)
                        && GameFilePaths.Validate(l.Manifest.LaunchExe) is null)
            .ToList();
        LoadedManifest? selected = null;
        FileCheckResult? files = null;
        if (candidates.Count > 0)
        {
            var evaluated = new List<(LoadedManifest Candidate, FileCheckResult Check)>(candidates.Count);
            foreach (var candidate in candidates)
            {
                evaluated.Add((candidate, CheckFiles(dir, candidate.Manifest!)));
            }

            var ordered = _options.SizeMismatchBlocksImport
                ? evaluated.OrderBy(e => e.Check.ProblemCount)
                : evaluated.OrderBy(e => e.Check.MissingCount).ThenBy(e => e.Check.SizeMismatchCount);
            var best = ordered
                .ThenByDescending(e => e.Candidate.File.LastWriteTimeUtc)
                .ThenBy(e => e.Candidate.Guid, StringComparer.OrdinalIgnoreCase)
                .First();
            selected = best.Candidate;
            files = best.Check;
            if (candidates.Count > 1)
            {
                var order = _options.SizeMismatchBlocksImport
                    ? "fewest missing + mismatched files, then newest manifest"
                    : "fewest missing files, then fewest size mismatches, then newest manifest";
                warnings.Add(
                    $"{candidates.Count} manifests declare a launch executable; selected {selected.Guid} ({order}).");
            }
        }

        var others = loaded.Where(l => !ReferenceEquals(l, selected)).Select(ToSummary).ToList();

        if (selected is null || files is null)
        {
            string reason;
            if (loaded.Any(l => l.Manifest is not null && !string.IsNullOrWhiteSpace(l.Manifest.LaunchExe)))
            {
                reason = $"None of the {loaded.Count} manifest(s) in .egstore declares a valid launch executable.";
            }
            else if (loaded.Any(l => l.Manifest is not null))
            {
                reason = $"None of the {loaded.Count} manifest(s) in .egstore declares a launch executable.";
            }
            else if (loaded.Count == 1)
            {
                reason = $"Manifest {loaded[0].Guid} cannot be used: {loaded[0].Error}";
            }
            else
            {
                reason = $"None of the {loaded.Count} manifests can be used; first error: {loaded[0].Error}";
            }

            return new ScannedGame
            {
                Directory = dir,
                Status = GameStatus.UnsupportedManifest,
                Reason = reason,
                OtherManifests = others,
                Warnings = warnings,
            };
        }

        var manifest = selected.Manifest!;
        if (manifest.PrereqIds.Count > 0 || !string.IsNullOrEmpty(manifest.PrereqPath))
        {
            warnings.Add("The manifest declares prerequisites; prereqSHA1Hash would be written empty (its computation is unknown).");
        }

        // Identification.
        var mancpnPath = Path.Combine(egstore, selected.Guid + ".mancpn");
        var mancpnRead = ReadMancpn(mancpnPath);
        GameIdentity? identity = null;
        var source = IdentitySource.None;
        if (mancpnRead.Kind == MancpnReadKind.Complete)
        {
            var data = mancpnRead.Data!;
            identity = new GameIdentity(data.CatalogNamespace, data.CatalogItemId, data.AppName);
            source = IdentitySource.Mancpn;
        }
        else if (manifest.CatalogNamespace is { } ns && manifest.CatalogItemId is { } itemId && manifest.CatalogAssetName is { } asset)
        {
            identity = new GameIdentity(ns, itemId, asset);
            source = IdentitySource.ManifestCustomFields;
        }
        else if (catalog.FindByAppId(manifest.MetaAppName) is { } byMeta
                 && !string.IsNullOrWhiteSpace(byMeta.Namespace)
                 && !string.IsNullOrWhiteSpace(byMeta.Id))
        {
            var appName = byMeta.AppIds.FirstOrDefault(a => Same(a, manifest.MetaAppName)) ?? manifest.MetaAppName;
            identity = new GameIdentity(byMeta.Namespace, byMeta.Id, appName);
            source = IdentitySource.CatalogByMetaAppName;
        }

        MancpnState mancpnState;
        switch (mancpnRead.Kind)
        {
            case MancpnReadKind.Missing:
                mancpnState = MancpnState.Missing;
                break;
            case MancpnReadKind.Complete:
                mancpnState = MancpnState.Present;
                break;
            case MancpnReadKind.Incomplete when mancpnRead.Data is { } partial && HasAnyValue(partial) && !AgreesWith(partial, identity):
                mancpnState = MancpnState.Foreign;
                break;
            case MancpnReadKind.Incomplete:
                mancpnState = MancpnState.Invalid;
                warnings.Add(".mancpn has empty fields; an import moves it to the Recycle Bin and writes a new one.");
                break;
            case MancpnReadKind.IoError:
                mancpnState = MancpnState.Unreadable;
                break;
            default:
                mancpnState = MancpnState.Invalid;
                warnings.Add(".mancpn cannot be read (" + mancpnRead.Error + "); an import moves it to the Recycle Bin and writes a new one.");
                break;
        }

        if (source == IdentitySource.Mancpn
            && identity is not null
            && manifest.CatalogNamespace is { } fieldNs
            && manifest.CatalogItemId is { } fieldItem
            && manifest.CatalogAssetName is { } fieldAsset
            && !(Same(fieldNs, identity.CatalogNamespace) && Same(fieldItem, identity.CatalogItemId) && Same(fieldAsset, identity.AppName)))
        {
            warnings.Add(".mancpn and the manifest custom fields identify different catalog items; .mancpn was used.");
        }

        var identityFormatValid = identity is not null
                                  && Identifiers.IsCatalogId(identity.CatalogNamespace)
                                  && Identifiers.IsCatalogId(identity.CatalogItemId)
                                  && Identifiers.IsCatalogId(identity.AppName);
        var usableIdentity = identityFormatValid ? identity : null;

        CatalogItem? catalogItem = usableIdentity is null ? null : catalog.FindByAppId(usableIdentity.AppName);
        if (usableIdentity is not null
            && catalogItem is not null
            && !(Same(catalogItem.Namespace, usableIdentity.CatalogNamespace) && Same(catalogItem.Id, usableIdentity.CatalogItemId)))
        {
            warnings.Add(
                $"The catalog lists app '{usableIdentity.AppName}' under namespace {catalogItem.Namespace} / item {catalogItem.Id}, "
                + "which differs from the identified game.");
        }

        var title = catalogItem?.Title is { } catalogTitle && !string.IsNullOrWhiteSpace(catalogTitle) ? catalogTitle : null;

        var known = eglv2 is null
            ? registry.ValidEntries.Select(e => new KnownEntry(e.Record!.InstallationId, e.Record.SandboxId, e.Record.ItemId, e.Record.Dir)).ToList()
            : eglv2.Installations.Installations.Select(i => new KnownEntry(i.InstallationId, i.Namespace, i.ItemId, i.Dir)).ToList();
        var addOns = FindAddOns(dir, loaded.Where(l => !ReferenceEquals(l, selected)), usableIdentity, catalog, known);

        // Registry.
        RegistryMatch? registered = null;
        var conflicts = new List<RegistryMatch>();
        string? targetNameProblem = null;
        string? pendingItemPath = null;
        var targetEgiName = selected.Guid + ".egi";
        if (eglv2 is not null)
        {
            ClassifyEglv2(dir, selected.Guid, usableIdentity, addOns, eglv2, warnings, ref registered, conflicts, ref targetNameProblem, ref pendingItemPath);
        }

        foreach (var entry in eglv2 is null ? registry.Entries : [])
        {
            if (entry.Record is null)
            {
                if (string.Equals(Path.GetFileName(entry.FilePath), targetEgiName, StringComparison.OrdinalIgnoreCase))
                {
                    targetNameProblem = $"The registry entry {targetEgiName} with this game's installation id cannot be read; "
                                        + "nothing is imported over it. If an interrupted import left it, recover that import first.";
                }

                continue;
            }

            var record = entry.Record;
            var sameDir = PathComparison.AreEqual(record.Dir, dir);
            var sameGame = usableIdentity is not null
                           && Same(record.SandboxId, usableIdentity.CatalogNamespace)
                           && Same(record.ItemId, usableIdentity.CatalogItemId)
                           && Same(record.ArtifactId, usableIdentity.AppName);
            if (sameGame)
            {
                var match = ToMatch(entry.FilePath, record, warnings);
                if (sameDir && registered is null)
                {
                    registered = match;
                }
                else
                {
                    conflicts.Add(match);
                }
            }
            else
            {
                // The launcher's own entry of a recognized add-on of this game is expected here.
                if (sameDir && !addOns.Any(a => IsAddOnEntry(record, a.CatalogNamespace, a.CatalogItemId, dir)))
                {
                    warnings.Add(
                        $"Registry entry {Path.GetFileName(entry.FilePath)} points at this folder but belongs to app '{record.ArtifactId}'.");
                }

                if (usableIdentity is not null && string.Equals(Path.GetFileName(entry.FilePath), targetEgiName, StringComparison.OrdinalIgnoreCase))
                {
                    targetNameProblem = $"The registry entry {targetEgiName} (this game's installation id) belongs to app '{record.ArtifactId}'; it is never overwritten.";
                }
            }
        }

        // The new launcher's entries are never replaced: every conflict blocks.
        var blocking = eglv2 is null ? conflicts.FirstOrDefault(c => !c.IsReplaceable) : conflicts.FirstOrDefault();
        var filesBlockImport = files.MissingCount > 0
                               || (_options.SizeMismatchBlocksImport && files.SizeMismatchCount > 0);

        GameStatus status;
        string statusReason;
        if (identity is null)
        {
            status = GameStatus.Unidentified;
            statusReason = DescribeUnidentified(manifest, catalog, mancpnState);
        }
        else if (usableIdentity is null)
        {
            status = GameStatus.Unidentified;
            statusReason = $"The identified catalog ids have an unsupported format ({identity.CatalogNamespace} / {identity.CatalogItemId} / {identity.AppName}); "
                           + "only 1-64 characters of A-Z, a-z, 0-9, '_', '.' and '-' are accepted.";
        }
        else if (eglv2 is { IsReadable: false })
        {
            status = GameStatus.LauncherListUnavailable;
            statusReason = "The new launcher's installations list or its Manifests folder cannot be read, so it is unknown whether this game is registered: "
                           + eglv2.Error;
        }
        else if (registered is not null)
        {
            status = GameStatus.AlreadyRegistered;
            statusReason = eglv2 is null
                ? $"The EOSH registry already has this game at this folder (entry {registered.InstallationId}, state {registered.State})."
                : $"The new launcher already lists this game at this folder (installation {registered.InstallationId}, state {registered.State}).";
            if (!files.IsComplete)
            {
                warnings.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Information: files differ from the manifest ({files.MissingCount} missing, {files.SizeMismatchCount} with a different size); the game is registered, nothing to import."));
            }
        }
        else if (pendingItemPath is not null)
        {
            status = GameStatus.PendingLauncherImport;
            statusReason = $"The launcher file {Path.GetFileName(pendingItemPath)} for this game already waits in the Manifests folder; "
                           + "the new launcher imports it when it starts. Nothing is written again.";
        }
        else if (filesBlockImport)
        {
            status = GameStatus.IncompleteFiles;
            statusReason = string.Create(
                CultureInfo.InvariantCulture,
                $"{files.MissingCount} of {files.TotalFiles} file(s) are missing ({files.MissingBytes} bytes) and {files.SizeMismatchCount} have a different size ({files.SizeMismatchBytes} bytes expected).");
        }
        else if (mancpnState == MancpnState.Foreign)
        {
            status = GameStatus.MancpnConflict;
            statusReason = $"The existing {Path.GetFileName(mancpnPath)} names another catalog item than this game; it is never overwritten. "
                           + "Move it away by hand if it is wrong, then scan again.";
        }
        else if (mancpnState == MancpnState.Unreadable)
        {
            status = GameStatus.MancpnConflict;
            statusReason = $"The existing {Path.GetFileName(mancpnPath)} cannot be opened ({mancpnRead.Error}); "
                           + "it is never overwritten or moved because it may name another catalog item.";
        }
        else if (targetNameProblem is not null)
        {
            status = GameStatus.ConflictBlocked;
            statusReason = targetNameProblem;
        }
        else if (blocking is not null && eglv2 is not null)
        {
            status = GameStatus.ConflictBlocked;
            statusReason = blocking.DirIsUntrusted
                ? $"The new launcher lists this game at a folder that is not a local drive path ({blocking.Dir}); it is not replaced."
                : $"The new launcher lists this game at another folder: {blocking.Dir} ("
                  + (blocking.DirExists ? "folder exists" : "folder missing; the launcher drops such an entry when it starts")
                  + "). The new launcher's entries are never replaced.";
        }
        else if (blocking is not null)
        {
            status = GameStatus.ConflictBlocked;
            statusReason = blocking switch
            {
                { DirIsUntrusted: true } =>
                    $"The EOSH registry has this game at a folder that is not a local drive path ({blocking.Dir}); it was not checked and is treated as existing.",
                { IsIncomplete: false, DirExists: true } =>
                    $"The EOSH registry has this game installed at another existing folder: {blocking.Dir} (state {blocking.State}).",
                _ => $"The EOSH registry has this game in an entry with a non-standard file name ({Path.GetFileName(blocking.EgiFilePath)}); it is not replaced.",
            };
        }
        else if (conflicts.Count > 0)
        {
            var first = conflicts[0];
            status = GameStatus.ConflictReplaceable;
            statusReason = $"The EOSH registry has this game at {first.Dir} (state {first.State}, "
                           + (first.DirExists ? "folder exists" : "folder missing")
                           + (conflicts.Count > 1 ? string.Create(CultureInfo.InvariantCulture, $", and {conflicts.Count - 1} more entr(ies)") : string.Empty)
                           + "); " + (conflicts.Count > 1 ? "those entries" : "that entry") + " can be replaced.";
        }
        else if (catalog.IsAvailable && catalogItem is null && eglv2 is not null)
        {
            // The old launcher's catalog may be stale with the new launcher, which checks ownership itself on import.
            status = GameStatus.Ready;
            statusReason = "Ready to import.";
            warnings.Add($"App '{usableIdentity.AppName}' is not in the local catalog cache (it may be outdated with the new launcher); the launcher checks ownership itself when it imports the game.");
        }
        else if (catalog.IsAvailable && catalogItem is null)
        {
            status = GameStatus.NotInLibrary;
            statusReason = $"App '{usableIdentity.AppName}' is not in the local catalog cache; the current account may not own it.";
        }
        else
        {
            status = GameStatus.Ready;
            statusReason = "Ready to import.";
        }

        if (status is not (GameStatus.Unidentified or GameStatus.AlreadyRegistered or GameStatus.IncompleteFiles)
            && files.SizeMismatchCount > 0)
        {
            warnings.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{files.SizeMismatchCount} file(s) have a different size than in the manifest (for example replaced by the user); the import is still allowed."));
        }

        RegistrationDraft? draft = null;
        if ((status is GameStatus.Ready or GameStatus.ConflictReplaceable) && usableIdentity is not null)
        {
            draft = new RegistrationDraft
            {
                InstallationId = selected.Guid,
                Dir = dir,
                MetaDir = egstore,
                ManifestPath = Path.Combine(egstore, selected.File.Name),
                PendingManifestPath = Path.Combine(egstore, "Pending", selected.Guid + ".manifest"),
                SandboxId = usableIdentity.CatalogNamespace,
                ItemId = usableIdentity.CatalogItemId,
                ArtifactId = usableIdentity.AppName,
                Version = manifest.BuildVersion,
                LaunchCommand = manifest.LaunchCommand,
                LaunchExe = manifest.LaunchExe,
                BuildSize = manifest.BuildSize,
                MancpnPath = mancpnPath,
                MancpnState = mancpnState,
                ReplacesEgiFiles = status == GameStatus.ConflictReplaceable
                    ? conflicts.Select(c => c.EgiFilePath).ToList()
                    : [],
            };

            var writable = eglv2 is null
                ? EgiSerializer.TrySerialize(draft.ToEgiRecord(default)) is not null
                : ItemSerializer.TrySerialize(ItemData.FromDraft(draft, title)) is not null;
            if (!writable || !MancpnSerializer.CanSerialize(draft.ToMancpnData()))
            {
                status = GameStatus.UnsupportedManifest;
                statusReason = "Text of the manifest or the folder path cannot be written into a registry entry (invalid UTF-16).";
                draft = null;
            }
        }

        return new ScannedGame
        {
            Directory = dir,
            Title = title,
            Status = status,
            Reason = statusReason,
            SelectedManifest = ToSummary(selected),
            OtherManifests = others,
            AddOns = addOns,
            Identity = identity,
            IdentitySource = source,
            MancpnState = mancpnState,
            Files = files,
            RegisteredEntry = registered,
            ConflictingEntries = conflicts,
            PendingItemPath = status == GameStatus.PendingLauncherImport ? pendingItemPath : null,
            Draft = draft,
            Warnings = warnings,
        };
    }

    /// <summary>
    /// Recognizes add-ons (DLC) among the other manifests of an identified game. Nothing is guessed: without the
    /// catalog, or when the catalog does not name this game as the item's main game, a manifest is not an add-on.
    /// Several manifests of the same item (the launcher leaves the old one when it registers an add-on) give one add-on.
    /// </summary>
    private static List<ScannedAddOn> FindAddOns(
        string dir,
        IEnumerable<LoadedManifest> others,
        GameIdentity? game,
        GameCatalog catalog,
        IReadOnlyList<KnownEntry> known)
    {
        var addOns = new List<ScannedAddOn>();
        if (game is null || !catalog.IsAvailable)
        {
            return addOns;
        }

        var groups = new List<(CatalogItem Item, List<LoadedManifest> Manifests)>();
        foreach (var other in others)
        {
            var manifest = other.Manifest;
            if (manifest is null
                || !string.IsNullOrWhiteSpace(manifest.LaunchExe)
                || manifest.CatalogNamespace is not { } ns
                || manifest.CatalogItemId is not { } itemId
                || !Same(ns, game.CatalogNamespace))
            {
                continue;
            }

            if (catalog.FindByItem(ns, itemId) is not { } item
                || !Same(item.MainGameItemId, game.CatalogItemId)
                || (item.MainGameNamespace is not null && !Same(item.MainGameNamespace, game.CatalogNamespace)))
            {
                continue;
            }

            var index = groups.FindIndex(g => ReferenceEquals(g.Item, item));
            if (index < 0)
            {
                groups.Add((item, [other]));
            }
            else
            {
                groups[index].Manifests.Add(other);
            }
        }

        foreach (var (item, manifests) in groups)
        {
            var newest = manifests
                .OrderByDescending(m => m.File.LastWriteTimeUtc)
                .ThenBy(m => m.Guid, StringComparer.OrdinalIgnoreCase)
                .First();
            var registered = known
                .Where(k => Same(k.Namespace, item.Namespace) && Same(k.ItemId, item.Id) && PathComparison.AreEqual(k.Dir, dir))
                .Select(k => k.InstallationId)
                .ToList();
            addOns.Add(new ScannedAddOn
            {
                CatalogNamespace = item.Namespace,
                CatalogItemId = item.Id,
                Title = string.IsNullOrWhiteSpace(item.Title) ? null : item.Title,
                InstallationGuids = manifests.Select(m => m.Guid).ToList(),
                BuildSize = newest.Manifest!.BuildSize,
                RegisteredInstallationIds = registered,
            });
        }

        return addOns;
    }

    /// <summary>
    /// True when a registry entry is the entry of the add-on <paramref name="catalogNamespace"/> /
    /// <paramref name="itemId"/> installed in the game folder <paramref name="dir"/> (the launcher gives it a new
    /// installation id, so only sandboxId + itemId + folder tell).
    /// </summary>
    private static bool IsAddOnEntry(EgiRecord record, string catalogNamespace, string itemId, string dir) =>
        Same(record.SandboxId, catalogNamespace)
        && Same(record.ItemId, itemId)
        && PathComparison.AreEqual(record.Dir, dir);

    /// <summary>A readable entry of the launcher's list (EOSH <c>.egi</c> or a live line of <c>installations.jsonl</c>).</summary>
    private sealed record KnownEntry(string InstallationId, string Namespace, string ItemId, string Dir);

    /// <summary>
    /// Classifies a game against the new launcher's state: a live installation of the same game at this folder is the
    /// registered entry, at another folder a conflict (never replaced); a live installation of another app with this
    /// installation id blocks; an <c>.item</c> waiting in the <c>Manifests</c> folder with this installation id, or for this
    /// game and folder, makes the game wait for the launcher; one for this game at another folder blocks.
    /// </summary>
    private static void ClassifyEglv2(
        string dir,
        string installationId,
        GameIdentity? identity,
        IReadOnlyList<ScannedAddOn> addOns,
        Eglv2Snapshot eglv2,
        List<string> warnings,
        ref RegistryMatch? registered,
        List<RegistryMatch> conflicts,
        ref string? targetNameProblem,
        ref string? pendingItemPath)
    {
        var listPath = eglv2.Installations.FilePath;
        foreach (var installation in eglv2.Installations.Installations)
        {
            var sameDir = PathComparison.AreEqual(installation.Dir, dir);
            var sameGame = identity is not null
                           && Same(installation.Namespace, identity.CatalogNamespace)
                           && Same(installation.ItemId, identity.CatalogItemId)
                           && Same(installation.ArtifactId, identity.AppName);
            if (sameGame)
            {
                var match = ToEglv2Match(listPath, installation, warnings);
                if (sameDir && registered is null)
                {
                    registered = match;
                }
                else
                {
                    conflicts.Add(match);
                }

                continue;
            }

            if (sameDir && !addOns.Any(a => Same(installation.Namespace, a.CatalogNamespace) && Same(installation.ItemId, a.CatalogItemId)))
            {
                warnings.Add($"The new launcher's installation {installation.InstallationId} points at this folder but belongs to app '{installation.ArtifactId}'.");
            }

            if (identity is not null && Same(installation.InstallationId, installationId))
            {
                targetNameProblem = $"The new launcher already uses installation id {installationId} for app '{installation.ArtifactId}'; nothing is imported under it.";
            }
        }

        foreach (var item in eglv2.PendingItems)
        {
            var sameId = Same(item.FileId, installationId);
            if (item.Item is not { } data)
            {
                if (sameId)
                {
                    pendingItemPath ??= item.FilePath;
                }

                continue;
            }

            var sameGame = identity is not null
                           && Same(data.CatalogNamespace, identity.CatalogNamespace)
                           && Same(data.CatalogItemId, identity.CatalogItemId)
                           && Same(data.AppName, identity.AppName);
            var sameDir = PathComparison.AreEqual(data.InstallLocation, dir);
            if (sameGame && sameDir)
            {
                pendingItemPath ??= item.FilePath;
            }
            else if (sameGame)
            {
                targetNameProblem ??= $"The launcher file {Path.GetFileName(item.FilePath)} for this game at another folder ({data.InstallLocation}) already waits in the Manifests folder; it is never replaced.";
            }
            else if (sameId && identity is not null)
            {
                targetNameProblem ??= $"The launcher file {Path.GetFileName(item.FilePath)} with this game's installation id belongs to app '{data.AppName}'; it is never overwritten.";
            }
        }
    }

    private static RegistryMatch ToEglv2Match(string listPath, Eglv2Installation installation, List<string> warnings)
    {
        var state = installation.Complete ? EgiStates.Installed : EgiStates.Incomplete;
        if (!NativePath.IsLocalDrivePath(installation.Dir))
        {
            warnings.Add($"The new launcher's installation {installation.InstallationId} has a folder that is not a local drive path; the folder was not accessed.");
            return new RegistryMatch(listPath, installation.InstallationId, installation.Dir, state, DirExists: true, DirIsUntrusted: true);
        }

        return new RegistryMatch(listPath, installation.InstallationId, installation.Dir, state, DirectoryExistsSafe(installation.Dir));
    }

    private static bool HasAnyValue(MancpnData data) =>
        !string.IsNullOrWhiteSpace(data.CatalogNamespace) || !string.IsNullOrWhiteSpace(data.CatalogItemId) || !string.IsNullOrWhiteSpace(data.AppName);

    /// <summary>True when every non-empty field of a partial <c>.mancpn</c> equals the identity.</summary>
    private static bool AgreesWith(MancpnData data, GameIdentity? identity) =>
        identity is not null
        && (string.IsNullOrWhiteSpace(data.CatalogNamespace) || Same(data.CatalogNamespace, identity.CatalogNamespace))
        && (string.IsNullOrWhiteSpace(data.CatalogItemId) || Same(data.CatalogItemId, identity.CatalogItemId))
        && (string.IsNullOrWhiteSpace(data.AppName) || Same(data.AppName, identity.AppName));

    private LoadedManifest Load(FileInfo file)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var guid = Path.GetFileNameWithoutExtension(file.Name);
        try
        {
            return new LoadedManifest(file, guid, ManifestReader.ReadFile(file.FullName), null, null);
        }
        catch (ManifestFormatException ex)
        {
            return new LoadedManifest(file, guid, null, ex.Kind, ex.Message);
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            return new LoadedManifest(file, guid, null, null, "Manifest cannot be read: " + ex.Message);
        }
    }

    private enum MancpnReadKind
    {
        Missing,
        Complete,

        /// <summary>Parsed, but at least one field is empty.</summary>
        Incomplete,

        /// <summary>Not parseable (garbage, zeros, truncated, too large).</summary>
        Corrupt,

        /// <summary>Could not be opened or read due to an I/O or access error.</summary>
        IoError,
    }

    private sealed record MancpnRead(MancpnReadKind Kind, MancpnData? Data, string? Error);

    private static MancpnRead ReadMancpn(string path)
    {
        if (!File.Exists(path))
        {
            return new MancpnRead(MancpnReadKind.Missing, null, null);
        }

        try
        {
            var data = MancpnSerializer.ReadFile(path);
            return new MancpnRead(data.IsComplete ? MancpnReadKind.Complete : MancpnReadKind.Incomplete, data, null);
        }
        catch (EoshFormatException ex)
        {
            return new MancpnRead(MancpnReadKind.Corrupt, null, ex.Message);
        }
        catch (Exception ex) when (IsAccessError(ex))
        {
            return new MancpnRead(MancpnReadKind.IoError, null, ex.Message);
        }
    }

    private FileCheckResult CheckFiles(string dir, BuildManifest manifest)
    {
        var root = GameFilePaths.RootWithSeparator(dir);

        int missing = 0, mismatched = 0;
        long missingBytes = 0, mismatchedBytes = 0;
        var missingFiles = new List<string>();
        var mismatchedFiles = new List<FileSizeMismatch>();
        for (var i = 0; i < manifest.Files.Count; i++)
        {
            if ((i & 0xFF) == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
            }

            var file = manifest.Files[i];
            var fullPath = GameFilePaths.ResolveInside(root, file.RelativePath);
            long? length = null;
            if (fullPath is not null)
            {
                try
                {
                    var info = new FileInfo(fullPath);
                    if (info.Exists)
                    {
                        length = info.Length;
                    }
                }
                catch (Exception ex) when (IsAccessError(ex))
                {
                    length = null;
                }
            }

            if (length is null)
            {
                missing++;
                missingBytes += file.Size;
                if (missingFiles.Count < FileCheckResult.MaxListedFiles)
                {
                    missingFiles.Add(file.RelativePath);
                }
            }
            else if (length.Value != file.Size)
            {
                mismatched++;
                mismatchedBytes += file.Size;
                if (mismatchedFiles.Count < FileCheckResult.MaxListedFiles)
                {
                    mismatchedFiles.Add(new FileSizeMismatch(file.RelativePath, file.Size, length.Value));
                }
            }
        }

        return new FileCheckResult(manifest.Files.Count, missing, missingBytes, mismatched, mismatchedBytes)
        {
            MissingFiles = missingFiles,
            SizeMismatchFiles = mismatchedFiles,
        };
    }

    private static string DescribeUnidentified(BuildManifest manifest, GameCatalog catalog, MancpnState mancpnState)
    {
        var mancpnPart = mancpnState switch
        {
            MancpnState.Invalid => ".mancpn is invalid",
            MancpnState.Foreign => ".mancpn is incomplete",
            MancpnState.Unreadable => ".mancpn cannot be opened",
            _ => "no .mancpn",
        };
        var catalogPart = catalog.IsAvailable
            ? string.IsNullOrWhiteSpace(manifest.MetaAppName)
                ? "the manifest has no app name to look up in the catalog"
                : $"manifest app name '{manifest.MetaAppName}' is not in the catalog"
            : "the catalog is unavailable for a lookup by manifest app name";
        return $"The game could not be identified: {mancpnPart}, no catalog ids in the manifest custom fields, and {catalogPart}.";
    }

    /// <summary>
    /// Builds a match. The folder of a foreign entry is only probed when it is a local drive path; any other form
    /// (UNC, device path, relative) is never accessed and is treated as existing.
    /// </summary>
    private static RegistryMatch ToMatch(string egiFilePath, EgiRecord record, List<string> warnings)
    {
        if (!NativePath.IsLocalDrivePath(record.Dir))
        {
            warnings.Add(
                $"Registry entry {Path.GetFileName(egiFilePath)} has a folder that is not a local drive path; the folder was not accessed and is treated as existing.");
            return new RegistryMatch(egiFilePath, record.InstallationId, record.Dir, record.State, DirExists: true, DirIsUntrusted: true);
        }

        return new RegistryMatch(egiFilePath, record.InstallationId, record.Dir, record.State, DirectoryExistsSafe(record.Dir));
    }

    private static bool DirectoryExistsSafe(string path)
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

    private static ManifestSummary ToSummary(LoadedManifest loaded)
    {
        var m = loaded.Manifest;
        return new ManifestSummary
        {
            InstallationGuid = loaded.Guid,
            FilePath = loaded.File.FullName,
            LastWriteTimeUtc = loaded.File.LastWriteTimeUtc,
            FileLength = loaded.File.Length,
            ErrorKind = loaded.ErrorKind,
            Error = loaded.Error,
            BuildVersion = m?.BuildVersion ?? string.Empty,
            LaunchExe = m?.LaunchExe ?? string.Empty,
            LaunchCommand = m?.LaunchCommand ?? string.Empty,
            MetaAppName = m?.MetaAppName ?? string.Empty,
            CatalogNamespace = m?.CatalogNamespace,
            CatalogItemId = m?.CatalogItemId,
            CatalogAssetName = m?.CatalogAssetName,
            PrereqCount = m?.PrereqIds.Count ?? 0,
            FileCount = m?.Files.Count ?? 0,
            BuildSize = m?.BuildSize ?? 0,
        };
    }

    private static bool Same(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool IsHiddenSystem(DirectoryInfo directory)
    {
        const FileAttributes hiddenSystem = FileAttributes.Hidden | FileAttributes.System;
        return (directory.Attributes & hiddenSystem) == hiddenSystem;
    }

    private static bool IsAccessError(Exception ex) =>
        ex is UnauthorizedAccessException or IOException or SecurityException;

    private void Report(ScanPhase phase, string path) =>
        _progress?.Report(new ScanProgress(phase, path, _directoriesVisited, _gamesFound, _gamesAnalyzed));

    private sealed record LoadedManifest(
        FileInfo File,
        string Guid,
        BuildManifest? Manifest,
        ManifestErrorKind? ErrorKind,
        string? Error);
}
