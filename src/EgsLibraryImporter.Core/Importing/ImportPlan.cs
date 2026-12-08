using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>An existing registry entry of the same game that the import replaces.</summary>
public sealed record ReplacedEntry(string EgiFilePath, string InstallationId, string Dir, string State, bool DirExists);

/// <summary>One game of an import plan: exactly what will be written.</summary>
public sealed record PlannedGame
{
    public required string Directory { get; init; }

    public string? Title { get; init; }

    public required RegistrationDraft Draft { get; init; }

    public string InstallationId => Draft.InstallationId;

    /// <summary>Revision this game's entry gets; also the number written to <c>Revision.json</c> after this game (EOSH; default with the new launcher).</summary>
    public required EoshRevision Revision { get; init; }

    /// <summary>Full path of the new <c>.egi</c> file, or with the new launcher of the new <c>.item</c> file in the <c>Manifests</c> folder.</summary>
    public required string EgiPath { get; init; }

    /// <summary>Exact bytes of the new <c>.egi</c> (or <c>.item</c> with the new launcher).</summary>
    public required byte[] EgiBytes { get; init; }

    public required string MancpnPath { get; init; }

    /// <summary>Bytes of the <c>.mancpn</c> to create, or null when a matching one already exists.</summary>
    public byte[]? MancpnBytes { get; init; }

    public bool WritesMancpn => MancpnBytes is not null;

    /// <summary>
    /// The existing <c>.mancpn</c> could not be read at scan time (garbage, zeros, truncated): the import moves it to the
    /// Recycle Bin before writing a new one, and reports a warning.
    /// </summary>
    public bool RecyclesUnreadableMancpn { get; init; }

    public required IReadOnlyList<ReplacedEntry> Replaces { get; init; }

    public required string ManifestPath { get; init; }

    public required long ManifestLength { get; init; }

    public required DateTime ManifestLastWriteTimeUtc { get; init; }
}

public enum ImportRejectionKind
{
    /// <summary>The scan status does not allow an import.</summary>
    StatusNotImportable,

    /// <summary>The scan produced no registration draft.</summary>
    NoDraft,

    /// <summary>The existing <c>.mancpn</c> changed since the scan and can no longer be read; the game is not imported.</summary>
    UnreadableMancpn,

    /// <summary>The manifest file is gone.</summary>
    ManifestMissing,

    /// <summary>The manifest file changed (size or time) since the scan.</summary>
    ManifestChanged,

    /// <summary>The registry already has a file with the target entry name.</summary>
    TargetEntryExists,

    /// <summary>An existing <c>.mancpn</c> names another catalog item; it is never overwritten.</summary>
    ForeignMancpn,

    /// <summary>The installation id or a catalog id has an unsupported format, or text cannot be encoded.</summary>
    InvalidIdentifier,

    /// <summary>The game folder or its <c>.egstore</c> is a junction or symbolic link.</summary>
    ReparsePoint,

    /// <summary>Files cannot be created in the game's <c>.egstore</c> (or the old <c>.mancpn</c> cannot be moved away).</summary>
    NotWritable,

    /// <summary>The registry entry with the target name exists but cannot be read.</summary>
    TargetEntryUnreadable,
}

/// <summary>A selected game that will not be imported.</summary>
public sealed record RejectedGame(string Directory, string? Title, GameStatus Status, ImportRejectionKind Kind, string Reason);

public sealed record ImportPlan
{
    /// <summary>The launcher the plan writes for. With <see cref="LauncherKind.Eglv2"/> <see cref="RegistryDirectory"/> is the <c>Manifests</c> folder.</summary>
    public LauncherKind Launcher { get; init; } = LauncherKind.Eosh;

    public required string RegistryDirectory { get; init; }

    /// <summary><c>Revision.json</c> content the plan was built on.</summary>
    public required EoshRevision BaseRevision { get; init; }

    public required RegistryFingerprint Fingerprint { get; init; }

    /// <summary>New launcher only: its state when the plan was built (installations list and waiting <c>.item</c> files).</summary>
    public Eglv2Fingerprint? Eglv2Fingerprint { get; init; }

    /// <summary>Games in the order they will be written.</summary>
    public required IReadOnlyList<PlannedGame> Games { get; init; }

    public required IReadOnlyList<RejectedGame> Rejected { get; init; }

    public EoshRevision FinalRevision => Games.Count == 0 ? BaseRevision : Games[^1].Revision;
}

public enum ImportPlanningErrorKind
{
    RegistryUnavailable,
    RevisionUnavailable,

    /// <summary>Two selected folders hold the same game (or the same folder was selected twice).</summary>
    DuplicateGame,

    /// <summary>A conflicting entry listed by the scan is not in the registry snapshot.</summary>
    ReplacedEntryNotInSnapshot,
}

public sealed class ImportPlanningException : Exception
{
    public ImportPlanningException(ImportPlanningErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    public ImportPlanningErrorKind Kind { get; }
}
