using System.Globalization;
using System.Text;
using System.Text.Json;

namespace EgsLibraryImporter.Core.Eosh;

/// <summary>
/// Reads and writes EOSH <c>.egi</c> entries.
/// Output is compact UTF-8 JSON without BOM or trailing newline, keys in the exact order EOSH uses:
/// <c>{"v4":{"installationId","state","revision","dir","metaDir","manifestPath","pendingManifestPath","platform",
/// "sandboxId","itemId","artifactId","tags","pendingTags","stagedVersion","manifestData","pendingManifestData"}}</c>,
/// manifest data keys <c>version, launchCommand, launchExe, prereqSHA1Hash, buildSize</c>.
/// </summary>
public static class EgiSerializer
{
    public const string SupportedRootVersion = "v4";

    public static byte[] Serialize(EgiRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var sb = new StringBuilder(1024);
        sb.Append("{\"v4\":{");
        AppendProperty(sb, "installationId", record.InstallationId);
        sb.Append(',');
        AppendProperty(sb, "state", record.State);
        sb.Append(',');
        AppendProperty(sb, "revision", record.Revision);
        sb.Append(',');
        AppendProperty(sb, "dir", record.Dir);
        sb.Append(',');
        AppendProperty(sb, "metaDir", record.MetaDir);
        sb.Append(',');
        AppendProperty(sb, "manifestPath", record.ManifestPath);
        sb.Append(',');
        AppendProperty(sb, "pendingManifestPath", record.PendingManifestPath);
        sb.Append(',');
        AppendProperty(sb, "platform", record.Platform);
        sb.Append(',');
        AppendProperty(sb, "sandboxId", record.SandboxId);
        sb.Append(',');
        AppendProperty(sb, "itemId", record.ItemId);
        sb.Append(',');
        AppendProperty(sb, "artifactId", record.ArtifactId);
        sb.Append(',');
        AppendStringArray(sb, "tags", record.Tags);
        sb.Append(',');
        AppendStringArray(sb, "pendingTags", record.PendingTags);
        sb.Append(',');
        AppendProperty(sb, "stagedVersion", record.StagedVersion);
        sb.Append(',');
        AppendManifestData(sb, "manifestData", record.ManifestData);
        sb.Append(',');
        AppendManifestData(sb, "pendingManifestData", record.PendingManifestData);
        sb.Append("}}");

        return JsonText.StrictUtf8.GetBytes(sb.ToString());
    }

    /// <summary>Parses an entry. Unknown fields (including <c>manifestUris</c>) are ignored and never retained.</summary>
    /// <exception cref="EoshFormatException">Invalid JSON, a root other than <c>v4</c>, or missing required fields.</exception>
    public static EgiRecord Parse(ReadOnlyMemory<byte> utf8Json)
    {
        using var document = JsonText.ParseDocument(utf8Json, "Registry entry");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new EoshFormatException(EoshErrorKind.InvalidStructure, "Registry entry root is not a JSON object.");
        }

        if (!root.TryGetProperty(SupportedRootVersion, out var v4))
        {
            // Only version-like keys ("v5") are echoed; anything else is described without its content.
            var names = root.EnumerateObject().Select(p => p.Name).ToList();
            var versionKey = names.FirstOrDefault(IsVersionKey);
            var described = versionKey is not null
                ? $"'{versionKey}'"
                : names.Count == 0 ? "an empty root object" : "an unexpected root key";
            throw new EoshFormatException(
                EoshErrorKind.UnsupportedVersion,
                $"Registry entry version is not supported: expected '{SupportedRootVersion}', found {described}.");
        }

        if (v4.ValueKind != JsonValueKind.Object)
        {
            throw new EoshFormatException(EoshErrorKind.InvalidStructure, "Registry entry 'v4' is not a JSON object.");
        }

