using System.Text;
using System.Text.Json;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Core.Tests;

public sealed class EgiSerializerTests
{
    /// <summary>Entry written by hand and accepted by EGS.</summary>
    internal const string ReferenceEgi =
        """{"v4":{"installationId":"0123456789ABCDEF0123456789ABCDEF","state":"Installed","revision":"08DEF5F63FDBF9A00000000000000009","dir":"D:\\Games\\SampleGame","metaDir":"D:\\Games\\SampleGame\\.egstore","manifestPath":"D:\\Games\\SampleGame\\.egstore\\0123456789ABCDEF0123456789ABCDEF.manifest","pendingManifestPath":"D:\\Games\\SampleGame\\.egstore\\Pending\\0123456789ABCDEF0123456789ABCDEF.manifest","platform":"Windows","sandboxId":"11111111111111111111111111111111","itemId":"22222222222222222222222222222222","artifactId":"33333333333333333333333333333333","tags":[],"pendingTags":[],"stagedVersion":"","manifestData":{"version":"1.2.3","launchCommand":"","launchExe":"SampleGame.exe","prereqSHA1Hash":"","buildSize":3352911566},"pendingManifestData":{"version":"","launchCommand":"","launchExe":"","prereqSHA1Hash":"","buildSize":0}}}""";

    internal const string SecretToken = "SuperSecretToken-7f3a9c";

    private static readonly EoshRevision ReferenceRevision = new(639218635115329952, 9);

    private static RegistrationDraft ReferenceDraft() => new()
    {
        InstallationId = "0123456789ABCDEF0123456789ABCDEF",
        Dir = @"D:\Games\SampleGame",
        MetaDir = @"D:\Games\SampleGame\.egstore",
        ManifestPath = @"D:\Games\SampleGame\.egstore\0123456789ABCDEF0123456789ABCDEF.manifest",
        PendingManifestPath = @"D:\Games\SampleGame\.egstore\Pending\0123456789ABCDEF0123456789ABCDEF.manifest",
        SandboxId = "11111111111111111111111111111111",
        ItemId = "22222222222222222222222222222222",
        ArtifactId = "33333333333333333333333333333333",
        Version = "1.2.3",
        LaunchCommand = string.Empty,
        LaunchExe = "SampleGame.exe",
        BuildSize = 3352911566,
        MancpnPath = @"D:\Games\SampleGame\.egstore\0123456789ABCDEF0123456789ABCDEF.mancpn",
        MancpnState = MancpnState.Missing,
    };

    [Fact]
    public void Serialize_ReferenceRecord_MatchesAcceptedEntryByteForByte()
    {
        var record = new EgiRecord
        {
            InstallationId = "0123456789ABCDEF0123456789ABCDEF",
            State = EgiStates.Installed,
            Revision = ReferenceRevision.ToRevisionString(),
            Dir = @"D:\Games\SampleGame",
            MetaDir = @"D:\Games\SampleGame\.egstore",
            ManifestPath = @"D:\Games\SampleGame\.egstore\0123456789ABCDEF0123456789ABCDEF.manifest",
            PendingManifestPath = @"D:\Games\SampleGame\.egstore\Pending\0123456789ABCDEF0123456789ABCDEF.manifest",
            Platform = "Windows",
            SandboxId = "11111111111111111111111111111111",
            ItemId = "22222222222222222222222222222222",
            ArtifactId = "33333333333333333333333333333333",
            ManifestData = new EgiManifestData("1.2.3", string.Empty, "SampleGame.exe", string.Empty, 3352911566),
        };

        var bytes = EgiSerializer.Serialize(record);

        Assert.Equal(Encoding.UTF8.GetBytes(ReferenceEgi), bytes);
    }

