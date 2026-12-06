namespace EgsLibraryImporter.Core.Eosh;

public static class EgiStates
{
    public const string Installed = "Installed";
    public const string Incomplete = "Incomplete";
}

/// <summary><c>manifestData</c> / <c>pendingManifestData</c> object of an <c>.egi</c> entry.</summary>
public sealed record EgiManifestData(
    string Version,
    string LaunchCommand,
    string LaunchExe,
    string PrereqSha1Hash,
    long BuildSize)
{
    public static EgiManifestData Empty { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty, 0);
}

/// <summary>
/// One EOSH registry entry (<c>InstalledItems\&lt;installationId&gt;.egi</c>, root <c>{"v4":{...}}</c>).
/// Deliberately has no member for <c>manifestUris</c>: those signed CDN links are never read into memory.
/// </summary>
public sealed record EgiRecord
{
    public required string InstallationId { get; init; }

    /// <summary><see cref="EgiStates.Installed"/> or <see cref="EgiStates.Incomplete"/>; other values are kept verbatim.</summary>
    public required string State { get; init; }

    public string Revision { get; init; } = string.Empty;

    public required string Dir { get; init; }

    public string MetaDir { get; init; } = string.Empty;

    public string ManifestPath { get; init; } = string.Empty;

    public string PendingManifestPath { get; init; } = string.Empty;

    public string Platform { get; init; } = string.Empty;

    /// <summary>Catalog namespace.</summary>
    public required string SandboxId { get; init; }

    /// <summary>Catalog item id.</summary>
    public required string ItemId { get; init; }

    /// <summary>AppName (catalog asset name).</summary>
    public required string ArtifactId { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<string> PendingTags { get; init; } = [];

    public string StagedVersion { get; init; } = string.Empty;

    public EgiManifestData ManifestData { get; init; } = EgiManifestData.Empty;

    public EgiManifestData PendingManifestData { get; init; } = EgiManifestData.Empty;

    public bool IsInstalled => string.Equals(State, EgiStates.Installed, StringComparison.OrdinalIgnoreCase);

    public bool IsIncomplete => string.Equals(State, EgiStates.Incomplete, StringComparison.OrdinalIgnoreCase);
}
