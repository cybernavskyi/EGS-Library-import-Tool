using System.Text;
using System.Text.Json;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

public sealed class EoshRegistryTests
{
    [Fact]
    public void Revision_FormatsAsTwoUpperCaseHexHalves()
    {
        var revision = new EoshRevision(639218635115329952, 9);

        Assert.Equal("08DEF5F63FDBF9A00000000000000009", revision.ToRevisionString());
        Assert.Equal("08DEF5F63FDBF9A00000000000000009", revision.ToString());
    }

    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(639218635115329952L, 9L)]
    [InlineData(639218635115329952L, 255L)]
    [InlineData(long.MaxValue, long.MaxValue)]
    [InlineData(-1L, 1L)]
    public void Revision_RoundTrips(long timestamp, long number)
    {
        var revision = new EoshRevision(timestamp, number);

        var text = revision.ToRevisionString();

        Assert.Equal(32, text.Length);
        Assert.Equal(text.ToUpperInvariant(), text);
        Assert.Equal(revision, EoshRevision.Parse(text));
    }

    [Fact]
    public void Revision_ParsesLowerCase_AndNextIncrementsNumber()
    {
        var revision = EoshRevision.Parse("08def5f63fdbf9a00000000000000009");

        Assert.Equal(new EoshRevision(639218635115329952, 9), revision);
        Assert.Equal("08DEF5F63FDBF9A0000000000000000A", revision.Next().ToRevisionString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("08DEF5F63FDBF9A0000000000000009")]
    [InlineData("08DEF5F63FDBF9A000000000000000090")]
    [InlineData("08DEF5F63FDBF9A0000000000000000G")]
    [InlineData("+8DEF5F63FDBF9A00000000000000009")]
    public void Revision_RejectsInvalidText(string? text)
    {
        Assert.False(EoshRevision.TryParse(text, out _));
    }

    [Fact]
    public void ParseRevision_ReadsTimestampAndNumber()
    {
        var revision = EoshRegistryReader.ParseRevision(Encoding.UTF8.GetBytes("""{"timestamp":639218635115329952,"number":9}"""));

        Assert.Equal(new EoshRevision(639218635115329952, 9), revision);
    }

    [Theory]
    [InlineData("""{"timestamp":1}""", EoshErrorKind.InvalidStructure)]
    [InlineData("""{"timestamp":"x","number":1}""", EoshErrorKind.InvalidStructure)]
    [InlineData("""[]""", EoshErrorKind.InvalidStructure)]
    [InlineData("""{"timestamp":""", EoshErrorKind.InvalidJson)]
    public void ParseRevision_InvalidContent_IsTypedError(string json, EoshErrorKind kind)
    {
        var ex = Assert.Throws<EoshFormatException>(() => EoshRegistryReader.ParseRevision(Encoding.UTF8.GetBytes(json)));

        Assert.Equal(kind, ex.Kind);
    }

    [Fact]
    public void Read_Folder_ReadsValidEntriesAndReportsBrokenOnes()
    {
        using var temp = new TempDirectory();
        var dir = temp.Combine("InstalledItems");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Revision.json"), """{"timestamp":639218635115329952,"number":9}""");
        File.WriteAllText(Path.Combine(dir, "0123456789ABCDEF0123456789ABCDEF.egi"), EgiSerializerTests.ReferenceEgi);
        var withUris = EgiSerializerTests.ReferenceEgi
            .Replace("0123456789ABCDEF0123456789ABCDEF", "11111111111111111111111111111111", StringComparison.Ordinal)
            .Replace("\"tags\":[]", "\"manifestUris\":[{\"uri\":\"https://x/?token=" + EgiSerializerTests.SecretToken + "\"}],\"tags\":[]", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(dir, "11111111111111111111111111111111.egi"), withUris);
        File.WriteAllText(
            Path.Combine(dir, "22222222222222222222222222222222.egi"),
            "{\"v9\":{\"manifestUris\":[\"https://x/?token=" + EgiSerializerTests.SecretToken + "\"]}}");
        File.WriteAllText(
            Path.Combine(dir, "33333333333333333333333333333333.egi"),
            "{\"v4\":{\"manifestUris\":[\"https://x/?token=" + EgiSerializerTests.SecretToken);
        File.WriteAllText(Path.Combine(dir, "unrelated.item"), "ignored");

        var snapshot = EoshRegistryReader.Read(dir, TestContext.Current.CancellationToken);

        Assert.True(snapshot.DirectoryExists);
        Assert.Equal(new EoshRevision(639218635115329952, 9), snapshot.Revision);
        Assert.Null(snapshot.RevisionError);
        Assert.Equal(4, snapshot.Entries.Count);
        Assert.Equal(2, snapshot.ValidEntries.Count());
        var unsupported = Assert.Single(snapshot.Entries, e => e.ErrorKind == EoshErrorKind.UnsupportedVersion);
        Assert.EndsWith("22222222222222222222222222222222.egi", unsupported.FilePath, StringComparison.Ordinal);
        Assert.Single(snapshot.Entries, e => e.ErrorKind == EoshErrorKind.InvalidJson);

        // No public representation of the snapshot leaks manifestUris values.
        var dump = string.Join("\n", snapshot.Entries.Select(e => e.ToString()))
                   + snapshot
                   + JsonSerializer.Serialize(snapshot);
        Assert.DoesNotContain(EgiSerializerTests.SecretToken, dump, StringComparison.Ordinal);
        Assert.DoesNotContain("token=", dump, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingFolder_IsReportedNotThrown()
    {
        using var temp = new TempDirectory();

        var snapshot = EoshRegistryReader.Read(temp.Combine("does-not-exist"), TestContext.Current.CancellationToken);

        Assert.False(snapshot.DirectoryExists);
        Assert.Empty(snapshot.Entries);
        Assert.Null(snapshot.Revision);
    }

    [Fact]
    public void Read_MissingRevisionFile_IsReported()
    {
        using var temp = new TempDirectory();

        var snapshot = EoshRegistryReader.Read(temp.Path, TestContext.Current.CancellationToken);

        Assert.True(snapshot.DirectoryExists);
        Assert.Null(snapshot.Revision);
        Assert.NotNull(snapshot.RevisionError);
    }
}