    [Fact]
    public void Serialize_DraftWithRevision_MatchesAcceptedEntryByteForByte()
    {
        var bytes = EgiSerializer.Serialize(ReferenceDraft().ToEgiRecord(ReferenceRevision));

        Assert.Equal(Encoding.UTF8.GetBytes(ReferenceEgi), bytes);
        Assert.False(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        Assert.NotEqual((byte)'\n', bytes[^1]);
    }

    [Fact]
    public void Parse_ReferenceEntry_RoundTripsByteForByte()
    {
        var record = EgiSerializer.Parse(Encoding.UTF8.GetBytes(ReferenceEgi));

        Assert.Equal("0123456789ABCDEF0123456789ABCDEF", record.InstallationId);
        Assert.True(record.IsInstalled);
        Assert.Equal(@"D:\Games\SampleGame", record.Dir);
        Assert.Equal("11111111111111111111111111111111", record.SandboxId);
        Assert.Equal(3352911566, record.ManifestData.BuildSize);
        Assert.Equal(EgiManifestData.Empty, record.PendingManifestData);
        Assert.True(EoshRevision.TryParse(record.Revision, out var revision));
        Assert.Equal(ReferenceRevision, revision);

        Assert.Equal(ReferenceEgi, Encoding.UTF8.GetString(EgiSerializer.Serialize(record)));
    }

    [Fact]
    public void Parse_EntryWithManifestUrisAndUnknownFields_IgnoresThem()
    {
        var json = ReferenceEgi.Replace(
            "\"tags\":[]",
            "\"manifestUris\":[{\"uri\":\"https://cdn.example/x.manifest?token=" + SecretToken + "\",\"queryParams\":[{\"name\":\"t\",\"value\":\"" + SecretToken + "\"}]}],"
            + "\"futureField\":{\"nested\":[1,2,3]},\"tags\":[]",
            StringComparison.Ordinal);

        var record = EgiSerializer.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(@"D:\Games\SampleGame", record.Dir);
        Assert.DoesNotContain(SecretToken, record.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToken, JsonSerializer.Serialize(record), StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToken, Encoding.UTF8.GetString(EgiSerializer.Serialize(record)), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_EntryWithMissingOptionalFields_UsesDefaults()
    {
        const string json = """{"v4":{"installationId":"A","state":"Installed","dir":"D:\\G","sandboxId":"ns","itemId":"it","artifactId":"app"}}""";

        var record = EgiSerializer.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(string.Empty, record.Revision);
        Assert.Empty(record.Tags);
        Assert.Equal(EgiManifestData.Empty, record.ManifestData);
    }

    [Fact]
    public void Parse_IncompleteEntry_HasPendingManifestData()
    {
        const string json = """{"v4":{"installationId":"B1","state":"Incomplete","revision":"08DEF5F63FDBF9A00000000000000003","dir":"C:\\Program Files\\Epic Games\\Game","metaDir":"C:\\Program Files\\Epic Games\\Game\\.egstore","manifestPath":"","pendingManifestPath":"C:\\Program Files\\Epic Games\\Game\\.egstore\\Pending\\B1.manifest","platform":"Windows","sandboxId":"ns","itemId":"it","artifactId":"app","tags":[],"pendingTags":["a"],"stagedVersion":"","manifestData":{"version":"","launchCommand":"","launchExe":"","prereqSHA1Hash":"","buildSize":0},"pendingManifestData":{"version":"2.0","launchCommand":"","launchExe":"Game.exe","prereqSHA1Hash":"","buildSize":12345}}}""";

        var record = EgiSerializer.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(record.IsIncomplete);
        Assert.False(record.IsInstalled);
        Assert.Equal(EgiManifestData.Empty, record.ManifestData);
        Assert.Equal(new EgiManifestData("2.0", string.Empty, "Game.exe", string.Empty, 12345), record.PendingManifestData);
        Assert.Equal(new[] { "a" }, record.PendingTags);
        Assert.Equal(json, Encoding.UTF8.GetString(EgiSerializer.Serialize(record)));
    }

    [Fact]
    public void Parse_UnknownRootVersion_IsTypedError()
    {
        var json = ReferenceEgi.Replace("{\"v4\":", "{\"v5\":", StringComparison.Ordinal);

        var ex = Assert.Throws<EoshFormatException>(() => EgiSerializer.Parse(Encoding.UTF8.GetBytes(json)));

        Assert.Equal(EoshErrorKind.UnsupportedVersion, ex.Kind);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{\"v4\":{\"installationId\":")]
    public void Parse_InvalidJson_IsTypedError(string text)
    {
        var ex = Assert.Throws<EoshFormatException>(() => EgiSerializer.Parse(Encoding.UTF8.GetBytes(text)));

        Assert.Equal(EoshErrorKind.InvalidJson, ex.Kind);
    }

    [Fact]
    public void Parse_MissingRequiredField_IsTypedError()
    {
        const string json = """{"v4":{"installationId":"A","state":"Installed","sandboxId":"ns","itemId":"it","artifactId":"app"}}""";

        var ex = Assert.Throws<EoshFormatException>(() => EgiSerializer.Parse(Encoding.UTF8.GetBytes(json)));

        Assert.Equal(EoshErrorKind.InvalidStructure, ex.Kind);
        Assert.Contains("'dir'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Errors_NeverContainManifestUriValues()
    {
        var uris = "\"manifestUris\":[{\"uri\":\"https://cdn.example/m?token=" + SecretToken + "\"}]";
        var candidates = new[]
        {
            // Broken JSON right inside the secret.
            "{\"v4\":{" + uris[..^10],
            "{\"v4\":{" + uris.Replace("\"}]", "\" ]", StringComparison.Ordinal) + "}}",
            "{\"v4\":{" + uris + ",\"state\":1}}",
            "{\"v5\":{" + uris + "}}",
            "{\"" + SecretToken + "\":{" + uris + "}}",
            "[" + uris.Replace("\"manifestUris\":", string.Empty, StringComparison.Ordinal) + "]",
        };

        foreach (var candidate in candidates)
        {
            var ex = Assert.Throws<EoshFormatException>(() => EgiSerializer.Parse(Encoding.UTF8.GetBytes(candidate)));
            Assert.DoesNotContain(SecretToken, ex.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("token=", ex.ToString(), StringComparison.Ordinal);
            Assert.Null(ex.InnerException);
        }
    }

    [Fact]
    public void Serialize_SpecialCharactersInPaths_WrittenRawNotEscaped()
    {
        const string dir = @"G:\Игры\Tom Clancy's R&D+ <Edition>";
        var record = new EgiRecord
        {
            InstallationId = "ABC",
            State = EgiStates.Installed,
            Dir = dir,
            MetaDir = dir + @"\.egstore",
            SandboxId = "ns",
            ItemId = "it",
            ArtifactId = "app",
        };

        var bytes = EgiSerializer.Serialize(record);
        var text = Encoding.UTF8.GetString(bytes);

        Assert.Contains("\"dir\":\"G:\\\\Игры\\\\Tom Clancy's R&D+ <Edition>\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u", text, StringComparison.Ordinal);
        var cyrillic = Encoding.UTF8.GetBytes("Игры");
        Assert.True(bytes.AsSpan().IndexOf(cyrillic) >= 0);
        Assert.False(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));

        var parsed = EgiSerializer.Parse(bytes);
        Assert.Equal(dir, parsed.Dir);
        Assert.Equal(dir + @"\.egstore", parsed.MetaDir);
    }

    [Fact]
    public void Serialize_QuotesAndControlCharacters_AreEscaped()
    {
        var record = new EgiRecord
        {
            InstallationId = "A\"B",
            State = EgiStates.Installed,
            Dir = "line\nbreak\ttab\u0001",
            SandboxId = "ns",
            ItemId = "it",
            ArtifactId = "app",
        };

        var text = Encoding.UTF8.GetString(EgiSerializer.Serialize(record));

        Assert.Contains("\"installationId\":\"A\\\"B\"", text, StringComparison.Ordinal);
        Assert.Contains("\"dir\":\"line\\nbreak\\ttab\\u0001\"", text, StringComparison.Ordinal);
        Assert.Equal(record.Dir, EgiSerializer.Parse(Encoding.UTF8.GetBytes(text)).Dir);
    }
}
