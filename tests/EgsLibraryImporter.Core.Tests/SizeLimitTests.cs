using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Size limits of every file the tool reads, streamed decompression, and name/identifier formats.</summary>
public sealed class SizeLimitTests
{
    [Fact]
    public void Inflate_DeclaredSizeLargerThanTheData_IsCorrupt_WithoutAllocatingIt()
    {
        var builder = new ManifestBuilder();
        builder.AddFile("a.bin", 10);
        var data = builder.BuildData();

        // Declares MaxDataSize of data, holds a few hundred bytes; the hash covers the real data.
        var bytes = builder.Wrap(data, uncompressedSizeOverride: (uint)ManifestReader.MaxDataSize);
        var before = GC.GetTotalAllocatedBytes(precise: true);
        var ex = Assert.Throws<ManifestFormatException>(() => ManifestReader.Parse(bytes));
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;

        Assert.Equal(ManifestErrorKind.Corrupt, ex.Kind);
        Assert.Contains("shorter than declared", ex.Message, StringComparison.Ordinal);
        Assert.True(allocated < 32L * 1024 * 1024, $"Allocated {allocated} bytes.");
    }

    [Fact]
    public void DeclaredDataSizeAboveMaxDataSize_IsTooLarge()
    {
        var builder = new ManifestBuilder();
        builder.AddFile("a.bin", 10);
        var data = builder.BuildData();

        var bytes = builder.Wrap(data, uncompressedSizeOverride: (uint)ManifestReader.MaxDataSize + 1);
        var ex = Assert.Throws<ManifestFormatException>(() => ManifestReader.Parse(bytes));

        Assert.Equal(ManifestErrorKind.TooLarge, ex.Kind);
    }

    [Fact]
    public void Inflate_DataLongerThanDeclared_IsCorrupt()
    {
        var builder = new ManifestBuilder();
        builder.AddFile("a.bin", 10);
        var data = builder.BuildData();

        var ex = Assert.Throws<ManifestFormatException>(() => ManifestReader.Parse(builder.Wrap(data, uncompressedSizeOverride: (uint)data.Length - 1)));

        Assert.Contains("longer than declared", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Inflate_LargeValidManifest_StillParses()
    {
        var builder = new ManifestBuilder();
        for (var i = 0; i < 20000; i++)
        {
            builder.AddFile($"Data/file-{i:D5}.bin", 1);
        }

        var manifest = ManifestReader.Parse(builder.Build());

        Assert.Equal(20000, manifest.Files.Count);
    }

    [Fact]
    public void RegistryReader_RefusesOversizedEgiAndRevision()
    {
        using var temp = new TempDirectory();
        var dir = temp.Combine("InstalledItems");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "Revision.json"), new byte[EoshRegistryReader.MaxRevisionFileSize + 1]);
        var big = Path.Combine(dir, "ABCDEFABCDEFABCDEFABCDEFABCDEF01.egi");
        File.WriteAllBytes(big, new byte[EoshRegistryReader.MaxEgiFileSize + 1]);

        var snapshot = EoshRegistryReader.Read(dir, TestContext.Current.CancellationToken);

        Assert.Null(snapshot.Revision);
        Assert.Contains("larger than", snapshot.RevisionError, StringComparison.Ordinal);
        var entry = Assert.Single(snapshot.Entries);
        Assert.Equal(EoshErrorKind.TooLarge, entry.ErrorKind);
        Assert.Equal(EoshErrorKind.TooLarge, Assert.Throws<EoshFormatException>(() => EoshRegistryReader.ReadRevisionFile(Path.Combine(dir, "Revision.json"))).Kind);
        Assert.Equal(EoshErrorKind.TooLarge, Assert.Throws<EoshFormatException>(() => EgiSerializer.ReadFile(big)).Kind);
    }

