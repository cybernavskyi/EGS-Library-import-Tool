using System.Text;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

public sealed class CatalogReaderTests
{
    private const string CatalogJson = """
        [
          {
            "title": "SampleGame",
            "id": "518490da62794d0a8f3695cbe2fcf0a6",
            "namespace": "3b391953ce4b42bb9a28a2fee249154b",
            "unknownField": { "x": [1, 2, 3] },
            "keyImages": [],
            "categories": [ { "path": "games" }, { "path": "applications" } ],
            "releaseInfo": [ { "id": "r1", "appId": "e8bbb84be35640cda646233152ff3428", "platform": ["Windows"] } ]
          },
          {
            "title": "No release info",
            "id": "id2",
            "namespace": "ns2"
          },
          {
            "title": 12345,
            "id": "id3",
            "namespace": "ns3",
            "releaseInfo": [ { "appId": "SecondApp" }, { "appId": null }, "garbage" ],
            "categories": "not-an-array"
          },
          "not an object"
        ]
        """;

    private static string ToBase64(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Parse_FindsItemByAppId()
    {
        var catalog = CatalogReader.Parse(ToBase64(CatalogJson), "test");

        Assert.True(catalog.IsAvailable);
        Assert.Equal(3, catalog.Items.Count);
        var item = catalog.FindByAppId("e8bbb84be35640cda646233152ff3428");
        Assert.NotNull(item);
        Assert.Equal("SampleGame", item.Title);
        Assert.Equal("3b391953ce4b42bb9a28a2fee249154b", item.Namespace);
        Assert.Equal("518490da62794d0a8f3695cbe2fcf0a6", item.Id);
        Assert.Equal(new[] { "games", "applications" }, item.CategoryPaths);
        Assert.Same(item, catalog.FindByAppId("E8BBB84BE35640CDA646233152FF3428"));
    }

    [Fact]
    public void Parse_ToleratesOddFieldTypes()
    {
        var catalog = CatalogReader.Parse(ToBase64(CatalogJson), "test");

        var item = catalog.FindByAppId("SecondApp");
        Assert.NotNull(item);
        Assert.Equal(string.Empty, item.Title);
        Assert.Empty(item.CategoryPaths);
        Assert.Null(catalog.FindByAppId("unknown"));
        Assert.Null(catalog.FindByAppId(""));
        Assert.Null(catalog.FindByAppId(null));
    }

    private const string AddOnCatalogJson = """
        [
          {
            "title": "Base Game",
            "id": "item-base",
            "namespace": "ns-base",
            "releaseInfo": [ { "appId": "app-base" } ],
            "mainGameItem": { "id": "", "namespace": "" }
          },
          {
            "title": "Add-on One",
            "id": "item-dlc",
            "namespace": "ns-base",
            "releaseInfo": [ { "appId": "app-dlc" } ],
            "mainGameItem": { "id": "item-base", "namespace": "ns-base" }
          },
          {
            "title": "Only the id",
            "id": "item-id-only",
            "namespace": "ns-base",
            "mainGameItem": { "id": "item-base" }
          },
          { "title": "No field", "id": "item-none", "namespace": "ns-base" },
          { "title": "String", "id": "item-string", "namespace": "ns-base", "mainGameItem": "item-base" },
          { "title": "Number", "id": "item-number", "namespace": "ns-base", "mainGameItem": 42 },
          { "title": "Array", "id": "item-array", "namespace": "ns-base", "mainGameItem": [ { "id": "item-base" } ] },
          { "title": "Null", "id": "item-null", "namespace": "ns-base", "mainGameItem": null },
          {
            "title": "Odd members",
            "id": "item-odd",
            "namespace": "ns-base",
            "mainGameItem": { "id": 7, "namespace": { "x": 1 } }
          },
          { "title": "Duplicate", "id": "ITEM-DLC", "namespace": "NS-BASE" }
        ]
        """;

    [Fact]
    public void Parse_ReadsMainGameItem()
    {
        var catalog = CatalogReader.Parse(ToBase64(AddOnCatalogJson), "test");

        Assert.True(catalog.IsAvailable);
        var addOn = catalog.FindByItem("ns-base", "item-dlc");
        Assert.NotNull(addOn);
        Assert.Equal("Add-on One", addOn.Title);
        Assert.Equal("item-base", addOn.MainGameItemId);
        Assert.Equal("ns-base", addOn.MainGameNamespace);

        var idOnly = catalog.FindByItem("ns-base", "item-id-only");
        Assert.NotNull(idOnly);
        Assert.Equal("item-base", idOnly.MainGameItemId);
        Assert.Null(idOnly.MainGameNamespace);

        // The launcher writes empty strings for items that are not add-ons.
        var main = catalog.FindByItem("ns-base", "item-base");
        Assert.NotNull(main);
        Assert.Null(main.MainGameItemId);
        Assert.Null(main.MainGameNamespace);
    }

    [Theory]
    [InlineData("item-none")]
    [InlineData("item-string")]
    [InlineData("item-number")]
    [InlineData("item-array")]
    [InlineData("item-null")]
    [InlineData("item-odd")]
    public void Parse_MissingOrOddMainGameItem_IsNull(string itemId)
    {
        var catalog = CatalogReader.Parse(ToBase64(AddOnCatalogJson), "test");

        var item = catalog.FindByItem("ns-base", itemId);
        Assert.NotNull(item);
        Assert.Null(item.MainGameItemId);
        Assert.Null(item.MainGameNamespace);
    }

    [Fact]
    public void FindByItem_IgnoresCase_FirstOccurrenceWins_AndNeverThrows()
    {
        var catalog = CatalogReader.Parse(ToBase64(AddOnCatalogJson), "test");

        Assert.Equal("Add-on One", catalog.FindByItem("NS-BASE", "Item-Dlc")?.Title);
        Assert.Null(catalog.FindByItem("ns-other", "item-dlc"));
        Assert.Null(catalog.FindByItem("ns-base", "unknown"));
        Assert.Null(catalog.FindByItem(null, "item-dlc"));
        Assert.Null(catalog.FindByItem("ns-base", null));
        Assert.Null(catalog.FindByItem("", ""));
        Assert.Null(CatalogReader.Parse("not base64 !!!", "test").FindByItem("ns-base", "item-dlc"));
    }

    [Fact]
    public void Load_MissingFile_IsUnavailableNotException()
    {
        using var temp = new TempDirectory();

        var catalog = CatalogReader.Load(temp.Combine("catcache.bin"));

        Assert.False(catalog.IsAvailable);
        Assert.Equal(CatalogState.NotFound, catalog.State);
        Assert.NotNull(catalog.Error);
        Assert.Null(catalog.FindByAppId("anything"));
    }

    [Fact]
    public async Task Load_FromDisk_Works()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("catcache.bin");
        await File.WriteAllTextAsync(path, ToBase64(CatalogJson), TestContext.Current.CancellationToken);

        Assert.True(CatalogReader.Load(path).IsAvailable);
        Assert.True((await CatalogReader.LoadAsync(path, TestContext.Current.CancellationToken)).IsAvailable);
    }

