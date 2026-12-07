using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

public sealed class ImportPlannerTests
{
    [Fact]
    public async Task OneGame_GetsCurrentPlusOne_AndFullEntry()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var scan = await fx.ScanAsync(dir);

        var plan = ImportPlanner.Plan(scan.Games, scan.Registry!);

        Assert.Empty(plan.Rejected);
        Assert.Equal(new EoshRevision(ScanFixture.RevisionTimestamp, 9), plan.BaseRevision);
        Assert.Equal(10, plan.FinalRevision.Number);
        var game = Assert.Single(plan.Games);
        Assert.Equal(dir, game.Directory);
        Assert.Equal(ScanFixture.Title, game.Title);
        Assert.Equal(new EoshRevision(ScanFixture.RevisionTimestamp, 10), game.Revision);
        Assert.Equal(Path.Combine(fx.RegistryDir, ScanFixture.Guid1 + ".egi"), game.EgiPath);
        var record = EgiSerializer.Parse(game.EgiBytes);
        Assert.Equal(ScanFixture.Guid1, record.InstallationId);
        Assert.Equal("08DEF5F63FDBF9A0000000000000000A", record.Revision);
        Assert.Equal(EgiStates.Installed, record.State);
        Assert.Equal(dir, record.Dir);
        Assert.True(game.WritesMancpn);
        Assert.Equal(new MancpnData(ScanFixture.Ns, ScanFixture.Item, ScanFixture.App), MancpnSerializer.Parse(game.MancpnBytes!));
        Assert.Empty(game.Replaces);
        var manifest = new FileInfo(game.ManifestPath);
        Assert.Equal(manifest.Length, game.ManifestLength);
        Assert.Equal(manifest.LastWriteTimeUtc, game.ManifestLastWriteTimeUtc);
    }

    [Fact]
    public async Task TwoGames_AreNumberedConsecutivelyInSelectionOrder()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        var scan = await fx.ScanAsync(second, first);

        var plan = ImportPlanner.Plan(scan.Games, scan.Registry!);

        Assert.Equal(2, plan.Games.Count);
        Assert.Equal(second, plan.Games[0].Directory);
        Assert.Equal(10, plan.Games[0].Revision.Number);
        Assert.Equal(first, plan.Games[1].Directory);
        Assert.Equal(11, plan.Games[1].Revision.Number);
        Assert.Equal(11, plan.FinalRevision.Number);
        Assert.Equal("08DEF5F63FDBF9A0000000000000000B", EgiSerializer.Parse(plan.Games[1].EgiBytes).Revision);
    }

    [Fact]
    public async Task Replacement_ListsOldEntry_UnderTheSameNumber()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var oldDir = Path.Combine(fx.Scan.Root, "old-install");
        Directory.CreateDirectory(oldDir);
        var oldEgi = fx.Scan.AddEgi("0123456789ABCDEF0123456789ABCD01", oldDir, EgiStates.Incomplete);
        var scan = await fx.ScanAsync(dir);
        Assert.Equal(GameStatus.ConflictReplaceable, Assert.Single(scan.Games).Status);

        var plan = ImportPlanner.Plan(scan.Games, scan.Registry!);

        var game = Assert.Single(plan.Games);
        Assert.Equal(10, game.Revision.Number);
        var replaced = Assert.Single(game.Replaces);
        Assert.Equal(oldEgi, replaced.EgiFilePath);
        Assert.Equal("0123456789ABCDEF0123456789ABCD01", replaced.InstallationId);
        Assert.Equal(oldDir, replaced.Dir);
        Assert.Equal(EgiStates.Incomplete, replaced.State);
        Assert.True(replaced.DirExists);
    }

    [Fact]
    public async Task OtherStatuses_AreRejectedWithReason_ReadyGamesStay()
    {
        using var fx = new ImportFixture();
        var ready = fx.CreateFirstGame();
        var incomplete = fx.Scan.CreateGame("Incomplete", ScanFixture.GameManifest(withCatalogIds: false).WithCatalogIds("ns-two", "item-two", "app-two"), ScanFixture.Guid2, writeFiles: false);
        var unidentified = fx.Scan.CreateGame("Unknown", ScanFixture.GameManifest(withCatalogIds: false), ScanFixture.Guid3);
        var scan = await fx.ScanAsync(ready, incomplete, unidentified);

        var plan = ImportPlanner.Plan(scan.Games, scan.Registry!);

        Assert.Equal(ready, Assert.Single(plan.Games).Directory);
        Assert.Equal(10, plan.Games[0].Revision.Number);
        Assert.Equal(2, plan.Rejected.Count);
        Assert.Contains(plan.Rejected, r => r.Directory == incomplete && r.Status == GameStatus.IncompleteFiles && r.Kind == ImportRejectionKind.StatusNotImportable);
        Assert.Contains(plan.Rejected, r => r.Directory == unidentified && r.Status == GameStatus.Unidentified && r.Kind == ImportRejectionKind.StatusNotImportable);
        Assert.All(plan.Rejected, r => Assert.False(string.IsNullOrWhiteSpace(r.Reason)));
    }

    [Fact]
    public async Task AlreadyRegistered_IsRejected()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        fx.Scan.AddEgi(ScanFixture.Guid1, dir);
        var scan = await fx.ScanAsync(dir);

        var plan = ImportPlanner.Plan(scan.Games, scan.Registry!);

        Assert.Empty(plan.Games);
        Assert.Equal(GameStatus.AlreadyRegistered, Assert.Single(plan.Rejected).Status);
        Assert.Equal(9, plan.FinalRevision.Number);
    }

    [Fact]
    public async Task TwoFoldersOfTheSameGame_IsPlanningError()
    {
        using var fx = new ImportFixture();
        var a = fx.CreateFirstGame("CopyA");
        var b = fx.Scan.CreateGame("CopyB", ScanFixture.GameManifest(), ScanFixture.Guid3);
        var scan = await fx.ScanAsync(a, b);
        Assert.All(scan.Games, g => Assert.Equal(GameStatus.Ready, g.Status));

        var ex = Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scan.Games, scan.Registry!));

        Assert.Equal(ImportPlanningErrorKind.DuplicateGame, ex.Kind);
    }

    [Fact]
    public async Task SameScannedGameTwice_IsPlanningError()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        var scan = await fx.ScanAsync(dir);
        var game = Assert.Single(scan.Games);

        var ex = Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan([game, game], scan.Registry!));

        Assert.Equal(ImportPlanningErrorKind.DuplicateGame, ex.Kind);
    }

    [Fact]
    public async Task MissingRevision_IsPlanningError()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        File.WriteAllText(fx.Paths.EoshRevisionFilePath, "{broken");
        var scan = await fx.ScanAsync(dir);

        var ex = Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scan.Games, scan.Registry!));

        Assert.Equal(ImportPlanningErrorKind.RevisionUnavailable, ex.Kind);
    }

    [Fact]
    public async Task ExistingValidMancpn_IsNotRewritten()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        ScanFixture.WriteMancpn(dir, ScanFixture.Guid1, ScanFixture.Ns, ScanFixture.Item, ScanFixture.App);
        var scan = await fx.ScanAsync(dir);

        var plan = ImportPlanner.Plan(scan.Games, scan.Registry!);

        Assert.False(Assert.Single(plan.Games).WritesMancpn);
    }

    [Fact]
    public async Task UnreadableMancpn_IsPlannedForReplacement()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        File.WriteAllText(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn"), "{broken");
        var scan = await fx.ScanAsync(dir);
        Assert.Equal(GameStatus.Ready, Assert.Single(scan.Games).Status);

        var plan = ImportPlanner.Plan(scan.Games, scan.Registry!);

        var game = Assert.Single(plan.Games);
        Assert.True(game.RecyclesUnreadableMancpn);
        Assert.True(game.WritesMancpn);
        Assert.Empty(plan.Rejected);
    }

    [Fact]
    public async Task ReplacedEntryWithNonStandardName_IsBlockedByTheScan()
    {
        using var fx = new ImportFixture();
        var dir = fx.CreateFirstGame();
        fx.Scan.AddEgi("OLD-ENTRY", Path.Combine(fx.Scan.Root, "gone"), EgiStates.Incomplete);

        var game = Assert.Single((await fx.ScanAsync(dir)).Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Contains("non-standard file name", game.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ScannedGameWithForgedIdentifiers_IsRejectedByThePlanner()
    {
        using var fx = new ImportFixture();
        var snapshot = EoshRegistryReader.Read(fx.RegistryDir, TestContext.Current.CancellationToken);
        var draft = new RegistrationDraft
        {
            InstallationId = ScanFixture.Guid1,
            Dir = Path.Combine(fx.Scan.GamesDir, "X"),
            MetaDir = Path.Combine(fx.Scan.GamesDir, "X", ".egstore"),
            ManifestPath = Path.Combine(fx.Scan.GamesDir, "X", ".egstore", ScanFixture.Guid1 + ".manifest"),
            PendingManifestPath = string.Empty,
            SandboxId = "ns",
            ItemId = "item",
            ArtifactId = "\u0418\u0433\u0440\u0430",
            Version = "1",
            LaunchCommand = string.Empty,
            LaunchExe = "a.exe",
            BuildSize = 1,
            MancpnPath = Path.Combine(fx.Scan.GamesDir, "X", ".egstore", ScanFixture.Guid1 + ".mancpn"),
            MancpnState = MancpnState.Missing,
        };
        var game = new ScannedGame
        {
            Directory = draft.Dir,
            Status = GameStatus.Ready,
            Reason = "forged",
            OtherManifests = [],
            SelectedManifest = new ManifestSummary { InstallationGuid = ScanFixture.Guid1, FilePath = draft.ManifestPath, LastWriteTimeUtc = DateTime.UtcNow },
            Draft = draft,
        };
        var badId = game with { Draft = draft with { ArtifactId = "ok", InstallationId = "../../x" } };

        var plan = ImportPlanner.Plan([game], snapshot);
        var plan2 = ImportPlanner.Plan([badId], snapshot);

        Assert.Equal(ImportRejectionKind.InvalidIdentifier, Assert.Single(plan.Rejected).Kind);
        Assert.Equal(ImportRejectionKind.InvalidIdentifier, Assert.Single(plan2.Rejected).Kind);
        Assert.Empty(plan.Games);
        Assert.Empty(plan2.Games);
    }

    [Fact]
    public async Task RevisionAtOrNearMaxValue_WithoutHeadroom_IsPlanningError()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();

        File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, new EoshRevision(ScanFixture.RevisionTimestamp, long.MaxValue).ToRevisionFileBytes());
        var scanAtMax = await fx.ScanAsync(first);
        var exAtMax = Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scanAtMax.Games, scanAtMax.Registry!));
        Assert.Equal(ImportPlanningErrorKind.RevisionUnavailable, exAtMax.Kind);

        File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, new EoshRevision(ScanFixture.RevisionTimestamp, long.MaxValue - 1).ToRevisionFileBytes());
        var scanTwo = await fx.ScanAsync(first, second);
        var exTwo = Assert.Throws<ImportPlanningException>(() => ImportPlanner.Plan(scanTwo.Games, scanTwo.Registry!));
        Assert.Equal(ImportPlanningErrorKind.RevisionUnavailable, exTwo.Kind);

        var scanOne = await fx.ScanAsync(first);
        var onePlan = ImportPlanner.Plan(scanOne.Games, scanOne.Registry!);
        Assert.Equal(long.MaxValue, onePlan.FinalRevision.Number);

        var exRenumber = Assert.Throws<ImportPlanningException>(
            () => ImportPlanner.Renumber(onePlan.Games, new EoshRevision(ScanFixture.RevisionTimestamp, long.MaxValue)));
        Assert.Equal(ImportPlanningErrorKind.RevisionUnavailable, exRenumber.Kind);
    }
}
