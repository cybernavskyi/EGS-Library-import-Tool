using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Manifests;

namespace EgsLibraryImporter.Core.Scanning;

public sealed record ScanOptions
{
    public const int DefaultMaxDepth = 8;

    /// <summary>How many folder levels below each root are inspected. 0 = only the root itself.</summary>
    public int MaxDepth { get; init; } = DefaultMaxDepth;

    /// <summary>
    /// When true, files whose size differs from the manifest make the game <see cref="GameStatus.IncompleteFiles"/>.
    /// When false (default) such files only add a warning and the game stays importable
    /// (typical case: the user replaced a DLL such as <c>nvngx_dlss.dll</c>). Missing files always block.
    /// </summary>
    public bool SizeMismatchBlocksImport { get; init; }
}

public enum ScanPhase
{
    Discovering,
    Analyzing,
}

public sealed record ScanProgress(
    ScanPhase Phase,
    string CurrentPath,
    int DirectoriesVisited,
    int GamesFound,
    int GamesAnalyzed);

/// <summary>
/// Classification of a found game folder. Declared order is not the priority order; the priority is
/// UnsupportedManifest, Unidentified, LauncherNotFound, LauncherListUnavailable, AlreadyRegistered, PendingLauncherImport,
/// IncompleteFiles, MancpnConflict, ConflictBlocked, ConflictReplaceable, NotInLibrary, Ready.
/// LauncherListUnavailable and PendingLauncherImport only occur with the new launcher (<see cref="LauncherKind.Eglv2"/>),
/// LauncherNotFound only when no launcher was found (<see cref="LauncherKind.None"/>).
/// </summary>
public enum GameStatus
{
    Ready,
    AlreadyRegistered,
    ConflictReplaceable,
    ConflictBlocked,
    IncompleteFiles,
    NotInLibrary,
    Unidentified,
    UnsupportedManifest,

    /// <summary>
    /// The existing <c>.mancpn</c> can be read but names another catalog item than the one identified for this
    /// folder. It is never overwritten, so the game cannot be imported until it is resolved by hand.
    /// </summary>
    MancpnConflict,

    /// <summary>
    /// New launcher only: an <c>.item</c> for this game (or with this installation id) already waits in the launcher's
    /// <c>Manifests</c> folder; the launcher imports it when it starts. Nothing is written again.
    /// </summary>
    PendingLauncherImport,

    /// <summary>
    /// New launcher only: its list of installations (or the <c>Manifests</c> folder) cannot be read, so it is unknown
    /// whether the game is registered already. Nothing is imported.
    /// </summary>
    LauncherListUnavailable,

    /// <summary>
    /// Neither the new launcher's data nor the EOSH registry was found (<see cref="LauncherKind.None"/>): there is no
    /// launcher to register the game with, and it is unknown whether it is registered. Nothing is imported.
    /// </summary>
    LauncherNotFound,
}

public enum IdentitySource
{
    None,

    /// <summary><c>.mancpn</c> next to the selected manifest.</summary>
    Mancpn,

    /// <summary>CatalogNamespace / CatalogItemId / CatalogAssetName custom fields of the manifest.</summary>
    ManifestCustomFields,

    /// <summary>Manifest Meta app name found in the catalog as <c>releaseInfo.appId</c>.</summary>
    CatalogByMetaAppName,
}

public enum MancpnState
{
    Missing,
    Present,

    /// <summary>
    /// The file exists but cannot be read (garbage, zeros, truncated) or holds no values. The import moves it to the
    /// Recycle Bin and writes a new one.
    /// </summary>
    Invalid,

    /// <summary>The file can be read but names another catalog item; it is never touched (<see cref="GameStatus.MancpnConflict"/>).</summary>
    Foreign,

    /// <summary>
    /// The file exists but could not be opened or read due to an I/O or access error; it is never touched
    /// (<see cref="GameStatus.MancpnConflict"/>) because it may belong to another catalog item.
    /// </summary>
    Unreadable,
}