    [Fact]
    public void Load_WithUtf8BomAndWhitespace_DecodesInPlace()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("catcache.bin");
        var base64 = ToBase64(CatalogJson);
        var withWhitespace = "  \r\n" + base64[..16] + "\r\n" + base64[16..] + "\t \n";
        var utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(withWhitespace);
        File.WriteAllBytes(path, utf8WithBom);

        var catalog = CatalogReader.Load(path);

        Assert.True(catalog.IsAvailable);
        Assert.Equal("SampleGame", catalog.FindByAppId("e8bbb84be35640cda646233152ff3428")?.Title);
    }

    [Theory]
    [InlineData("this is *not* base64 !!!")]
    [InlineData("AAAA====AAAA")]
    [InlineData("ABC")]
    public void Parse_GarbageInsteadOfBase64_IsUnreadable(string text)
    {
        var catalog = CatalogReader.Parse(text, "test");

        Assert.Equal(CatalogState.Unreadable, catalog.State);
        Assert.False(catalog.IsAvailable);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"title\":\"object, not array\"}")]
    [InlineData("[{\"title\":")]
    public void Parse_Base64OfNonCatalog_IsUnreadable(string content)
    {
        var catalog = CatalogReader.Parse(ToBase64(content), "test");

        Assert.Equal(CatalogState.Unreadable, catalog.State);
    }

    [Fact]
    public void Parse_ItemCountAboveLimit_IsUnreadable()
    {
        var json = new StringBuilder((CatalogReader.MaxItemCount + 1) * 3 + 2);
        json.Append('[');
        for (var i = 0; i <= CatalogReader.MaxItemCount; i++)
        {
            if (i > 0)
            {
                json.Append(',');
            }

            json.Append("{}");
        }

        json.Append(']');

        var catalog = CatalogReader.Parse(ToBase64(json.ToString()), "test");

        Assert.False(catalog.IsAvailable);
        Assert.Equal(CatalogState.Unreadable, catalog.State);
        Assert.Contains("more than", catalog.Error, StringComparison.Ordinal);
    }
}
