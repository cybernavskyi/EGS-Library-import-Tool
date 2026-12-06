using System.Globalization;
using System.Text;
using System.Text.Json;

namespace EgsLibraryImporter.Core.Eosh;

/// <summary>Content of <c>.egstore\&lt;installationId&gt;.mancpn</c>.</summary>
public sealed record MancpnData(string CatalogNamespace, string CatalogItemId, string AppName, int FormatVersion = 0)
{
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(CatalogNamespace)
        && !string.IsNullOrWhiteSpace(CatalogItemId)
        && !string.IsNullOrWhiteSpace(AppName);
}

/// <summary>
/// Writes <c>.mancpn</c> exactly as EGS does: ASCII, no BOM, one TAB indent, CRLF line breaks,
/// no trailing line break. Reading is tolerant to whitespace, key order, key case, LF and a BOM.
/// </summary>
public static class MancpnSerializer
{
    public static byte[] Serialize(string catalogNamespace, string catalogItemId, string appName)
    {
        var sb = new StringBuilder(256);
        sb.Append("{\r\n\t\"FormatVersion\": 0,\r\n\t\"CatalogNamespace\": ");
        AppendAsciiString(sb, catalogNamespace, nameof(catalogNamespace));
        sb.Append(",\r\n\t\"CatalogItemId\": ");
        AppendAsciiString(sb, catalogItemId, nameof(catalogItemId));
        sb.Append(",\r\n\t\"AppName\": ");
        AppendAsciiString(sb, appName, nameof(appName));
        sb.Append("\r\n}");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    public static byte[] Serialize(MancpnData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Serialize(data.CatalogNamespace, data.CatalogItemId, data.AppName);
    }

    /// <exception cref="EoshFormatException">Invalid JSON or missing fields.</exception>
    public static MancpnData Parse(ReadOnlyMemory<byte> bytes)
    {
        using var document = JsonText.ParseDocument(bytes, "Manifest catalog file (.mancpn)");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new EoshFormatException(EoshErrorKind.InvalidStructure, ".mancpn root is not a JSON object.");
        }

        var formatVersion = 0;
        if (JsonText.TryGetProperty(root, "FormatVersion", StringComparison.OrdinalIgnoreCase, out var version)
            && version.ValueKind == JsonValueKind.Number
            && version.TryGetInt32(out var parsedVersion))
        {
            formatVersion = parsedVersion;
        }

        return new MancpnData(
            RequiredString(root, "CatalogNamespace"),
            RequiredString(root, "CatalogItemId"),
            RequiredString(root, "AppName"),
            formatVersion);
    }

    /// <exception cref="EoshFormatException">Invalid content, or the file is larger than <see cref="EoshRegistryReader.MaxMancpnFileSize"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static MancpnData ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        byte[] bytes;
        try
        {
            bytes = BoundedFile.ReadAllBytes(path, EoshRegistryReader.MaxMancpnFileSize);
        }
        catch (FileTooLargeException)
        {
            throw new EoshFormatException(EoshErrorKind.TooLarge, $".mancpn is larger than {EoshRegistryReader.MaxMancpnFileSize} bytes.");
        }

        return Parse(bytes);
    }

    /// <summary>True when every value can be written by <see cref="Serialize(string, string, string)"/>.</summary>
    public static bool CanSerialize(MancpnData data) =>
        data is not null && IsPrintableAscii(data.CatalogNamespace) && IsPrintableAscii(data.CatalogItemId) && IsPrintableAscii(data.AppName);

    private static bool IsPrintableAscii(string? value)
    {
        if (value is null)
        {
            return false;
        }

        foreach (var c in value)
        {
            if (c < 0x20 || c > 0x7E)
            {
                return false;
            }
        }

        return true;
    }

    private static string RequiredString(JsonElement root, string name)
    {
        if (JsonText.TryGetProperty(root, name, StringComparison.OrdinalIgnoreCase, out var value)
            && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() ?? string.Empty;
        }

        throw new EoshFormatException(
            EoshErrorKind.InvalidStructure,
            $".mancpn field '{name}' is missing or is not a string.");
    }

    private static void AppendAsciiString(StringBuilder sb, string value, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(value, parameterName);
        foreach (var c in value)
        {
            if (c < 0x20 || c > 0x7E)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $".mancpn values must be printable ASCII; found U+{(int)c:X4}."),
                    parameterName);
            }
        }

        JsonText.AppendString(sb, value);
    }
}
