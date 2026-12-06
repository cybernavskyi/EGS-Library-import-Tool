using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Recognition of add-on (DLC) manifests in a game's <c>.egstore</c>; information only.</summary>
public sealed class AddOnScanTests
{
    internal const string DlcItem = "item-dlc-one";
    internal const string DlcApp = "app-dlc-one";
    internal const string DlcTitle = "Test Add-on One";
    private const string OtherId = "0123456789ABCDEF0123456789ABCDEF";

    internal static TestCatalogItem AddOnCatalogItem((string Namespace, string Id)? mainGame, string ns = ScanFixture.Ns) =>
        new(DlcApp, DlcTitle, ns, DlcItem) { MainGame = mainGame };

    /// <summary>Manifest of an add-on: no launch executable, its own catalog item.</summary>
    internal static ManifestBuilder AddOnManifest(string ns = ScanFixture.Ns, string item = DlcItem, string fileName = "DLC/one.pak")
    {
        var builder = new ManifestBuilder { AppName = "MetaDlc", BuildVersion = "1.2.3", LaunchExe = string.Empty };
        builder.AddFile(fileName, 70, 30);
        builder.WithCatalogIds(ns, item, DlcApp);
        return builder;
    }

    private static string CreateGameWithAddOn(ScanFixture fx, string guid = ScanFixture.Guid2, ManifestBuilder? addOn = null)
    {
        var dir = fx.CreateGame("Game", ScanFixture.GameManifest());
        ScanFixture.WriteManifest(dir, guid, (addOn ?? AddOnManifest()).Build());
        return dir;
    }

