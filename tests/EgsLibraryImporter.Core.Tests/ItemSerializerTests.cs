using System.Text;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Tests;

public sealed class ItemSerializerTests
{
    private const string Id = "0F0E0D0C0B0A09080706050403020100";

    private static ItemData Sample() => new()
    {
        InstallationGuid = Id,
        InstallLocation = @"D:\Library\Sample Game",
        ManifestLocation = @"D:\Library\Sample Game\.egstore",
        CompleteManifestPath = @"D:\Library\Sample Game\.egstore\" + Id + ".manifest",
        PendingManifestPath = @"D:\Library\Sample Game\.egstore\Pending\" + Id + ".manifest",
        LaunchCommand = "-dx12",
        LaunchExecutable = "Bin/Sample.exe",
        Version = "1.0.42-Windows",
        DisplayName = "Sample Game",
        InstallSize = 12345678901,
        CatalogNamespace = "ns-sample",
        CatalogItemId = "item-sample",
        AppName = "AppSample",
    };

    /// <summary>
    /// The synthetic reference, written by hand in the old launcher's format: TAB indent, <c>"key": value</c>, CRLF, no
    /// BOM, no final line break, the fields in the launcher's order (taken from launcher-written files, values invented).
    /// </summary>
    private static readonly string[] ReferenceLines =
    [
        "{",
        "\t\"FormatVersion\": 0,",
        "\t\"EoshRevision\": \"00000000000000000000000000000000\",",
        "\t\"bIsIncompleteInstall\": false,",
        "\t\"LaunchCommand\": \"-dx12\",",
        "\t\"LaunchExecutable\": \"Bin/Sample.exe\",",
        "\t\"ManifestLocation\": \"D:\\\\Library\\\\Sample Game\\\\.egstore\",",
        "\t\"CompleteManifestPath\": \"D:\\\\Library\\\\Sample Game\\\\.egstore\\\\0F0E0D0C0B0A09080706050403020100.manifest\",",
        "\t\"CompleteVersion\": \"1.0.42-Windows\",",
        "\t\"PendingManifestPath\": \"D:\\\\Library\\\\Sample Game\\\\.egstore\\\\Pending\\\\0F0E0D0C0B0A09080706050403020100.manifest\",",
        "\t\"ManifestHash\": \"\",",
        "\t\"SDMetaHash\": \"\",",
        "\t\"SDMetaLocation\": \"\",",
        "\t\"bIsApplication\": true,",
        "\t\"bIsExecutable\": true,",
        "\t\"bIsManaged\": false,",
        "\t\"bIsFab\": false,",
        "\t\"bNeedsValidation\": false,",
        "\t\"bSDMetaMigrated\": false,",
        "\t\"bRequiresAuth\": true,",
        "\t\"bAllowMultipleInstances\": false,",
        "\t\"bCanRunOffline\": true,",
        "\t\"bAllowUriCmdArgs\": false,",
        "\t\"bLaunchElevated\": false,",
        "\t\"BaseURLs\": [],",
        "\t\"BuildLabel\": \"\",",
        "\t\"AppCategories\": [",
        "\t\t\"public\",",
        "\t\t\"games\",",
        "\t\t\"applications\"",
        "\t],",
        "\t\"ChunkDbs\": [],",
        "\t\"CompatibleApps\": [],",
        "\t\"DisplayName\": \"Sample Game\",",
        "\t\"InstallationGuid\": \"0F0E0D0C0B0A09080706050403020100\",",
        "\t\"InstallLocation\": \"D:\\\\Library\\\\Sample Game\",",
        "\t\"InstallSessionId\": \"00000000000000000000000000000000\",",
        "\t\"InstallTags\": [],",
        "\t\"InstallComponents\": [],",
        "\t\"HostInstallationGuid\": \"\",",
        "\t\"PrereqSHA1Hash\": \"\",",
        "\t\"LastPrereqSucceededSHA1Hash\": \"\",",
        "\t\"StagingLocation\": \"D:\\\\Library\\\\Sample Game\\\\.egstore/bps\",",
        "\t\"TechnicalType\": \"public,games,applications\",",
        "\t\"VaultThumbnailUrl\": \"\",",
        "\t\"VaultTitleText\": \"\",",
        "\t\"InstallSize\": 12345678901,",
        "\t\"MainWindowProcessName\": \"\",",
        "\t\"ProcessNames\": [],",
        "\t\"BackgroundProcessNames\": [],",
        "\t\"IgnoredProcessNames\": [],",
        "\t\"DlcProcessNames\": [],",
        "\t\"MandatoryAppFolderName\": \"Sample Game\",",
        "\t\"OwnershipToken\": \"false\",",
        "\t\"SidecarConfigRevision\": 0,",
        "\t\"SidecarDeploymentId\": \"\",",
        "\t\"PreloadState\": 0,",
        "\t\"CatalogNamespace\": \"ns-sample\",",
        "\t\"CatalogItemId\": \"item-sample\",",
        "\t\"AppName\": \"AppSample\",",
        "\t\"AppVersionString\": \"1.0.42-Windows\",",
        "\t\"MainGameCatalogNamespace\": \"\",",
        "\t\"MainGameCatalogItemId\": \"\",",
        "\t\"MainGameAppName\": \"\",",
        "\t\"AllowedUriEnvVars\": []",
        "}",
    ];

