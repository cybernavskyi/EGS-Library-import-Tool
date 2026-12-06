using System.Buffers.Binary;
using System.Text;

namespace EgsLibraryImporter.Core.Manifests;

/// <summary>
/// Bounds-checked little-endian reader over a window of the decompressed manifest data.
/// Every failure surfaces as <see cref="ManifestFormatException"/> with <see cref="ManifestErrorKind.Corrupt"/>.
/// </summary>
internal sealed class ManifestDataReader
{
    /// <summary>Upper bound for a single serialized string, independent of the remaining data.</summary>
    internal const int MaxStringBytes = 1 << 20;

    private readonly byte[] _data;
    private readonly int _end;
    private int _position;

    public ManifestDataReader(byte[] data, int start, int end)
    {
        if (start < 0 || end < start || end > data.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(end));
        }

        _data = data;
        _position = start;
        _end = end;
    }

    public int Position => _position;

    public int End => _end;

    public int Remaining => _end - _position;

    public static ManifestFormatException Corrupt(string what, int offset) =>
        new(ManifestErrorKind.Corrupt, $"Manifest data is truncated or corrupt: {what} at offset {offset}.");

    public void Seek(int position)
    {
        if (position < 0 || position > _end)
        {
            throw Corrupt("seek outside of the current section", _position);
        }

        _position = position;
    }

    public void Skip(int count, string field)
    {
        Require(count, field);
        _position += count;
    }

    public byte ReadByte(string field)
    {
        Require(1, field);
        return _data[_position++];
    }

    public uint ReadUInt32(string field)
    {
        Require(4, field);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(_position, 4));
        _position += 4;
        return value;
    }

    public int ReadInt32(string field)
    {
        Require(4, field);
        var value = BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(_position, 4));
        _position += 4;
        return value;
    }

    public ReadOnlySpan<byte> ReadSpan(int count, string field)
    {
        Require(count, field);
        var span = _data.AsSpan(_position, count);
        _position += count;
        return span;
    }

    /// <summary>
    /// Reads a count and verifies that <paramref name="minBytesPerItem"/> bytes per item still fit,
    /// so a corrupt count can never trigger a huge allocation.
    /// </summary>
    public int ReadCount(string field, int minBytesPerItem)
    {
        var offset = _position;
        var count = ReadUInt32(field + " count");
        if ((ulong)count * (ulong)Math.Max(1, minBytesPerItem) > (ulong)Remaining)
        {
            throw Corrupt($"{field} count {count} exceeds the remaining data", offset);
        }

        return (int)count;
    }

    /// <summary>
    /// FString: int32 length; 0 = empty; &gt;0 = ANSI bytes incl. terminator; &lt;0 = UTF-16LE code units incl. terminator.
    /// </summary>
    public string ReadFString(string field)
    {
        var offset = _position;
        var length = ReadInt32(field + " length");
        if (length == 0)
        {
            return string.Empty;
        }

        string value;
        if (length > 0)
        {
            if (length > MaxStringBytes || length > Remaining)
            {
                throw Corrupt($"{field} has an invalid length {length}", offset);
            }

            value = Encoding.Latin1.GetString(_data, _position, length);
            _position += length;
        }
        else
        {
            if (length == int.MinValue)
            {
                throw Corrupt($"{field} has an invalid length {length}", offset);
            }

            var byteCount = -(long)length * 2;
            if (byteCount > MaxStringBytes || byteCount > Remaining)
            {
                throw Corrupt($"{field} has an invalid length {length}", offset);
            }

            value = Encoding.Unicode.GetString(_data, _position, (int)byteCount);
            _position += (int)byteCount;
        }

        return value.Length > 0 && value[^1] == '\0' ? value[..^1] : value;
    }

    /// <summary>
    /// Reads a section that starts with its own uint32 total size, positions this reader right after the
    /// section and returns a reader limited to the section body (after the size field).
    /// </summary>
    public ManifestDataReader ReadSection(string name)
    {
        var start = _position;
        var size = ReadUInt32(name + " size");
        if (size < 4 || size > (uint)(_end - start))
        {
            throw Corrupt($"{name} has an invalid size {size}", start);
        }

        var sectionEnd = start + (int)size;
        _position = sectionEnd;
        return new ManifestDataReader(_data, start + 4, sectionEnd);
    }

    private void Require(int count, string field)
    {
        if (count < 0 || count > Remaining)
        {
            throw Corrupt($"unexpected end of data while reading {field}", _position);
        }
    }
}
