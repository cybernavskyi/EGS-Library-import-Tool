using System.Globalization;
using System.Text;
using System.Text.Json;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Core.Eglv2;

/// <summary>What goes into a game's <c>.item</c> file (the old launcher's manifest record).</summary>
public sealed record ItemData
{
    public required string InstallationGuid { get; init; }

    public required string InstallLocation { get; init; }

    /// <summary><c>&lt;InstallLocation&gt;\.egstore</c>.</summary>
    public required string ManifestLocation { get; init; }

    /// <summary>The manifest file in <c>.egstore</c>.</summary>
    public required string CompleteManifestPath { get; init; }

    public required string PendingManifestPath { get; init; }

    public required string LaunchCommand { get; init; }

    public required string LaunchExecutable { get; init; }

    /// <summary>Build version of the manifest (<c>CompleteVersion</c> and <c>AppVersionString</c>).</summary>
    public required string Version { get; init; }

    public required string DisplayName { get; init; }

    /// <summary>Size of the build (<c>InstallSize</c>).</summary>
    public required long InstallSize { get; init; }

    public required string CatalogNamespace { get; init; }

    public required string CatalogItemId { get; init; }

    public required string AppName { get; init; }

    /// <summary>
    /// <c>EoshRevision</c>. The old launcher wrote the EOSH revision of the entry here; the new launcher has no EOSH
    /// registry, so a neutral value of 32 zeros is written (whether the new launcher reads it is not known).
    /// </summary>
    public string EoshRevision { get; init; } = ItemSerializer.NeutralRevision;

    /// <summary>The data of a game found by the scan. The display name is the catalog title, else the folder name.</summary>
    public static ItemData FromDraft(RegistrationDraft draft, string? title)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(draft.Dir));
        return new ItemData
        {
            InstallationGuid = draft.InstallationId,
            InstallLocation = draft.Dir,
            ManifestLocation = draft.MetaDir,
            CompleteManifestPath = draft.ManifestPath,
            PendingManifestPath = draft.PendingManifestPath,
            LaunchCommand = draft.LaunchCommand,
            LaunchExecutable = draft.LaunchExe,
            Version = draft.Version,
            DisplayName = string.IsNullOrWhiteSpace(title) ? folderName : title,
            InstallSize = draft.BuildSize,
            CatalogNamespace = draft.SandboxId,
            CatalogItemId = draft.ItemId,
            AppName = draft.ArtifactId,
        };
    }
}

/// <summary>The fields of an existing <c>.item</c> that the importer looks at.</summary>
public sealed record ItemSummary(string InstallationGuid, string InstallLocation, string CatalogNamespace, string CatalogItemId, string AppName);

/// <summary>
/// Writes a game's <c>.item</c> exactly in the form the old launcher wrote them: JSON with one TAB indent and
/// <c>"key": value</c>, CRLF line breaks, no BOM, no trailing line break, the fields in the launcher's order. Text
/// outside printable ASCII is written as <c>\uXXXX</c>, so the file is plain ASCII.
/// </summary>
public static class ItemSerializer
{
    /// <summary>32 zeros: <c>EoshRevision</c> and <c>InstallSessionId</c> when there is nothing better to write.</summary>
    public const string NeutralRevision = "00000000000000000000000000000000";

    /// <summary>Largest <c>.item</c> that is read (real files are about 3 KB).</summary>
    public const int MaxFileSize = 1024 * 1024;

    public const string FileExtension = ".item";

    /// <exception cref="ArgumentException">A text contains a lone surrogate.</exception>
    public static byte[] Serialize(ItemData data) =>
        TrySerialize(data) ?? throw new ArgumentException("A text of the .item cannot be written (invalid UTF-16).", nameof(data));