    [Fact]
    public void Serialize_MatchesTheReferenceByteForByte()
    {
        var expected = Encoding.ASCII.GetBytes(string.Join("\r\n", ReferenceLines));

        var actual = ItemSerializer.Serialize(Sample());

        Assert.Equal(Encoding.ASCII.GetString(expected), Encoding.ASCII.GetString(actual));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Serialize_HasNoBom_NoBareLf_AndNoFinalLineBreak()
    {
        var bytes = ItemSerializer.Serialize(Sample());

        Assert.Equal((byte)'{', bytes[0]);
        Assert.Equal((byte)'}', bytes[^1]);
        Assert.Equal(ReferenceLines.Length - 1, bytes.Count(b => b == (byte)'\n'));
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\n')
            {
                Assert.Equal((byte)'\r', bytes[i - 1]);
            }
        }
    }

    [Fact]
    public void Serialize_EscapesNonAsciiAndControlCharacters_FileIsAscii()
    {
        var data = Sample() with { DisplayName = "Игра \"Ü\" 😀\t\u0001", InstallLocation = @"D:\Ігри\Gra" };

        var bytes = ItemSerializer.Serialize(data);

        Assert.All(bytes, b => Assert.InRange(b, (byte)0x09, (byte)0x7E));
        var text = Encoding.ASCII.GetString(bytes);
        Assert.Contains("\"DisplayName\": \"\\u0418\\u0433\\u0440\\u0430 \\\"\\u00dc\\\" \\ud83d\\ude00\\t\\u0001\",", text, StringComparison.Ordinal);
        Assert.Contains("\"MandatoryAppFolderName\": \"Gra\",", text, StringComparison.Ordinal);
        var parsed = ItemSerializer.Parse(bytes);
        Assert.Equal(@"D:\Ігри\Gra", parsed.InstallLocation);
    }

    [Fact]
    public void Serialize_TrailingSeparatorOfTheFolder_StillNamesTheFolder()
    {
        var text = Encoding.ASCII.GetString(ItemSerializer.Serialize(Sample() with { InstallLocation = @"D:\Library\Sample Game\" }));

        Assert.Contains("\"MandatoryAppFolderName\": \"Sample Game\",", text, StringComparison.Ordinal);
    }

    [Fact]
    public void LoneSurrogate_CannotBeWritten()
    {
        var data = Sample() with { DisplayName = "bad \ud800 text" };

        Assert.Null(ItemSerializer.TrySerialize(data));
        Assert.Throws<ArgumentException>(() => ItemSerializer.Serialize(data));
        Assert.Null(ItemSerializer.TrySerialize(Sample() with { AppName = "\udc00" }));
    }

    [Fact]
    public void Parse_ReadsTheWrittenFields()
    {
        var parsed = ItemSerializer.Parse(ItemSerializer.Serialize(Sample()));

        Assert.Equal(new ItemSummary(Id, @"D:\Library\Sample Game", "ns-sample", "item-sample", "AppSample"), parsed);
    }

    [Fact]
    public void Parse_IsTolerantToLfBomOrderAndCase()
    {
        const string json = "{\n  \"appname\": \"A\",\n  \"CatalogItemId\": \"I\",\n  \"catalognamespace\": \"N\",\n  \"InstallLocation\": \"D:\\\\G\",\n  \"InstallationGuid\": \"X\",\n  \"Extra\": [1]\n}\n";
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(json)).ToArray();

        Assert.Equal(new ItemSummary("X", @"D:\G", "N", "I", "A"), ItemSerializer.Parse(bytes));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"InstallationGuid\":\"X\",\"InstallLocation\":\"D:\\\\G\",\"CatalogNamespace\":\"N\",\"CatalogItemId\":\"I\"}")]
    [InlineData("{\"InstallationGuid\":\"X\",\"InstallLocation\":5,\"CatalogNamespace\":\"N\",\"CatalogItemId\":\"I\",\"AppName\":\"A\"}")]
    public void Parse_InvalidContent_Throws(string json)
    {
        Assert.Throws<EoshFormatException>(() => ItemSerializer.Parse(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void FromDraft_UsesTheCatalogTitle_ElseTheFolderName()
    {
        var draft = new Scanning.RegistrationDraft
        {
            InstallationId = Id,
            Dir = @"D:\Library\Folder Name",
            MetaDir = @"D:\Library\Folder Name\.egstore",
            ManifestPath = @"D:\Library\Folder Name\.egstore\" + Id + ".manifest",
            PendingManifestPath = @"D:\Library\Folder Name\.egstore\Pending\" + Id + ".manifest",
            LaunchCommand = string.Empty,
            LaunchExe = "Game.exe",
            Version = "1.0",
            BuildSize = 123456,
            SandboxId = "ns",
            ItemId = "item",
            ArtifactId = "app",
            MancpnPath = @"D:\Library\Folder Name\.egstore\" + Id + ".mancpn",
            MancpnState = Scanning.MancpnState.Missing,
        };

        var withTitle = ItemData.FromDraft(draft, "Catalog Title");
        var withoutTitle = ItemData.FromDraft(draft, null);

        Assert.Equal("Catalog Title", withTitle.DisplayName);
        Assert.Equal("Folder Name", withoutTitle.DisplayName);
        Assert.Equal(123456, withTitle.InstallSize);
        Assert.Equal(ItemSerializer.NeutralRevision, withTitle.EoshRevision);
        Assert.Equal(draft.MetaDir, withTitle.ManifestLocation);
        Assert.Equal("app", withTitle.AppName);
    }
}
