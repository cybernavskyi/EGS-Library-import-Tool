using System.Buffers.Binary;
using System.Text;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

public sealed class ManifestReaderTests
{
    private static ManifestBuilder SampleBuilder()
    {
        var builder = new ManifestBuilder
        {
            AppName = "SampleApp",
            BuildVersion = "5.5.0",
            LaunchExe = "Bin/Game.exe",
            LaunchCommand = "-silent",
            AppId = 42,
        };
        builder.PrereqIds.Add("prereq-1");
        builder.PrereqName = "Redist";
        builder.PrereqPath = "Redist/setup.exe";
        builder.PrereqArgs = "/q";
        builder.AddFile("Bin/Game.exe", 100, 50);
        builder.AddTaggedFile("Data/pak0.pak", ["tag-a", "tag-b"], 1000);
        builder.AddFile("readme.txt");
        return builder;
    }

    private static ManifestFormatException ParseFails(byte[] bytes) =>
        Assert.Throws<ManifestFormatException>(() => ManifestReader.Parse(bytes));

    [Fact]
    public void Parse_ValidCompressedManifest_ReadsMetaAndFiles()
    {
        var builder = SampleBuilder();

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal(21u, manifest.HeaderVersion);
        Assert.Equal((byte)1, manifest.MetaDataVersion);
        Assert.Equal(18, manifest.FeatureLevel);
        Assert.Equal(42u, manifest.AppId);
        Assert.Equal("SampleApp", manifest.MetaAppName);
        Assert.Equal("5.5.0", manifest.BuildVersion);
        Assert.Equal("Bin/Game.exe", manifest.LaunchExe);
        Assert.Equal("-silent", manifest.LaunchCommand);
        Assert.Equal("TestBuildId", manifest.BuildId);
        Assert.Equal(new[] { "prereq-1" }, manifest.PrereqIds);
        Assert.Equal("Redist", manifest.PrereqName);
        Assert.Equal("Redist/setup.exe", manifest.PrereqPath);
        Assert.Equal("/q", manifest.PrereqArgs);

        Assert.Equal(3, manifest.Files.Count);
        Assert.Equal(new ManifestFile("Bin/Game.exe", 150, builder.Files[0].Sha1Hex), manifest.Files[0]);
        Assert.Equal(new ManifestFile("Data/pak0.pak", 1000, builder.Files[1].Sha1Hex), manifest.Files[1]);
        Assert.Equal(new ManifestFile("readme.txt", 0, builder.Files[2].Sha1Hex), manifest.Files[2]);
        Assert.Equal(1150, manifest.BuildSize);
        Assert.Empty(manifest.CustomFields);
        Assert.Null(manifest.CatalogNamespace);
        Assert.Null(manifest.CatalogItemId);
        Assert.Null(manifest.CatalogAssetName);
    }

    [Fact]
    public void Parse_BuildSize_IsLongSumOfAllChunkParts()
    {
        var builder = new ManifestBuilder();
        builder.AddFile("big1.bin", uint.MaxValue, uint.MaxValue);
        builder.AddFile("big2.bin", 4_000_000_000u);

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal(2L * uint.MaxValue, manifest.Files[0].Size);
        Assert.Equal((2L * uint.MaxValue) + 4_000_000_000L, manifest.BuildSize);
    }

    [Fact]
    public void Parse_ChunkPartWithLargerStructSize_SeeksToNextPart()
    {
        var builder = new ManifestBuilder { ChunkPartStructSize = 40 };
        builder.AddFile("a.bin", 10, 20, 30);
        builder.AddFile("b.bin", 5);

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal(60, manifest.Files[0].Size);
        Assert.Equal(5, manifest.Files[1].Size);
    }

    [Fact]
    public void Parse_Utf16Strings_AreDecoded()
    {
        var builder = new ManifestBuilder { ForceUtf16 = true, BuildVersion = "1.0" };
        builder.AddFile("Данные/файл №1.pak", 10);
        builder.AddFile("plain.txt", 20);

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal("Данные/файл №1.pak", manifest.Files[0].RelativePath);
        Assert.Equal("plain.txt", manifest.Files[1].RelativePath);
        Assert.Equal("1.0", manifest.BuildVersion);
        Assert.Equal("Game.exe", manifest.LaunchExe);
    }

