using System.Text;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

public sealed class Eglv2InstallationsReaderTests
{
    private const string Id1 = "11111111111111111111111111111111";
    private const string Id2 = "22222222222222222222222222222222";
    private const string Dlc = "33333333333333333333333333333333";

    private static Eglv2InstallationsSnapshot Parse(string text) =>
        Eglv2InstallationsReader.Parse(Encoding.UTF8.GetBytes(text), "installations.jsonl");

    [Fact]
    public void HeaderAndEntries_AreRead_InOrder()
    {
        var snapshot = Eglv2InstallationsReader.Parse(
            Eglv2TestData.ListBytes(
                Eglv2TestData.Line(Id1, @"D:\Games\One"),
                Eglv2TestData.Line(Id2, @"D:\Games\Two", "ns-two", "item-two", "app-two", complete: false, version: "2.0")),
            "list");

        Assert.True(snapshot.IsReadable, snapshot.Error);
        Assert.Equal(1, snapshot.Version);
        Assert.Collection(
            snapshot.Installations,
            first =>
            {
                Assert.Equal(Id1, first.InstallationId);
                Assert.Equal(@"D:\Games\One", first.Dir);
                Assert.Equal(ScanFixture.Ns, first.Namespace);
                Assert.Equal(ScanFixture.Item, first.ItemId);
                Assert.Equal(ScanFixture.App, first.ArtifactId);
                Assert.True(first.Complete);
                Assert.False(first.IsAddOn);
                Assert.Equal("1.2.3", first.Version);
            },
            second =>
            {
                Assert.Equal(Id2, second.InstallationId);
                Assert.Equal("app-two", second.ArtifactId);
                Assert.False(second.Complete);
                Assert.Equal("2.0", second.Version);
            });
        Assert.Equal(64, snapshot.Sha256!.Length);
    }

    [Fact]
    public void Tombstone_RemovesTheInstallation()
    {
        var snapshot = Eglv2InstallationsReader.Parse(
            Eglv2TestData.ListBytes(
                Eglv2TestData.Line(Id1, @"D:\Games\One"),
                Eglv2TestData.Line(Id2, @"D:\Games\Two"),
                Eglv2TestData.Tombstone(Id1)),
            "list");

        Assert.True(snapshot.IsReadable, snapshot.Error);
        Assert.Equal(Id2, Assert.Single(snapshot.Installations).InstallationId);
        Assert.Null(snapshot.Find(Id1));
    }

    [Fact]
    public void LastLineOfAnId_Wins_AndMovesItToTheEnd()
    {
        var snapshot = Eglv2InstallationsReader.Parse(
            Eglv2TestData.ListBytes(
                Eglv2TestData.Line(Id1, @"D:\Games\Old"),
                Eglv2TestData.Line(Id2, @"D:\Games\Two"),
                Eglv2TestData.Line(Id1.ToLowerInvariant(), @"D:\Games\New")),
            "list");

        Assert.Equal([Id2, Id1.ToLowerInvariant()], snapshot.Installations.Select(i => i.InstallationId));
        Assert.Equal(@"D:\Games\New", snapshot.Find(Id1)!.Dir);
    }

    [Fact]
    public void LineAfterTombstone_RestoresTheInstallation()
    {
        var snapshot = Eglv2InstallationsReader.Parse(
            Eglv2TestData.ListBytes(
                Eglv2TestData.Line(Id1, @"D:\Games\One"),
                Eglv2TestData.Tombstone(Id1),
                Eglv2TestData.Line(Id1, @"D:\Games\Again")),
            "list");

        Assert.Equal(@"D:\Games\Again", Assert.Single(snapshot.Installations).Dir);
    }

    [Fact]
    public void ExtraFields_AreIgnored_EverywhereIncludingTheHeader()
    {
        const string text =
            "{\"version\":1,\"writtenAt\":\"x\",\"entries\":1,\"futureHeaderField\":{\"a\":[1,2]}}\n"
            + "{\"installationId\":\"" + Id1 + "\",\"dir\":\"D:\\\\Games\\\\One\",\"namespace\":\"ns-game\",\"itemId\":\"item-game\","
            + "\"artifactId\":\"app-game\",\"unknownNumber\":5,\"unknownObject\":{\"deleted\":true},\"unknownArray\":[null]}\n";

        var snapshot = Parse(text);

        Assert.True(snapshot.IsReadable, snapshot.Error);
        var entry = Assert.Single(snapshot.Installations);
        Assert.Equal(@"D:\Games\One", entry.Dir);
        Assert.True(entry.Complete);
        Assert.Equal(string.Empty, entry.Version);
    }

    [Fact]
    public void AddOn_HasItsParent()
    {
        var snapshot = Eglv2InstallationsReader.Parse(
            Eglv2TestData.ListBytes(
                Eglv2TestData.Line(Id1, @"D:\Games\One"),
                Eglv2TestData.Line(Dlc, @"D:\Games\One", "ns-game", "item-dlc", "app-dlc", parentInstallationId: Id1)),
            "list");

        var addOn = snapshot.Find(Dlc)!;
        Assert.True(addOn.IsAddOn);
        Assert.Equal(Id1, addOn.ParentInstallationId);
    }

    [Fact]
    public void CrLf_Bom_BlankLines_AndNoHeader_AreAccepted()
    {
        var line = Eglv2TestData.Line(Id1, @"D:\Games\One");
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("\r\n" + line + "\r\n\r\n   \r\n")).ToArray();

