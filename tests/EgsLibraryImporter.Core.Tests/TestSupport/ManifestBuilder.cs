using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace EgsLibraryImporter.Core.Tests.TestSupport;

internal sealed record TestManifestFile(string Path, uint[] PartSizes, string[] Tags)
{
    public long Size => PartSizes.Sum(p => (long)p);

    /// <summary>SHA-1 written to the manifest; by default a hash of the path (not of any content).</summary>
    public byte[]? Sha1 { get; init; }

    /// <summary>Content the fixture writes for this file; null = zero-filled file of <see cref="Size"/> bytes.</summary>
    public byte[]? Content { get; init; }

    public byte[] Sha1Bytes => Sha1 ?? ManifestBuilder.FileHash(Path);

    public string Sha1Hex => Convert.ToHexStringLower(Sha1Bytes);
}

/// <summary>Builds synthetic binary manifests in the layout the reader expects.</summary>
internal sealed class ManifestBuilder
{
    public const uint DefaultMagic = 0x44BEC00C;

    public byte MetaDataVersion { get; set; } = 1;

    public uint FeatureLevel { get; set; } = 18;

    public uint AppId { get; set; }

    public string AppName { get; set; } = "TestApp";

    public string BuildVersion { get; set; } = "1.0.0";

    public string LaunchExe { get; set; } = "Game.exe";

    public string LaunchCommand { get; set; } = string.Empty;

    public List<string> PrereqIds { get; } = [];

    public string PrereqName { get; set; } = string.Empty;

    public string PrereqPath { get; set; } = string.Empty;

    public string PrereqArgs { get; set; } = string.Empty;

    public string BuildId { get; set; } = "TestBuildId";

    public byte FileListVersion { get; set; }

    public uint ChunkPartStructSize { get; set; } = 28;

    public List<TestManifestFile> Files { get; } = [];

    /// <summary>Null = no custom fields section at all.</summary>
    public Dictionary<string, string>? CustomFields { get; set; }

    /// <summary>Writes a custom fields section that holds only its size field.</summary>
    public bool EmptyCustomFieldsSection { get; set; }

    /// <summary>Writes every non-empty string as UTF-16.</summary>
    public bool ForceUtf16 { get; set; }

    public bool Compress { get; set; } = true;

    public byte? StoredAsOverride { get; set; }

    public uint Magic { get; set; } = DefaultMagic;

    public uint HeaderVersion { get; set; } = 21;

    public long BuildSize => Files.Sum(f => f.Size);

    public static byte[] FileHash(string path) => SHA1.HashData(Encoding.UTF8.GetBytes(path));

    public ManifestBuilder AddFile(string path, params uint[] partSizes)
    {
        Files.Add(new TestManifestFile(path, partSizes, []));
        return this;
    }

    /// <summary>Adds a file whose manifest size and SHA-1 match <paramref name="content"/> (one chunk part).</summary>
    public ManifestBuilder AddFileWithContent(string path, byte[] content)
    {
        Files.Add(new TestManifestFile(path, [(uint)content.Length], []) { Sha1 = SHA1.HashData(content), Content = content });
        return this;
    }

    public ManifestBuilder AddTaggedFile(string path, string[] tags, params uint[] partSizes)
    {
        Files.Add(new TestManifestFile(path, partSizes, tags));
        return this;
    }

    public ManifestBuilder WithCatalogIds(string catalogNamespace, string itemId, string assetName)
    {
        CustomFields = new Dictionary<string, string>
        {
            ["CatalogNamespace"] = catalogNamespace,
            ["CatalogItemId"] = itemId,
            ["CatalogAssetName"] = assetName,
        };
        return this;
    }

    public byte[] Build() => Wrap(BuildData());

    /// <summary>Uncompressed data block (all sections).</summary>
    public byte[] BuildData()
    {
        using var data = new MemoryStream();
        WriteSection(data, WriteMeta);
        WriteSection(data, WriteChunkDataList);
        WriteSection(data, WriteFileList);
        if (CustomFields is not null)
        {
            WriteSection(data, WriteCustomFields);
        }
        else if (EmptyCustomFieldsSection)
        {
            WriteSection(data, _ => { });
        }

        return data.ToArray();
    }