        return new EgiRecord
        {
            InstallationId = RequiredString(v4, "installationId"),
            State = RequiredString(v4, "state"),
            Revision = OptionalString(v4, "revision"),
            Dir = RequiredString(v4, "dir"),
            MetaDir = OptionalString(v4, "metaDir"),
            ManifestPath = OptionalString(v4, "manifestPath"),
            PendingManifestPath = OptionalString(v4, "pendingManifestPath"),
            Platform = OptionalString(v4, "platform"),
            SandboxId = RequiredString(v4, "sandboxId"),
            ItemId = RequiredString(v4, "itemId"),
            ArtifactId = RequiredString(v4, "artifactId"),
            Tags = OptionalStringArray(v4, "tags"),
            PendingTags = OptionalStringArray(v4, "pendingTags"),
            StagedVersion = OptionalString(v4, "stagedVersion"),
            ManifestData = OptionalManifestData(v4, "manifestData"),
            PendingManifestData = OptionalManifestData(v4, "pendingManifestData"),
        };
    }

    /// <exception cref="EoshFormatException">Invalid content, or the file is larger than <see cref="EoshRegistryReader.MaxEgiFileSize"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static EgiRecord ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        byte[] bytes;
        try
        {
            bytes = BoundedFile.ReadAllBytes(path, EoshRegistryReader.MaxEgiFileSize);
        }
        catch (FileTooLargeException)
        {
            throw new EoshFormatException(EoshErrorKind.TooLarge, $"Registry entry is larger than {EoshRegistryReader.MaxEgiFileSize} bytes.");
        }

        return Parse(bytes);
    }

    /// <summary>Serializes, or returns null when a value cannot be encoded (for example a lone surrogate).</summary>
    public static byte[]? TrySerialize(EgiRecord record)
    {
        try
        {
            return Serialize(record);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static void AppendProperty(StringBuilder sb, string name, string value)
    {
        sb.Append('"').Append(name).Append("\":");
        JsonText.AppendString(sb, value ?? string.Empty);
    }

    private static void AppendStringArray(StringBuilder sb, string name, IReadOnlyList<string> values)
    {
        sb.Append('"').Append(name).Append("\":[");
        for (var i = 0; i < values.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            JsonText.AppendString(sb, values[i] ?? string.Empty);
        }

        sb.Append(']');
    }

    private static void AppendManifestData(StringBuilder sb, string name, EgiManifestData data)
    {
        data ??= EgiManifestData.Empty;
        sb.Append('"').Append(name).Append("\":{");
        AppendProperty(sb, "version", data.Version);
        sb.Append(',');
        AppendProperty(sb, "launchCommand", data.LaunchCommand);
        sb.Append(',');
        AppendProperty(sb, "launchExe", data.LaunchExe);
        sb.Append(',');
        AppendProperty(sb, "prereqSHA1Hash", data.PrereqSha1Hash);
        sb.Append(",\"buildSize\":");
        sb.Append(data.BuildSize.ToString(CultureInfo.InvariantCulture));
        sb.Append('}');
    }

    private static string RequiredString(JsonElement obj, string name)
    {
        if (obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() ?? string.Empty;
        }

        throw new EoshFormatException(
            EoshErrorKind.InvalidStructure,
            $"Registry entry field '{name}' is missing or is not a string.");
    }

    private static string OptionalString(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static long OptionalInt64(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : 0;

    private static IReadOnlyList<string> OptionalStringArray(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString() ?? string.Empty)
            .ToList();
    }

    private static EgiManifestData OptionalManifestData(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
        {
            return EgiManifestData.Empty;
        }

        return new EgiManifestData(
            OptionalString(value, "version"),
            OptionalString(value, "launchCommand"),
            OptionalString(value, "launchExe"),
            OptionalString(value, "prereqSHA1Hash"),
            OptionalInt64(value, "buildSize"));
    }

    private static bool IsVersionKey(string name) =>
        name.Length is >= 2 and <= 5 && name[0] == 'v' && name.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;
}
