using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace EgsLibraryImporter.Core.Manifests;

/// <summary>
/// Reader for the binary Epic build manifest.
/// Header (LE): uint32 magic, uint32 headerSize, uint32 dataSizeUncompressed, uint32 dataSizeCompressed,
/// 20-byte SHA-1 of the uncompressed data, uint8 storedAs (bit 0 zlib, bit 1 encrypted), uint32 version.
/// Data: Meta, ChunkDataList, FileManifestList, optional CustomFields; each section starts with its uint32 size.
/// </summary>
public static class ManifestReader
{
    public const uint Magic = 0x44BEC00C;

    /// <summary>Largest manifest file the reader accepts from disk.</summary>
    public const int MaxFileSize = 64 * 1024 * 1024;

    /// <summary>Largest declared decompressed data size the reader will allocate.</summary>
    public const int MaxDataSize = 128 * 1024 * 1024;

    /// <summary>Largest number of prerequisite ids accepted in the meta section.</summary>
    public const int MaxPrereqIds = 1_024;

    /// <summary>Largest number of custom fields accepted in the custom fields section.</summary>
    public const int MaxCustomFields = 1_024;

    /// <summary>Largest number of file entries accepted in the file manifest list.</summary>
    public const int MaxFileCount = 500_000;

    private const int HeaderSizeWithoutVersion = 37;
    private const int HeaderSizeWithVersion = 41;
    private const int Sha1Length = 20;
    private const int MinChunkPartSize = 28;

    // Minimal serialized footprint of one FML entry: name, symlink, sha1, flags, tag count, part count.
    private const int MinFileEntryBytes = 4 + 4 + Sha1Length + 1 + 4 + 4;

    public static BuildManifest ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        byte[] bytes;
        try
        {
            bytes = BoundedFile.ReadAllBytes(path, MaxFileSize);
        }
        catch (FileTooLargeException)
        {
            throw new ManifestFormatException(ManifestErrorKind.TooLarge, $"Manifest file is larger than {MaxFileSize} bytes.");
        }