    /// <summary>Header + (optionally compressed) data. SHA-1 is computed over <paramref name="data"/> unless overridden.</summary>
    public byte[] Wrap(byte[] data, byte[]? sha1Override = null, uint? uncompressedSizeOverride = null)
    {
        var payload = Compress ? Deflate(data) : data;
        var storedAs = StoredAsOverride ?? (byte)(Compress ? 1 : 0);
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            w.Write(Magic);
            w.Write(41u);
            w.Write(uncompressedSizeOverride ?? (uint)data.Length);
            w.Write((uint)payload.Length);
            w.Write(sha1Override ?? SHA1.HashData(data));
            w.Write(storedAs);
            w.Write(HeaderVersion);
            w.Write(payload);
        }

        return stream.ToArray();
    }

    public static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    public static void WriteSection(MemoryStream stream, Action<BinaryWriter> body)
    {
        var start = stream.Position;
        using var w = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        w.Write(0u);
        body(w);
        w.Flush();
        var end = stream.Position;
        stream.Position = start;
        w.Write((uint)(end - start));
        w.Flush();
        stream.Position = end;
    }

    public void WriteFString(BinaryWriter w, string value)
    {
        if (value.Length == 0)
        {
            w.Write(0);
            return;
        }

        if (ForceUtf16 || value.Any(c => c > 0x7F))
        {
            w.Write(-(value.Length + 1));
            w.Write(Encoding.Unicode.GetBytes(value));
            w.Write((ushort)0);
        }
        else
        {
            w.Write(value.Length + 1);
            w.Write(Encoding.ASCII.GetBytes(value));
            w.Write((byte)0);
        }
    }

    private void WriteMeta(BinaryWriter w)
    {
        w.Write(MetaDataVersion);
        w.Write(FeatureLevel);
        w.Write((byte)0);
        w.Write(AppId);
        WriteFString(w, AppName);
        WriteFString(w, BuildVersion);
        WriteFString(w, LaunchExe);
        WriteFString(w, LaunchCommand);
        w.Write(PrereqIds.Count);
        foreach (var id in PrereqIds)
        {
            WriteFString(w, id);
        }

        WriteFString(w, PrereqName);
        WriteFString(w, PrereqPath);
        WriteFString(w, PrereqArgs);
        if (MetaDataVersion >= 1)
        {
            WriteFString(w, BuildId);
        }

        if (MetaDataVersion >= 2)
        {
            WriteFString(w, "uninstall.exe");
            WriteFString(w, "/quiet");
        }
    }

    private static void WriteChunkDataList(BinaryWriter w)
    {
        w.Write((byte)0);
        w.Write(1u);
        w.Write(new byte[16]); // guid
        w.Write(0x0123456789ABCDEFUL); // rolling hash
        w.Write(new byte[20]); // sha1
        w.Write((byte)7); // group
        w.Write(1048576u); // window size
        w.Write(1234L); // file size
    }

    private void WriteFileList(BinaryWriter w)
    {
        w.Write(FileListVersion);
        w.Write(Files.Count);
        foreach (var f in Files)
        {
            WriteFString(w, f.Path);
        }

        foreach (var _ in Files)
        {
            WriteFString(w, string.Empty);
        }

        foreach (var f in Files)
        {
            w.Write(f.Sha1Bytes);
        }

        foreach (var _ in Files)
        {
            w.Write((byte)0);
        }

        foreach (var f in Files)
        {
            w.Write(f.Tags.Length);
            foreach (var tag in f.Tags)
            {
                WriteFString(w, tag);
            }
        }

        foreach (var f in Files)
        {
            w.Write(f.PartSizes.Length);
            foreach (var size in f.PartSizes)
            {
                w.Write(ChunkPartStructSize);
                w.Write(new byte[16]);
                w.Write(0u);
                w.Write(size);
                if (ChunkPartStructSize > 28)
                {
                    w.Write(new byte[ChunkPartStructSize - 28]);
                }
            }
        }

        if (FileListVersion >= 1)
        {
            foreach (var _ in Files)
            {
                w.Write(1u);
                w.Write(new byte[16]);
            }

            foreach (var _ in Files)
            {
                WriteFString(w, "application/octet-stream");
            }
        }

        if (FileListVersion >= 2)
        {
            foreach (var _ in Files)
            {
                w.Write(new byte[32]);
            }
        }
    }

    private void WriteCustomFields(BinaryWriter w)
    {
        var fields = CustomFields!;
        w.Write((byte)0);
        w.Write(fields.Count);
        foreach (var key in fields.Keys)
        {
            WriteFString(w, key);
        }

        foreach (var value in fields.Values)
        {
            WriteFString(w, value);
        }
    }
}