public sealed record GameIdentity(string CatalogNamespace, string CatalogItemId, string AppName);

public sealed record PathIssue(string Path, string Reason);

/// <summary>Summary of one <c>.manifest</c> file (no file list).</summary>
public sealed record ManifestSummary
{
    /// <summary>File name without extension; becomes the installation id.</summary>
    public required string InstallationGuid { get; init; }

    public required string FilePath { get; init; }

    public required DateTime LastWriteTimeUtc { get; init; }

    /// <summary>Size of the manifest file in bytes at scan time.</summary>
    public long FileLength { get; init; }

    public ManifestErrorKind? ErrorKind { get; init; }

    public string? Error { get; init; }

    public bool IsReadable => Error is null;

    public string BuildVersion { get; init; } = string.Empty;

    public string LaunchExe { get; init; } = string.Empty;

    public string LaunchCommand { get; init; } = string.Empty;

    public string MetaAppName { get; init; } = string.Empty;

    public string? CatalogNamespace { get; init; }

    public string? CatalogItemId { get; init; }

    public string? CatalogAssetName { get; init; }

    public int PrereqCount { get; init; }

    public int FileCount { get; init; }

    public long BuildSize { get; init; }
}

/// <summary>A manifest file whose size on disk differs from the manifest.</summary>
/// <param name="RelativePath">Path relative to the game folder as written in the manifest.</param>
public sealed record FileSizeMismatch(string RelativePath, long ExpectedSize, long ActualSize);

/// <summary>Existence and size check of manifest files on disk (no hashing).</summary>
public sealed record FileCheckResult(
    int TotalFiles,
    int MissingCount,
    long MissingBytes,
    int SizeMismatchCount,
    long SizeMismatchBytes)
{
    /// <summary>Maximum number of file names kept in <see cref="MissingFiles"/> and <see cref="SizeMismatchFiles"/>.</summary>
    public const int MaxListedFiles = 20;

    /// <summary>First <see cref="MaxListedFiles"/> missing files (relative paths); the full count is <see cref="MissingCount"/>.</summary>
    public IReadOnlyList<string> MissingFiles { get; init; } = [];

    /// <summary>First <see cref="MaxListedFiles"/> files with a different size; the full count is <see cref="SizeMismatchCount"/>.</summary>
    public IReadOnlyList<FileSizeMismatch> SizeMismatchFiles { get; init; } = [];

    public int ProblemCount => MissingCount + SizeMismatchCount;

    public bool IsComplete => ProblemCount == 0;
}

/// <summary>
/// A registry entry of the same game (same sandboxId + itemId + artifactId). With the new launcher it is a line of its
/// installations list: <see cref="EgiFilePath"/> is then the path of <c>installations.jsonl</c> (never replaceable).
/// </summary>
/// <param name="DirIsUntrusted">
/// The entry's folder is not a local drive path (UNC, device path, relative): the file system was not accessed
/// for it and <paramref name="DirExists"/> is assumed true.
/// </param>
public sealed record RegistryMatch(
    string EgiFilePath,
    string InstallationId,
    string Dir,
    string State,
    bool DirExists,
    bool DirIsUntrusted = false)
{
    public bool IsIncomplete => string.Equals(State, EgiStates.Incomplete, StringComparison.OrdinalIgnoreCase);

    /// <summary>The entry file has the standard name <c>&lt;32 hex&gt;.egi</c>.</summary>
    public bool HasStandardFileName => Identifiers.IsEgiFileName(System.IO.Path.GetFileName(EgiFilePath));

    /// <summary>
    /// A conflicting entry can be replaced if it is Incomplete or its folder no longer exists, its folder is a local
    /// path and its file has the standard name.
    /// </summary>
    public bool IsReplaceable => HasStandardFileName && !DirIsUntrusted && (IsIncomplete || !DirExists);
}

/// <summary>Everything needed to write the future <c>.egi</c> (minus the revision) and <c>.mancpn</c>.</summary>
public sealed record RegistrationDraft
{
    public const string DefaultPlatform = "Windows";