    [Fact]
    public async Task AddOn_IsRecognized_AndChangesNothingElse()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        CreateGameWithAddOn(fx);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Equal("Ready to import.", game.Reason);
        Assert.NotNull(game.Draft);
        Assert.Empty(game.Warnings);
        Assert.Equal(ScanFixture.Guid1, game.SelectedManifest!.InstallationGuid);
        Assert.Equal(ScanFixture.Guid2, Assert.Single(game.OtherManifests).InstallationGuid);
        var addOn = Assert.Single(game.AddOns);
        Assert.Equal(ScanFixture.Ns, addOn.CatalogNamespace);
        Assert.Equal(DlcItem, addOn.CatalogItemId);
        Assert.Equal(DlcTitle, addOn.Title);
        Assert.Equal(new[] { ScanFixture.Guid2 }, addOn.InstallationGuids);
        Assert.Equal(100, addOn.BuildSize);
        Assert.False(addOn.IsRegistered);
        Assert.Empty(addOn.RegisteredInstallationIds);
    }

    [Fact]
    public async Task ManifestWithoutExe_NoMainGameItem_IsNotAnAddOn()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem(null));
        CreateGameWithAddOn(fx);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Single(game.OtherManifests);
        Assert.Empty(game.AddOns);
    }

    [Theory]
    [InlineData(ScanFixture.Ns, "item-another-game")]
    [InlineData("ns-another", ScanFixture.Item)]
    public async Task MainGameItem_OfAnotherGame_IsNotAnAddOn(string mainNamespace, string mainItem)
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((mainNamespace, mainItem)));
        CreateGameWithAddOn(fx);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Single(game.OtherManifests);
        Assert.Empty(game.AddOns);
    }

    [Fact]
    public async Task AddOn_InAnotherNamespace_IsNotAnAddOn()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item), ns: "ns-another"));
        CreateGameWithAddOn(fx, addOn: AddOnManifest(ns: "ns-another"));

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Single(game.OtherManifests);
        Assert.Empty(game.AddOns);
    }

    [Fact]
    public async Task ManifestWithoutCatalogIds_OrUnknownItem_IsNotAnAddOn()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        var noIds = AddOnManifest();
        noIds.CustomFields = null;
        var dir = CreateGameWithAddOn(fx, addOn: noIds);
        ScanFixture.WriteManifest(dir, ScanFixture.Guid3, AddOnManifest(item: "item-not-in-catalog").Build());

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(2, game.OtherManifests.Count);
        Assert.Empty(game.AddOns);
    }

    [Fact]
    public async Task CatalogUnavailable_NoAddOns()
    {
        using var fx = new ScanFixture();
        CreateGameWithAddOn(fx);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Single(game.OtherManifests);
        Assert.Empty(game.AddOns);
    }

    [Fact]
    public async Task UnidentifiedGame_NoAddOns()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        var dir = fx.CreateGame("Game", ScanFixture.GameManifest(withCatalogIds: false));
        ScanFixture.WriteManifest(dir, ScanFixture.Guid2, AddOnManifest().Build());

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Unidentified, game.Status);
        Assert.Empty(game.AddOns);
    }

    [Fact]
    public async Task TwoManifestsOfOneAddOn_GiveOneEntry_WithTheNewestBuildSize()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        var dir = CreateGameWithAddOn(fx);
        var older = Path.Combine(dir, ".egstore", ScanFixture.Guid2 + ".manifest");
        var newer = ScanFixture.WriteManifest(dir, ScanFixture.Guid3, AddOnManifest(fileName: "DLC/one-v2.pak").AddFile("DLC/extra.pak", 5).Build());
        File.SetLastWriteTimeUtc(older, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newer, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(2, game.OtherManifests.Count);
        var addOn = Assert.Single(game.AddOns);
        Assert.Equal(new[] { ScanFixture.Guid2, ScanFixture.Guid3 }, addOn.InstallationGuids);
        Assert.Equal(105, addOn.BuildSize);
    }

    [Fact]
    public async Task AddOnRegisteredUnderAnotherInstallationId_IsRegistered()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        var dir = CreateGameWithAddOn(fx);
        fx.AddEgi(OtherId, dir.ToUpperInvariant() + @"\", item: DlcItem, app: DlcApp);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.NotNull(game.Draft);
        var addOn = Assert.Single(game.AddOns);
        Assert.True(addOn.IsRegistered);
        Assert.Equal(new[] { OtherId }, addOn.RegisteredInstallationIds);
        Assert.Equal(new[] { ScanFixture.Guid2 }, addOn.InstallationGuids);

        // The launcher's entry of the add-on in this folder is expected: no "belongs to app" warning.
        Assert.Empty(game.Warnings);
    }

    [Fact]
    public async Task ForeignEntryInTheGameFolder_StillWarns_NextToARegisteredAddOn()
    {
        const string foreignId = "FEDCBA9876543210FEDCBA9876543210";
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        var dir = CreateGameWithAddOn(fx);
        fx.AddEgi(OtherId, dir, item: DlcItem, app: DlcApp);
        fx.AddEgi(foreignId, dir, ns: "ns-foreign", item: "item-foreign", app: "app-foreign");

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.True(Assert.Single(game.AddOns).IsRegistered);
        Assert.Equal(
            $"Registry entry {foreignId}.egi points at this folder but belongs to app 'app-foreign'.",
            Assert.Single(game.Warnings));
    }

    [Fact]
    public async Task AddOnEntry_WhenTheCatalogIsUnavailable_StillWarns()
    {
        using var fx = new ScanFixture();
        var dir = CreateGameWithAddOn(fx);
        fx.AddEgi(OtherId, dir, item: DlcItem, app: DlcApp);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Empty(game.AddOns);
        Assert.Equal(
            $"Registry entry {OtherId}.egi points at this folder but belongs to app '{DlcApp}'.",
            Assert.Single(game.Warnings));
    }

    [Fact]
    public async Task RegistryEntryOfTheAddOn_AtAnotherFolder_DoesNotCount()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem, AddOnCatalogItem((ScanFixture.Ns, ScanFixture.Item)));
        CreateGameWithAddOn(fx);
        var elsewhere = Path.Combine(fx.Root, "elsewhere", "Game");
        Directory.CreateDirectory(elsewhere);
        fx.AddEgi(OtherId, elsewhere, item: DlcItem, app: DlcApp);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        var addOn = Assert.Single(game.AddOns);
        Assert.False(addOn.IsRegistered);
        Assert.Empty(addOn.RegisteredInstallationIds);
        Assert.Empty(game.Warnings);
    }
}
