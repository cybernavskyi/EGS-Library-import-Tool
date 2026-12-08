using System.Text.RegularExpressions;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

/// <summary>The window logic with the new launcher (eglv2), and with no launcher found.</summary>
public sealed class Eglv2PresentationTests
{
    private const string D8Ru = "Запустите лаунчер (если открыт — выйдите через значок у часов и откройте снова), игры появятся сами.";

    private static void UseEglv2(PresentationFixture fx, params string[] lines)
    {
        fx.Import.Scan.MoveEoshRegistryAway();
        fx.Import.Scan.UseEglv2(lines);
    }

    private static T InLanguage<T>(AppLanguage language, Func<T> read)
    {
        try
        {
            UiText.SetLanguage(language);
            return read();
        }
        finally
        {
            UiText.SetLanguage(AppLanguage.En);
        }
    }

    // ---------------------------------------------------------------- Game items

    [Fact]
    public void LauncherNotFoundGame_IsShownAsNotImportable()
    {
        var item = new GameItemViewModel(TestGames.Make(GameStatus.LauncherNotFound), LauncherKind.None);

        Assert.Equal(GameStatus.LauncherNotFound, item.Status);
        Assert.False(item.CanImport);
        Assert.False(item.IsSelected);
        Assert.True(item.IsProblem);
        Assert.Equal("Launcher not found", item.StatusLabel);
        Assert.Contains("wasn't found", item.StatusExplanation, StringComparison.Ordinal);
        Assert.Contains("Install Epic Games Launcher", item.WhatYouCanDo, StringComparison.Ordinal);
        item.IsSelected = true;
        Assert.False(item.IsSelected);
    }

    [Theory]
    [InlineData(GameStatus.Ready)]
    [InlineData(GameStatus.AlreadyRegistered)]
    [InlineData(GameStatus.IncompleteFiles)]
    [InlineData(GameStatus.Unidentified)]
    [InlineData(GameStatus.LauncherNotFound)]
    public void TheItemShowsTheScansStatus_WithoutItsOwnMapping(GameStatus status)
    {
        // The scan decides "launcher not found"; the window only shows the status it gets.
        Assert.Equal(status, new GameItemViewModel(TestGames.Make(status), LauncherKind.None).Status);
    }

    [Fact]
    public void PendingGame_IsNotAProblem_AndCountsAsInTheLauncher()
    {
        var item = new GameItemViewModel(TestGames.Make(GameStatus.PendingLauncherImport), LauncherKind.Eglv2);

        Assert.False(item.CanImport);
        Assert.False(item.IsSelected);
        Assert.False(item.IsProblem);
        Assert.True(item.IsPendingInLauncher);
        Assert.True(item.IsInLauncherOrPending);
        Assert.False(item.IsAlreadyRegistered);
        Assert.Equal(UiText.Eglv2LauncherStartHint, item.WhatYouCanDo);
        Assert.Equal(LauncherKind.Eglv2, item.Launcher);
    }

    [Fact]
    public void Eglv2_ReadyAndConflictTexts_TalkAboutTheNewLauncher()
    {
        var ready = new GameItemViewModel(TestGames.Make(GameStatus.Ready), LauncherKind.Eglv2);
        var conflict = new GameItemViewModel(TestGames.Make(GameStatus.ConflictBlocked), LauncherKind.Eglv2);
        var eoshConflict = new GameItemViewModel(TestGames.Make(GameStatus.ConflictBlocked), LauncherKind.Eosh);

        Assert.True(ready.CanImport);
        Assert.Contains("next start", ready.WhatYouCanDo, StringComparison.Ordinal);
        Assert.Contains("never replaces", conflict.StatusExplanation, StringComparison.Ordinal);
        Assert.NotEqual(eoshConflict.StatusExplanation, conflict.StatusExplanation);
        Assert.NotEqual(eoshConflict.WhatYouCanDo, conflict.WhatYouCanDo);
        Assert.Equal(eoshConflict.StatusLabel, conflict.StatusLabel);
    }

    // ---------------------------------------------------------------- Window with the new launcher

    [Fact]
    public async Task Eglv2_ImportFromTheWindow_ShowsTheStartHint_AndTheUndoText()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        Assert.True(main.CanImport);
        Assert.Equal(GameStatus.Ready, Assert.Single(main.Scan.Games).Status);
        Assert.Equal(LauncherKind.Eglv2, main.Scan.Games[0].Launcher);
        var flow = main.ImportFlow;

