namespace EgsLibraryImporter.Core.Manifests;

/// <summary>A file entry of a build manifest. <see cref="Size"/> is the sum of its chunk parts.</summary>
/// <param name="RelativePath">Path relative to the install folder, separated by '/'.</param>
/// <param name="Sha1">Lower-case hex SHA-1 recorded in the manifest.</param>
public sealed record ManifestFile(string RelativePath, long Size, string Sha1);

/// <summary>Parsed binary Epic build manifest (<c>.egstore\&lt;guid&gt;.manifest</c>).</summary>
public sealed record BuildManifest
{
    public const string CatalogNamespaceField = "CatalogNamespace";
    public const string CatalogItemIdField = "CatalogItemId";
    public const string CatalogAssetNameField = "CatalogAssetName";

    /// <summary>Version field of the file header, if the header carries one.</summary>
    public uint? HeaderVersion { get; init; }

    public byte MetaDataVersion { get; init; }

    public int FeatureLevel { get; init; }

    public bool IsFileData { get; init; }

    public uint AppId { get; init; }

    /// <summary>App name from the Meta section; not always equal to the catalog AppName.</summary>
    public required string MetaAppName { get; init; }

    public required string BuildVersion { get; init; }

    public required string LaunchExe { get; init; }

    public required string LaunchCommand { get; init; }

    public required string BuildId { get; init; }

    public required IReadOnlyList<string> PrereqIds { get; init; }

    public required string PrereqName { get; init; }

    public required string PrereqPath { get; init; }

    public required string PrereqArgs { get; init; }

    public required IReadOnlyList<ManifestFile> Files { get; init; }

    /// <summary>Sum of all file sizes; equals the <c>buildSize</c> EOSH stores.</summary>
    public required long BuildSize { get; init; }

    /// <summary>Custom fields; keys are compared case-insensitively. Empty when the section is absent.</summary>
    public required IReadOnlyDictionary<string, string> CustomFields { get; init; }

    public string? CatalogNamespace => GetCustomField(CatalogNamespaceField);

    public string? CatalogItemId => GetCustomField(CatalogItemIdField);

    public string? CatalogAssetName => GetCustomField(CatalogAssetNameField);

    /// <summary>Returns the custom field value, or null when it is missing or empty.</summary>
    public string? GetCustomField(string key) =>
        CustomFields.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
}
