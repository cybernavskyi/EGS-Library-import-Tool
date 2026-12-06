using System.Globalization;

namespace EgsLibraryImporter.Core.Eosh;

/// <summary>
/// EOSH registry revision. <c>Revision.json</c> holds <c>{"timestamp":&lt;int64&gt;,"number":&lt;int64&gt;}</c>;
/// an entry's <c>revision</c> string is the timestamp as 16 upper-case hex digits followed by the number
/// as 16 upper-case hex digits.
/// </summary>
public readonly record struct EoshRevision(long Timestamp, long Number)
{
    public const int TextLength = 32;

    /// <summary>Same timestamp, number + 1: the revision a new entry gets.</summary>
    public EoshRevision Next() => new(Timestamp, checked(Number + 1));

    public string ToRevisionString() =>
        Timestamp.ToString("X16", CultureInfo.InvariantCulture) + Number.ToString("X16", CultureInfo.InvariantCulture);

    public override string ToString() => ToRevisionString();

    /// <summary>
    /// Content of <c>Revision.json</c> in the form EOSH writes it: compact ASCII JSON
    /// <c>{"timestamp":&lt;int64&gt;,"number":&lt;int64&gt;}</c>, no BOM, no trailing newline.
    /// </summary>
    public byte[] ToRevisionFileBytes() =>
        System.Text.Encoding.ASCII.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"timestamp\":{Timestamp},\"number\":{Number}}}"));

    public static EoshRevision Parse(string text)
    {
        if (!TryParse(text, out var revision))
        {
            throw new FormatException("A revision must be exactly 32 hexadecimal characters.");
        }

        return revision;
    }

    public static bool TryParse(string? text, out EoshRevision revision)
    {
        revision = default;
        if (text is null || text.Length != TextLength)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        if (!long.TryParse(text.AsSpan(0, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var timestamp)
            || !long.TryParse(text.AsSpan(16, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number))
        {
            return false;
        }

        revision = new EoshRevision(timestamp, number);
        return true;
    }
}