        await flow.StartCommand.ExecuteAsync();
        await flow.ConfirmCommand.ExecuteAsync();

        var result = Assert.IsType<ImportResult>(flow.Result);
        Assert.Equal(ImportOutcome.Completed, result.Outcome);
        Assert.Equal(LauncherKind.Eglv2, result.Launcher);
        Assert.Equal(UiText.Eglv2LauncherStartHint, flow.LauncherHint);
        Assert.Equal(UiText.UndoThisImportTextFor(LauncherKind.Eglv2), flow.UndoText);
        Assert.NotEqual(UiText.UndoThisImportText, flow.UndoText);
        Assert.True(File.Exists(Path.Combine(fx.Import.Scan.ManifestsDir(), ScanFixture.Guid1 + ".item")));

        // Searched again: the game now waits for the launcher; nothing is offered for import.
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(GameStatus.PendingLauncherImport, game.Status);
        Assert.Equal(1, main.Scan.RegisteredCount);
        Assert.Equal(0, main.Scan.IssuesCount);
        Assert.False(main.CanImport);
        Assert.Contains(main.Scan.Notices, n => n.Title == UiText.PendingLauncherImportNotice(1).Title);
    }

    [Fact]
    public async Task Eglv2_UndoBeforeTheLauncherStarts_RemovesThePreparedFiles()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        var flow = main.RollbackFlow;

        await main.UndoLatestImportCommand.ExecuteAsync();

        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        Assert.Equal(UiText.RollbackConfirmTextFor(LauncherKind.Eglv2), flow.StatusText);
        var entry = Assert.Single(Assert.Single(flow.PlannedGames).Actions, a => a.Kind == RollbackActionKind.RecycleEntry);
        Assert.Equal(UiText.RollbackActionText(RollbackActionKind.RecycleEntry, LauncherKind.Eglv2), entry.Text);

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(RollbackOutcome.Completed, flow.Result!.Outcome);
        Assert.False(File.Exists(Path.Combine(fx.Import.Scan.ManifestsDir(), ScanFixture.Guid1 + ".item")));
        Assert.Equal(GameStatus.Ready, Assert.Single(main.Scan.Games).Status);
        Assert.True(main.CanImport);
    }

    [Fact]
    public async Task Eglv2_UndoAfterTheLauncherTookTheGame_IsRefusedWithTheHonestText()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        var dir = fx.Import.CreateFirstGame();
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        Eglv2ImportTests.LauncherTakes(fx.Import, ScanFixture.Guid1, dir);
        var flow = main.RollbackFlow;

        await main.UndoLatestImportCommand.ExecuteAsync();

        Assert.Equal(RollbackFlowState.Refused, flow.State);
        Assert.Equal(RollbackRefusalKind.AlreadyInLauncher, flow.RefusalKind);
        Assert.Equal(UiText.RollbackRefusalText(RollbackRefusalKind.AlreadyInLauncher), flow.RefusalText);
        Assert.Contains("delete its files", flow.RefusalText, StringComparison.Ordinal);
        Assert.Empty(fx.Import.RecycleBin.Recycled);
    }

    [Fact]
    public async Task Eglv2_UndoWhenTheLauncherTookOneOfTwoGames_UndoesTheOther_AndNamesTheTakenOne()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        var first = fx.Import.CreateFirstGame();
        var second = fx.Import.CreateSecondGame();
        var main = await fx.CreateReadyMainAsync();
        Assert.Equal(2, main.SelectedCount);
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        Eglv2ImportTests.LauncherTakes(fx.Import, ScanFixture.Guid2, second, "ns-two", "item-two", "app-two");
        var flow = main.RollbackFlow;

        await main.UndoLatestImportCommand.ExecuteAsync();

        Assert.Equal(RollbackFlowState.Confirming, flow.State);
        Assert.Contains(UiText.RollbackConfirmTextFor(LauncherKind.Eglv2), flow.StatusText, StringComparison.Ordinal);
        Assert.Contains("Already added by the launcher, so not undone: Second Game.", flow.StatusText, StringComparison.Ordinal);

        await flow.ConfirmCommand.ExecuteAsync();

        Assert.Equal(RollbackOutcome.Completed, flow.Result!.Outcome);
        Assert.Contains("Already added by the launcher, so not undone: Second Game.", flow.StatusText, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(fx.Import.Scan.ManifestsDir(), ScanFixture.Guid1 + ".item")));
        Assert.False(File.Exists(Path.Combine(first, ".egstore", ScanFixture.Guid1 + ".mancpn")));
        Assert.True(File.Exists(Path.Combine(second, ".egstore", ScanFixture.Guid2 + ".mancpn")));
    }

    [Fact]
    public async Task Eglv2_ClosingTheLauncherFromTheWindow_KeepsACopyOfItsListFirst()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        var list = File.ReadAllBytes(fx.Import.Scan.InstallationsPath());
        var main = await fx.CreateReadyMainAsync();
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.Launcher.RefreshAsync();
        main.Launcher.RequestClose();

        await main.Launcher.ConfirmCloseCommand.ExecuteAsync();

        Assert.Equal(1, fx.Launcher.CloseCalls);
        var folder = Path.Combine(fx.Import.BackupRoot, "launcher-close-20261002-120000");
        Assert.Equal(list, File.ReadAllBytes(Path.Combine(folder, "installations.jsonl")));
        Assert.Contains(folder, main.Launcher.CloseResult!.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Eglv2_ListCannotBeCopied_TheLauncherIsNotClosed()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        var main = await fx.CreateReadyMainAsync();
        File.WriteAllText(fx.Import.BackupRoot, "a file where the backup folder should be");
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.Launcher.RefreshAsync();
        main.Launcher.RequestClose();

        await main.Launcher.ConfirmCloseCommand.ExecuteAsync();

        Assert.Equal(0, fx.Launcher.CloseCalls);
        Assert.Equal(LauncherCloseStatus.Failed, main.Launcher.LastCloseStatus);
        Assert.Equal(UiText.LauncherListBackupFailed("x", null).Title, main.Launcher.CloseResult!.Title);
    }

    [Fact]
    public async Task Eglv2_UnreadableList_BlocksImport_WithItsOwnNotice()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        File.AppendAllText(fx.Import.Scan.InstallationsPath(), "{broken\n");
        fx.Import.CreateFirstGame();

        var main = await fx.CreateReadyMainAsync();

        Assert.Equal(ImportBlocker.RegistryUnavailable, main.ImportBlocker);
        Assert.False(main.CanImport);
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(GameStatus.LauncherListUnavailable, game.Status);
        Assert.True(game.IsProblem);
        var notice = Assert.Single(main.Scan.Notices, n => n.Message == UiText.Eglv2ListUnavailableNotice(string.Empty, null).Message);
        Assert.Equal(NotificationSeverity.Error, notice.Severity);
        Assert.Contains("Start Epic Games Launcher, close it", notice.Message, StringComparison.Ordinal);

        // Not the old launcher's advice ("has been launched at least once").
        Assert.DoesNotContain(main.Scan.Notices, n => n.Message == UiText.RegistryUnavailableNotice(string.Empty).Message);
    }

    [Fact]
    public async Task Eglv2_WithoutTheOldCatalog_ShowsAnInfoNotice_NotAnError()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        File.Move(fx.Import.Paths.CatalogCachePath, fx.Import.Paths.CatalogCachePath + ".away");
        fx.Import.CreateFirstGame();

        var main = await fx.CreateReadyMainAsync();

        var notice = Assert.Single(main.Scan.Notices, n => n.Title == UiText.Eglv2CatalogNotice(Core.Catalog.CatalogState.NotFound, null, string.Empty).Title);
        Assert.Equal(NotificationSeverity.Info, notice.Severity);
        // Without the catalog add-ons are not detected at all (not "shown as found on disk").
        Assert.Contains("add-ons (DLC) aren't detected at all", notice.Message, StringComparison.Ordinal);
        Assert.True(main.CanImport);
    }

    [Fact]
    public async Task Eglv2_UnreadableWaitingItem_IsAWarning_OtherGamesStillImport()
    {
        using var fx = new PresentationFixture();
        UseEglv2(fx);
        Directory.CreateDirectory(fx.Import.Scan.ManifestsDir());
        File.WriteAllText(Path.Combine(fx.Import.Scan.ManifestsDir(), "ABABABABABABABABABABABABABABABAB.item"), "garbage");
        fx.Import.CreateFirstGame();

        var main = await fx.CreateReadyMainAsync();

        var notice = Assert.Single(main.Scan.Notices, n => n.Title == UiText.Eglv2UnreadableItemsNotice([]).Title);
        Assert.Equal(NotificationSeverity.Warning, notice.Severity);
        Assert.True(main.CanImport);
    }

    [Fact]
    public async Task NoLauncherFound_TheGameIsNotShownAsReady_AndImportIsBlocked()
    {
        using var fx = new PresentationFixture();
        fx.Import.Scan.MoveEoshRegistryAway();
        fx.Import.CreateFirstGame();

        var main = await fx.CreateReadyMainAsync();

        Assert.Equal(ImportBlocker.RegistryUnavailable, main.ImportBlocker);
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(GameStatus.LauncherNotFound, game.Status);
        Assert.Equal("Launcher not found", game.StatusLabel);
        Assert.False(game.CanImport);
        Assert.True(game.IsProblem);
        Assert.Equal(0, main.Scan.ReadyCount);
        Assert.Equal(0, main.SelectedCount);
    }

    // ---------------------------------------------------------------- Texts in three languages

    public static TheoryData<AppLanguage> Languages() => new(AppLanguage.En, AppLanguage.Ru, AppLanguage.Uk);

    private static IReadOnlyList<string> NewTexts() =>
    [
        UiText.Eglv2LauncherStartHint,
        UiText.LauncherStartHintFor(LauncherKind.Eglv2),
        UiText.StatusLabel(GameStatus.PendingLauncherImport),
        UiText.StatusExplanation(GameStatus.PendingLauncherImport),
        UiText.StatusAction(GameStatus.PendingLauncherImport),
        UiText.StatusLabel(GameStatus.LauncherListUnavailable),
        UiText.StatusExplanation(GameStatus.LauncherListUnavailable),
        UiText.StatusAction(GameStatus.LauncherListUnavailable),
        UiText.StatusLabel(GameStatus.LauncherNotFound),
        UiText.StatusExplanation(GameStatus.LauncherNotFound),
        UiText.StatusAction(GameStatus.LauncherNotFound),
        UiText.StatusExplanation(GameStatus.ConflictBlocked, MancpnState.Missing, LauncherKind.Eglv2),
        UiText.StatusAction(GameStatus.ConflictBlocked, MancpnState.Missing, LauncherKind.Eglv2),
        UiText.StatusAction(GameStatus.Ready, MancpnState.Missing, LauncherKind.Eglv2),
        UiText.StatusAction(GameStatus.Unidentified, MancpnState.Missing, LauncherKind.Eglv2),
        UiText.Eglv2ListUnavailableNotice("list", "error").Title,
        UiText.Eglv2ListUnavailableNotice("list", "error").Message,
        UiText.Eglv2UnreadableItemsNotice(["a.item", "b.item"]).Title,
        UiText.Eglv2UnreadableItemsNotice(["a.item", "b.item"]).Message,
        UiText.Eglv2CatalogNotice(Core.Catalog.CatalogState.NotFound, null, "catcache.bin").Title,
        UiText.Eglv2CatalogNotice(Core.Catalog.CatalogState.NotFound, null, "catcache.bin").Message,
        UiText.PendingLauncherImportNotice(2).Title,
        UiText.PendingLauncherImportNotice(2).Message,
        UiText.ImportPlanningErrorText(ImportPlanningErrorKind.RegistryUnavailable, LauncherKind.Eglv2),
        UiText.UndoThisImportTextFor(LauncherKind.Eglv2),
        UiText.RollbackConfirmTextFor(LauncherKind.Eglv2),
        UiText.RecoveryConfirmTextFor(LauncherKind.Eglv2),
        UiText.RollbackActionText(RollbackActionKind.RecycleEntry, LauncherKind.Eglv2),
        UiText.RollbackRefusalText(RollbackRefusalKind.AlreadyInLauncher),
        UiText.RecoveryRefusalText(RollbackRefusalKind.AlreadyInLauncher),
        UiText.LauncherListBackupFailed("error", null).Title,
        UiText.LauncherListBackupFailed("error", null).Message,
        UiText.WithLauncherListCopy(new Notification(NotificationSeverity.Success, "t", "m"), "folder").Details!,
        UiText.RollbackSomeInLauncherNote([new GameRollbackResult(@"D:\Library\Game", "Game", "ID", [])]),
    ];

    [Theory]
    [MemberData(nameof(Languages))]
    public void NewTexts_ExistInEveryLanguage_AndAreWrittenInIt(AppLanguage language)
    {
        var english = InLanguage(AppLanguage.En, NewTexts);
        var texts = InLanguage(language, NewTexts);

        Assert.Equal(english.Count, texts.Count);
        for (var i = 0; i < texts.Count; i++)
        {
            Assert.False(string.IsNullOrWhiteSpace(texts[i]), $"text {i} is empty");
            Assert.DoesNotContain("{", texts[i], StringComparison.Ordinal);
            switch (language)
            {
                case AppLanguage.En:
                    Assert.DoesNotMatch(new Regex("[А-Яа-яЁёІіЇїЄєҐґ]"), texts[i]);
                    break;
                case AppLanguage.Ru:
                    Assert.NotEqual(english[i], texts[i]);
                    Assert.Matches(new Regex("[А-Яа-я]"), texts[i]);
                    Assert.DoesNotMatch(new Regex("[ІіЇїЄєҐґ]"), texts[i]);
                    break;
                case AppLanguage.Uk:
                    Assert.NotEqual(english[i], texts[i]);
                    Assert.Matches(new Regex("[А-Яа-яІіЇїЄє]"), texts[i]);
                    Assert.DoesNotMatch(new Regex("[ЫыЭэЪъЁё]"), texts[i]);
                    Assert.DoesNotContain("від хвилин до годин", texts[i], StringComparison.OrdinalIgnoreCase);
                    break;
            }
        }
    }

    [Fact]
    public void D8Hint_HasTheOwnersMeaningInEveryLanguage()
    {
        Assert.Equal(D8Ru, InLanguage(AppLanguage.Ru, () => UiText.Eglv2LauncherStartHint));
        var en = InLanguage(AppLanguage.En, () => UiText.Eglv2LauncherStartHint);
        Assert.Contains("clock", en, StringComparison.Ordinal);
        Assert.Contains("appear by themselves", en, StringComparison.Ordinal);
        var uk = InLanguage(AppLanguage.Uk, () => UiText.Eglv2LauncherStartHint);
        Assert.Contains("годинника", uk, StringComparison.Ordinal);
        Assert.Contains("з’являться самі", uk, StringComparison.Ordinal);
        Assert.NotEqual(UiText.LauncherStartHint, UiText.LauncherStartHintFor(LauncherKind.Eglv2));
        Assert.Equal(UiText.LauncherStartHint, UiText.LauncherStartHintFor(LauncherKind.Eosh));
    }

    [Fact]
    public void RollbackAndRecoveryRefusals_ForTheLauncherTakingTheGames_AreDifferent()
    {
        Assert.NotEqual(
            UiText.RollbackRefusalText(RollbackRefusalKind.AlreadyInLauncher),
            UiText.RecoveryRefusalText(RollbackRefusalKind.AlreadyInLauncher));
        Assert.Contains("delete its files", UiText.RollbackRefusalText(RollbackRefusalKind.AlreadyInLauncher), StringComparison.Ordinal);
        Assert.Contains("сотрёт", InLanguage(AppLanguage.Ru, () => UiText.RollbackRefusalText(RollbackRefusalKind.AlreadyInLauncher)), StringComparison.Ordinal);
        Assert.Contains("зітре", InLanguage(AppLanguage.Uk, () => UiText.RollbackRefusalText(RollbackRefusalKind.AlreadyInLauncher)), StringComparison.Ordinal);
    }

    [Fact]
    public void Eosh_KeepsItsOwnTexts()
    {
        Assert.Equal(UiText.UndoThisImportText, UiText.UndoThisImportTextFor(LauncherKind.Eosh));
        Assert.Equal(UiText.RollbackConfirmText, UiText.RollbackConfirmTextFor(LauncherKind.Eosh));
        Assert.Equal(UiText.RecoveryConfirmText, UiText.RecoveryConfirmTextFor(LauncherKind.Eosh));
        Assert.Equal(UiText.RollbackActionText(RollbackActionKind.RecycleEntry), UiText.RollbackActionText(RollbackActionKind.RecycleEntry, LauncherKind.Eosh));
        Assert.Equal(UiText.ImportPlanningErrorText(ImportPlanningErrorKind.RegistryUnavailable), UiText.ImportPlanningErrorText(ImportPlanningErrorKind.RegistryUnavailable, LauncherKind.Eosh));
        foreach (var status in Enum.GetValues<GameStatus>())
        {
            Assert.Equal(UiText.StatusLabel(status, MancpnState.Missing), UiText.StatusLabel(status, MancpnState.Missing, LauncherKind.Eosh));
            Assert.Equal(UiText.StatusExplanation(status, MancpnState.Missing), UiText.StatusExplanation(status, MancpnState.Missing, LauncherKind.Eosh));
            Assert.Equal(UiText.StatusAction(status, MancpnState.Missing), UiText.StatusAction(status, MancpnState.Missing, LauncherKind.Eosh));
        }
    }
}
