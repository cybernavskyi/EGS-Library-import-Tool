using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Cleanup;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Settings;
using EgsLibraryImporter.Presentation.Text;
using EgsLibraryImporter.Presentation.Verification;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class LocalizationAndFilterTests
{
    // ---------------------------------------------------------------- F4: Language detection & resolution priority

    [Theory]
    [InlineData("ru", AppLanguage.Ru)]
    [InlineData("ru-RU", AppLanguage.Ru)]
    [InlineData("ru-UA", AppLanguage.Ru)]
    [InlineData("ru-KZ", AppLanguage.Ru)]
    [InlineData("uk", AppLanguage.Uk)]
    [InlineData("uk-UA", AppLanguage.Uk)]
    [InlineData("en", AppLanguage.En)]
    [InlineData("en-US", AppLanguage.En)]
    [InlineData("be-BY", AppLanguage.En)]
    [InlineData("de-DE", AppLanguage.En)]
    [InlineData("pl-PL", AppLanguage.En)]
    [InlineData("ja-JP", AppLanguage.En)]
    public void DetectFromCulture_MapsRussianUkrainianAndFallbackEnglish(string cultureName, AppLanguage expected)
    {
        var actual = AppLanguages.DetectFromCulture(CultureInfo.GetCultureInfo(cultureName));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void DetectFromCulture_NullAndInvariantFallBackToEnglish()
    {
        Assert.Equal(AppLanguage.En, AppLanguages.DetectFromCulture(null));
        Assert.Equal(AppLanguage.En, AppLanguages.DetectFromCulture(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("uk", "ru", "en-US", AppLanguage.Uk)]
    [InlineData(" RU ", "uk", "en-US", AppLanguage.Ru)]
    [InlineData(null, "ru", "en-US", AppLanguage.Ru)]
    [InlineData(null, " UK ", "ru-RU", AppLanguage.Uk)]
    [InlineData("ru-RU", "uk", "en-US", AppLanguage.Uk)]
    [InlineData("ua", "ru", "en-US", AppLanguage.Ru)]
    [InlineData(null, null, "uk-UA", AppLanguage.Uk)]
    [InlineData(null, "de", "ru-RU", AppLanguage.Ru)]
    [InlineData("ua", "ru-RU", "be-BY", AppLanguage.En)]
    public void Resolve_RespectsPriorityCliThenSavedThenSystem_AndHandlesEdgeCases(
        string? cliCode,
        string? savedCode,
        string systemCulture,
        AppLanguage expected)
    {
        var actual = AppLanguages.Resolve(cliCode, savedCode, CultureInfo.GetCultureInfo(systemCulture));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Resolve_InvariantCultureAndInvalidCodesFallbackToEnglish()
    {
        Assert.False(AppLanguages.TryParse("ru-RU", out _));
        Assert.False(AppLanguages.TryParse("ua", out _));
        Assert.True(AppLanguages.TryParse(" RU ", out var parsedRu));
        Assert.Equal(AppLanguage.Ru, parsedRu);
        Assert.Equal(AppLanguage.En, AppLanguages.Resolve(null, null, CultureInfo.InvariantCulture));
        Assert.Equal(AppLanguage.En, AppLanguages.Resolve("ru-RU", "ua", CultureInfo.InvariantCulture));
    }

    // ---------------------------------------------------------------- F1 (A2): Damaged/unreadable settings preservation

    [Fact]
    public async Task ChangeLanguage_DoesNotOverwriteCorruptSettingsFile_UntilExplicitFolderChange()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        var corruptContent = """{"version":1,"scanFolders":5}""";
        var originalBytes = Encoding.UTF8.GetBytes(corruptContent);
        File.WriteAllBytes(settingsPath, originalBytes);

        using var fx = new PresentationFixture();
        var folderToAdd = Directory.CreateDirectory(temp.Combine("GamesRoot")).FullName;
        var dependencies = fx.Dependencies with { SettingsStore = new JsonUserSettingsStore(settingsPath) };
        var main = new MainViewModel(dependencies);

        try
        {
            await main.InitializeAsync();
            Assert.Empty(main.Folders.Folders);

            await main.ChangeLanguageAsync(AppLanguage.Uk);

            Assert.Equal(AppLanguage.Uk, UiText.CurrentLanguage);
            Assert.Equal("uk", main.Folders.SavedLanguage);
            Assert.Equal(originalBytes, File.ReadAllBytes(settingsPath));

            // Explicit folder addition writes the file including the chosen language.
            await main.Folders.AddFolderAsync(folderToAdd);

            var reloaded = new JsonUserSettingsStore(settingsPath).Load();
            Assert.Equal(SettingsLoadStatus.Loaded, reloaded.Status);
            Assert.Equal("uk", reloaded.Settings.Language);
            Assert.Equal(new[] { folderToAdd }, reloaded.Settings.ScanFolders);
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    [Fact]
    public async Task ChangeLanguage_DoesNotOverwriteUnreadableSettingsFile_UntilExplicitFolderChange()
    {
        using var temp = new TempDirectory();
        var settingsPath = temp.Combine("settings.json");
        var originalBytes = Encoding.UTF8.GetBytes("""{"version":1,"scanFolders":["D:\\KeepMe"]}""");
        File.WriteAllBytes(settingsPath, originalBytes);

        using var fx = new PresentationFixture();
        var folderToAdd = Directory.CreateDirectory(temp.Combine("NewGames")).FullName;
        var dependencies = fx.Dependencies with { SettingsStore = new JsonUserSettingsStore(settingsPath) };
        var main = new MainViewModel(dependencies);

        try
        {
            // Lock settings.json exclusively during Load so Load returns SettingsLoadStatus.Unreadable.
            using (new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                await main.InitializeAsync();
            }

            Assert.Empty(main.Folders.Folders);

            await main.ChangeLanguageAsync(AppLanguage.Uk);

            Assert.Equal(AppLanguage.Uk, UiText.CurrentLanguage);
            Assert.Equal("uk", main.Folders.SavedLanguage);
            Assert.Equal(originalBytes, File.ReadAllBytes(settingsPath));

            // Explicit folder edit now persists both folder and language.
            await main.Folders.AddFolderAsync(folderToAdd);

            var reloaded = new JsonUserSettingsStore(settingsPath).Load();
            Assert.Equal(SettingsLoadStatus.Loaded, reloaded.Status);
            Assert.Equal("uk", reloaded.Settings.Language);
            Assert.Equal(new[] { folderToAdd }, reloaded.Settings.ScanFolders);
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- F2: JsonUserSettingsStore language resilience

    [Fact]
    public void JsonSettings_PersistsNormalizedLanguage_AndIgnoresNonStringOrUnknownLanguage()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        var store = new JsonUserSettingsStore(path);

        // " RU " serializes as normalized "ru".
        var save = store.Save(new UserSettings { ScanFolders = [@"D:\Epic Games"], Language = " RU " });
        Assert.True(save.Succeeded);
        Assert.Contains("\"language\": \"ru\"", File.ReadAllText(path), StringComparison.Ordinal);

        var loaded = store.Load();
        Assert.Equal(SettingsLoadStatus.Loaded, loaded.Status);
        Assert.Equal("ru", loaded.Settings.Language);
        Assert.Equal(new[] { @"D:\Epic Games" }, loaded.Settings.ScanFolders);

        // Non-string "language":5 keeps folders intact and sets language = null (no FormatException).
        File.WriteAllText(path, """{"version":1,"scanFolders":["E:\\Games"],"language":5}""");
        var numericLang = store.Load();
        Assert.Equal(SettingsLoadStatus.Loaded, numericLang.Status);
        Assert.Null(numericLang.Settings.Language);
        Assert.Equal(new[] { @"E:\Games" }, numericLang.Settings.ScanFolders);

        // Object / array language also ignored safely.
        File.WriteAllText(path, """{"version":1,"scanFolders":["E:\\Games"],"language":{"code":"ru"}}""");
        var objectLang = store.Load();
        Assert.Equal(SettingsLoadStatus.Loaded, objectLang.Status);
        Assert.Null(objectLang.Settings.Language);
        Assert.Equal(new[] { @"E:\Games" }, objectLang.Settings.ScanFolders);

        // Unknown language "de" -> null, folders preserved.
        File.WriteAllText(path, """{"version":1,"scanFolders":["E:\\Games"],"language":"de"}""");
        var unknownLang = store.Load();
        Assert.Equal(SettingsLoadStatus.Loaded, unknownLang.Status);
        Assert.Null(unknownLang.Settings.Language);
        Assert.Equal(new[] { @"E:\Games" }, unknownLang.Settings.ScanFolders);

        // Legacy file without "language" field still loads cleanly as null (auto-detect).
        File.WriteAllText(path, """{"version":1,"scanFolders":["E:\\Games"]}""");
        var legacy = store.Load();
        Assert.Equal(SettingsLoadStatus.Loaded, legacy.Status);
        Assert.Null(legacy.Settings.Language);
        Assert.Equal(new[] { @"E:\Games" }, legacy.Settings.ScanFolders);
    }

    // ---------------------------------------------------------------- F3: Auto language removes "language" from file

    [Fact]
    public async Task AutoLanguage_RemovesLanguageFromFile_AndFallsBackToSystemCulture()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        var gamesDir = Directory.CreateDirectory(temp.Combine("Games")).FullName;
        var store = new JsonUserSettingsStore(path);
        store.Save(new UserSettings { ScanFolders = [gamesDir], Language = "uk" });

        using var fx = new PresentationFixture();
        var dependencies = fx.Dependencies with { SettingsStore = store };
        var main = new MainViewModel(dependencies);

        try
        {
            await main.InitializeAsync();
            Assert.Equal("uk", main.Folders.SavedLanguage);
            Assert.False(main.Folders.IsAutoLanguage);

            await main.ChangeLanguageAsync(null, CultureInfo.GetCultureInfo("ru-RU"));

            Assert.Null(main.Folders.SavedLanguage);
            Assert.True(main.Folders.IsAutoLanguage);
            Assert.Equal(AppLanguage.Ru, UiText.CurrentLanguage);

            var rawJson = File.ReadAllText(path);
            Assert.DoesNotContain("\"language\"", rawJson, StringComparison.Ordinal);

            var reloaded = store.Load();
            Assert.Equal(SettingsLoadStatus.Loaded, reloaded.Status);
            Assert.Null(reloaded.Settings.Language);
            Assert.Equal(new[] { gamesDir }, reloaded.Settings.ScanFolders);
            Assert.Equal(AppLanguage.Ru, AppLanguages.Resolve(null, reloaded.Settings.Language, CultureInfo.GetCultureInfo("ru-RU")));
            Assert.Equal(AppLanguage.Uk, AppLanguages.Resolve(null, reloaded.Settings.Language, CultureInfo.GetCultureInfo("uk-UA")));
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- Localization completeness

    [Theory]
    [InlineData(AppLanguage.En)]
    [InlineData(AppLanguage.Ru)]
    [InlineData(AppLanguage.Uk)]
    public void AllLanguages_ProvideLocalizedNonEmptyTexts(AppLanguage language)
    {
        try
        {
            UiText.SetLanguage(language);

            foreach (var status in Enum.GetValues<GameStatus>())
            {
                var label = UiText.StatusLabel(status);
                Assert.False(string.IsNullOrWhiteSpace(label));
                Assert.NotEqual(status.ToString(), label);
            }

            foreach (var outcome in Enum.GetValues<ImportOutcome>())
            {
                Assert.False(string.IsNullOrWhiteSpace(UiText.ImportOutcomeTitle(outcome)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.ImportOutcomeText(outcome, canUndo: true)));
            }

            foreach (var refusal in Enum.GetValues<ImportRefusalKind>())
            {
                Assert.False(string.IsNullOrWhiteSpace(UiText.ImportRefusalText(refusal)));
            }

            foreach (var refusal in Enum.GetValues<RollbackRefusalKind>())
            {
                Assert.False(string.IsNullOrWhiteSpace(UiText.RollbackRefusalText(refusal)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.RecoveryRefusalText(refusal)));
            }

            foreach (var summary in Enum.GetValues<CleanupSummaryKind>())
            {
                Assert.False(string.IsNullOrWhiteSpace(UiText.CleanupSummaryTitle(summary)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.CleanupSummaryText(summary)));
            }

            foreach (var kind in Enum.GetValues<FileProblemKind>())
            {
                Assert.False(string.IsNullOrWhiteSpace(UiText.FileProblemTitle(kind, 2)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.FileProblemExplanation(kind)));
            }

            Assert.False(string.IsNullOrWhiteSpace(UiText.EmptyFoldersTitle));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ImportSelectedButtonWithCount(3)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.SelectionSummaryWithSize(2, 5L * 1024 * 1024 * 1024)));
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- F5: Exact full-string plural assertions (RU, UK, D3)

    [Theory]
    [InlineData(0, "Отметьте игры, которые нужно добавить в лаунчер.")]
    [InlineData(1, "Выбрано: 1 игра")]
    [InlineData(2, "Выбрано: 2 игры")]
    [InlineData(4, "Выбрано: 4 игры")]
    [InlineData(5, "Выбрано: 5 игр")]
    [InlineData(11, "Выбрано: 11 игр")]
    [InlineData(12, "Выбрано: 12 игр")]
    [InlineData(14, "Выбрано: 14 игр")]
    [InlineData(21, "Выбрано: 21 игра")]
    [InlineData(22, "Выбрано: 22 игры")]
    [InlineData(25, "Выбрано: 25 игр")]
    [InlineData(101, "Выбрано: 101 игра")]
    [InlineData(111, "Выбрано: 111 игр")]
    public void SelectionSummaryWithSize_ExactRussianPlurals(int count, string expected)
    {
        try
        {
            UiText.SetLanguage(AppLanguage.Ru);
            Assert.Equal(expected, UiText.SelectionSummaryWithSize(count, 0));
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    [Theory]
    [InlineData(0, "Позначте ігри, які потрібно додати до лаунчера.")]
    [InlineData(1, "Вибрано: 1 гра")]
    [InlineData(2, "Вибрано: 2 гри")]
    [InlineData(4, "Вибрано: 4 гри")]
    [InlineData(5, "Вибрано: 5 ігор")]
    [InlineData(11, "Вибрано: 11 ігор")]
    [InlineData(12, "Вибрано: 12 ігор")]
    [InlineData(14, "Вибрано: 14 ігор")]
    [InlineData(21, "Вибрано: 21 гра")]
    [InlineData(22, "Вибрано: 22 гри")]
    [InlineData(25, "Вибрано: 25 ігор")]
    [InlineData(101, "Вибрано: 101 гра")]
    [InlineData(111, "Вибрано: 111 ігор")]
    public void SelectionSummaryWithSize_ExactUkrainianPlurals(int count, string expected)
    {
        try
        {
            UiText.SetLanguage(AppLanguage.Uk);
            Assert.Equal(expected, UiText.SelectionSummaryWithSize(count, 0));
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    [Theory]
    [InlineData(AppLanguage.Ru, 1, "из них 1 скрыта фильтром")]
    [InlineData(AppLanguage.Ru, 2, "из них 2 скрыты фильтром")]
    [InlineData(AppLanguage.Ru, 4, "из них 4 скрыты фильтром")]
    [InlineData(AppLanguage.Ru, 5, "из них 5 скрыто фильтром")]
    [InlineData(AppLanguage.Ru, 11, "из них 11 скрыто фильтром")]
    [InlineData(AppLanguage.Ru, 21, "из них 21 скрыта фильтром")]
    [InlineData(AppLanguage.Ru, 101, "из них 101 скрыта фильтром")]
    [InlineData(AppLanguage.Uk, 1, "з них 1 прихована фільтром")]
    [InlineData(AppLanguage.Uk, 2, "з них 2 приховані фільтром")]
    [InlineData(AppLanguage.Uk, 4, "з них 4 приховані фільтром")]
    [InlineData(AppLanguage.Uk, 5, "з них 5 приховано фільтром")]
    [InlineData(AppLanguage.Uk, 11, "з них 11 приховано фільтром")]
    [InlineData(AppLanguage.Uk, 21, "з них 21 прихована фільтром")]
    [InlineData(AppLanguage.Uk, 101, "з них 101 прихована фільтром")]
    [InlineData(AppLanguage.En, 1, "1 of them hidden by the filter")]
    [InlineData(AppLanguage.En, 5, "5 of them hidden by the filter")]
    public void HiddenByFilterText_ExactPluralsAcrossAllLanguages(AppLanguage language, int count, string expected)
    {
        try
        {
            UiText.SetLanguage(language);
            Assert.Equal(expected, UiText.HiddenByFilterText(count));
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- F6: Language switch preserves selection & refreshes game/history strings

    [Fact]
    public async Task ChangeLanguageAsync_PreservesPartialSelection_AndUpdatesGameAndHistoryStrings()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        fx.Import.CreateThirdGame();
        var main = await fx.CreateReadyMainAsync();

        // Import Third game so History has an entry, leaving First and Second Ready.
        foreach (var g in main.Scan.Games)
        {
            g.IsSelected = g.Directory.EndsWith("Third", StringComparison.OrdinalIgnoreCase);
        }

        await main.ImportFlow.StartAsync();
        await main.ImportFlow.ConfirmAsync();
        main.ImportFlow.CloseCommand.Execute(null);

        var readyGames = main.Scan.Games.Where(g => g.Status == GameStatus.Ready).ToList();
        Assert.Equal(2, readyGames.Count);
        readyGames[0].IsSelected = true;
        readyGames[1].IsSelected = false;
        var uncheckedDir = readyGames[1].Directory;

        Assert.NotEmpty(main.History.Items);

        try
        {
            await main.ChangeLanguageAsync(AppLanguage.Ru);

            Assert.Equal(AppLanguage.Ru, UiText.CurrentLanguage);
            Assert.Equal("ru", main.Folders.SavedLanguage);
            Assert.Equal("ru", main.Dependencies.SettingsStore.Load().Settings.Language);

            var refreshedReady = main.Scan.Games.Where(g => g.Status == GameStatus.Ready).ToList();
            Assert.Equal(2, refreshedReady.Count);
            Assert.False(refreshedReady.Single(g => g.Directory == uncheckedDir).IsSelected);
            Assert.True(refreshedReady.Single(g => g.Directory != uncheckedDir).IsSelected);
            Assert.Equal("Готова к импорту", refreshedReady[0].StatusLabel);
            Assert.Equal("ГОТОВО", main.StatusLine);
            Assert.Equal("Импортировать (1)", main.ImportButtonText);

            var historyItem = main.History.Items[0];
            Assert.StartsWith("Импорт · ", historyItem.Title, StringComparison.Ordinal);
            Assert.Equal("Завершён", historyItem.OutcomeText);
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- F7: Refusal during Busy / open operation panel + save failure notification

    [Fact]
    public async Task ChangeLanguageAsync_RefusedWhenBusyOrOperationOpen_AndNotifiesOnSaveFailure()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        var savesBefore = fx.Store.SaveCount;

        try
        {
            // Busy blocks language change.
            using (main.Busy.TryBegin("Testing"))
            {
                Assert.False(main.CanChangeLanguage);
                await main.ChangeLanguageAsync(AppLanguage.Ru);
                Assert.Equal(AppLanguage.En, UiText.CurrentLanguage);
                Assert.Equal(savesBefore, fx.Store.SaveCount);
            }

            // Open operation panel blocks language change.
            await main.ImportFlow.StartAsync();
            Assert.True(main.IsOperationActive);
            Assert.False(main.CanChangeLanguage);
            await main.ChangeLanguageAsync(AppLanguage.Uk);
            Assert.Equal(AppLanguage.En, UiText.CurrentLanguage);
            Assert.Equal(savesBefore, fx.Store.SaveCount);
            main.ImportFlow.CancelCommand.Execute(null);
            Assert.False(main.IsOperationActive);

            // Save failure adds a SettingsSaveFailed notification (Brief 2 item 6).
            fx.Store.SaveResult = new SettingsSaveResult(false, "Disk full");
            var notificationsBefore = main.Notifications.Items.Count;
            await main.ChangeLanguageAsync(AppLanguage.Ru);
            Assert.Equal(notificationsBefore + 1, main.Notifications.Items.Count);
            Assert.Equal(UiText.SettingsSaveFailed("Disk full").Title, main.Notifications.Items[^1].Title);
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- F8 (D2): Ready-only bulk select & filter + uncheck-one safety

    [Fact]
    public async Task SelectAllReady_AndReadyFilter_OnlyTargetReadyStatus_AndUncheckingOneKeepsOthers()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateThirdGame();
        fx.Import.CreateSecondGame();
        fx.Import.AddReplaceableSecondGameEntry();

        var main = await fx.CreateReadyMainAsync();
        var scan = main.Scan;

        var readyGames = scan.Games.Where(g => g.Status == GameStatus.Ready).ToList();
        var replaceable = scan.Games.Single(g => g.Status == GameStatus.ConflictReplaceable);
        Assert.Equal(2, readyGames.Count);
        Assert.Equal(2, scan.ReadyCount);

        // Ready filter hides ConflictReplaceable.
        scan.SetFilter(GameFilterKind.Ready);
        Assert.Equal(2, scan.FilteredGames.Count);
        Assert.All(scan.FilteredGames, g => Assert.Equal(GameStatus.Ready, g.Status));
        Assert.DoesNotContain(replaceable, scan.FilteredGames);
        scan.ResetFilters();

        // SetAllReadySelected(true) checks Ready games and leaves ConflictReplaceable unchecked.
        scan.SetAllReadySelected(false);
        replaceable.IsSelected = false;
        scan.SetAllReadySelected(true);
        Assert.All(readyGames, g => Assert.True(g.IsSelected));
        Assert.False(replaceable.IsSelected);
        Assert.True(scan.AreAllReadySelected);

        // Unchecking one ready game leaves the second ready game checked (A1).
        readyGames[0].IsSelected = false;
        Assert.False(scan.AreAllReadySelected);
        Assert.True(readyGames[1].IsSelected);

        // Unchecking all ready leaves a manually checked replaceable game untouched.
        replaceable.IsSelected = true;
        scan.SetAllReadySelected(false);
        Assert.All(readyGames, g => Assert.False(g.IsSelected));
        Assert.True(replaceable.IsSelected);
    }

    // ---------------------------------------------------------------- F9 (D3): Hidden selected count when search hides checked game

    [Fact]
    public async Task SearchHidingSelectedGame_KeepsSelectedCount_AndReportsHiddenSelectedCount()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame("AlphaGame");
        fx.Import.CreateSecondGame("BetaGame");
        var main = await fx.CreateReadyMainAsync();

        Assert.Equal(2, main.SelectedCount);
        Assert.Equal(0, main.HiddenSelectedCount);
        Assert.False(main.HasHiddenSelected);
        Assert.Null(main.HiddenSelectedText);

        main.Scan.SearchQuery = "Alpha";

        Assert.Single(main.Scan.FilteredGames);
        Assert.Equal(2, main.SelectedCount);
        Assert.Equal(1, main.HiddenSelectedCount);
        Assert.True(main.HasHiddenSelected);
        Assert.Equal(UiText.HiddenByFilterText(1), main.HiddenSelectedText);

        main.Scan.ResetFilters();
        Assert.Equal(0, main.HiddenSelectedCount);
        Assert.Null(main.HiddenSelectedText);
    }

    // ---------------------------------------------------------------- F10: Search case, trim, Cyrillic title, path substring

    [Fact]
    public async Task Search_HandlesCaseTrimmingCyrillicAndPathSubstring()
    {
        using var fx = new PresentationFixture();
        // Uncataloged game in Cyrillic folder -> Title is "Ведьмак 3".
        var cyrillicManifest = ScanFixture.GameManifest(withCatalogIds: false).WithCatalogIds("ns-cyr", "item-cyr", "app-cyr");
        fx.Import.Scan.CreateGame("Ведьмак 3", cyrillicManifest, ScanFixture.Guid1);
        // Cataloged game "Second Game" inside a distinct path subdir -> tests title AND path matching.
        fx.Import.CreateSecondGame(@"special-subdir\FolderTwo");
        var main = await fx.CreateReadyMainAsync();
        var scan = main.Scan;

        Assert.Equal(2, scan.FilteredGames.Count);

        // Case-insensitive match on title.
        scan.SearchQuery = "SECOND GAME";
        Assert.Single(scan.FilteredGames);
        Assert.Equal("Second Game", scan.FilteredGames[0].Title);

        // Leading and trailing spaces trimmed.
        scan.SearchQuery = "   second game   ";
        Assert.Single(scan.FilteredGames);
        Assert.Equal("Second Game", scan.FilteredGames[0].Title);

        // Cyrillic title match (case-insensitive).
        scan.SearchQuery = "ведьмак";
        Assert.Single(scan.FilteredGames);
        Assert.Equal("Ведьмак 3", scan.FilteredGames[0].Title);

        // Path substring match (not in Title).
        scan.SearchQuery = "special-subdir";
        Assert.Single(scan.FilteredGames);
        Assert.Contains("special-subdir", scan.FilteredGames[0].Directory, StringComparison.OrdinalIgnoreCase);

        scan.ResetFilters();
        Assert.Equal(2, scan.FilteredGames.Count);
    }

    // ---------------------------------------------------------------- Brief 2 item 1 (D4): Issues filter excludes ConflictReplaceable

    [Fact]
    public async Task IssuesFilter_ExcludesConflictReplaceable_AndMatchesIsProblem()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        fx.Import.AddReplaceableSecondGameEntry();

        var main = await fx.CreateReadyMainAsync();
        var scan = main.Scan;

        Assert.Equal(2, scan.TotalCount);
        Assert.Equal(1, scan.ReadyCount);
        Assert.Equal(0, scan.IssuesCount);

        var replaceable = scan.Games.Single(g => g.Status == GameStatus.ConflictReplaceable);
        Assert.False(replaceable.IsProblem);

        scan.SetFilter(GameFilterKind.Issues);
        Assert.Empty(scan.FilteredGames);

        scan.SetFilter(GameFilterKind.All);
        Assert.Contains(replaceable, scan.FilteredGames);
    }

    // ---------------------------------------------------------------- Brief 2 item 2 (D5): UA short label, uk storage code

    [Fact]
    public void UkrainianButtonLabel_UsesUA_WhileCodeRemainsUk()
    {
        try
        {
            UiText.SetLanguage(AppLanguage.Uk);
            Assert.Equal("UA", UiText.LanguageMenuButtonText(isAuto: false, AppLanguage.Uk));
            Assert.Contains("UA", UiText.LanguageMenuButtonText(isAuto: true, AppLanguage.Uk), StringComparison.Ordinal);
            Assert.Equal("uk", AppLanguages.ToCode(AppLanguage.Uk));
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- Brief 2 item 4: SaveLanguageAsync before LoadAsync does not write

    [Fact]
    public async Task SaveLanguageAsync_BeforeLoadAsync_DoesNotCallStoreSave()
    {
        using var fx = new PresentationFixture();
        var main = fx.CreateMain();
        Assert.False(main.Folders.IsLoaded);
        Assert.Equal(0, fx.Store.SaveCount);

        await main.Folders.SaveLanguageAsync(AppLanguage.Uk);

        Assert.Equal("uk", main.Folders.SavedLanguage);
        Assert.Equal(0, fx.Store.SaveCount);
    }

    // ---------------------------------------------------------------- Brief 2 item 5: Busy lock during ChangeLanguageAsync

    [Fact]
    public async Task ChangeLanguageAsync_HoldsBusyLockWhileSaving_AndBlocksConcurrentSwitch()
    {
        using var fx = new PresentationFixture();
        var blockingStore = new BlockingSettingsStore(fx.GamesDir);
        var dependencies = fx.Dependencies with { SettingsStore = blockingStore };
        var main = new MainViewModel(dependencies);

        try
        {
            await main.InitializeAsync();
            Assert.Equal(AppLanguage.En, UiText.CurrentLanguage);

            var switchTask = main.ChangeLanguageAsync(AppLanguage.Ru);
            await blockingStore.SaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            Assert.True(main.IsBusy);
            Assert.False(main.CanChangeLanguage);

            // Second language switch while busy must be ignored.
            await main.ChangeLanguageAsync(AppLanguage.Uk);
            Assert.Equal(AppLanguage.Ru, UiText.CurrentLanguage);

            blockingStore.ReleaseSave.SetResult(SettingsSaveResult.Success);
            await switchTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            Assert.False(main.IsBusy);
            Assert.True(main.CanChangeLanguage);
            Assert.Equal(AppLanguage.Ru, UiText.CurrentLanguage);
        }
        finally
        {
            blockingStore.ReleaseSave.TrySetResult(SettingsSaveResult.Success);
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    private sealed class BlockingSettingsStore(string initialFolder) : IUserSettingsStore
    {
        private UserSettings _stored = new() { ScanFolders = [initialFolder] };

        public TaskCompletionSource SaveStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<SettingsSaveResult> ReleaseSave { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public SettingsLoadResult Load() => new(_stored, SettingsLoadStatus.Loaded);

        public SettingsSaveResult Save(UserSettings settings)
        {
            SaveStarted.TrySetResult();
            var result = ReleaseSave.Task.GetAwaiter().GetResult();
            if (result.Succeeded)
            {
                _stored = settings;
            }

            return result;
        }
    }

    // ---------------------------------------------------------------- Brief 3 A2: FormatAddedReplacingNested singular only for count == 1

    [Theory]
    [InlineData(AppLanguage.Ru, 1, "Вложенная папка (", "убрана из списка")]
    [InlineData(AppLanguage.Ru, 2, "Вложенные папки (2:", "убраны из списка")]
    [InlineData(AppLanguage.Ru, 5, "Вложенные папки (5:", "убраны из списка")]
    [InlineData(AppLanguage.Ru, 21, "Вложенные папки (21:", "убраны из списка")]
    [InlineData(AppLanguage.Uk, 1, "Вкладену теку (", "вона все одно")]
    [InlineData(AppLanguage.Uk, 2, "Вкладені теки (2:", "вони все одно")]
    [InlineData(AppLanguage.Uk, 5, "Вкладені теки (5:", "вони все одно")]
    [InlineData(AppLanguage.Uk, 21, "Вкладені теки (21:", "вони все одно")]
    public void FolderAddMessage_AddedReplacingNested_UsesSingularOnlyForOne(
        AppLanguage language,
        int removedCount,
        string expectedPrefix,
        string expectedAgreement)
    {
        var removed = Enumerable.Range(1, removedCount).Select(i => $@"D:\Games\Sub{i}").ToList();
        try
        {
            UiText.SetLanguage(language);
            var text = UiText.FolderAddMessage(FolderAddOutcome.AddedReplacingNested, @"D:\Games", null, removed);
            Assert.Contains(expectedPrefix, text, StringComparison.Ordinal);
            Assert.Contains(expectedAgreement, text, StringComparison.Ordinal);
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- Brief 3 U2/U3: Ukrainian terminology and typography guard

    [Fact]
    public void UkrainianTexts_SatisfyTerminologyAndTypographyGuards()
    {
        var forbiddenSubstrings = new[]
        {
            "деталі",
            "деталей",
            "деталях",
            "обрати",
            "обран",
            "оберіт",
            "запускач",
            "читабельн",
            "непередбачуван",
            "перенес",
            "\u02BC",
        };
        var forbiddenRecycleBinDirection = new Regex(@"[ув]\s+Кошик(?!у)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        var violations = new List<string>();

        void CheckText(string source, string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            foreach (var bad in forbiddenSubstrings)
            {
                if (value.Contains(bad, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{source}: contains '{bad}' -> \"{value}\"");
                }
            }

            if (forbiddenRecycleBinDirection.IsMatch(value))
            {
                violations.Add($"{source}: wrong Recycle Bin preposition -> \"{value}\"");
            }
        }

        void CheckResult(string source, object? result)
        {
            switch (result)
            {
                case string s:
                    CheckText(source, s);
                    break;
                case Notification n:
                    CheckText(source + ".Title", n.Title);
                    CheckText(source + ".Message", n.Message);
                    break;
            }
        }

        try
        {
            UiText.SetLanguage(AppLanguage.Uk);

            var flags = BindingFlags.Public | BindingFlags.Static;

            foreach (var prop in typeof(UiText).GetProperties(flags))
            {
                if (prop.PropertyType == typeof(string) || prop.PropertyType == typeof(Notification))
                {
                    CheckResult(prop.Name, prop.GetValue(null));
                }
            }

            foreach (var method in typeof(UiText).GetMethods(flags))
            {
                if (method.IsSpecialName)
                {
                    continue;
                }

                if (method.ReturnType != typeof(string) && method.ReturnType != typeof(Notification))
                {
                    continue;
                }

                var parameters = method.GetParameters();
                var argSets = BuildSampleArgumentSets(parameters);
                if (argSets is null)
                {
                    continue;
                }

                foreach (var args in argSets)
                {
                    var label = $"{method.Name}({string.Join(", ", args.Select(a => a?.ToString() ?? "null"))})";
                    CheckResult(label, method.Invoke(null, args));
                }
            }
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }

        Assert.True(violations.Count == 0, "Ukrainian localization guard violations:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static IReadOnlyList<object?[]>? BuildSampleArgumentSets(ParameterInfo[] parameters)
    {
        var intParamCount = parameters.Count(p => p.ParameterType == typeof(int));
        var perParamValues = new List<object?[]>(parameters.Length);

        foreach (var p in parameters)
        {
            var values = GetSampleValuesForType(p.ParameterType, expandInt: intParamCount == 1);
            if (values is null)
            {
                return null;
            }

            perParamValues.Add(values);
        }

        // Cartesian product across parameter sample sets.
        List<object?[]> combinations = [[]];
        foreach (var values in perParamValues)
        {
            var next = new List<object?[]>(combinations.Count * values.Length);
            foreach (var prefix in combinations)
            {
                foreach (var v in values)
                {
                    var row = new object?[prefix.Length + 1];
                    Array.Copy(prefix, row, prefix.Length);
                    row[prefix.Length] = v;
                    next.Add(row);
                }
            }

            combinations = next;
        }

        return combinations;
    }

    private static object?[]? GetSampleValuesForType(Type type, bool expandInt)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null)
        {
            if (underlying.IsEnum)
            {
                var enumValues = Enum.GetValues(underlying).Cast<object?>().ToList();
                enumValues.Add(null);
                return [.. enumValues];
            }

            return null;
        }

        if (type.IsEnum)
        {
            return [.. Enum.GetValues(type).Cast<object?>()];
        }

        if (type == typeof(bool))
        {
            return [false, true];
        }

        if (type == typeof(int))
        {
            return expandInt ? [1, 5] : [2];
        }

        if (type == typeof(long))
        {
            return [2048L];
        }

        if (type == typeof(string))
        {
            return ["Sample"];
        }

        if (type == typeof(string[]))
        {
            return [new[] { "Sample" }];
        }

        if (type == typeof(DateTime))
        {
            return [new DateTime(2026, 12, 8, 12, 0, 0)];
        }

        if (type == typeof(Exception))
        {
            return [new InvalidOperationException("Sample")];
        }

        if (type == typeof(IReadOnlyList<string>) || type == typeof(IReadOnlyCollection<string>) || type == typeof(IEnumerable<string>))
        {
            return [new[] { "Sample" }];
        }

        if (type == typeof(IReadOnlyCollection<RollbackActionStatus>))
        {
            return
            [
                Array.Empty<RollbackActionStatus>(),
                new[] { RollbackActionStatus.Planned },
                new[] { RollbackActionStatus.Done },
                new[] { RollbackActionStatus.Failed },
            ];
        }

        if (type == typeof(PathIssue))
        {
            return [new PathIssue(@"X:\Sample", "sample")];
        }

        if (type == typeof(IReadOnlyList<PathIssue>))
        {
            return [new[] { new PathIssue(@"X:\Sample", "sample") }];
        }

        if (type == typeof(ScanProgress))
        {
            return
            [
                new ScanProgress(ScanPhase.Discovering, @"X:\Sample", 2, 1, 0),
                new ScanProgress(ScanPhase.Analyzing, @"X:\Sample", 2, 1, 1),
            ];
        }

        if (type == typeof(ImportProgress))
        {
            return
            [
                new ImportProgress(ImportPhase.WritingGame) { Title = "Sample", GameNumber = 1, GameCount = 2, Step = ImportStep.RecycleReplacedEntry },
                new ImportProgress(ImportPhase.WritingGame) { Title = "Sample", GameNumber = 1, GameCount = 2 },
                new ImportProgress(ImportPhase.UndoingGame) { Title = "Sample", GameNumber = 1, GameCount = 2 },
                new ImportProgress(ImportPhase.Finishing),
            ];
        }

        if (type == typeof(RollbackProgress))
        {
            return
            [
                new RollbackProgress(RollbackPhase.Checking),
                new RollbackProgress(RollbackPhase.UndoingGame) { Title = "Sample", GameNumber = 1, GameCount = 2, Action = RollbackActionKind.RecycleEntry },
            ];
        }

        if (type == typeof(CleanupProgress))
        {
            return
            [
                new CleanupProgress(CleanupPhase.Checking),
                new CleanupProgress(CleanupPhase.CheckingFolder) { Path = @"X:\Old", FolderNumber = 1, FolderCount = 2 },
                new CleanupProgress(CleanupPhase.MovingFolderToRecycleBin) { Path = @"X:\Old", FolderNumber = 1, FolderCount = 2 },
            ];
        }

        if (type == typeof(LauncherCloseResult))
        {
            return [.. Enum.GetValues<LauncherCloseStatus>().Select(s => (object?)new LauncherCloseResult(s, []))];
        }

        return null;
    }
}