    [Fact]
    public async Task OversizedMancpn_IsUnreadable()
    {
        using var fx = new ScanFixture();
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn");
        File.WriteAllBytes(mancpn, new byte[EoshRegistryReader.MaxMancpnFileSize + 1]);

        Assert.Equal(EoshErrorKind.TooLarge, Assert.Throws<EoshFormatException>(() => MancpnSerializer.ReadFile(mancpn)).Kind);
        var game = Assert.Single((await fx.ScanAsync()).Games);
        Assert.Equal(MancpnState.Invalid, game.MancpnState);
    }

    [Fact]
    public async Task OversizedJournal_IsRefused()
    {
        using var fx = new ImportFixture();
        var import = await fx.ImportAsync(fx.CreateFirstGame());
        using (var stream = new FileStream(fx.JournalPath(import.BackupId!), FileMode.Open, FileAccess.Write))
        {
            stream.SetLength(BackupStore.MaxJournalSize + 1L);
        }

        var result = fx.CreateService().Rollback(import.BackupId!);

        Assert.Equal(RollbackRefusalKind.JournalInvalid, result.Refusal!.Kind);
        Assert.Contains("larger than", result.Refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OversizedCatalog_IsUnavailable()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("catcache.bin");
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            stream.SetLength(CatalogReader.MaxFileSize + 1L);
        }

        var catalog = CatalogReader.Load(path);

        Assert.False(catalog.IsAvailable);
        Assert.Equal(CatalogState.Unreadable, catalog.State);
        Assert.Contains("larger than", catalog.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Game.exe", true)]
    [InlineData("Data/Sub Folder/file.pak", true)]
    [InlineData("Engine\\Binaries\\Win64\\x.dll", true)]
    [InlineData("Data/CONFIG.ini", true)]
    [InlineData("Data/console.log", true)]
    [InlineData("AUX", false)]
    [InlineData("aux.txt", false)]
    [InlineData("Data/Com9.bin", false)]
    [InlineData("Data/conout$", false)]
    [InlineData("Data/a:b", false)]
    [InlineData("Data/a.", false)]
    [InlineData("Data/a ", false)]
    [InlineData("../a", false)]
    [InlineData("./a", false)]
    [InlineData("\\a", false)]
    [InlineData("", false)]
    [InlineData("a*b", false)]
    [InlineData("a\tb", false)]
    public void ManifestFileNames_AreValidated(string name, bool valid)
    {
        Assert.Equal(valid, GameFilePaths.Validate(name) is null);
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789ABCDEF", true)]
    [InlineData("0123456789abcdef0123456789ABCDE", false)]
    [InlineData("0123456789abcdef0123456789ABCDEG", false)]
    [InlineData("..\\..\\0123456789abcdef0123456789", false)]
    public void InstallationIds_AreExactly32Hex(string id, bool valid)
    {
        Assert.Equal(valid, Identifiers.IsInstallationId(id));
        Assert.Equal(valid, Identifiers.IsEgiFileName(id + ".egi"));
    }

    [Theory]
    [InlineData("f588333a02fe4011980472c7be02db12", true)]
    [InlineData("Fortnite_Live.Win-64", true)]
    [InlineData("a b", false)]
    [InlineData("a/b", false)]
    [InlineData("", false)]
    [InlineData("1234567890123456789012345678901234567890123456789012345678901234", true)]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345", false)]
    public void CatalogIds_HaveTheAllowedFormat(string id, bool valid)
    {
        Assert.Equal(valid, Identifiers.IsCatalogId(id));
    }

    [Theory]
    [InlineData(@"D:\Games\X", true)]
    [InlineData(@"d:/Games/X", true)]
    [InlineData(@"\\server\share\X", false)]
    [InlineData(@"\\?\D:\Games\X", false)]
    [InlineData(@"\\.\D:\Games\X", false)]
    [InlineData(@"D:Games\X", false)]
    [InlineData(@"Games\X", false)]
    [InlineData(@"D:\Games\X:stream", false)]
    [InlineData(@"D:\Games\*", false)]
    public void LocalDrivePaths_AreRecognized(string path, bool local)
    {
        Assert.Equal(local, NativePath.IsLocalDrivePath(path));
    }
}