    [Fact]
    public void Parse_MixedAsciiAndUtf16FileNames()
    {
        var builder = new ManifestBuilder();
        builder.AddFile("Игра/data.bin", 1);
        builder.AddFile("ascii/data.bin", 2);

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal("Игра/data.bin", manifest.Files[0].RelativePath);
        Assert.Equal("ascii/data.bin", manifest.Files[1].RelativePath);
    }

    [Fact]
    public void Parse_CustomFields_ExposeCatalogIds()
    {
        var builder = new ManifestBuilder().WithCatalogIds("ns-1", "item-1", "asset-1");
        builder.CustomFields!["Other"] = "value";
        builder.AddFile("a.bin", 1);

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal(4, manifest.CustomFields.Count);
        Assert.Equal("ns-1", manifest.CatalogNamespace);
        Assert.Equal("item-1", manifest.CatalogItemId);
        Assert.Equal("asset-1", manifest.CatalogAssetName);
        Assert.Equal("value", manifest.CustomFields["other"]);
    }

    [Fact]
    public void Parse_EmptyCustomFieldsSection_GivesEmptyDictionary()
    {
        var builder = new ManifestBuilder { EmptyCustomFieldsSection = true };
        builder.AddFile("a.bin", 1);

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Empty(manifest.CustomFields);
        Assert.Null(manifest.CatalogNamespace);
    }

    [Fact]
    public void Parse_CustomFieldsWithZeroCount_GivesEmptyDictionary()
    {
        var builder = new ManifestBuilder { CustomFields = new Dictionary<string, string>() };
        builder.AddFile("a.bin", 1);

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Empty(manifest.CustomFields);
    }

