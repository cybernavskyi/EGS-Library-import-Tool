using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class MainViewModelTests
{
    [Fact]
    public async Task Initialize_WithSavedFolders_LoadsChecksAndScans()
    {
        using var fx = new PresentationFixture();
        var game = fx.Import.CreateFirstGame();
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();
        var activities = new List<string?>();
        main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentActivity))
            {
                lock (activities)
                {
                    activities.Add(main.CurrentActivity);
                }
            }
        };

        await main.InitializeCommand.ExecuteAsync();

        Assert.True(main.IsInitialized);
        Assert.False(main.IsBusy);
        Assert.Null(main.CurrentActivity);
        Assert.Equal(new[] { fx.GamesDir }, main.Folders.Folders);
        Assert.Equal(LauncherState.NotRunning, main.Launcher.State);
        Assert.False(main.InterruptedImports.HasItems);
        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Equal(game, Assert.Single(main.Scan.Games).Directory);
        Assert.Empty(main.Notifications.Items);
        Assert.Contains(UiText.ActivityScanning, activities);
        Assert.Contains(UiText.ActivityCheckingLauncher, activities);
        Assert.False(main.InitializeCommand.CanExecute(null));

        // A second start does nothing.
        var queries = fx.Launcher.QueryCalls;
        await main.InitializeAsync();
        Assert.Equal(queries, fx.Launcher.QueryCalls);
    }

    [Fact]
    public async Task Initialize_WithoutFolders_DoesNotScan()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        var main = fx.CreateMain();

        await main.InitializeAsync();

        Assert.True(main.IsInitialized);
        Assert.Equal(ScanState.NotStarted, main.Scan.State);
        Assert.Equal(ImportBlocker.NotScanned, main.ImportBlocker);
        Assert.False(main.RescanCommand.CanExecute(null));
    }

    [Fact]
    public async Task Initialize_SurvivesFailingSettingsAndLauncher()
    {
        using var fx = new PresentationFixture();
        fx.Store.ThrowOnLoad = new IOException("CORE-SETTINGS");
        fx.Launcher.ThrowOnQuery = new InvalidOperationException("CORE-LAUNCHER");
        var main = fx.CreateMain();

        await main.InitializeAsync();

        Assert.True(main.IsInitialized);
        Assert.False(main.IsBusy);
        Assert.Equal(LauncherState.CheckFailed, main.Launcher.State);
        Assert.Contains(main.Notifications.Items, n => n.Title == UiText.SettingsLoadProblem(null).Title);
        Assert.Equal(ImportBlocker.NotScanned, main.ImportBlocker);
    }

    [Fact]
    public async Task KeyProperties_RaiseChangeNotifications()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();
        var recorder = new PropertyRecorder(main);

        await main.InitializeAsync();

        Assert.Contains(nameof(MainViewModel.IsBusy), recorder.Names);
        Assert.Contains(nameof(MainViewModel.CurrentActivity), recorder.Names);
        Assert.Contains(nameof(MainViewModel.IsInitialized), recorder.Names);
        Assert.Contains(nameof(MainViewModel.ImportBlocker), recorder.Names);
        Assert.Contains(nameof(MainViewModel.CanImport), recorder.Names);
        Assert.Contains(nameof(MainViewModel.ImportUnavailableReason), recorder.Names);
        Assert.Contains(nameof(MainViewModel.SelectedCount), recorder.Names);
        Assert.Contains(nameof(MainViewModel.SelectedGames), recorder.Names);

        recorder.Clear();
        main.Scan.Games[0].IsSelected = false;
        Assert.Contains(nameof(MainViewModel.SelectedCount), recorder.Names);
        Assert.Contains(nameof(MainViewModel.SelectionSummary), recorder.Names);
        Assert.Contains(nameof(MainViewModel.CanImport), recorder.Names);
        Assert.Contains(nameof(MainViewModel.ImportUnavailableReason), recorder.Names);

        var scanRecorder = new PropertyRecorder(main.Scan);
        var launcherRecorder = new PropertyRecorder(main.Launcher);
        await main.RescanCommand.ExecuteAsync();
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();
        Assert.Contains(nameof(ScanViewModel.State), scanRecorder.Names);
        Assert.Contains(nameof(ScanViewModel.LastResult), scanRecorder.Names);
        Assert.Contains(nameof(ScanViewModel.StatusTitle), scanRecorder.Names);
        Assert.Contains(nameof(LauncherViewModel.State), launcherRecorder.Names);
        Assert.Contains(nameof(LauncherViewModel.BannerText), launcherRecorder.Names);
        Assert.Contains(nameof(LauncherViewModel.IsRunning), launcherRecorder.Names);
    }

    [Fact]
    public async Task OnlyOneOperation_RunsAtATime()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();
        await main.InitializeAsync();
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherAsync();
        fx.Launcher.PendingClose = new TaskCompletionSource<Core.Importing.LauncherCloseResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        main.Launcher.RequestClose();

        var closing = main.Launcher.ConfirmCloseCommand.ExecuteAsync();
        Assert.True(main.IsBusy);
        Assert.Equal(UiText.ActivityClosingLauncher, main.CurrentActivity);
        Assert.Equal(ImportBlocker.Busy, main.ImportBlocker);
        Assert.False(main.RescanCommand.CanExecute(null));
        Assert.False(main.InterruptedImports.RefreshCommand.CanExecute(null));
        var scansBefore = main.Scan.LastResult;
        await main.RescanAsync();
        await main.Scan.ScanAsync();
        Assert.Same(scansBefore, main.Scan.LastResult);

        fx.Launcher.PendingClose.SetResult(new Core.Importing.LauncherCloseResult(Core.Importing.LauncherCloseStatus.Closed, []));
        await closing;

        Assert.False(main.IsBusy);
        Assert.Equal(LauncherState.NotRunning, main.Launcher.State);
        Assert.True(main.RescanCommand.CanExecute(null));
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);
    }
}
