using System.Text;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

public sealed class LibraryScannerTests
{
    private const string OldId = "0123456789ABCDEF0123456789ABCDEF";

    [Fact]
    public async Task Ready_GameWithCustomFieldsInCatalog_ProducesDraft()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());

        var result = await fx.ScanAsync();

        Assert.Empty(result.Warnings);
        Assert.Empty(result.RootIssues);
        Assert.Equal(new EoshRevision(ScanFixture.RevisionTimestamp, ScanFixture.RevisionNumber), result.RegistryRevision);
        var game = Assert.Single(result.Games);
        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Equal(dir, game.Directory);
        Assert.Equal(ScanFixture.Title, game.Title);
        Assert.Equal(IdentitySource.ManifestCustomFields, game.IdentitySource);
        Assert.Equal(new GameIdentity(ScanFixture.Ns, ScanFixture.Item, ScanFixture.App), game.Identity);
        AssertFiles(game.Files, 2, 0, 0, 0, 0);
        Assert.Empty(game.Files!.MissingFiles);
        Assert.Empty(game.Files.SizeMismatchFiles);
        Assert.Equal(ScanFixture.Guid1, game.SelectedManifest!.InstallationGuid);
        Assert.Equal(new FileInfo(game.SelectedManifest.FilePath).Length, game.SelectedManifest.FileLength);
        Assert.True(game.SelectedManifest.FileLength > 0);
        Assert.Equal("1.2.3", game.SelectedManifest.BuildVersion);
        Assert.Empty(game.OtherManifests);
        Assert.Null(game.RegisteredEntry);
        Assert.Empty(game.ConflictingEntries);

        var draft = Assert.IsType<RegistrationDraft>(game.Draft);
        var egstore = Path.Combine(dir, ".egstore");
        Assert.Equal(ScanFixture.Guid1, draft.InstallationId);
        Assert.Equal(dir, draft.Dir);
        Assert.Equal(egstore, draft.MetaDir);
        Assert.Equal(Path.Combine(egstore, ScanFixture.Guid1 + ".manifest"), draft.ManifestPath);
        Assert.Equal(Path.Combine(egstore, "Pending", ScanFixture.Guid1 + ".manifest"), draft.PendingManifestPath);
        Assert.Equal("Windows", draft.Platform);
        Assert.Equal(ScanFixture.Ns, draft.SandboxId);
        Assert.Equal(ScanFixture.Item, draft.ItemId);
        Assert.Equal(ScanFixture.App, draft.ArtifactId);
        Assert.Equal("1.2.3", draft.Version);
        Assert.Equal("Game.exe", draft.LaunchExe);
        Assert.Equal("-dx12", draft.LaunchCommand);
        Assert.Equal(350, draft.BuildSize);
        Assert.Equal(MancpnState.Missing, draft.MancpnState);
        Assert.True(draft.NeedsMancpn);
        Assert.Equal(Path.Combine(egstore, ScanFixture.Guid1 + ".mancpn"), draft.MancpnPath);
        Assert.Empty(draft.ReplacesEgiFiles);

        var egi = EgiSerializer.Serialize(draft.ToEgiRecord(result.RegistryRevision!.Value.Next()));
        var parsed = EgiSerializer.Parse(egi);
        Assert.Equal("08DEF5F63FDBF9A0000000000000000A", parsed.Revision);
        Assert.Equal(EgiStates.Installed, parsed.State);
        Assert.Equal(350, parsed.ManifestData.BuildSize);
        Assert.Equal(string.Empty, parsed.ManifestData.PrereqSha1Hash);
        Assert.Equal(EgiManifestData.Empty, parsed.PendingManifestData);
    }

    [Fact]
    public async Task AlreadyRegistered_SameDirWithDifferentCaseSlashesAndTrailingSeparator()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        fx.AddEgi("EXISTING", dir.ToUpperInvariant().Replace('\\', '/') + "/");

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.AlreadyRegistered, game.Status);
        Assert.Equal("EXISTING", game.RegisteredEntry!.InstallationId);
        Assert.Null(game.Draft);
    }

    [Fact]
    public async Task ConflictReplaceable_OtherEntryIncomplete()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        var otherDir = Path.Combine(fx.Root, "other-install");
        Directory.CreateDirectory(otherDir);
        var egiPath = fx.AddEgi(OldId, otherDir, EgiStates.Incomplete);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.ConflictReplaceable, game.Status);
        var conflict = Assert.Single(game.ConflictingEntries);
        Assert.Equal(otherDir, conflict.Dir);
        Assert.True(conflict.DirExists);
        Assert.Equal(EgiStates.Incomplete, conflict.State);
        Assert.Equal(dir, game.Draft!.Dir);
        Assert.Equal(new[] { egiPath }, game.Draft.ReplacesEgiFiles);
    }

    [Fact]
    public async Task ConflictReplaceable_OtherEntryInstalledButFolderMissing()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        fx.CreateGame("MyGame", ScanFixture.GameManifest());
        fx.AddEgi(OldId, Path.Combine(fx.Root, "gone"), EgiStates.Installed);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.ConflictReplaceable, game.Status);
        Assert.False(Assert.Single(game.ConflictingEntries).DirExists);
        Assert.NotNull(game.Draft);
    }

    [Fact]
    public async Task ConflictBlocked_OtherEntryInstalledAndFolderExists()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        fx.CreateGame("MyGame", ScanFixture.GameManifest());
        var otherDir = Path.Combine(fx.Root, "other-install");
        Directory.CreateDirectory(otherDir);
        fx.AddEgi("OLD", otherDir, EgiStates.Installed);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.ConflictBlocked, game.Status);
        Assert.Contains(otherDir, game.Reason, StringComparison.Ordinal);
        Assert.Null(game.Draft);
    }

    [Fact]
    public async Task IncompleteFiles_CountsMissingAndMismatched()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var builder = ScanFixture.GameManifest();
        builder.AddFile("Data/pak1.pak", 1000);
        var dir = fx.CreateGame("MyGame", builder, writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 100);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 249);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.IncompleteFiles, game.Status);
        AssertFiles(game.Files, 3, 1, 1000, 1, 250);
        Assert.Equal(new[] { "Data/pak1.pak" }, game.Files!.MissingFiles);
        Assert.Equal(new[] { new FileSizeMismatch("Data/pak0.pak", 250, 249) }, game.Files.SizeMismatchFiles);
        Assert.Null(game.Draft);
    }

    [Fact]
    public async Task SizeMismatchOnly_ByDefault_IsReadyWithWarningAndFileList()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest(), writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 100);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 300);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.NotNull(game.Draft);
        AssertFiles(game.Files, 2, 0, 0, 1, 250);
        Assert.Equal(new[] { new FileSizeMismatch("Data/pak0.pak", 250, 300) }, game.Files!.SizeMismatchFiles);
        Assert.Contains(game.Warnings, w => w.Contains("1 file(s) have a different size", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SizeMismatchOnly_WhenStrict_IsIncompleteFiles()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest(), writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 100);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 300);

        var game = Assert.Single((await fx.ScanAsync(new ScanOptions { SizeMismatchBlocksImport = true })).Games);

        Assert.Equal(GameStatus.IncompleteFiles, game.Status);
        Assert.Null(game.Draft);
    }

    [Fact]
    public async Task SizeMismatch_WithReplaceableConflict_IsConflictReplaceableWithWarning()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest(), writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 99);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 250);
        fx.AddEgi(OldId, Path.Combine(fx.Root, "gone"), EgiStates.Incomplete);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.ConflictReplaceable, game.Status);
        Assert.NotNull(game.Draft);
        Assert.Contains(game.Warnings, w => w.Contains("different size", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MissingFile_AlwaysBlocks_EvenWhenSizeMismatchIsAllowed()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest(), writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 100);

        var game = Assert.Single((await fx.ScanAsync(new ScanOptions { SizeMismatchBlocksImport = false })).Games);

        Assert.Equal(GameStatus.IncompleteFiles, game.Status);
        Assert.Equal(new[] { "Data/pak0.pak" }, game.Files!.MissingFiles);
    }

    [Fact]
    public async Task AlreadyRegistered_TakesPriorityOverIncompleteFiles_DifferencesAreInformation()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var builder = ScanFixture.GameManifest();
        builder.AddFile("nvngx_dlss.dll", 500);
        builder.AddFile("Data/gone.pak", 10);
        var dir = fx.CreateGame("MyGame", builder, writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 100);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 250);
        ScanFixture.WriteGameFile(dir, "nvngx_dlss.dll", 777);
        fx.AddEgi("SAME", dir);

        var game = Assert.Single((await fx.ScanAsync(new ScanOptions { SizeMismatchBlocksImport = true })).Games);

        Assert.Equal(GameStatus.AlreadyRegistered, game.Status);
        Assert.Null(game.Draft);
        Assert.Equal(new[] { new FileSizeMismatch("nvngx_dlss.dll", 500, 777) }, game.Files!.SizeMismatchFiles);
        Assert.Equal(new[] { "Data/gone.pak" }, game.Files.MissingFiles);
        Assert.Contains(game.Warnings, w => w.StartsWith("Information: files differ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProblemFileLists_AreLimitedTo20_CountsStayComplete()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var builder = ScanFixture.GameManifest();
        for (var i = 0; i < 25; i++)
        {
            builder.AddFile($"Missing/m{i:D2}.bin", 1);
        }

        for (var i = 0; i < 22; i++)
        {
            builder.AddFile($"Sized/s{i:D2}.bin", 10);
        }

        var dir = fx.CreateGame("MyGame", builder, writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 100);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 250);
        for (var i = 0; i < 22; i++)
        {
            ScanFixture.WriteGameFile(dir, $"Sized/s{i:D2}.bin", 11);
        }

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.IncompleteFiles, game.Status);
        Assert.Equal(25, game.Files!.MissingCount);
        Assert.Equal(22, game.Files.SizeMismatchCount);
        Assert.Equal(FileCheckResult.MaxListedFiles, game.Files.MissingFiles.Count);
        Assert.Equal(FileCheckResult.MaxListedFiles, game.Files.SizeMismatchFiles.Count);
        Assert.Equal("Missing/m00.bin", game.Files.MissingFiles[0]);
        Assert.All(game.Files.SizeMismatchFiles, m => Assert.Equal((10L, 11L), (m.ExpectedSize, m.ActualSize)));
    }

    [Fact]
    public async Task ScanResult_ExposesRegistrySnapshotWithFileStamps()
    {
        using var fx = new ScanFixture();
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        var egi = fx.AddEgi("EXISTING", dir);

        var result = await fx.ScanAsync();

        var snapshot = Assert.IsType<EoshRegistrySnapshot>(result.Registry);
        var entry = Assert.Single(snapshot.Entries);
        Assert.Equal(new FileInfo(egi).Length, entry.Length);
        Assert.Equal(new FileInfo(egi).LastWriteTimeUtc, entry.LastWriteTimeUtc);
        Assert.Equal(File.ReadAllBytes(fx.Paths.EoshRevisionFilePath), snapshot.RevisionFileBytes);
    }

    private static void AssertFiles(FileCheckResult? files, int total, int missing, long missingBytes, int mismatch, long mismatchBytes)
    {
        Assert.NotNull(files);
        Assert.Equal(
            (total, missing, missingBytes, mismatch, mismatchBytes),
            (files.TotalFiles, files.MissingCount, files.MissingBytes, files.SizeMismatchCount, files.SizeMismatchBytes));
    }

    [Fact]
    public async Task NotInLibrary_CatalogAvailableWithoutTheGame()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(new TestCatalogItem("other-app", "Other", "ns2", "item2"));
        fx.CreateGame("MyGame", ScanFixture.GameManifest());

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.NotInLibrary, game.Status);
        Assert.Null(game.Title);
        Assert.Null(game.Draft);
    }

    [Fact]
    public async Task CatalogUnavailable_IsWarningNotNotInLibrary()
    {
        using var fx = new ScanFixture();
        fx.CreateGame("MyGame", ScanFixture.GameManifest());

        var result = await fx.ScanAsync();

        var game = Assert.Single(result.Games);
        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Null(game.Title);
        Assert.Equal(Catalog.CatalogState.NotFound, result.CatalogState);
        Assert.Contains(result.Warnings, w => w.Contains("catalog", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CatalogGarbage_IsWarningNotNotInLibrary()
    {
        using var fx = new ScanFixture();
        File.WriteAllText(fx.Paths.CatalogCachePath, "garbage!!");
        fx.CreateGame("MyGame", ScanFixture.GameManifest());

        var result = await fx.ScanAsync();

        Assert.Equal(GameStatus.Ready, Assert.Single(result.Games).Status);
        Assert.Equal(Catalog.CatalogState.Unreadable, result.CatalogState);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task Unidentified_NoMancpnNoFieldsNotInCatalog()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        fx.CreateGame("MyGame", ScanFixture.GameManifest(withCatalogIds: false));

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Unidentified, game.Status);
        Assert.Equal(IdentitySource.None, game.IdentitySource);
        Assert.Null(game.Identity);
        Assert.Contains("MetaName", game.Reason, StringComparison.Ordinal);
        Assert.NotNull(game.Files);
    }

    [Fact]
    public async Task Unidentified_TakesPriorityOverIncompleteFiles()
    {
        using var fx = new ScanFixture();
        fx.CreateGame("MyGame", ScanFixture.GameManifest(withCatalogIds: false), writeFiles: false);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Unidentified, game.Status);
        Assert.Equal(2, game.Files!.MissingCount);
    }

    [Fact]
    public async Task IncompleteFiles_TakesPriorityOverConflicts()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        fx.CreateGame("MyGame", ScanFixture.GameManifest(), writeFiles: false);
        var otherDir = Path.Combine(fx.Root, "other-install");
        Directory.CreateDirectory(otherDir);
        fx.AddEgi("OLD", otherDir);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.IncompleteFiles, game.Status);
        Assert.Single(game.ConflictingEntries);
    }

    [Fact]
    public async Task AlreadyRegistered_TakesPriorityOverConflictsAndCatalog()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(new TestCatalogItem("other-app", "Other", "ns2", "item2"));
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        fx.AddEgi("SAME", dir);
        var otherDir = Path.Combine(fx.Root, "other-install");
        Directory.CreateDirectory(otherDir);
        fx.AddEgi("OTHER", otherDir);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.AlreadyRegistered, game.Status);
        Assert.Single(game.ConflictingEntries);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("encrypted")]
    [InlineData("json")]
    [InlineData("no-launch-exe")]
    public async Task UnsupportedManifest(string kind)
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = Path.Combine(fx.GamesDir, "MyGame");
        byte[] content = kind switch
        {
            "garbage" => Encoding.ASCII.GetBytes("this is not a manifest"),
            "encrypted" => BuildEncrypted(),
            "json" => Encoding.ASCII.GetBytes("{\"ManifestFileVersion\":\"013000000000\"}"),
            _ => BuildWithoutLaunchExe(),
        };
        ScanFixture.WriteManifest(dir, ScanFixture.Guid1, content);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.UnsupportedManifest, game.Status);
        Assert.Null(game.SelectedManifest);
        Assert.Null(game.Draft);
        var other = Assert.Single(game.OtherManifests);
        Assert.Equal(kind == "no-launch-exe", other.IsReadable);
        if (kind == "encrypted")
        {
            Assert.Equal(ManifestErrorKind.EncryptedUnsupported, other.ErrorKind);
        }

        static byte[] BuildEncrypted()
        {
            var builder = ScanFixture.GameManifest();
            builder.StoredAsOverride = 0x02;
            return builder.Build();
        }

        static byte[] BuildWithoutLaunchExe()
        {
            var builder = ScanFixture.GameManifest();
            builder.LaunchExe = string.Empty;
            return builder.Build();
        }
    }

    [Fact]
    public async Task Identity_FromMancpn_WinsOverCustomFields()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(new TestCatalogItem("mancpn-app", "From Mancpn", "mancpn-ns", "mancpn-item"));
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        ScanFixture.WriteMancpn(dir, ScanFixture.Guid1, "mancpn-ns", "mancpn-item", "mancpn-app");

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Equal(IdentitySource.Mancpn, game.IdentitySource);
        Assert.Equal(new GameIdentity("mancpn-ns", "mancpn-item", "mancpn-app"), game.Identity);
        Assert.Equal("From Mancpn", game.Title);
        Assert.Equal(MancpnState.Present, game.MancpnState);
        Assert.False(game.Draft!.NeedsMancpn);
        Assert.Contains(game.Warnings, w => w.Contains(".mancpn", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Identity_FromMancpn_WithoutCustomFields()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest(withCatalogIds: false));
        ScanFixture.WriteMancpn(dir, ScanFixture.Guid1, ScanFixture.Ns, ScanFixture.Item, ScanFixture.App);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Equal(IdentitySource.Mancpn, game.IdentitySource);
        Assert.Empty(game.Warnings);
    }

    [Fact]
    public async Task Identity_InvalidMancpn_FallsBackToCustomFields()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        File.WriteAllText(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn"), "{broken");

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Equal(IdentitySource.ManifestCustomFields, game.IdentitySource);
        Assert.Equal(MancpnState.Invalid, game.MancpnState);
        Assert.True(game.Draft!.NeedsMancpn);
    }

    [Fact]
    public async Task Identity_FromCatalogByMetaAppName()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(new TestCatalogItem("MetaName", "Meta Game", "meta-ns", "meta-item"));
        fx.CreateGame("MyGame", ScanFixture.GameManifest(withCatalogIds: false));

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Equal(IdentitySource.CatalogByMetaAppName, game.IdentitySource);
        Assert.Equal(new GameIdentity("meta-ns", "meta-item", "MetaName"), game.Identity);
        Assert.Equal("Meta Game", game.Title);
    }

    [Fact]
    public async Task MultipleManifests_PrefersFewestMissingFiles_ListsOthers()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest(), ScanFixture.Guid1);

        var newerButIncomplete = ScanFixture.GameManifest();
        newerButIncomplete.BuildVersion = "2.0";
        newerButIncomplete.AddFile("Data/new.pak", 10);
        var newerPath = ScanFixture.WriteManifest(dir, ScanFixture.Guid2, newerButIncomplete.Build());
        File.SetLastWriteTimeUtc(newerPath, DateTime.UtcNow.AddDays(1));

        var dlc = new ManifestBuilder { LaunchExe = string.Empty, BuildVersion = "dlc" }.WithCatalogIds(ScanFixture.Ns, "dlc-item", "dlc-app");
        dlc.AddFile("DLC/dlc.pak", 5);
        ScanFixture.WriteManifest(dir, ScanFixture.Guid3, dlc.Build());

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Equal(ScanFixture.Guid1, game.SelectedManifest!.InstallationGuid);
        Assert.Equal(2, game.OtherManifests.Count);
        Assert.Contains(game.OtherManifests, m => m.InstallationGuid == ScanFixture.Guid2 && m.BuildVersion == "2.0");
        Assert.Contains(game.OtherManifests, m => m.InstallationGuid == ScanFixture.Guid3 && m.LaunchExe.Length == 0 && m.CatalogItemId == "dlc-item");
    }

    [Fact]
    public async Task MultipleManifests_EquallyComplete_PrefersNewerManifestFile()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest(), ScanFixture.Guid1);
        File.SetLastWriteTimeUtc(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".manifest"), DateTime.UtcNow.AddDays(-2));
        var second = ScanFixture.GameManifest();
        second.BuildVersion = "2.0";
        var secondPath = ScanFixture.WriteManifest(dir, ScanFixture.Guid2, second.Build());
        File.SetLastWriteTimeUtc(secondPath, DateTime.UtcNow.AddDays(-1));

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(ScanFixture.Guid2, game.SelectedManifest!.InstallationGuid);
        Assert.Equal("2.0", game.Draft!.Version);
        Assert.Equal(ScanFixture.Guid1, Assert.Single(game.OtherManifests).InstallationGuid);
    }

    [Fact]
    public async Task RootItselfIsGameFolder()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());

        var result = await fx.ScanAsync(dir + Path.DirectorySeparatorChar);

        var game = Assert.Single(result.Games);
        Assert.Equal(dir, game.Directory);
        Assert.Equal(GameStatus.Ready, game.Status);
    }

    [Fact]
    public async Task GameFolder_IsNotSearchedDeeper_AndSiblingsAreFound()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var outer = fx.CreateGame("Outer", ScanFixture.GameManifest());
        fx.CreateGame(Path.Combine("Outer", "Inner"), ScanFixture.GameManifest());
        var sibling = fx.CreateGame(Path.Combine("Group", "Sibling"), ScanFixture.GameManifest());

        var result = await fx.ScanAsync();

        Assert.Equal(new[] { sibling, outer }.Order(StringComparer.OrdinalIgnoreCase), result.Games.Select(g => g.Directory).Order(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task MaxDepth_LimitsDiscovery()
    {
        using var fx = new ScanFixture();
        fx.CreateGame(Path.Combine("a", "b", "Deep"), ScanFixture.GameManifest());

        var shallow = await fx.ScanAsync(new ScanOptions { MaxDepth = 2 });
        var deep = await fx.ScanAsync(new ScanOptions { MaxDepth = 3 });

        Assert.Empty(shallow.Games);
        Assert.Single(deep.Games);
    }

    [Fact]
    public async Task OverlappingRoots_ReportGameOnce()
    {
        using var fx = new ScanFixture();
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());

        var result = await fx.ScanAsync(fx.GamesDir, dir, dir.ToUpperInvariant());

        Assert.Single(result.Games);
    }

    [Fact]
    public async Task EgstoreWithoutManifest_IsNotAGame()
    {
        using var fx = new ScanFixture();
        Directory.CreateDirectory(Path.Combine(fx.GamesDir, "Empty", ".egstore", "Pending"));

        var result = await fx.ScanAsync();

        Assert.Empty(result.Games);
    }

    [Fact]
    public async Task MissingRootAndFileRoot_AreReported()
    {
        using var fx = new ScanFixture();
        var file = Path.Combine(fx.Root, "file.txt");
        File.WriteAllText(file, "x");
        var missing = Path.Combine(fx.Root, "missing");

        var result = await fx.ScanAsync(missing, file);

        Assert.Empty(result.Games);
        Assert.Equal(2, result.RootIssues.Count);
        Assert.Contains(result.RootIssues, i => i.Path == missing && i.Reason.Contains("not found", StringComparison.Ordinal));
        Assert.Contains(result.RootIssues, i => i.Path == file && i.Reason.Contains("file", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RegistryFolderMissing_IsWarning()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        fx.CreateGame("MyGame", ScanFixture.GameManifest());
        var paths = fx.Paths with { EoshInstalledItemsDir = Path.Combine(fx.Root, "no-registry") };

        var result = await new LibraryScanner(paths).ScanAsync([fx.GamesDir], null, TestContext.Current.CancellationToken);

        Assert.False(result.RegistryAvailable);
        Assert.Null(result.RegistryRevision);
        Assert.Contains(result.Warnings, w => w.Contains("registry", StringComparison.OrdinalIgnoreCase));
        // Neither launcher was found, so the game is not Ready: there is nothing to register it with.
        Assert.Equal(LauncherKind.None, result.Launcher);
        Assert.Equal(GameStatus.LauncherNotFound, Assert.Single(result.Games).Status);
    }

    [Fact]
    public async Task OtherGameRegisteredAtSameFolder_IsWarning()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        fx.AddEgi("FOREIGN", dir, ns: "x", item: "y", app: "z");

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.Contains(game.Warnings, w => w.Contains("FOREIGN.egi", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancellation_BeforeStart_Throws()
    {
        using var fx = new ScanFixture();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new LibraryScanner(fx.Paths).ScanAsync([fx.GamesDir], null, cts.Token));
    }

    [Fact]
    public async Task Cancellation_DuringScan_Throws()
    {
        using var fx = new ScanFixture();
        for (var i = 0; i < 5; i++)
        {
            fx.CreateGame("Game" + i, ScanFixture.GameManifest());
        }

        using var cts = new CancellationTokenSource();
        var reports = 0;
        var progress = new SyncProgress<ScanProgress>(_ =>
        {
            if (++reports == 3)
            {
                cts.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new LibraryScanner(fx.Paths).ScanAsync([fx.GamesDir], progress, cts.Token));
        Assert.Equal(3, reports);
    }

    [Fact]
    public async Task Progress_ReportsDiscoveryAndAnalysis()
    {
        using var fx = new ScanFixture();
        fx.CreateGame("MyGame", ScanFixture.GameManifest());
        var reports = new List<ScanProgress>();

        await new LibraryScanner(fx.Paths).ScanAsync(
            [fx.GamesDir],
            new SyncProgress<ScanProgress>(reports.Add),
            TestContext.Current.CancellationToken);

        Assert.Contains(reports, r => r.Phase == ScanPhase.Discovering);
        Assert.Contains(reports, r => r.Phase == ScanPhase.Analyzing && r.GamesFound == 1);
    }

    [Theory]
    [InlineData("../outside.bin")]
    [InlineData("Data/CON")]
    [InlineData("nul.txt")]
    [InlineData("Data/com1.dat")]
    [InlineData("LPT9")]
    [InlineData("Data/file.bin:stream")]
    [InlineData("Data/trailing.")]
    [InlineData("Data/trailing ")]
    [InlineData("Dir./file.bin")]
    [InlineData("C:/absolute.bin")]
    [InlineData("/rooted.bin")]
    [InlineData("a//b.bin")]
    public async Task ManifestWithUnsafeFileName_IsUnsupported(string name)
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var builder = ScanFixture.GameManifest();
        builder.AddFile(name, 1);
        var dir = fx.CreateGame("MyGame", builder, writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 100);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 250);

        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.UnsupportedManifest, game.Status);
        Assert.Null(game.Draft);
        Assert.Equal(ManifestErrorKind.UnsafeFilePath, Assert.Single(game.OtherManifests).ErrorKind);
        Assert.Contains("not allowed", game.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LockedMancpn_IsMancpnConflictNotInvalid_AndBlocksImport()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var dir = fx.CreateGame("MyGame", ScanFixture.GameManifest());
        ScanFixture.WriteMancpn(dir, ScanFixture.Guid1, "other-ns", "other-item", "other-app");
        var mancpnPath = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".mancpn");

        using var locked = new FileStream(mancpnPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var game = Assert.Single((await fx.ScanAsync()).Games);

        Assert.Equal(GameStatus.MancpnConflict, game.Status);
        Assert.Equal(MancpnState.Unreadable, game.MancpnState);
        Assert.Null(game.Draft);
        Assert.DoesNotContain(game.Warnings, w => w.Contains("Recycle Bin", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MultipleManifests_DefaultPrefersZeroMissingOverSizeMismatch_StrictPrefersFewestProblems()
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);

        // Manifest A (Guid1, older): 0 missing, 2 size mismatches.
        var manifestA = ScanFixture.GameManifest();
        manifestA.BuildVersion = "1.0";
        var dir = fx.CreateGame("MyGame", manifestA, ScanFixture.Guid1, writeFiles: false);
        ScanFixture.WriteGameFile(dir, "Game.exe", 99);
        ScanFixture.WriteGameFile(dir, "Data/pak0.pak", 251);
        File.SetLastWriteTimeUtc(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".manifest"), DateTime.UtcNow.AddDays(-2));

        // Manifest B (Guid2, newer): 1 missing, 0 size mismatches (ProblemCount = 1 < 2).
        var manifestB = new ManifestBuilder { LaunchExe = "Game.exe", BuildVersion = "2.0" }
            .WithCatalogIds(ScanFixture.Ns, ScanFixture.Item, ScanFixture.App);
        manifestB.AddFile("Game.exe", 99);
        manifestB.AddFile("Data/pak0.pak", 251);
        manifestB.AddFile("Data/missing.pak", 500);
        var pathB = ScanFixture.WriteManifest(dir, ScanFixture.Guid2, manifestB.Build());
        File.SetLastWriteTimeUtc(pathB, DateTime.UtcNow.AddDays(-1));

        var defaultGame = Assert.Single((await fx.ScanAsync()).Games);
        Assert.Equal(ScanFixture.Guid1, defaultGame.SelectedManifest!.InstallationGuid);
        Assert.Equal(GameStatus.Ready, defaultGame.Status);
        Assert.Equal(0, defaultGame.Files!.MissingCount);
        Assert.Equal(2, defaultGame.Files.SizeMismatchCount);
        Assert.Contains(
            defaultGame.Warnings,
            w => w.Contains("fewest missing files, then fewest size mismatches, then newest manifest", StringComparison.Ordinal));

        var strictGame = Assert.Single((await fx.ScanAsync(new ScanOptions { SizeMismatchBlocksImport = true })).Games);
        Assert.Equal(ScanFixture.Guid2, strictGame.SelectedManifest!.InstallationGuid);
        Assert.Equal(GameStatus.IncompleteFiles, strictGame.Status);
        Assert.Contains(
            strictGame.Warnings,
            w => w.Contains("fewest missing + mismatched files, then newest manifest", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("../evil.exe")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"\\server\share\game.exe")]
    public async Task UnsafeLaunchExe_IsRejectedAsCandidate(string launchExe)
    {
        using var fx = new ScanFixture();
        fx.WriteCatalog(ScanFixture.DefaultCatalogItem);
        var unsafeManifest = ScanFixture.GameManifest();
        unsafeManifest.LaunchExe = launchExe;
        var dir = fx.CreateGame("MyGame", unsafeManifest, ScanFixture.Guid1);

        var solo = Assert.Single((await fx.ScanAsync()).Games);
        Assert.Equal(GameStatus.UnsupportedManifest, solo.Status);
        Assert.Null(solo.SelectedManifest);
        Assert.Null(solo.Draft);

        // When a valid manifest is also present, the valid one is selected and the unsafe one is ignored.
        var validManifest = ScanFixture.GameManifest();
        ScanFixture.WriteManifest(dir, ScanFixture.Guid2, validManifest.Build());
        var withValid = Assert.Single((await fx.ScanAsync()).Games);
        Assert.Equal(GameStatus.Ready, withValid.Status);
        Assert.Equal(ScanFixture.Guid2, withValid.SelectedManifest!.InstallationGuid);
    }
}