    [Fact]
    public void Parse_UncompressedManifest()
    {
        var builder = SampleBuilder();
        builder.Compress = false;

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal("5.5.0", manifest.BuildVersion);
        Assert.Equal(1150, manifest.BuildSize);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Parse_MetaDataVersions(byte dataVersion)
    {
        var builder = SampleBuilder();
        builder.MetaDataVersion = dataVersion;

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal(dataVersion, manifest.MetaDataVersion);
        Assert.Equal(dataVersion >= 1 ? "TestBuildId" : string.Empty, manifest.BuildId);
        Assert.Equal("Bin/Game.exe", manifest.LaunchExe);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Parse_FileListVersions(byte fileListVersion)
    {
        var builder = SampleBuilder().WithCatalogIds("ns", "item", "asset");
        builder.FileListVersion = fileListVersion;

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal(3, manifest.Files.Count);
        Assert.Equal(1150, manifest.BuildSize);
        Assert.Equal("asset", manifest.CatalogAssetName);
    }

    [Fact]
    public void Parse_EmptyFile_IsNotAManifest()
    {
        Assert.Equal(ManifestErrorKind.NotAManifest, ParseFails([]).Kind);
    }

    [Fact]
    public void Parse_WrongMagic_IsNotAManifest()
    {
        var builder = SampleBuilder();
        builder.Magic = 0x12345678;

        Assert.Equal(ManifestErrorKind.NotAManifest, ParseFails(builder.Build()).Kind);
        Assert.Equal(ManifestErrorKind.NotAManifest, ParseFails(Encoding.ASCII.GetBytes("MZ\x90\0 random binary")).Kind);
    }

    [Theory]
    [InlineData("{\"ManifestFileVersion\":\"013000000000\"}")]
    [InlineData("  \r\n\t{ }")]
    [InlineData("﻿{\"a\":1}")]
    public void Parse_JsonManifest_IsUnsupported(string json)
    {
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json);

        Assert.Equal(ManifestErrorKind.JsonManifestUnsupported, ParseFails(bytes).Kind);
    }

    [Fact]
    public void Parse_EncryptedManifest_IsUnsupported()
    {
        var builder = SampleBuilder();
        builder.StoredAsOverride = 0x03;

        Assert.Equal(ManifestErrorKind.EncryptedUnsupported, ParseFails(builder.Build()).Kind);
    }

    [Fact]
    public void Parse_Sha1Mismatch_IsReported()
    {
        var builder = SampleBuilder();
        var bytes = builder.Wrap(builder.BuildData(), sha1Override: new byte[20]);

        Assert.Equal(ManifestErrorKind.HashMismatch, ParseFails(bytes).Kind);
    }

    [Fact]
    public void Parse_FileTruncatedAtAnyOffset_FailsWithTypedError()
    {
        foreach (var compress in new[] { true, false })
        {
            var builder = SampleBuilder().WithCatalogIds("ns", "item", "asset");
            builder.Compress = compress;
            var full = builder.Build();

            for (var length = 1; length < full.Length; length++)
            {
                var truncated = full.AsSpan(0, length).ToArray();
                var ex = ParseFails(truncated);
                Assert.True(
                    ex.Kind == ManifestErrorKind.Corrupt,
                    $"compress={compress}, length={length}: unexpected kind {ex.Kind}");
            }
        }
    }

    [Fact]
    public void Parse_DataTruncatedAtAnyOffsetWithValidHash_FailsAsCorrupt()
    {
        // No custom fields: every truncation of the data block cuts into a mandatory section.
        var builder = SampleBuilder();
        builder.FileListVersion = 2;
        builder.MetaDataVersion = 2;
        var data = builder.BuildData();

        for (var length = 0; length < data.Length; length++)
        {
            var bytes = builder.Wrap(data.AsSpan(0, length).ToArray());
            var ex = ParseFails(bytes);
            Assert.True(ex.Kind == ManifestErrorKind.Corrupt, $"length={length}: unexpected kind {ex.Kind}");
        }
    }

    [Fact]
    public void Parse_CorruptZlibStream_IsCorrupt()
    {
        var builder = SampleBuilder();
        var bytes = builder.Build();
        for (var i = 43; i < bytes.Length; i++)
        {
            bytes[i] ^= 0x5A;
        }

        var ex = ParseFails(bytes);
        Assert.True(ex.Kind is ManifestErrorKind.Corrupt or ManifestErrorKind.HashMismatch, ex.Kind.ToString());
    }

    [Fact]
    public void Parse_DeclaredDataSizeTooLarge_IsRejectedBeforeAllocation()
    {
        var builder = SampleBuilder();
        var bytes = builder.Wrap(builder.BuildData(), uncompressedSizeOverride: 0xFFFFFFF0);

        Assert.Equal(ManifestErrorKind.TooLarge, ParseFails(bytes).Kind);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    [InlineData(-0x40000000)]
    [InlineData(5_000_000)]
    public void Parse_AbsurdStringLength_IsCorrupt(int length)
    {
        var data = BuildRawData(meta =>
        {
            meta.Write((byte)1);
            meta.Write(18u);
            meta.Write((byte)0);
            meta.Write(0u);
            meta.Write(length); // app name length
            meta.Write(new byte[64]);
        });

        Assert.Equal(ManifestErrorKind.Corrupt, ParseFails(new ManifestBuilder().Wrap(data)).Kind);
    }

    [Fact]
    public void Parse_AbsurdFileCount_IsCorrupt()
    {
        var builder = SampleBuilder();
        var data = builder.BuildData();

        // Locate the FML section: meta size + cdl size, then version byte, then the file count.
        var metaSize = BinaryPrimitives.ReadUInt32LittleEndian(data);
        var cdlSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)metaSize));
        var countOffset = (int)(metaSize + cdlSize) + 4 + 1;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(countOffset), 0xFFFFFFFF);

        Assert.Equal(ManifestErrorKind.Corrupt, ParseFails(builder.Wrap(data)).Kind);
    }

    [Fact]
    public void Parse_AbsurdSectionSize_IsCorrupt()
    {
        var builder = SampleBuilder();
        var data = builder.BuildData();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 0x7FFFFFFF);

        Assert.Equal(ManifestErrorKind.Corrupt, ParseFails(builder.Wrap(data)).Kind);
    }

    [Fact]
    public void Parse_SectionSizeBelowMinimum_IsCorrupt()
    {
        var builder = SampleBuilder();
        var data = builder.BuildData();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 2);

        Assert.Equal(ManifestErrorKind.Corrupt, ParseFails(builder.Wrap(data)).Kind);
    }

    [Fact]
    public void Parse_InvalidHeaderSize_IsCorrupt()
    {
        var bytes = SampleBuilder().Build();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 5);

        Assert.Equal(ManifestErrorKind.Corrupt, ParseFails(bytes).Kind);
    }

    [Fact]
    public async Task ReadFileAsync_ReadsFromDisk()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("test.manifest");
        await File.WriteAllBytesAsync(path, SampleBuilder().Build(), TestContext.Current.CancellationToken);

        var manifest = await ManifestReader.ReadFileAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal("5.5.0", manifest.BuildVersion);
        Assert.Equal("5.5.0", ManifestReader.ReadFile(path).BuildVersion);
    }

    [Fact]
    public void Parse_UncompressedManifest_DoesNotCopyPayloadBuffer()
    {
        var builder = SampleBuilder();
        builder.Compress = false;
        var baseData = builder.BuildData();

        // Replace the skipped CDL section with a 4 MB section to make any full-buffer copy unmistakable.
        var metaSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(baseData);
        var cdlSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(baseData.AsSpan(metaSize));
        const int bigCdlSize = 4 * 1024 * 1024;
        var bigData = new byte[metaSize + bigCdlSize + (baseData.Length - metaSize - cdlSize)];
        Buffer.BlockCopy(baseData, 0, bigData, 0, metaSize);
        BinaryPrimitives.WriteUInt32LittleEndian(bigData.AsSpan(metaSize), bigCdlSize);
        Buffer.BlockCopy(baseData, metaSize + cdlSize, bigData, metaSize + bigCdlSize, baseData.Length - metaSize - cdlSize);
        var bytes = builder.Wrap(bigData);

        var before = GC.GetTotalAllocatedBytes(precise: true);
        var manifest = ManifestReader.Parse(bytes);
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;

        Assert.Equal("5.5.0", manifest.BuildVersion);
        Assert.Equal(3, manifest.Files.Count);
        Assert.True(allocated < 1024 * 1024, $"Allocated {allocated} bytes for uncompressed parse.");
    }

    [Fact]
    public void Parse_PrereqCountAboveLimit_IsTooLarge()
    {
        var builder = SampleBuilder();
        builder.PrereqIds.Clear();
        for (var i = 0; i <= ManifestReader.MaxPrereqIds; i++)
        {
            builder.PrereqIds.Add("p");
        }

        Assert.Equal(ManifestErrorKind.TooLarge, ParseFails(builder.Build()).Kind);
    }

    [Fact]
    public void Parse_CustomFieldCountAboveLimit_IsTooLarge()
    {
        var builder = SampleBuilder();
        builder.CustomFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i <= ManifestReader.MaxCustomFields; i++)
        {
            builder.CustomFields["k" + i] = "v";
        }

        Assert.Equal(ManifestErrorKind.TooLarge, ParseFails(builder.Build()).Kind);
    }

    [Fact]
    public void Parse_FileCountAboveLimit_IsTooLarge()
    {
        var builder = SampleBuilder();
        builder.Compress = false;
        var baseData = builder.BuildData();
        var metaSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(baseData);
        var cdlSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(baseData.AsSpan(metaSize));
        var headerPrefix = metaSize + cdlSize;

        var overLimitCount = ManifestReader.MaxFileCount + 1;
        var fmlBodyBytes = 1 + 4 + (overLimitCount * 37);
        var fmlSize = 4 + fmlBodyBytes;
        var raw = new byte[headerPrefix + fmlSize];
        Buffer.BlockCopy(baseData, 0, raw, 0, headerPrefix);
        BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(headerPrefix), (uint)fmlSize);
        raw[headerPrefix + 4] = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(headerPrefix + 5), (uint)overLimitCount);

        var bytes = builder.Wrap(raw);

        Assert.Equal(ManifestErrorKind.TooLarge, ParseFails(bytes).Kind);
    }

    private static byte[] BuildRawData(Action<BinaryWriter> meta)
    {
        using var stream = new MemoryStream();
        ManifestBuilder.WriteSection(stream, meta);
        return stream.ToArray();
    }
}