    public required string InstallationId { get; init; }

    public required string Dir { get; init; }

    public required string MetaDir { get; init; }

    public required string ManifestPath { get; init; }

    public required string PendingManifestPath { get; init; }

    public string Platform { get; init; } = DefaultPlatform;

    public required string SandboxId { get; init; }

    public required string ItemId { get; init; }

    public required string ArtifactId { get; init; }

    public required string Version { get; init; }

    public required string LaunchCommand { get; init; }

    public required string LaunchExe { get; init; }

    public required long BuildSize { get; init; }

    public required string MancpnPath { get; init; }

    public required MancpnState MancpnState { get; init; }

    public bool NeedsMancpn => MancpnState != MancpnState.Present;

    /// <summary>Registry entries of the same game that the import would replace (ConflictReplaceable).</summary>
    public IReadOnlyList<string> ReplacesEgiFiles { get; init; } = [];

    public EgiRecord ToEgiRecord(EoshRevision revision) => new()
    {
        InstallationId = InstallationId,
        State = EgiStates.Installed,
        Revision = revision.ToRevisionString(),
        Dir = Dir,
        MetaDir = MetaDir,
        ManifestPath = ManifestPath,
        PendingManifestPath = PendingManifestPath,
        Platform = Platform,
        SandboxId = SandboxId,
        ItemId = ItemId,
        ArtifactId = ArtifactId,
        Tags = [],
        PendingTags = [],
        StagedVersion = string.Empty,

        // prereqSHA1Hash is left empty: how EOSH computes it for games with prerequisites is unknown.
        ManifestData = new EgiManifestData(Version, LaunchCommand, LaunchExe, string.Empty, BuildSize),
        PendingManifestData = EgiManifestData.Empty,
    };

    public MancpnData ToMancpnData() => new(SandboxId, ItemId, ArtifactId);
}

/// <summary>
/// An add-on (DLC) whose manifest lies in the game's <c>.egstore</c>: a readable manifest without a launch executable
/// whose catalog item is in the game's namespace and names the game's item as <c>mainGameItem</c> in the catalog.
/// </summary>
public sealed record ScannedAddOn
{
    public required string CatalogNamespace { get; init; }

    public required string CatalogItemId { get; init; }

    /// <summary>Catalog title, when not empty.</summary>
    public string? Title { get; init; }

    /// <summary>Installation ids (manifest file names) of every manifest of this add-on; the launcher may leave more than one.</summary>
    public required IReadOnlyList<string> InstallationGuids { get; init; }

    /// <summary>Build size of the newest of those manifests.</summary>
    public long BuildSize { get; init; }

    /// <summary>
    /// Installation ids of readable registry entries with this add-on's sandboxId + itemId that point at the game's
    /// folder. The launcher registers an add-on under a new installation id, so the manifest file names do not tell.
    /// </summary>
    public IReadOnlyList<string> RegisteredInstallationIds { get; init; } = [];

    public bool IsRegistered => RegisteredInstallationIds.Count > 0;
}

public sealed record ScannedGame
{
    public required string Directory { get; init; }

    /// <summary>Catalog title, when the catalog is available and lists the game.</summary>
    public string? Title { get; init; }

    public required GameStatus Status { get; init; }

    /// <summary>Human-readable explanation of <see cref="Status"/> (English).</summary>
    public required string Reason { get; init; }

    public ManifestSummary? SelectedManifest { get; init; }

    /// <summary>All other manifests in <c>.egstore</c> (usually DLC or stale builds), including unreadable ones.</summary>
    public required IReadOnlyList<ManifestSummary> OtherManifests { get; init; }

    /// <summary>
    /// Add-ons (DLC) of this game recognized among <see cref="OtherManifests"/>, one per catalog item. Information
    /// only: they never change the status and the import never registers them.
    /// </summary>
    public IReadOnlyList<ScannedAddOn> AddOns { get; init; } = [];

    public GameIdentity? Identity { get; init; }

    public IdentitySource IdentitySource { get; init; }

    public MancpnState MancpnState { get; init; }