    /// <summary>The bytes of the <c>.item</c>, or null when a text contains a lone surrogate.</summary>
    public static byte[]? TrySerialize(ItemData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var w = new Writer();
        w.Number("FormatVersion", 0);
        w.String("EoshRevision", data.EoshRevision);
        w.Bool("bIsIncompleteInstall", false);
        w.String("LaunchCommand", data.LaunchCommand);
        w.String("LaunchExecutable", data.LaunchExecutable);
        w.String("ManifestLocation", data.ManifestLocation);
        w.String("CompleteManifestPath", data.CompleteManifestPath);
        w.String("CompleteVersion", data.Version);
        w.String("PendingManifestPath", data.PendingManifestPath);
        w.String("ManifestHash", string.Empty);
        w.String("SDMetaHash", string.Empty);
        w.String("SDMetaLocation", string.Empty);
        w.Bool("bIsApplication", true);
        w.Bool("bIsExecutable", true);
        w.Bool("bIsManaged", false);
        w.Bool("bIsFab", false);
        w.Bool("bNeedsValidation", false);
        w.Bool("bSDMetaMigrated", false);
        w.Bool("bRequiresAuth", true);
        w.Bool("bAllowMultipleInstances", false);
        w.Bool("bCanRunOffline", true);
        w.Bool("bAllowUriCmdArgs", false);
        w.Bool("bLaunchElevated", false);
        w.EmptyArray("BaseURLs");
        w.String("BuildLabel", string.Empty);
        w.StringArray("AppCategories", ["public", "games", "applications"]);
        w.EmptyArray("ChunkDbs");
        w.EmptyArray("CompatibleApps");
        w.String("DisplayName", data.DisplayName);
        w.String("InstallationGuid", data.InstallationGuid);
        w.String("InstallLocation", data.InstallLocation);
        w.String("InstallSessionId", NeutralRevision);
        w.EmptyArray("InstallTags");
        w.EmptyArray("InstallComponents");
        w.String("HostInstallationGuid", string.Empty);
        w.String("PrereqSHA1Hash", string.Empty);
        w.String("LastPrereqSucceededSHA1Hash", string.Empty);
        w.String("StagingLocation", data.ManifestLocation + "/bps");
        w.String("TechnicalType", "public,games,applications");
        w.String("VaultThumbnailUrl", string.Empty);
        w.String("VaultTitleText", string.Empty);
        w.Number("InstallSize", data.InstallSize);
        w.String("MainWindowProcessName", string.Empty);
        w.EmptyArray("ProcessNames");
        w.EmptyArray("BackgroundProcessNames");
        w.EmptyArray("IgnoredProcessNames");
        w.EmptyArray("DlcProcessNames");
        w.String("MandatoryAppFolderName", Path.GetFileName(Path.TrimEndingDirectorySeparator(data.InstallLocation)));
        w.String("OwnershipToken", "false");
        w.Number("SidecarConfigRevision", 0);
        w.String("SidecarDeploymentId", string.Empty);
        w.Number("PreloadState", 0);
        w.String("CatalogNamespace", data.CatalogNamespace);
        w.String("CatalogItemId", data.CatalogItemId);
        w.String("AppName", data.AppName);
        w.String("AppVersionString", data.Version);
        w.String("MainGameCatalogNamespace", string.Empty);
        w.String("MainGameCatalogItemId", string.Empty);
        w.String("MainGameAppName", string.Empty);
        w.EmptyArray("AllowedUriEnvVars");
        return w.Finish();
    }

    /// <summary>Reads the fields the importer needs from an <c>.item</c>; tolerant to whitespace, order, case, LF and a BOM.</summary>
    /// <exception cref="EoshFormatException">Not valid JSON, or a needed field is missing.</exception>
    public static ItemSummary Parse(ReadOnlyMemory<byte> bytes)
    {
        using var document = JsonText.ParseDocument(bytes, "The .item file");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new EoshFormatException(EoshErrorKind.InvalidStructure, ".item root is not a JSON object.");
        }

        return new ItemSummary(
            Required(root, "InstallationGuid"),
            Required(root, "InstallLocation"),
            Required(root, "CatalogNamespace"),
            Required(root, "CatalogItemId"),
            Required(root, "AppName"));
    }

    /// <exception cref="EoshFormatException">Invalid content or too large.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static ItemSummary ReadFile(string path)
    {
        byte[] bytes;
        try
        {
            bytes = BoundedFile.ReadAllBytes(path, MaxFileSize);
        }
        catch (FileTooLargeException)
        {
            throw new EoshFormatException(EoshErrorKind.TooLarge, $".item is larger than {MaxFileSize} bytes.");
        }

        return Parse(bytes);
    }

    private static string Required(JsonElement root, string name)
    {
        if (JsonText.TryGetProperty(root, name, StringComparison.OrdinalIgnoreCase, out var value) && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() ?? string.Empty;
        }

        throw new EoshFormatException(EoshErrorKind.InvalidStructure, $".item field '{name}' is missing or is not a string.");
    }

    private sealed class Writer
    {
        private readonly StringBuilder _sb = new(4096);
        private bool _first = true;
        private bool _invalid;

        public Writer() => _sb.Append('{');

        public void Number(string key, long value) => Key(key).Append(value.ToString(CultureInfo.InvariantCulture));

        public void Bool(string key, bool value) => Key(key).Append(value ? "true" : "false");

        public void String(string key, string value) => AppendString(Key(key), value);

        public void EmptyArray(string key) => Key(key).Append("[]");

        public void StringArray(string key, IReadOnlyList<string> values)
        {
            Key(key).Append('[');
            for (var i = 0; i < values.Count; i++)
            {
                _sb.Append(i == 0 ? "\r\n\t\t" : ",\r\n\t\t");
                AppendString(_sb, values[i]);
            }

            _sb.Append("\r\n\t]");
        }

        public byte[]? Finish()
        {
            _sb.Append("\r\n}");
            return _invalid ? null : Encoding.ASCII.GetBytes(_sb.ToString());
        }

        private StringBuilder Key(string key)
        {
            _sb.Append(_first ? "\r\n\t" : ",\r\n\t");
            _first = false;
            AppendString(_sb, key);
            return _sb.Append(": ");
        }

        private void AppendString(StringBuilder sb, string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            sb.Append('"');
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                    {
                        _invalid = true;
                        return;
                    }
                }
                else if (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(value[i - 1])))
                {
                    _invalid = true;
                    return;
                }

                switch (c)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (c < 0x20 || c > 0x7E)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }

                        break;
                }
            }

            sb.Append('"');
        }
    }
}