        return Parse(bytes);
    }

    public static Task<BuildManifest> ReadFileAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Task.Run(() => ReadFile(path), cancellationToken);
    }

    public static BuildManifest Parse(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        try
        {
            return ParseCore(bytes);
        }
        catch (ManifestFormatException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or OverflowException
                                       or EndOfStreamException or InvalidDataException)
        {
            throw new ManifestFormatException(ManifestErrorKind.Corrupt, "Manifest data is corrupt.", ex);
        }
    }

    private static BuildManifest ParseCore(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            throw new ManifestFormatException(ManifestErrorKind.NotAManifest, "The file is empty.");
        }

        if (LooksLikeJson(bytes))
        {
            throw new ManifestFormatException(
                ManifestErrorKind.JsonManifestUnsupported,
                "Legacy JSON manifests are not supported.");
        }

        if (bytes.Length < 4)
        {
            Span<byte> magicBytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(magicBytes, Magic);
            if (magicBytes.StartsWith(bytes))
            {
                throw new ManifestFormatException(ManifestErrorKind.Corrupt, "Manifest header is truncated.");
            }

            throw new ManifestFormatException(ManifestErrorKind.NotAManifest, "The file is not a binary build manifest.");
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Magic)
        {
            throw new ManifestFormatException(ManifestErrorKind.NotAManifest, "The file is not a binary build manifest.");
        }

        if (bytes.Length < HeaderSizeWithoutVersion)
        {
            throw new ManifestFormatException(ManifestErrorKind.Corrupt, "Manifest header is truncated.");
        }

        var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4));
        var dataSizeUncompressed = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        var dataSizeCompressed = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12));
        var expectedSha1 = bytes.AsSpan(16, Sha1Length);
        var storedAs = bytes[36];

        if (headerSize < HeaderSizeWithoutVersion || headerSize > (uint)bytes.Length)
        {
            throw new ManifestFormatException(ManifestErrorKind.Corrupt, $"Manifest header size {headerSize} is invalid.");
        }

        uint? headerVersion = headerSize >= HeaderSizeWithVersion
            ? BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(37))
            : null;

        if ((storedAs & 0x02) != 0)
        {
            throw new ManifestFormatException(
                ManifestErrorKind.EncryptedUnsupported,
                "Encrypted manifests are not supported.");
        }

        if (dataSizeUncompressed > MaxDataSize)
        {
            throw new ManifestFormatException(
                ManifestErrorKind.TooLarge,
                $"Declared manifest data size {dataSizeUncompressed} exceeds the supported limit.");
        }

        var compressed = (storedAs & 0x01) != 0;
        var storedSize = compressed ? dataSizeCompressed : dataSizeUncompressed;
        if ((ulong)headerSize + storedSize > (ulong)bytes.Length)
        {
            throw new ManifestFormatException(ManifestErrorKind.Corrupt, "Manifest data is truncated.");
        }

        byte[] data;
        int dataOffset;
        int dataLength;
        if (compressed)
        {
            data = Inflate(bytes, (int)headerSize, (int)storedSize, (int)dataSizeUncompressed);
            dataOffset = 0;
            dataLength = data.Length;
        }
        else
        {
            data = bytes;
            dataOffset = (int)headerSize;
            dataLength = (int)storedSize;
        }

        Span<byte> actualSha1 = stackalloc byte[Sha1Length];
        SHA1.HashData(data.AsSpan(dataOffset, dataLength), actualSha1);
        if (!actualSha1.SequenceEqual(expectedSha1))
        {
            throw new ManifestFormatException(
                ManifestErrorKind.HashMismatch,
                "Manifest data SHA-1 does not match the header.");
        }

        return ParseData(data, dataOffset, dataOffset + dataLength, headerVersion);
    }

    private static bool LooksLikeJson(byte[] bytes)
    {
        var i = 0;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            i = 3;
        }

        for (; i < bytes.Length; i++)
        {
            var b = bytes[i];
            if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                continue;
            }

            return b == (byte)'{';
        }

        return false;
    }

    /// <summary>
    /// Decompresses into a buffer that grows with the real output (never allocated up front from the declared size),
    /// stops as soon as the output exceeds the declared size and checks the final length.
    /// </summary>
    private static byte[] Inflate(byte[] bytes, int offset, int count, int uncompressedSize)
    {
        const int initialCapacity = 1024 * 1024;
        var output = new byte[Math.Min(uncompressedSize, initialCapacity)];
        var length = 0;
        var chunk = new byte[64 * 1024];
        using var input = new MemoryStream(bytes, offset, count, writable: false);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        try
        {
            while (true)
            {
                var read = zlib.Read(chunk, 0, chunk.Length);
                if (read == 0)
                {
                    break;
                }

                if ((long)length + read > uncompressedSize)
                {
                    throw new ManifestFormatException(
                        ManifestErrorKind.Corrupt,
                        "Decompressed manifest data is longer than declared.");
                }

                if (length + read > output.Length)
                {
                    var capacity = (int)Math.Min(uncompressedSize, Math.Max((long)length + read, (long)output.Length * 2));
                    Array.Resize(ref output, capacity);
                }

                Array.Copy(chunk, 0, output, length, read);
                length += read;
            }
        }
        catch (InvalidDataException ex)
        {
            throw new ManifestFormatException(ManifestErrorKind.Corrupt, "Compressed manifest data is invalid.", ex);
        }

        if (length != uncompressedSize)
        {
            throw new ManifestFormatException(
                ManifestErrorKind.Corrupt,
                "Decompressed manifest data is shorter than declared.");
        }

        return output.Length == length ? output : output[..length];
    }

    private static BuildManifest ParseData(byte[] data, int start, int end, uint? headerVersion)
    {
        var reader = new ManifestDataReader(data, start, end);

        // Meta.
        var meta = reader.ReadSection("meta section");
        var dataVersion = meta.ReadByte("meta data version");
        var featureLevel = (int)meta.ReadUInt32("feature level");
        var isFileData = meta.ReadByte("is-file-data flag") != 0;
        var appId = meta.ReadUInt32("app id");
        var appName = meta.ReadFString("app name");
        var buildVersion = meta.ReadFString("build version");
        var launchExe = meta.ReadFString("launch exe");
        var launchCommand = meta.ReadFString("launch command");
        var prereqCount = meta.ReadCount("prerequisite id", 4);
        if (prereqCount > MaxPrereqIds)
        {
            throw new ManifestFormatException(
                ManifestErrorKind.TooLarge,
                string.Create(CultureInfo.InvariantCulture, $"Manifest prerequisite id count {prereqCount} exceeds the supported limit ({MaxPrereqIds})."));
        }

        var prereqIds = new List<string>(Math.Min(prereqCount, 64));
        for (var i = 0; i < prereqCount; i++)
        {
            prereqIds.Add(meta.ReadFString("prerequisite id"));
        }

        var prereqName = meta.ReadFString("prerequisite name");
        var prereqPath = meta.ReadFString("prerequisite path");
        var prereqArgs = meta.ReadFString("prerequisite args");
        var buildId = dataVersion >= 1 ? meta.ReadFString("build id") : string.Empty;

        // Chunk data list: not needed, skipped by its size.
        reader.ReadSection("chunk data list section");

        // File manifest list.
        var fml = reader.ReadSection("file manifest list section");
        fml.ReadByte("file manifest list version");
        var fileCount = fml.ReadCount("file", MinFileEntryBytes);
        if (fileCount > MaxFileCount)
        {
            throw new ManifestFormatException(
                ManifestErrorKind.TooLarge,
                string.Create(CultureInfo.InvariantCulture, $"Manifest file count {fileCount} exceeds the supported limit ({MaxFileCount})."));
        }

        var names = new string[fileCount];
        for (var i = 0; i < fileCount; i++)
        {
            names[i] = fml.ReadFString("file name");
        }

        for (var i = 0; i < fileCount; i++)
        {
            if (GameFilePaths.Validate(names[i]) is { } problem)
            {
                var shown = names[i].Length > 120 ? names[i][..120] + "..." : names[i];
                throw new ManifestFormatException(
                    ManifestErrorKind.UnsafeFilePath,
                    $"File #{i + 1} of the manifest has a name that is not allowed ({problem}): '{shown}'.");
            }
        }

        for (var i = 0; i < fileCount; i++)
        {
            fml.ReadFString("symlink target");
        }

        var hashes = new string[fileCount];
        for (var i = 0; i < fileCount; i++)
        {
            hashes[i] = Convert.ToHexStringLower(fml.ReadSpan(Sha1Length, "file hash"));
        }

        fml.Skip(fileCount, "file flags");

        for (var i = 0; i < fileCount; i++)
        {
            var tagCount = fml.ReadCount("install tag", 4);
            for (var t = 0; t < tagCount; t++)
            {
                fml.ReadFString("install tag");
            }
        }

        var files = new List<ManifestFile>(fileCount);
        long buildSize = 0;
        for (var i = 0; i < fileCount; i++)
        {
            var partCount = fml.ReadCount("chunk part", MinChunkPartSize);
            long fileSize = 0;
            for (var p = 0; p < partCount; p++)
            {
                var partStart = fml.Position;
                var partStructSize = fml.ReadUInt32("chunk part size");
                if (partStructSize < MinChunkPartSize || partStructSize > (uint)(fml.End - partStart))
                {
                    throw ManifestDataReader.Corrupt($"chunk part has an invalid size {partStructSize}", partStart);
                }

                fml.Skip(16, "chunk guid");
                fml.ReadUInt32("chunk offset");
                fileSize += fml.ReadUInt32("chunk part data size");
                fml.Seek(partStart + (int)partStructSize);
            }

            files.Add(new ManifestFile(names[i], fileSize, hashes[i]));
            buildSize += fileSize;
        }

        // Custom fields: optional, may be empty.
        var customFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (reader.Remaining > 0)
        {
            var custom = reader.ReadSection("custom fields section");
            if (custom.Remaining > 0)
            {
                custom.ReadByte("custom fields version");
                var fieldCount = custom.ReadCount("custom field", 8);
                if (fieldCount > MaxCustomFields)
                {
                    throw new ManifestFormatException(
                        ManifestErrorKind.TooLarge,
                        string.Create(CultureInfo.InvariantCulture, $"Manifest custom field count {fieldCount} exceeds the supported limit ({MaxCustomFields})."));
                }
                var keys = new string[fieldCount];
                for (var i = 0; i < fieldCount; i++)
                {
                    keys[i] = custom.ReadFString("custom field key");
                }

                for (var i = 0; i < fieldCount; i++)
                {
                    customFields[keys[i]] = custom.ReadFString("custom field value");
                }
            }
        }

        return new BuildManifest
        {
            HeaderVersion = headerVersion,
            MetaDataVersion = dataVersion,
            FeatureLevel = featureLevel,
            IsFileData = isFileData,
            AppId = appId,
            MetaAppName = appName,
            BuildVersion = buildVersion,
            LaunchExe = launchExe,
            LaunchCommand = launchCommand,
            BuildId = buildId,
            PrereqIds = prereqIds,
            PrereqName = prereqName,
            PrereqPath = prereqPath,
            PrereqArgs = prereqArgs,
            Files = files,
            BuildSize = buildSize,
            CustomFields = customFields,
        };
    }
}
