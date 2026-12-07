using System.Collections.Concurrent;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class ScanNoticeTests
{
    [Fact]
    public void CleanResult_WithGames_HasNoNotices()
    {
        var result = TestGames.Result(b => b.Games.Add(TestGames.Make(GameStatus.Ready)));
        Assert.Empty(ScanNotices.Build(result));
    }

    [Theory]
    [InlineData(CatalogState.NotFound)]
    [InlineData(CatalogState.Unreadable)]
    public void UnavailableCatalog_GivesAWarning_WithTheCoreErrorOnlyInDetails(CatalogState state)
    {
        var result = TestGames.Result(b => b.CatalogState = state);

        var notice = Assert.Single(ScanNotices.Build(result), n => n.Title == UiText.CatalogNotice(state, null, string.Empty).Title);

        Assert.Equal(NotificationSeverity.Warning, notice.Severity);
        Assert.DoesNotContain("CORE-CATALOG-ERROR", notice.Message, StringComparison.Ordinal);
        Assert.Contains("CORE-CATALOG-ERROR", notice.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void UnavailableRegistry_GivesAnError()
    {
        var result = TestGames.Result(b => b.RegistryAvailable = false);

        var notice = Assert.Single(ScanNotices.Build(result), n => n.Severity == NotificationSeverity.Error);
        Assert.Equal(UiText.RegistryUnavailableNotice(string.Empty).Title, notice.Title);
        Assert.Contains(@"X:\EpicData\InstalledItems", notice.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void UnreadableRegistryEntries_GiveAWarning_WithTheFileNames()
    {
        var result = TestGames.Result(b =>
        {
            b.Games.Add(TestGames.Make(GameStatus.Ready));
            b.UnreadableEntries.Add("0000000000000000000000000000000F.egi");
        });

        var notice = Assert.Single(ScanNotices.Build(result));
        Assert.Equal(NotificationSeverity.Warning, notice.Severity);
        Assert.Equal(UiText.UnreadableEntriesNotice(["x"]).Title, notice.Title);
        Assert.Contains("0000000000000000000000000000000F.egi", notice.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void ProblemRootFolder_IsNamedInTheMessage_AndTheCoreReasonIsOnlyInDetails()
    {
        var result = TestGames.Result(b =>
        {
            b.Roots.Clear();
            b.RootIssues.Add(new PathIssue(@"X:\Missing Folder", "CORE-ROOT-REASON"));
        });

        var notice = Assert.Single(ScanNotices.Build(result));
        Assert.Equal(NotificationSeverity.Warning, notice.Severity);
        Assert.Contains(@"X:\Missing Folder", notice.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("CORE-ROOT-REASON", notice.Message, StringComparison.Ordinal);
        Assert.Contains("CORE-ROOT-REASON", notice.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void InaccessibleSkippedWarningsAndNoGames_EachGiveANotice()
    {
        var result = TestGames.Result(b =>
        {
            b.Inaccessible.Add(new PathIssue(@"X:\Library\Locked", "denied"));
            b.Skipped.Add(new PathIssue(@"X:\Library\Link", "junction"));
            b.SkippedCount = 3;
            b.DepthLimitCount = 1;
            b.Warnings.Add("CORE-WARNING");
        });

        var notices = ScanNotices.Build(result);

        Assert.Equal(4, notices.Count);
        Assert.Contains(notices, n => n.Title == UiText.InaccessibleNotice([]).Title && n.Details!.Contains(@"X:\Library\Locked", StringComparison.Ordinal));
        Assert.Contains(notices, n => n.Title == UiText.SkippedNotice(0, 0, []).Title && n.Message.Contains('3'));
        Assert.Contains(notices, n => n.Title == UiText.NoGamesNotice.Title);
        Assert.Contains(notices, n => n.Title == UiText.ScanWarningsNotice([]).Title && n.Details == "CORE-WARNING");
    }
}

public sealed class ScanViewModelTests
{
    private static async Task<(ScanViewModel Scan, ScanFoldersViewModel Folders, BusyTracker Busy, NotificationCenter Notifications)> CreateAsync(
        EpicPaths paths, params string[] folders)
    {
        var store = new MemorySettingsStore { Stored = new() { ScanFolders = folders } };
        var notifications = new NotificationCenter();
        var busy = new BusyTracker();
        var folderModel = new ScanFoldersViewModel(store, paths, notifications);
        await folderModel.LoadAsync();
        return (new ScanViewModel(paths, new ScanOptions(), folderModel, busy, notifications), folderModel, busy, notifications);
    }

    [Fact]
    public async Task Scan_ReportsProgress_AndShowsTheGamesInOrder()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        fx.Scan.AddEgi(ScanFixture.Guid2, second, ns: "ns-two", item: "item-two", app: "app-two");
        var (scan, _, busy, _) = await CreateAsync(fx.Paths, fx.Scan.GamesDir);
        var paths = new ConcurrentBag<string?>();
        var texts = new ConcurrentBag<string?>();
        var busyDuringScan = false;
        scan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScanViewModel.ProgressPath))
            {
                paths.Add(scan.ProgressPath);
                busyDuringScan |= busy.IsBusy;
            }
            else if (e.PropertyName == nameof(ScanViewModel.ProgressText))
            {
                texts.Add(scan.ProgressText);
            }
        };

        await scan.ScanAsync();

        Assert.Equal(ScanState.Completed, scan.State);
        Assert.Contains(first, paths);
        Assert.Contains(second, paths);
        Assert.Contains(texts, t => t is not null && t != UiText.ScanStarting);
        Assert.True(busyDuringScan);
        Assert.False(busy.IsBusy);
        Assert.Null(scan.ProgressText);
        Assert.NotNull(scan.Summary);
        Assert.NotNull(scan.LastResult);
        Assert.Equal(new[] { first, second }, scan.Games.Select(g => g.Directory));
        Assert.Equal(GameStatus.Ready, scan.Games[0].Status);
        Assert.Equal(GameStatus.AlreadyRegistered, scan.Games[1].Status);
    }

    [Fact]
    public async Task Cancel_GivesCancelled_AndAnEmptyList_EvenAfterAnEarlierResult()
    {
        using var fx = new ImportFixture();
        fx.CreateFirstGame();
        fx.CreateSecondGame();
        var (scan, _, busy, notifications) = await CreateAsync(fx.Paths, fx.Scan.GamesDir);
        await scan.ScanAsync();
        Assert.Equal(2, scan.Games.Count);

        var cancelled = 0;
        scan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScanViewModel.ProgressPath) && scan.ProgressPath is not null && Interlocked.Exchange(ref cancelled, 1) == 0)
            {
                scan.CancelCommand.Execute(null);
            }
        };

        await scan.ScanAsync();

        Assert.Equal(1, cancelled);
        Assert.Equal(ScanState.Cancelled, scan.State);
        Assert.Empty(scan.Games);
        Assert.Empty(scan.Notices);
        Assert.Null(scan.LastResult);
        Assert.False(busy.IsBusy);
        Assert.Empty(notifications.Items);
        Assert.Equal(UiText.ScanStateTitle(ScanState.Cancelled, true), scan.StatusTitle);
    }

    [Fact]
    public async Task Failure_BecomesANotification_AndClearsBusy()
    {
        var paths = new EpicPaths(string.Empty, string.Empty);
        var (scan, _, busy, notifications) = await CreateAsync(paths, @"X:\Library");

        await scan.ScanCommand.ExecuteAsync();

        Assert.Equal(ScanState.Failed, scan.State);
        Assert.False(busy.IsBusy);
        Assert.False(scan.ScanCommand.IsRunning);
        Assert.NotNull(scan.ErrorDetails);
        Assert.Empty(scan.Games);
        var notice = Assert.Single(notifications.Items);
        Assert.Equal(NotificationSeverity.Error, notice.Severity);
        Assert.Equal(UiText.ScanFailed(string.Empty).Title, notice.Title);
        Assert.True(notice.HasDetails);
    }

    [Fact]
    public async Task EmptyFolderList_ExplainsThatAFolderIsNeeded_AndDoesNotScan()
    {
        using var fx = new ImportFixture();
        var (scan, _, busy, _) = await CreateAsync(fx.Paths);

        Assert.False(scan.CanScan);
        Assert.False(scan.ScanCommand.CanExecute(null));
        await scan.ScanAsync();

        Assert.Equal(ScanState.NotStarted, scan.State);
        Assert.Equal(UiText.ScanStateTitle(ScanState.NotStarted, false), scan.StatusTitle);
        Assert.Equal(UiText.ScanStateText(ScanState.NotStarted, false), scan.StatusText);
        Assert.NotEqual(UiText.ScanStateText(ScanState.NotStarted, true), scan.StatusText);
        Assert.False(busy.IsBusy);
    }

    [Fact]
    public async Task MissingCatalog_IsReportedAfterARealScan()
    {
        using var fx = new ScanFixture();
        fx.CreateGame("One", ScanFixture.GameManifest());
        var (scan, _, _, _) = await CreateAsync(fx.Paths, fx.GamesDir);

        await scan.ScanAsync();

        Assert.Equal(ScanState.Completed, scan.State);
        Assert.Contains(scan.Notices, n => n.Title == UiText.CatalogNotice(CatalogState.NotFound, null, string.Empty).Title);
    }

    [Fact]
    public async Task ScanDoesNotStart_WhileAnotherOperationRuns()
    {
        using var fx = new ImportFixture();
        fx.CreateFirstGame();
        var (scan, _, busy, _) = await CreateAsync(fx.Paths, fx.Scan.GamesDir);

        using (busy.TryBegin("other"))
        {
            Assert.False(scan.CanScan);
            await scan.ScanAsync();
            Assert.Equal(ScanState.NotStarted, scan.State);
        }

        Assert.True(scan.CanScan);
    }

    [Fact]
    public async Task AddingAFolder_WhileTheScanRuns_MarksTheResultOutdated()
    {
        using var fx = new ImportFixture();
        fx.CreateFirstGame();
        var (scan, folders, _, _) = await CreateAsync(fx.Paths, fx.Scan.GamesDir);
        FolderAddResult? added = null;
        scan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScanViewModel.ProgressPath) && scan.ProgressPath is not null && added is null)
            {
                // No synchronization context in tests: this runs on the scanning thread and blocks it until the folder is in.
                added = folders.AddFolderAsync(fx.Scan.EpicRoot).GetAwaiter().GetResult();
            }
        };

        await scan.ScanAsync();

        Assert.NotNull(added);
        Assert.True(added.IsAdded);
        Assert.Equal(ScanState.Completed, scan.State);
        Assert.Single(scan.Games);
        Assert.True(scan.FoldersChangedSinceScan);
        Assert.Equal(UiText.ScanResultOutdated, scan.OutdatedText);

        // A new search over the current list is up to date again.
        await scan.ScanAsync();
        Assert.False(scan.FoldersChangedSinceScan);
        Assert.Null(scan.OutdatedText);
    }

    [Fact]
    public void SameFolders_IgnoresOrderAndSpelling()
    {
        Assert.True(ScanViewModel.SameFolders([@"X:\A", @"X:\B"], [@"x:\b\", @"X:/A"]));
        Assert.False(ScanViewModel.SameFolders([@"X:\A"], [@"X:\A", @"X:\B"]));
        Assert.False(ScanViewModel.SameFolders([@"X:\A", @"X:\A"], [@"X:\A", @"X:\B"]));
    }

    [Fact]
    public async Task ChangingFolders_AfterAScan_MarksTheResultOutdated()
    {
        using var fx = new ImportFixture();
        fx.CreateFirstGame();
        var (scan, folders, _, _) = await CreateAsync(fx.Paths, fx.Scan.GamesDir);
        await scan.ScanAsync();
        Assert.False(scan.FoldersChangedSinceScan);

        var added = await folders.AddFolderAsync(fx.Scan.EpicRoot);

        Assert.True(added.IsAdded);

        Assert.True(scan.FoldersChangedSinceScan);
        Assert.Equal(UiText.ScanResultOutdated, scan.OutdatedText);
    }

    [Fact]
    public async Task Scan_ThrottlesDiscoveringProgress_WhileDeliveringPhaseTransitions()
    {
        using var fx = new ImportFixture();
        var first = fx.CreateFirstGame();
        var second = fx.CreateSecondGame();
        for (var i = 0; i < 200; i++)
        {
            Directory.CreateDirectory(Path.Combine(fx.Scan.GamesDir, $"Empty_{i:D3}"));
        }

        var (scan, _, _, notifications) = await CreateAsync(fx.Paths, fx.Scan.GamesDir);
        var paths = new ConcurrentBag<string?>();
        scan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScanViewModel.ProgressPath) && scan.ProgressPath is not null)
            {
                paths.Add(scan.ProgressPath);
            }
        };

        await scan.ScanAsync();

        Assert.Equal(ScanState.Completed, scan.State);
        Assert.Empty(notifications.Items);
        Assert.Equal(2, scan.Games.Count);
        Assert.Contains(first, paths);
        Assert.Contains(second, paths);
        Assert.True(paths.Count < 100, $"Expected throttled progress updates (< 100 for 200+ folders), got {paths.Count}.");

        // Important transitions: entering analysis and analyzing the final game bypass throttling.
        Assert.False(ScanViewModel.IsImportantProgress(new ScanProgress(ScanPhase.Discovering, @"X:\A", 5, 0, 0)));
        Assert.True(ScanViewModel.IsImportantProgress(new ScanProgress(ScanPhase.Analyzing, first, 10, 3, 0)));
        Assert.False(ScanViewModel.IsImportantProgress(new ScanProgress(ScanPhase.Analyzing, second, 10, 3, 1)));
        Assert.True(ScanViewModel.IsImportantProgress(new ScanProgress(ScanPhase.Analyzing, second, 10, 3, 2)));
    }

    [Fact]
    public async Task Scan_ReportsProgressHandlerErrorsToNotifications()
    {
        using var fx = new ImportFixture();
        fx.CreateFirstGame();
        var (scan, _, busy, notifications) = await CreateAsync(fx.Paths, fx.Scan.GamesDir);
        var thrown = 0;
        scan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScanViewModel.ProgressPath)
                && scan.ProgressPath is not null
                && Interlocked.Exchange(ref thrown, 1) == 0)
            {
                throw new InvalidOperationException("progress handler boom");
            }
        };

        await scan.ScanAsync();

        Assert.Equal(1, thrown);
        Assert.Equal(ScanState.Completed, scan.State);
        Assert.False(busy.IsBusy);
        var notice = Assert.Single(notifications.Items);
        Assert.Equal(UiText.UnexpectedErrorTitle, notice.Title);
        Assert.Contains("progress handler boom", notice.Details, StringComparison.Ordinal);
    }
}
