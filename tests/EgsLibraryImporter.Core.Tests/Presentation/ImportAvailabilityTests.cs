using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class ImportAvailabilityTests
{
    private static readonly ScanResult Good = TestGames.Result();
    private static readonly ScanResult NoRegistry = TestGames.Result(b => b.RegistryAvailable = false);

    private const InterruptedCheckStatus Checked = InterruptedCheckStatus.Succeeded;

    [Fact]
    public void AllClear_IsAvailable()
    {
        Assert.Equal(ImportBlocker.None, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, Checked, LauncherState.NotRunning, 1));
        Assert.Null(UiText.ImportBlockedReason(ImportBlocker.None));
    }

    [Fact]
    public void EachReason_AloneBlocks()
    {
        Assert.Equal(ImportBlocker.Busy, ImportAvailability.Evaluate(true, ScanState.Completed, Good, false, Checked, LauncherState.NotRunning, 1));
        foreach (var state in new[] { ScanState.NotStarted, ScanState.Running, ScanState.Cancelled, ScanState.Failed })
        {
            Assert.Equal(ImportBlocker.NotScanned, ImportAvailability.Evaluate(false, state, Good, false, Checked, LauncherState.NotRunning, 1));
        }

        Assert.Equal(ImportBlocker.NotScanned, ImportAvailability.Evaluate(false, ScanState.Completed, null, false, Checked, LauncherState.NotRunning, 1));
        Assert.Equal(ImportBlocker.RegistryUnavailable, ImportAvailability.Evaluate(false, ScanState.Completed, NoRegistry, false, Checked, LauncherState.NotRunning, 1));
        Assert.Equal(ImportBlocker.InterruptedImport, ImportAvailability.Evaluate(false, ScanState.Completed, Good, true, Checked, LauncherState.NotRunning, 1));
        foreach (var check in new[] { InterruptedCheckStatus.NotChecked, InterruptedCheckStatus.Failed })
        {
            Assert.Equal(ImportBlocker.InterruptedImportsNotChecked, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, check, LauncherState.NotRunning, 1));
        }

        foreach (var state in new[] { LauncherState.Running, LauncherState.ConfirmingClose, LauncherState.Closing })
        {
            Assert.Equal(ImportBlocker.LauncherRunning, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, Checked, state, 1));
        }

        Assert.Equal(ImportBlocker.LauncherCheckPending, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, Checked, LauncherState.Unknown, 1));
        Assert.Equal(ImportBlocker.LauncherCheckFailed, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, Checked, LauncherState.CheckFailed, 1));
        Assert.Equal(ImportBlocker.NothingSelected, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, Checked, LauncherState.NotRunning, 0));
    }

    [Fact]
    public void Priority_BusyThenScanThenRegistryThenInterruptedThenCheckThenLauncherThenSelection()
    {
        // Everything wrong at once; remove the winning reason one by one.
        var failed = InterruptedCheckStatus.Failed;
        Assert.Equal(ImportBlocker.Busy, ImportAvailability.Evaluate(true, ScanState.Cancelled, NoRegistry, true, failed, LauncherState.Running, 0));
        Assert.Equal(ImportBlocker.NotScanned, ImportAvailability.Evaluate(false, ScanState.Cancelled, NoRegistry, true, failed, LauncherState.Running, 0));
        Assert.Equal(ImportBlocker.RegistryUnavailable, ImportAvailability.Evaluate(false, ScanState.Completed, NoRegistry, true, failed, LauncherState.Running, 0));
        Assert.Equal(ImportBlocker.InterruptedImport, ImportAvailability.Evaluate(false, ScanState.Completed, Good, true, failed, LauncherState.Running, 0));
        Assert.Equal(ImportBlocker.InterruptedImportsNotChecked, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, failed, LauncherState.Running, 0));
        Assert.Equal(ImportBlocker.InterruptedImportsNotChecked, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, InterruptedCheckStatus.NotChecked, LauncherState.CheckFailed, 0));
        Assert.Equal(ImportBlocker.LauncherRunning, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, Checked, LauncherState.Running, 0));
        Assert.Equal(ImportBlocker.LauncherCheckFailed, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, Checked, LauncherState.CheckFailed, 0));
        Assert.Equal(ImportBlocker.NothingSelected, ImportAvailability.Evaluate(false, ScanState.Completed, Good, false, Checked, LauncherState.NotRunning, 0));
    }

    [Fact]
    public void LauncherReasons_DifferBetweenPendingAndFailedCheck()
    {
        Assert.NotEqual(UiText.ImportBlockedReason(ImportBlocker.LauncherCheckPending), UiText.ImportBlockedReason(ImportBlocker.LauncherCheckFailed));
        Assert.Contains("still checking", UiText.ImportBlockedReason(ImportBlocker.LauncherCheckPending), StringComparison.Ordinal);
        Assert.Contains("again", UiText.ImportBlockedReason(ImportBlocker.LauncherCheckFailed), StringComparison.Ordinal);
        Assert.Contains("again", UiText.ImportBlockedReason(ImportBlocker.InterruptedImportsNotChecked), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MainModel_InterruptedCheck_BlocksUntilItSucceeds()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();

        // The search finishes and the launcher is closed, but the backups were never checked.
        await main.Folders.LoadAsync();
        await main.Launcher.RefreshAsync();
        await main.Scan.ScanAsync();
        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Equal(InterruptedCheckStatus.NotChecked, main.InterruptedImports.CheckStatus);
        Assert.Equal(ImportBlocker.InterruptedImportsNotChecked, main.ImportBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.InterruptedImportsNotChecked), main.ImportUnavailableReason);

        // A successful check without findings lifts the block.
        await main.InterruptedImports.RefreshCommand.ExecuteAsync();
        Assert.Equal(InterruptedCheckStatus.Succeeded, main.InterruptedImports.CheckStatus);
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);

    }

    [Fact]
    public async Task MainModel_FailedInterruptedCheck_BlocksImport()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.SaveFolders(fx.GamesDir);

        // The import service refuses this setting, so every check of the backups fails.
        var main = new MainViewModel(fx.Dependencies with { ImportSettings = fx.Import.Settings with { BackupsToKeep = 0 } });

        await main.InitializeAsync();

        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Equal(LauncherState.NotRunning, main.Launcher.State);
        Assert.Equal(1, main.SelectedCount);
        Assert.Equal(InterruptedCheckStatus.Failed, main.InterruptedImports.CheckStatus);
        Assert.True(main.InterruptedImports.CheckFailed);
        Assert.False(main.InterruptedImports.HasItems);
        Assert.Equal(ImportBlocker.InterruptedImportsNotChecked, main.ImportBlocker);
        Assert.False(main.CanImport);
        Assert.Contains(main.Notifications.Items, n => n.Title == UiText.InterruptedCheckFailed(new IOException()).Title);

        await main.InterruptedImports.RefreshCommand.ExecuteAsync();
        Assert.Equal(ImportBlocker.InterruptedImportsNotChecked, main.ImportBlocker);
    }

    [Fact]
    public void EveryBlocker_HasOnePlainReason()
    {
        var reasons = Enum.GetValues<ImportBlocker>().Where(b => b != ImportBlocker.None).Select(UiText.ImportBlockedReason).ToList();
        Assert.All(reasons, r => Assert.False(string.IsNullOrWhiteSpace(r)));
        Assert.Equal(reasons.Count, reasons.Distinct().Count());
    }

    [Fact]
    public async Task MainModel_FollowsTheRealState()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.Import.CreateSecondGame();
        fx.SaveFolders(fx.GamesDir);
        var main = fx.CreateMain();
        Assert.Equal(ImportBlocker.NotScanned, main.ImportBlocker);
        Assert.False(main.CanImport);

        await main.InitializeAsync();

        Assert.Equal(ImportBlocker.None, main.ImportBlocker);
        Assert.True(main.CanImport);
        Assert.Null(main.ImportUnavailableReason);
        Assert.Equal(2, main.SelectedCount);
        Assert.Equal(2, main.ImportableCount);

        foreach (var game in main.Scan.Games)
        {
            game.IsSelected = false;
        }

        Assert.Equal(ImportBlocker.NothingSelected, main.ImportBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.NothingSelected), main.ImportUnavailableReason);
        Assert.Equal(0, main.SelectedCount);

        main.Scan.Games[0].IsSelected = true;
        fx.Launcher.SetRunning("EpicGamesLauncher");
        await main.RefreshLauncherCommand.ExecuteAsync();
        Assert.Equal(ImportBlocker.LauncherRunning, main.ImportBlocker);
        Assert.Equal(UiText.ImportBlockedReason(ImportBlocker.LauncherRunning), main.ImportUnavailableReason);

        fx.Launcher.SetRunning();
        await main.RefreshLauncherAsync();
        Assert.Equal(ImportBlocker.None, main.ImportBlocker);

        fx.Import.WriteFinishedBackup("20261001-080000");
        fx.Import.EditJournal("20261001-080000", j => j.Outcome = JournalOutcome.Applying);
        await main.InterruptedImports.RefreshCommand.ExecuteAsync();
        Assert.Equal(ImportBlocker.InterruptedImport, main.ImportBlocker);
    }

    [Fact]
    public async Task MainModel_RegistryMissing_BlocksImport()
    {
        using var fx = new PresentationFixture();
        fx.Import.CreateFirstGame();
        fx.SaveFolders(fx.GamesDir);
        Directory.Move(fx.Import.RegistryDir, fx.Import.RegistryDir + "-moved");
        var main = fx.CreateMain();

        await main.InitializeAsync();

        Assert.Equal(ScanState.Completed, main.Scan.State);
        Assert.Equal(ImportBlocker.RegistryUnavailable, main.ImportBlocker);
        Assert.Contains(main.Scan.Notices, n => n.Title == UiText.RegistryUnavailableNotice(string.Empty).Title);
    }
}