        var snapshot = Eglv2InstallationsReader.Parse(bytes, "list");

        Assert.True(snapshot.IsReadable, snapshot.Error);
        Assert.Null(snapshot.Version);
        Assert.Equal(Id1, Assert.Single(snapshot.Installations).InstallationId);
    }

    [Fact]
    public void HeaderOnly_IsAnEmptyReadableList()
    {
        var snapshot = Parse(Eglv2TestData.Header() + "\n");

        Assert.True(snapshot.IsReadable, snapshot.Error);
        Assert.Empty(snapshot.Installations);
    }

    [Theory]
    [InlineData("{\"installationId\":\"" + Id1 + "\",\"dir\":\"D:\\\\x\"")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"dir\":\"D:\\\\x\"}")]
    [InlineData("{\"installationId\":42}")]
    [InlineData("{\"installationId\":\"  \"}")]
    public void BrokenLine_MakesTheWholeListUnreadable(string broken)
    {
        var snapshot = Parse(Eglv2TestData.Header() + "\n" + Eglv2TestData.Line(Id1, @"D:\Games\One") + "\n" + broken + "\n" + Eglv2TestData.Line(Id2, @"D:\Games\Two") + "\n");

        Assert.False(snapshot.IsReadable);
        Assert.Contains("Line 3", snapshot.Error, StringComparison.Ordinal);
        Assert.Empty(snapshot.Installations);
    }

    [Fact]
    public void TruncatedLastLine_MakesTheListUnreadable()
    {
        var full = Eglv2TestData.Header() + "\n" + Eglv2TestData.Line(Id1, @"D:\Games\One") + "\n";
        var text = full + Eglv2TestData.Line(Id2, @"D:\Games\Two")[..40];

        var snapshot = Parse(text);

        Assert.False(snapshot.IsReadable);
        Assert.Empty(snapshot.Installations);
    }

    [Theory]
    [InlineData("{\"version\":2,\"entries\":0}", "version 2")]
    [InlineData("{\"version\":\"1\",\"entries\":0}", "no version")]
    [InlineData("{\"writtenAt\":\"x\",\"entries\":0}", "no version")]
    public void UnknownOrMissingHeaderVersion_IsUnreadable(string header, string expected)
    {
        var snapshot = Parse(header + "\n" + Eglv2TestData.Line(Id1, @"D:\Games\One") + "\n");

        Assert.False(snapshot.IsReadable);
        Assert.Contains(expected, snapshot.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidUtf8_IsUnreadable()
    {
        var bytes = Eglv2TestData.ListBytes(Eglv2TestData.Line(Id1, @"D:\Games\One")).Concat(new byte[] { 0xC3, 0x28, 0x0A }).ToArray();

        var snapshot = Eglv2InstallationsReader.Parse(bytes, "list");

        Assert.False(snapshot.IsReadable);
        Assert.Contains("UTF-8", snapshot.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingFile_WithoutPreviousCopy_IsAnEmptyReadableList()
    {
        // A fresh launcher folder that has not written its list yet: nothing is installed through it.
        using var temp = new TempDirectory();

        var snapshot = Eglv2InstallationsReader.Read(temp.Combine("installations.jsonl"));

        Assert.True(snapshot.IsReadable);
        Assert.False(snapshot.FileExists);
        Assert.Empty(snapshot.Installations);
        Assert.Null(snapshot.Sha256);
    }

    [Fact]
    public void Read_MissingFile_WithOnlyThePreviousCopy_IsUnreadable_NotThrown()
    {
        // The launcher may have stopped between moving the list to .prev and writing the new one.
        using var temp = new TempDirectory();
        File.WriteAllBytes(temp.Combine("installations.jsonl.prev"), Eglv2TestData.ListBytes());

        var snapshot = Eglv2InstallationsReader.Read(temp.Combine("installations.jsonl"));

        Assert.False(snapshot.IsReadable);
        Assert.False(snapshot.FileExists);
        Assert.Contains("installations.jsonl.prev", snapshot.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingFolder_IsUnreadable_NotThrown()
    {
        using var temp = new TempDirectory();

        var snapshot = Eglv2InstallationsReader.Read(Path.Combine(temp.Combine("no-launcher"), "installations.jsonl"));

        Assert.False(snapshot.IsReadable);
        Assert.False(snapshot.FileExists);
    }

    [Fact]
    public void Read_File_RecordsSizeTimeAndChecksum_AndDoesNotChangeIt()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("installations.jsonl");
        var bytes = Eglv2TestData.ListBytes(Eglv2TestData.Line(Id1, @"D:\Games\One"));
        File.WriteAllBytes(path, bytes);
        var time = File.GetLastWriteTimeUtc(path);

        var snapshot = Eglv2InstallationsReader.Read(path);

        Assert.True(snapshot.IsReadable, snapshot.Error);
        Assert.True(snapshot.FileExists);
        Assert.Equal(bytes.Length, snapshot.Length);
        Assert.Equal(time, snapshot.LastWriteTimeUtc);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), snapshot.Sha256);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Equal(time, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Read_FileOpenWithoutSharing_IsUnreadable_NotThrown()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("installations.jsonl");
        File.WriteAllBytes(path, Eglv2TestData.ListBytes());
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var snapshot = Eglv2InstallationsReader.Read(path);

        Assert.False(snapshot.IsReadable);
        Assert.True(snapshot.FileExists);
    }
}
