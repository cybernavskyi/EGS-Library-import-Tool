using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class GameItemTests
{
    public static TheoryData<GameStatus> AllStatuses()
    {
        var data = new TheoryData<GameStatus>();
        foreach (var status in Enum.GetValues<GameStatus>())
        {
            data.Add(status);
        }

        return data;
    }

    [Fact]
    public void AllElevenStatusesAreKnown()
    {
        Assert.Equal(11, Enum.GetValues<GameStatus>().Length);
    }

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void EveryStatus_HasLabelExplanationAndAction_AndTheRightFlags(GameStatus status)
    {
        var item = new GameItemViewModel(TestGames.Make(status));

        Assert.False(string.IsNullOrWhiteSpace(item.StatusLabel));
        Assert.False(string.IsNullOrWhiteSpace(item.StatusExplanation));
        Assert.False(string.IsNullOrWhiteSpace(item.WhatYouCanDo));
        Assert.NotEqual(status.ToString(), item.StatusLabel);
        Assert.DoesNotContain("CORE-REASON", item.StatusExplanation, StringComparison.Ordinal);

        var importable = status is GameStatus.Ready or GameStatus.ConflictReplaceable;
        Assert.Equal(importable, item.CanImport);
        Assert.Equal(importable, item.CanChangeSelection);
        Assert.Equal(status == GameStatus.Ready, item.IsSelected);
        Assert.Equal(status == GameStatus.AlreadyRegistered, item.IsAlreadyRegistered);
        Assert.Equal(status == GameStatus.AlreadyRegistered, item.IsDimmed);
        Assert.Contains("CORE-REASON", item.TechnicalDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void StatusTexts_AreDistinctPerStatus()
    {
        var statuses = Enum.GetValues<GameStatus>();
        Assert.Equal(statuses.Length, statuses.Select(UiText.StatusLabel).Distinct().Count());
        Assert.Equal(statuses.Length, statuses.Select(UiText.StatusExplanation).Distinct().Count());
        Assert.Equal(statuses.Length, statuses.Select(UiText.StatusAction).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void GamesThatCannotBeImported_CannotBeSelected(GameStatus status)
    {
        var item = new GameItemViewModel(TestGames.Make(status));
        var recorder = new PropertyRecorder(item);

        item.IsSelected = true;
        Assert.Equal(item.CanImport, item.IsSelected);
        item.IsSelected = false;
        Assert.False(item.IsSelected);
        Assert.Contains(nameof(GameItemViewModel.IsSelected), recorder.Names);
    }

    [Fact]
    public void ReplaceableConflict_StartsUnselected_ExplainsWhatIsReplaced_AndCanBeSelected()
    {
        var game = TestGames.Make(GameStatus.ConflictReplaceable) with
        {
            ConflictingEntries =
            [
                new RegistryMatch(@"X:\EpicData\InstalledItems\0123456789ABCDEF0123456789ABCDEF.egi", "0123456789ABCDEF0123456789ABCDEF", @"X:\Old\Sample Game", "Incomplete", DirExists: true),
            ],
        };

        var item = new GameItemViewModel(game);

        Assert.False(item.IsSelected);
        Assert.NotNull(item.ReplacementNote);
        Assert.Contains(@"X:\Old\Sample Game", item.ReplacementNote, StringComparison.Ordinal);
        Assert.Contains("Recycle Bin", item.ReplacementNote, StringComparison.Ordinal);
        var entry = Assert.Single(item.ConflictingEntries);
        Assert.Equal(@"X:\Old\Sample Game", entry.Folder);
        Assert.True(entry.FolderExists);
        Assert.True(entry.CanBeReplaced);
        Assert.Equal(UiText.RegistryEntryState("Incomplete"), entry.StateText);

        item.IsSelected = true;
        Assert.True(item.IsSelected);
    }

    [Fact]
    public void BlockedConflict_ShowsTheOtherFolder()
    {
        var game = TestGames.Make(GameStatus.ConflictBlocked) with
        {
            ConflictingEntries =
            [
                new RegistryMatch(@"X:\EpicData\InstalledItems\0123456789ABCDEF0123456789ABCDEF.egi", "0123456789ABCDEF0123456789ABCDEF", @"Y:\Other\Sample Game", "Installed", DirExists: true),
                new RegistryMatch(@"X:\EpicData\InstalledItems\1123456789ABCDEF0123456789ABCDEF.egi", "1123456789ABCDEF0123456789ABCDEF", @"\\server\share\Sample Game", "Installed", DirExists: true, DirIsUntrusted: true),
            ],
        };

        var item = new GameItemViewModel(game);

        Assert.Null(item.ReplacementNote);
        Assert.Equal(2, item.ConflictingEntries.Count);
        Assert.False(item.ConflictingEntries[0].CanBeReplaced);
        Assert.Equal(UiText.RegistryEntryFolder(game.ConflictingEntries[0]), item.ConflictingEntries[0].FolderText);
        Assert.False(item.ConflictingEntries[1].FolderExists);
        Assert.NotEqual(item.ConflictingEntries[0].FolderText, item.ConflictingEntries[1].FolderText);
    }

    [Fact]
    public void Title_FallsBackToTheFolderName()
    {
        var item = new GameItemViewModel(TestGames.Make(GameStatus.Unidentified, title: null, directory: @"X:\Library\Folder Of Game\"));

        Assert.Equal("Folder Of Game", item.Title);
        Assert.False(item.HasCatalogTitle);
        Assert.True(new GameItemViewModel(TestGames.Make(GameStatus.Ready, "Named")).HasCatalogTitle);
    }

    [Fact]
    public void VersionSizeAndFiles_AreShownInPlainWords()
    {
        using var culture = new CultureScope(CultureInfo.InvariantCulture);
        var game = TestGames.Make(GameStatus.Ready) with
        {
            SelectedManifest = new ManifestSummary
            {
                InstallationGuid = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1",
                FilePath = @"X:\Library\Sample Game\.egstore\AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1.manifest",
                LastWriteTimeUtc = DateTime.UnixEpoch,
                BuildVersion = "1.2.3",
                BuildSize = 3L * 1024 * 1024 * 1024 / 2,
            },
            Files = new FileCheckResult(1200, 0, 0, 2, 4096),
        };

        var item = new GameItemViewModel(game);

        Assert.Equal("1.2.3", item.Version);
        Assert.Equal("1.5 GB", item.SizeText);
        Assert.Equal(UiText.FilesSummary(game.Files), item.FilesSummary);
        Assert.Contains("2 of 1,200 files have a different size", item.FilesSummary, StringComparison.Ordinal);
        Assert.Contains("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1", item.TechnicalDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void FilesSummary_CoversCompleteMissingAndMismatched()
    {
        using var culture = new CultureScope(CultureInfo.InvariantCulture);

        Assert.Equal("All 3 files are in place.", UiText.FilesSummary(new FileCheckResult(3, 0, 0, 0, 0)));
        Assert.Equal("All 1 file is in place.", UiText.FilesSummary(new FileCheckResult(1, 0, 0, 0, 0)));
        var missing = UiText.FilesSummary(new FileCheckResult(10, 2, 2048, 1, 5));
        Assert.StartsWith("2 of 10 files are missing (2.0 KB).", missing, StringComparison.Ordinal);
        Assert.Contains("1 of 10 files has a different size", missing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0L, "0 bytes")]
    [InlineData(512L, "512 bytes")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(10L * 1024 * 1024, "10.0 MB")]
    [InlineData(200L * 1024 * 1024 * 1024, "200 GB")]
    [InlineData(-5L, "0 bytes")]
    public void FormatSize_UsesBinaryUnits(long bytes, string expected)
    {
        using var culture = new CultureScope(CultureInfo.InvariantCulture);
        Assert.Equal(expected, UiText.FormatSize(bytes));
    }

    [Fact]
    public void AddOns_AreListed_AndTheHintAppearsOnlyForUnregisteredOnes()
    {
        using var culture = new CultureScope(CultureInfo.InvariantCulture);
        ScannedAddOn AddOn(string? title, bool registered) => new()
        {
            CatalogNamespace = "ns-sample",
            CatalogItemId = "item-addon-" + (title ?? "x"),
            Title = title,
            InstallationGuids = ["BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB2"],
            BuildSize = 2048,
            RegisteredInstallationIds = registered ? ["CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC3"] : [],
        };

        var mixed = new GameItemViewModel(TestGames.Make(GameStatus.Ready) with { AddOns = [AddOn("Bonus Pack", true), AddOn(null, false)] });

        Assert.True(mixed.HasAddOns);
        Assert.Equal(2, mixed.AddOns.Count);
        Assert.Equal("Bonus Pack", mixed.AddOns[0].Name);
        Assert.True(mixed.AddOns[0].IsRegistered);
        Assert.Equal(UiText.AddOnRegistered, mixed.AddOns[0].RegistrationText);
        Assert.Equal(UiText.AddOnUnknownName, mixed.AddOns[1].Name);
        Assert.Equal(UiText.AddOnNotRegistered, mixed.AddOns[1].RegistrationText);
        Assert.Equal("2.0 KB", mixed.AddOns[1].SizeText);
        Assert.Equal(UiText.AddOnHint, mixed.AddOnHint);

        var registered = new GameItemViewModel(TestGames.Make(GameStatus.AlreadyRegistered) with { AddOns = [AddOn("Bonus Pack", true)] });
        Assert.Null(registered.AddOnHint);

        var none = new GameItemViewModel(TestGames.Make(GameStatus.Ready));
        Assert.False(none.HasAddOns);
        Assert.Null(none.AddOnHint);
    }

    [Fact]
    public void WarningsAndTechnicalDetails_AreSeparateFields()
    {
        var item = new GameItemViewModel(TestGames.Make(GameStatus.Ready) with
        {
            Warnings = ["CORE-WARNING one"],
            Identity = new GameIdentity("ns-sample", "item-sample", "app-sample"),
            IdentitySource = IdentitySource.Mancpn,
        });

        Assert.True(item.HasWarnings);
        Assert.Equal(new[] { "CORE-WARNING one" }, item.Warnings);
        Assert.DoesNotContain("CORE-WARNING", item.StatusExplanation, StringComparison.Ordinal);
        Assert.Contains("ns-sample / item-sample / app-sample", item.TechnicalDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void ListOrder_ImportableFirst_ThenProblems_ThenRegistered_ByTitle()
    {
        var games = new[]
        {
            TestGames.Make(GameStatus.AlreadyRegistered, "Alpha"),
            TestGames.Make(GameStatus.Ready, "Zeta"),
            TestGames.Make(GameStatus.IncompleteFiles, "Delta"),
            TestGames.Make(GameStatus.ConflictReplaceable, "Alpha Replace"),
            TestGames.Make(GameStatus.Ready, "Beta"),
            TestGames.Make(GameStatus.Unidentified, "Charlie"),
            TestGames.Make(GameStatus.AlreadyRegistered, "Aardvark"),
            TestGames.Make(GameStatus.ConflictBlocked, "Bravo"),
        }.Select(g => new GameItemViewModel(g));

        var ordered = GameItemViewModel.Sort(games).Select(g => g.Title).ToList();

        Assert.Equal(new[] { "Beta", "Zeta", "Alpha Replace", "Bravo", "Charlie", "Delta", "Aardvark", "Alpha" }, ordered);
    }

    [Fact]
    public void MancpnConflict_DistinguishesUnreadableFromForeign()
    {
        var manifest = new ManifestSummary
        {
            InstallationGuid = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1",
            FilePath = @"X:\Library\Sample Game\.egstore\AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1.manifest",
            LastWriteTimeUtc = DateTime.UnixEpoch,
        };
        var foreign = new GameItemViewModel(TestGames.Make(GameStatus.MancpnConflict) with
        {
            MancpnState = MancpnState.Foreign,
            SelectedManifest = manifest,
        });
        var unreadable = new GameItemViewModel(TestGames.Make(GameStatus.MancpnConflict) with
        {
            MancpnState = MancpnState.Unreadable,
            SelectedManifest = manifest,
        });

        // Foreign keeps the existing conflicting-info wording and move advice.
        Assert.Equal(MancpnState.Foreign, foreign.MancpnState);
        Assert.Equal(UiText.StatusLabel(GameStatus.MancpnConflict), foreign.StatusLabel);
        Assert.Equal(UiText.StatusExplanation(GameStatus.MancpnConflict), foreign.StatusExplanation);
        Assert.Equal(UiText.StatusAction(GameStatus.MancpnConflict), foreign.WhatYouCanDo);
        Assert.Contains("points to a different game", foreign.StatusExplanation, StringComparison.Ordinal);
        Assert.Contains("move", foreign.WhatYouCanDo, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(UiText.DetailConflictingInfoFile, foreign.TechnicalDetails, StringComparison.Ordinal);

        // Unreadable gets its own explanation and advice: locked/inaccessible, close the program and search again, never advise moving.
        Assert.Equal(MancpnState.Unreadable, unreadable.MancpnState);
        Assert.Equal(UiText.StatusLabel(GameStatus.MancpnConflict, MancpnState.Unreadable), unreadable.StatusLabel);
        Assert.Equal(UiText.StatusExplanation(GameStatus.MancpnConflict, MancpnState.Unreadable), unreadable.StatusExplanation);
        Assert.Equal(UiText.StatusAction(GameStatus.MancpnConflict, MancpnState.Unreadable), unreadable.WhatYouCanDo);
        Assert.NotEqual(foreign.StatusLabel, unreadable.StatusLabel);
        Assert.NotEqual(foreign.StatusExplanation, unreadable.StatusExplanation);
        Assert.NotEqual(foreign.WhatYouCanDo, unreadable.WhatYouCanDo);
        Assert.NotEqual(
            UiText.StatusBadgeName(GameStatus.MancpnConflict, MancpnState.Foreign),
            UiText.StatusBadgeName(GameStatus.MancpnConflict, MancpnState.Unreadable));
        Assert.DoesNotContain("points to a different game", unreadable.StatusExplanation, StringComparison.Ordinal);
        Assert.Contains("in use", unreadable.StatusExplanation, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Close", unreadable.WhatYouCanDo, StringComparison.Ordinal);
        Assert.Contains("search again", unreadable.WhatYouCanDo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("move", unreadable.WhatYouCanDo, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(UiText.DetailUnreadableInfoFile, unreadable.TechnicalDetails, StringComparison.Ordinal);
        Assert.Contains("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1.mancpn", unreadable.TechnicalDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void TextClass_HasNoConsoleCommandsOrInternalRegistryName()
    {
        // Every string literal of the text class (the namespace "EgsLibraryImporter" itself contains "EgsLi").
        var source = File.ReadAllText(UiTextSourcePath());
        var literals = System.Text.RegularExpressions.Regex.Matches(source, "\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"").Select(m => m.Value).ToList();
        Assert.True(literals.Count > 100, "too few string literals found: " + literals.Count);
        Assert.All(literals, l => Assert.DoesNotContain("egsli", l, StringComparison.OrdinalIgnoreCase));
        Assert.All(literals, l => Assert.DoesNotContain("EOSH", l, StringComparison.Ordinal));
        Assert.All(literals, l => Assert.DoesNotContain(".egi", l, StringComparison.OrdinalIgnoreCase));

        foreach (var property in typeof(UiText).GetProperties(BindingFlags.Public | BindingFlags.Static).Where(p => p.PropertyType == typeof(string)))
        {
            var value = (string)property.GetValue(null)!;
            Assert.DoesNotContain("egsli", value, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string UiTextSourcePath([CallerFilePath] string thisFile = "")
    {
        var testsProject = Path.GetDirectoryName(Path.GetDirectoryName(thisFile))!;
        var repo = Path.GetDirectoryName(Path.GetDirectoryName(testsProject))!;
        var path = Path.Combine(repo, "src", "EgsLibraryImporter.Presentation", "Text", "UiText.cs");
        Assert.True(File.Exists(path), "UiText.cs not found at " + path);
        return path;
    }
}

/// <summary>Sets the current culture for the duration of a test.</summary>
internal sealed class CultureScope : IDisposable
{
    private readonly CultureInfo _culture;
    private readonly CultureInfo _uiCulture;

    public CultureScope(CultureInfo culture)
    {
        _culture = CultureInfo.CurrentCulture;
        _uiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }
}
