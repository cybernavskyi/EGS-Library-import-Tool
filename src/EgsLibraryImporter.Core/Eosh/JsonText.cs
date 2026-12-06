using System.Globalization;
using System.Text;
using System.Text.Json;

namespace EgsLibraryImporter.Core.Eosh;

/// <summary>Minimal JSON helpers shared by the EOSH serializers and readers.</summary>
internal static class JsonText
{
    /// <summary>UTF-8 without BOM that throws on lone surrogates instead of writing U+FFFD.</summary>
    public static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Appends a JSON string literal. Only '"', '\' and control characters are escaped;
    /// everything else (non-ASCII, '+', '&amp;', '\'', '&lt;', '&gt;', '/') is written as is.
    /// </summary>
    public static void AppendString(StringBuilder builder, string value)
    {
        builder.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (c < 0x20)
                    {
                        builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        builder.Append('"');
    }

    public static ReadOnlyMemory<byte> StripUtf8Bom(ReadOnlyMemory<byte> utf8)
    {
        var span = utf8.Span;
        return span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF ? utf8[3..] : utf8;
    }

    /// <summary>Parses JSON, converting parser errors into a message with position only (no content).</summary>
    public static JsonDocument ParseDocument(ReadOnlyMemory<byte> utf8, string what)
    {
        try
        {
            return JsonDocument.Parse(StripUtf8Bom(utf8));
        }
        catch (JsonException ex)
        {
            throw new EoshFormatException(
                EoshErrorKind.InvalidJson,
                $"{what} is not valid JSON (line {ex.LineNumber}, byte {ex.BytePositionInLine}).");
        }
    }

    public static bool TryGetProperty(JsonElement obj, string name, StringComparison comparison, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            if (comparison == StringComparison.Ordinal)
            {
                return obj.TryGetProperty(name, out value);
            }

            foreach (var property in obj.EnumerateObject())
            {
                if (string.Equals(property.Name, name, comparison))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }
}
