using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.Settings;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class FolderTests
{
    private static async Task<(ScanFoldersViewModel Folders, NotificationCenter Notifications)> CreateAsync(
        IUserSettingsStore store, EpicPaths? paths = null)
    {
        var notifications = new NotificationCenter();
        var folders = new ScanFoldersViewModel(store, paths ?? EpicPaths.FromEpicDataRoot(@"X:\NoEpicData"), notifications);
        await folders.LoadAsync();
        return (folders, notifications);
    }

    private static string MakeDir(TempDirectory temp, params string[] parts)
    {
        var path = temp.Combine(parts);
        Directory.CreateDirectory(path);
        return path;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    public async Task Empty_IsRefused(string? input)
    {
        var (folders, _) = await CreateAsync(new MemorySettingsStore());

        var result = await folders.AddFolderAsync(input);

        Assert.Equal(FolderAddOutcome.Empty, result.Outcome);
        Assert.Empty(folders.Folders);
        Assert.Equal(result.Message, folders.LastMessage);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Theory]
    [InlineData("Games")]
    [InlineData(@"Games\Epic")]
    [InlineData(@"\Games")]
    [InlineData("X:Games")]
    public async Task RelativePath_IsRefused(string input)
    {
        var (folders, _) = await CreateAsync(new MemorySettingsStore());

        var result = await folders.AddFolderAsync(input);

        Assert.Equal(FolderAddOutcome.NotFullPath, result.Outcome);
        Assert.Empty(folders.Folders);
    }

    [Fact]
    public async Task InvalidPath_IsRefused()
    {
        var (folders, _) = await CreateAsync(new MemorySettingsStore());

        var result = await folders.AddFolderAsync(@"X:\Games<1>");

        Assert.Equal(FolderAddOutcome.InvalidPath, result.Outcome);
    }

    [Fact]
    public async Task MissingFolder_AndFile_AreRefused()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("note.txt");
        File.WriteAllText(file, "x");
        var store = new MemorySettingsStore();
        var (folders, _) = await CreateAsync(store);

        var missing = await folders.AddFolderAsync(temp.Combine("does-not-exist"));
        var notFolder = await folders.AddFolderAsync(file);

        Assert.Equal(FolderAddOutcome.NotFound, missing.Outcome);
        Assert.Contains(temp.Combine("does-not-exist"), missing.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(FolderAddOutcome.NotAFolder, notFolder.Outcome);
        Assert.Empty(folders.Folders);
        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public async Task Folder_IsAdded_AndSaved_AndQuotesAndTrailingSlashesAreIgnored()
    {
        using var temp = new TempDirectory();
        var games = MakeDir(temp, "Games");
        var store = new MemorySettingsStore();
        var (folders, _) = await CreateAsync(store);
        folders.NewFolderText = "\"" + games + "\\\"";

        await folders.AddFolderCommand.ExecuteAsync();

        Assert.Equal(new[] { games }, folders.Folders);
        Assert.Equal(new[] { games }, store.Stored.ScanFolders);
        Assert.Equal(string.Empty, folders.NewFolderText);
        Assert.Equal(UiText.FolderAddMessage(FolderAddOutcome.Added, games, null, []), folders.LastMessage);
        Assert.Equal(NotificationSeverity.Success, folders.LastMessageSeverity);
    }

    [Fact]
    public async Task SameFolder_InAnotherSpelling_IsAlreadyAdded()
    {
        using var temp = new TempDirectory();
        var games = MakeDir(temp, "Games");
        var (folders, _) = await CreateAsync(new MemorySettingsStore());
        await folders.AddFolderAsync(games);

        var again = await folders.AddFolderAsync(games.ToUpperInvariant().Replace('\\', '/') + "/");

        Assert.Equal(FolderAddOutcome.AlreadyAdded, again.Outcome);
        Assert.Single(folders.Folders);
    }

    [Fact]
    public async Task FolderInsideAnAddedOne_IsRefused_NamingTheCoveringFolder()
    {
        using var temp = new TempDirectory();
        var games = MakeDir(temp, "Games");
        var inner = MakeDir(temp, "Games", "Epic", "Inner");
        var (folders, _) = await CreateAsync(new MemorySettingsStore());
        await folders.AddFolderAsync(games);

        var result = await folders.AddFolderAsync(inner);

        Assert.Equal(FolderAddOutcome.CoveredByExisting, result.Outcome);
        Assert.Equal(games, result.CoveringFolder);
        Assert.Contains(games, result.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { games }, folders.Folders);
    }

    [Fact]
    public async Task FolderContainingAddedOnes_IsAdded_AndReplacesThem()
    {
        using var temp = new TempDirectory();
        var games = MakeDir(temp, "Games");
        var one = MakeDir(temp, "Games", "One");
        var two = MakeDir(temp, "Games", "Deep", "Two");
        var other = MakeDir(temp, "Other");
        var gamesLike = MakeDir(temp, "GamesExtra");
        var store = new MemorySettingsStore();
        var (folders, _) = await CreateAsync(store);
        await folders.AddFolderAsync(one);
        await folders.AddFolderAsync(other);
        await folders.AddFolderAsync(two);
        await folders.AddFolderAsync(gamesLike);

        var result = await folders.AddFolderAsync(games);

        Assert.Equal(FolderAddOutcome.AddedReplacingNested, result.Outcome);
        Assert.Equal(new[] { one, two }, result.RemovedFolders);
        Assert.Contains(one, result.Message, StringComparison.Ordinal);
        Assert.Contains(two, result.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { other, gamesLike, games }, folders.Folders);
        Assert.Equal(new[] { other, gamesLike, games }, store.Stored.ScanFolders);
    }

    [Fact]
    public async Task Remove_TakesTheFolderOutOfTheList_AndSaves()
    {
        using var temp = new TempDirectory();
        var games = MakeDir(temp, "Games");
        var other = MakeDir(temp, "Other");
        var store = new MemorySettingsStore();
        var (folders, _) = await CreateAsync(store);
        await folders.AddFolderAsync(games);
        await folders.AddFolderAsync(other);

        await folders.RemoveFolderCommand.ExecuteAsync(games.ToLowerInvariant());

        Assert.Equal(new[] { other }, folders.Folders);
        Assert.Equal(new[] { other }, store.Stored.ScanFolders);
        Assert.True(Directory.Exists(games));
        Assert.Equal(UiText.FolderRemoved(games), folders.LastMessage);
    }

    [Fact]
    public async Task JsonStore_KeepsTheListBetweenRuns()
    {
        using var temp = new TempDirectory();
        var games = MakeDir(temp, "Games");
        var other = MakeDir(temp, "Other");
        var settingsPath = temp.Combine("settings", "settings.json");
        var (first, firstNotes) = await CreateAsync(new JsonUserSettingsStore(settingsPath));
        await first.AddFolderAsync(games);
        await first.AddFolderAsync(other);

        var (second, secondNotes) = await CreateAsync(new JsonUserSettingsStore(settingsPath));

        Assert.Equal(new[] { games, other }, second.Folders);
        Assert.Empty(firstNotes.Items);
        Assert.Empty(secondNotes.Items);
        Assert.False(File.Exists(settingsPath + JsonUserSettingsStore.TempSuffix));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"version\":2,\"scanFolders\":[]}")]
    [InlineData("{\"scanFolders\":[\"X:\\\\Games\"]}")]
    [InlineData("{\"version\":1,\"scanFolders\":[1]}")]
    [InlineData("{\"version\":1,\"scanFolders\":\"X:\\\\Games\"}")]
    public async Task DamagedSettingsFile_GivesDefaults_AndAMessage_AndIsLeftUntouched(string content)
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        File.WriteAllText(settingsPath, content);
        var before = File.ReadAllBytes(settingsPath);
        var store = new JsonUserSettingsStore(settingsPath);

        var load = store.Load();
        var (folders, notifications) = await CreateAsync(store);

        Assert.Equal(SettingsLoadStatus.Corrupt, load.Status);
        Assert.NotNull(load.Error);
        Assert.Empty(folders.Folders);
        var notice = Assert.Single(notifications.Items);
        Assert.Equal(UiText.SettingsLoadProblem(null).Title, notice.Title);
        Assert.Equal(before, File.ReadAllBytes(settingsPath));
    }

    [Fact]
    public async Task ZeroFilledSettingsFile_IsCorrupt()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        File.WriteAllBytes(settingsPath, new byte[64]);

        var (folders, notifications) = await CreateAsync(new JsonUserSettingsStore(settingsPath));

        Assert.Empty(folders.Folders);
        Assert.Single(notifications.Items);
    }

    [Fact]
    public void JsonStore_MissingFile_GivesDefaults_WithoutCreatingIt()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("sub", "settings.json");

        var load = new JsonUserSettingsStore(settingsPath).Load();

        Assert.Equal(SettingsLoadStatus.NotFound, load.Status);
        Assert.Empty(load.Settings.ScanFolders);
        Assert.False(Directory.Exists(temp.Combine("sub")));
    }

    [Fact]
    public void JsonStore_ReadsAFileWithAByteOrderMark()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        File.WriteAllText(settingsPath, "{\"version\":1,\"scanFolders\":[\"X:\\\\Games\",\"  \"]}", new System.Text.UTF8Encoding(true));

        var load = new JsonUserSettingsStore(settingsPath).Load();

        Assert.Equal(SettingsLoadStatus.Loaded, load.Status);
        Assert.Equal(new[] { @"X:\Games" }, load.Settings.ScanFolders);
    }

    [Fact]
    public async Task SaveFailure_GivesAMessage_AndKeepsTheFolderInTheList()
    {
        using var temp = new TempDirectory();
        var games = MakeDir(temp, "Games");
        var settingsPath = temp.Combine("settings.json");
        Directory.CreateDirectory(settingsPath); // a folder where the file should be: saving must fail
        var store = new JsonUserSettingsStore(settingsPath);
        var (folders, notifications) = await CreateAsync(store);

        var direct = store.Save(new UserSettings { ScanFolders = [games] });
        var result = await folders.AddFolderAsync(games);

        Assert.False(direct.Succeeded);
        Assert.NotNull(direct.Error);
        Assert.True(result.IsAdded);
        Assert.Equal(new[] { games }, folders.Folders);
        var notice = Assert.Single(notifications.Items);
        Assert.Equal(UiText.SettingsSaveFailed(null).Title, notice.Title);
        Assert.True(notice.HasDetails);
    }

    [Fact]
    public void JsonStore_EscapedLoneSurrogate_MakesTheFileUnreadable()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        File.WriteAllText(settingsPath, "{\"version\":1,\"scanFolders\":[\"X:\\\\Good\",\"X:\\\\Bad\\ud800\"]}");

        var load = new JsonUserSettingsStore(settingsPath).Load();

        Assert.Equal(SettingsLoadStatus.Corrupt, load.Status);
    }

    [Fact]
    public void JsonStore_TextThatCannotBeWritten_IsAFailedSave_NotAnException()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        var store = new JsonUserSettingsStore(settingsPath);
        Assert.True(store.Save(new UserSettings { ScanFolders = [@"X:\Games"] }).Succeeded);
        var before = File.ReadAllBytes(settingsPath);
        var loneSurrogate = @"X:\Games" + (char)0xD800;

        var result = store.Save(new UserSettings { ScanFolders = [loneSurrogate] });

        Assert.False(result.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.Equal(before, File.ReadAllBytes(settingsPath));
        Assert.False(store.Save(null!).Succeeded);

        // A proper surrogate pair is ordinary text and round-trips.
        var pair = @"X:\Games " + char.ConvertFromUtf32(0x1F3AE);
        Assert.True(store.Save(new UserSettings { ScanFolders = [pair] }).Succeeded);
        Assert.Equal(new[] { pair }, store.Load().Settings.ScanFolders);
    }

    [Fact]
    public async Task StoreThatThrows_NeverBreaksTheList()
    {
        using var temp = new TempDirectory();
        var games = MakeDir(temp, "Games");
        var store = new MemorySettingsStore
        {
            ThrowOnLoad = new IOException("CORE-LOAD"),
            ThrowOnSave = new UnauthorizedAccessException("CORE-SAVE"),
        };

        var (folders, notifications) = await CreateAsync(store);
        var result = await folders.AddFolderAsync(games);

        Assert.True(folders.IsLoaded);
        Assert.True(result.IsAdded);
        Assert.Equal(2, notifications.Items.Count);
        Assert.Contains(notifications.Items, n => n.Title == UiText.SettingsLoadProblem(null).Title && n.Details!.Contains("CORE-LOAD", StringComparison.Ordinal));
        Assert.Contains(notifications.Items, n => n.Title == UiText.SettingsSaveFailed(null).Title && n.Details!.Contains("CORE-SAVE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Suggestions_ComeFromRegisteredGames_LocalExistingAndUnique()
    {
        using var fx = new ScanFixture();
        var first = Path.Combine(fx.GamesDir, "First");
        var second = Path.Combine(fx.GamesDir, "Second");
        var otherParent = Path.Combine(fx.Root, "more-games");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(otherParent);
        fx.AddEgi(ScanFixture.Guid1, first);
        fx.AddEgi(ScanFixture.Guid2, second, app: "app-two");
        fx.AddEgi(ScanFixture.Guid3, Path.Combine(otherParent, "Third"), app: "app-three");
        fx.AddEgi("DDDDDDDDDDDDDDDDDDDDDDDDDDDDDDD4", Path.Combine(fx.Root, "gone", "Fourth"), app: "app-four");
        fx.AddEgi("EEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE5", @"\\server\share\Fifth", app: "app-five");
        File.WriteAllText(Path.Combine(fx.Paths.EoshInstalledItemsDir, "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF6.egi"), "garbage");

        var (folders, notifications) = await CreateAsync(new MemorySettingsStore(), fx.Paths);

        Assert.Equal(new[] { fx.GamesDir, otherParent }.Order(StringComparer.OrdinalIgnoreCase), folders.Suggestions);
        Assert.True(folders.HasSuggestions);
        Assert.Empty(folders.Folders);
        Assert.Empty(notifications.Items);

        await folders.AddSuggestionCommand.ExecuteAsync(fx.GamesDir);
        Assert.Equal(new[] { fx.GamesDir }, folders.Folders);
        Assert.Equal(new[] { otherParent }, folders.Suggestions);

        await folders.AddAllSuggestionsCommand.ExecuteAsync();
        Assert.Equal(new[] { fx.GamesDir, otherParent }, folders.Folders);
        Assert.Empty(folders.Suggestions);
    }

    [Fact]
    public void Suggestions_NeverOfferADriveRoot_ButTheGameFolderItself()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"X:\", @"X:\Lone Game", @"Y:\", @"Y:\Games", @"X:\Other" };
        string?[] registered =
        [
            @"X:\Lone Game",       // directly in a drive root: the game folder itself
            @"X:\Lone Game\",      // the same, another spelling
            @"Y:\Games\Some Game", // the usual case: the parent folder
            @"Y:\",                // a game in the drive root itself: nothing
            @"Z:\Missing Game",    // the game folder does not exist: nothing
            null,
        ];

        var suggestions = FolderPaths.FindSuggestions(registered, existing.Contains, _ => true);

        Assert.Equal(new[] { @"X:\Lone Game", @"Y:\Games" }, suggestions);
        Assert.DoesNotContain(suggestions, FolderPaths.IsDriveRoot);
        Assert.True(FolderPaths.IsDriveRoot("x:/"));
        Assert.False(FolderPaths.IsDriveRoot(@"X:\Games"));
    }

    [Fact]
    public void Suggestions_SkipNetworkDrives_AndNestedSuggestions()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"X:\Games", @"X:\Games\More", @"N:\Shared" };
        string?[] registered = [@"X:\Games\One", @"X:\Games\More\Two", @"N:\Shared\Three"];

        var suggestions = FolderPaths.FindSuggestions(registered, existing.Contains, p => !p.StartsWith("N:", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(new[] { @"X:\Games" }, suggestions);
    }

    [Fact]
    public async Task Suggestions_AreNotOffered_WhenFoldersAreSaved()
    {
        using var fx = new ScanFixture();
        var first = Path.Combine(fx.GamesDir, "First");
        Directory.CreateDirectory(first);
        fx.AddEgi(ScanFixture.Guid1, first);
        var store = new MemorySettingsStore { Stored = new UserSettings { ScanFolders = [fx.Root] } };

        var (folders, _) = await CreateAsync(store, fx.Paths);

        Assert.Equal(new[] { fx.Root }, folders.Folders);
        Assert.Empty(folders.Suggestions);
    }

    [Fact]
    public async Task Suggestions_ReturnAfterTheLastFolderIsRemoved()
    {
        using var fx = new ScanFixture();
        var first = Path.Combine(fx.GamesDir, "First");
        Directory.CreateDirectory(first);
        fx.AddEgi(ScanFixture.Guid1, first);
        var store = new MemorySettingsStore { Stored = new UserSettings { ScanFolders = [fx.Root] } };
        var (folders, _) = await CreateAsync(store, fx.Paths);

        await folders.RemoveFolderAsync(fx.Root);

        Assert.Empty(folders.Folders);
        Assert.Equal(new[] { fx.GamesDir }, folders.Suggestions);
    }
}