    public FileCheckResult? Files { get; init; }

    /// <summary>Registry entry of this game pointing at this very folder.</summary>
    public RegistryMatch? RegisteredEntry { get; init; }

    /// <summary>Registry entries of this game pointing at other folders.</summary>
    public IReadOnlyList<RegistryMatch> ConflictingEntries { get; init; } = [];

    /// <summary>New launcher: the <c>.item</c> waiting in the <c>Manifests</c> folder for this game (<see cref="GameStatus.PendingLauncherImport"/>).</summary>
    public string? PendingItemPath { get; init; }

    /// <summary>Set only for <see cref="GameStatus.Ready"/> and <see cref="GameStatus.ConflictReplaceable"/>.</summary>
    public RegistrationDraft? Draft { get; init; }

    public IReadOnlyList<string> Warnings { get; init; } = [];
}

public sealed record ScanResult
{
    public required IReadOnlyList<string> Roots { get; init; }

    public required IReadOnlyList<ScannedGame> Games { get; init; }

    /// <summary>Roots that do not exist, are not folders, or are invalid paths.</summary>
    public required IReadOnlyList<PathIssue> RootIssues { get; init; }

    /// <summary>Folders that could not be listed during the walk.</summary>
    public required IReadOnlyList<PathIssue> InaccessiblePaths { get; init; }

    /// <summary>
    /// Folders that were deliberately not searched (junctions and symbolic links, hidden system folders, folders at the
    /// depth limit, game folders whose folder or <c>.egstore</c> is a junction). At most
    /// <see cref="MaxListedSkippedFolders"/> are listed; the total is <see cref="SkippedFolderCount"/>.
    /// </summary>
    public IReadOnlyList<PathIssue> SkippedFolders { get; init; } = [];

    public int SkippedFolderCount { get; init; }

    /// <summary>How many of the skipped folders (listed or not) were skipped at the depth limit.</summary>
    public int DepthLimitSkippedCount { get; init; }

    /// <summary>The reason recorded in <see cref="SkippedFolders"/> for a folder skipped at the depth limit.</summary>
    public static string DepthLimitReason(int maxDepth) => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"The depth limit ({maxDepth} level(s) below the root) was reached; its sub-folders were not searched.");

    public const int MaxListedSkippedFolders = 50;

    /// <summary>File names of registry entries that cannot be read (garbage, zeros, truncated, too large).</summary>
    public IReadOnlyList<string> UnreadableRegistryEntries { get; init; } = [];

    public required IReadOnlyList<string> Warnings { get; init; }

    public required string CatalogPath { get; init; }

    public required CatalogState CatalogState { get; init; }

    public string? CatalogError { get; init; }

    public int CatalogItemCount { get; init; }

    public required string RegistryDirectory { get; init; }

    public required bool RegistryAvailable { get; init; }

    /// <summary>Current <c>Revision.json</c> content; a new entry would use <see cref="EoshRevision.Next"/>.</summary>
    public EoshRevision? RegistryRevision { get; init; }

    public int RegistryEntryCount { get; init; }

    public int RegistryInvalidEntryCount { get; init; }

    /// <summary>The registry snapshot the scan was classified against; an import plan is built from it (EOSH only).</summary>
    public EoshRegistrySnapshot? Registry { get; init; }

    /// <summary>
    /// The launcher the scan worked with. <see cref="LauncherKind.None"/>: neither launcher's data was found (the scan
    /// then behaves as for a missing EOSH registry and nothing can be imported).
    /// </summary>
    public LauncherKind Launcher { get; init; } = LauncherKind.Eosh;

    /// <summary>
    /// New launcher only: the state the scan was classified against (installations list and waiting <c>.item</c> files);
    /// an import plan is built from it. With the new launcher <see cref="RegistryDirectory"/> is the list's path and
    /// <see cref="RegistryAvailable"/> tells whether the list and the <c>Manifests</c> folder could be read.
    /// </summary>
    public Eglv2Snapshot? Eglv2 { get; init; }
}
