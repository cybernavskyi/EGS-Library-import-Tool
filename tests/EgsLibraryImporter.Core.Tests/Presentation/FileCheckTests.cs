using System.ComponentModel;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;
using EgsLibraryImporter.Presentation.Verification;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class FileCheckTests
{
    private static readonly byte[] ExeContent = [.. Enumerable.Range(0, 300).Select(i => (byte)i)];
    private static readonly byte[] PakContent = [.. Enumerable.Range(0, 500).Select(i => (byte)(i * 7))];
    private static readonly byte[] ReadmeContent = "Sample readme text"u8.ToArray();

    [Fact]
    public async Task IntactGame_IsAllInOrder_AndTheProgressReachesTheEnd()
    {
        using var fx = new PresentationFixture();
        CreateCheckedGame(fx);
        var main = await fx.CreateReadyMainAsync();
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(GameStatus.Ready, game.Status);
        Assert.True(game.CanCheckFiles);
        var check = main.FileCheck;
        Assert.Equal(UiText.FileCheckStartNote, check.StartNote);
        Assert.True(main.CheckFilesCommand.CanExecute(game));
        var states = new ValueRecorder<FileCheckState>(check, nameof(FileCheckViewModel.State), () => check.State);
        var fractions = new ValueRecorder<double>(check, nameof(FileCheckViewModel.ProgressFraction), () => check.ProgressFraction);
        var progressTexts = new ValueRecorder<string?>(check, nameof(FileCheckViewModel.ProgressText), () => check.ProgressText);
        var activities = new ValueRecorder<string?>(main.Busy, nameof(BusyTracker.CurrentActivity), () => main.Busy.CurrentActivity);
        var before = Snapshot(fx);

        await main.CheckFilesCommand.ExecuteAsync(game);

        Assert.Equal(new[] { FileCheckState.Running, FileCheckState.Completed }, states.Values);
        Assert.Contains(UiText.ActivityCheckingFiles(game.Title), activities.Values);
        Assert.False(main.IsBusy);
        Assert.True(check.IsAllGood);
        Assert.Equal(UiText.FileCheckAllGoodTitle, check.StatusTitle);
        Assert.Equal(UiText.FileCheckAllGoodText(3, ExeContent.Length + PakContent.Length + ReadmeContent.Length), check.StatusText);
        Assert.Equal(NotificationSeverity.Success, check.StatusSeverity);
        Assert.Empty(check.ProblemGroups);
        Assert.Null(check.AdviceText);
        Assert.Equal(3, check.Result!.TotalFiles);
        Assert.Equal(game.Title, check.GameTitle);
        Assert.Equal(game.Directory, check.GameFolder);
        Assert.False(check.IsRegisteredGame);

        // The progress grows by bytes and ends at the whole game.
        Assert.Equal(1, check.ProgressFraction);
        Assert.Equal(1, fractions.Values[^1]);
        Assert.Equal(fractions.Values.Order(), fractions.Values);
        Assert.Contains(UiText.FileCheckProgressText(0, 3), progressTexts.Values);
        Assert.Equal(UiText.FileCheckProgressText(3, 3), check.ProgressText);
        Assert.Equal(UiText.FileCheckProcessedText(check.Result.TotalBytes, check.Result.TotalBytes), check.ProcessedText);

        // Nothing was changed.
        Assert.Equal(before, Snapshot(fx));
        Assert.Empty(fx.Import.RecycleBin.Recycled);

        check.CloseCommand.Execute(null);
        Assert.Equal(FileCheckState.None, check.State);
        Assert.Null(check.Result);
    }

    [Fact]
    public async Task MissingResizedAndChangedFiles_AreCountedAndListed_WithAdviceForAGameNotImportedYet()
    {
        using var fx = new PresentationFixture();
        var dir = CreateCheckedGame(fx);
        var main = await fx.CreateReadyMainAsync();
        var game = Assert.Single(main.Scan.Games);
        File.Delete(Path.Combine(dir, "Game.exe"));
        File.WriteAllBytes(Path.Combine(dir, "Data", "pak0.pak"), new byte[PakContent.Length + 10]);
        var changed = ReadmeContent.ToArray();
        changed[0] ^= 0xFF;
        File.WriteAllBytes(Path.Combine(dir, "readme.txt"), changed);
        var check = main.FileCheck;

        await check.StartCommand.ExecuteAsync(game);

        Assert.Equal(FileCheckState.Completed, check.State);
        Assert.False(check.IsAllGood);
        var result = check.Result!;
        Assert.Equal(new[] { "Game.exe" }, result.Missing);
        Assert.Single(result.SizeMismatches);
        Assert.Single(result.HashMismatches);
        Assert.Empty(result.Unreadable);
        Assert.Equal(UiText.FileCheckProblemsTitle, check.StatusTitle);
        Assert.Equal(UiText.FileCheckProblemsText(3, 1, 1, 1, 0), check.StatusText);
        Assert.Equal(NotificationSeverity.Warning, check.StatusSeverity);
        Assert.Equal(
            new[] { FileProblemKind.Missing, FileProblemKind.DifferentSize, FileProblemKind.DifferentContent },
            check.ProblemGroups.Select(g => g.Kind));

        var missing = check.ProblemGroups[0];
        Assert.Equal(1, missing.TotalCount);
        Assert.Equal(new[] { "Game.exe" }, missing.Files);
        Assert.Equal(UiText.FileProblemTitle(FileProblemKind.Missing, 1), missing.Title);
        Assert.Equal(UiText.FileProblemExplanation(FileProblemKind.Missing), missing.Explanation);
        Assert.Null(missing.MoreText);
        Assert.Equal(new[] { UiText.FileCheckSizeLine("Data/pak0.pak", PakContent.Length, PakContent.Length + 10) }, check.ProblemGroups[1].Files);
        Assert.Equal(new[] { "readme.txt" }, check.ProblemGroups[2].Files);
        Assert.Equal(UiText.FileCheckAdvice(isRegistered: false, hasMissingFiles: true, hasSizeMismatches: true, sizeMismatchBlocksImport: false), check.AdviceText);
        Assert.Contains("readme.txt", check.StatusDetails, StringComparison.Ordinal);
        Assert.False(main.IsBusy);
    }

    [Fact]
    public async Task ManyProblems_ListTheFirstTwenty_AndTheTotal()
    {
        using var fx = new PresentationFixture();
        var builder = ScanFixture.GameManifest(withCatalogIds: true);
        builder.Files.Clear();
        for (var i = 0; i < 25; i++)
        {
            builder.AddFileWithContent($"Data/file{i:D2}.bin", [(byte)i, 1, 2]);
        }

        var dir = fx.Import.Scan.CreateGame("Many", builder, ScanFixture.Guid1);
        var main = await fx.CreateReadyMainAsync();
        var game = Assert.Single(main.Scan.Games);
        foreach (var file in Directory.GetFiles(Path.Combine(dir, "Data")))
        {
            File.Delete(file);
        }

        await main.StartFileCheckAsync(game);

        var group = Assert.Single(main.FileCheck.ProblemGroups);
        Assert.Equal(FileProblemKind.Missing, group.Kind);
        Assert.Equal(25, group.TotalCount);
        Assert.Equal(FileCheckViewModel.MaxListedFiles, group.Files.Count);
        Assert.Equal(UiText.FileCheckMoreFiles(5), group.MoreText);
        Assert.Equal(UiText.FileProblemTitle(FileProblemKind.Missing, 25), group.Title);
    }

    [Fact]
    public async Task StoppingTheCheck_IsNotAnError_AndEndsTheBusyState()
    {
        using var fx = new PresentationFixture();
        CreateCheckedGame(fx);
        var main = await fx.CreateReadyMainAsync();
        var game = Assert.Single(main.Scan.Games);
        var check = main.FileCheck;
        var busyWhileRunning = false;
        var otherOperationsBlocked = false;
        PropertyChangedEventHandler stopAtTheFirstFile = (_, e) =>
        {
            if (e.PropertyName == nameof(FileCheckViewModel.ProgressText) && check.ProgressText == UiText.FileCheckProgressText(0, 3))
            {
                busyWhileRunning = main.IsBusy;
                otherOperationsBlocked = !main.CleanupFlow.CanStart && !main.RollbackFlow.CanStart && !main.CheckFilesCommand.CanExecute(game);
                Assert.True(check.CancelCommand.CanExecute(null));
                check.CancelCommand.Execute(null);
            }
        };
        check.PropertyChanged += stopAtTheFirstFile;

        await check.StartAsync(game);
        check.PropertyChanged -= stopAtTheFirstFile;

        Assert.True(busyWhileRunning);
        Assert.True(otherOperationsBlocked);
        Assert.Equal(FileCheckState.Cancelled, check.State);
        Assert.True(check.IsCancelled);
        Assert.Null(check.Result);
        Assert.Empty(check.ProblemGroups);
        Assert.Equal(UiText.FileCheckCancelledTitle, check.StatusTitle);
        Assert.Equal(UiText.FileCheckCancelledText, check.StatusText);
        Assert.Equal(NotificationSeverity.Info, check.StatusSeverity);
        Assert.False(main.IsBusy);
        Assert.Null(main.CurrentActivity);
        Assert.False(check.CancelCommand.CanExecute(null));
        Assert.Empty(main.Notifications.Items);

        // It can be started again right away.
        Assert.True(main.CheckFilesCommand.CanExecute(game));
        await main.CheckFilesCommand.ExecuteAsync(game);
        Assert.True(check.IsAllGood);
    }

    [Fact]
    public async Task UnreadableInformationFile_IsAPlainError()
    {
        using var fx = new PresentationFixture();
        var dir = CreateCheckedGame(fx);
        var main = await fx.CreateReadyMainAsync();
        var game = Assert.Single(main.Scan.Games);
        var manifest = Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".manifest");
        File.WriteAllBytes(manifest, new byte[64]);
        var check = main.FileCheck;

        await check.StartAsync(game);

        Assert.Equal(FileCheckState.Failed, check.State);
        Assert.True(check.IsFailed);
        Assert.Equal(UiText.FileCheckFailedTitle, check.StatusTitle);
        Assert.Contains(check.StatusText, Enum.GetValues<ManifestErrorKind>().Select(UiText.FileCheckManifestErrorText));
        Assert.Equal(NotificationSeverity.Error, check.StatusSeverity);
        Assert.NotNull(check.StatusDetails);
        Assert.Null(check.Result);
        Assert.False(main.IsBusy);

        // A file that is gone altogether is an error of its own.
        File.Delete(manifest);
        await check.StartAsync(game);
        Assert.Equal(FileCheckState.Failed, check.State);
        Assert.Equal(UiText.FileCheckManifestUnreadableText, check.StatusText);
        Assert.False(main.IsBusy);
        Assert.Empty(main.Notifications.Items);
    }

    [Fact]
    public async Task RegisteredGame_GetsTheAdviceForTheLauncher()
    {
        using var fx = new PresentationFixture();
        var dir = CreateCheckedGame(fx);
        var main = await fx.CreateReadyMainAsync();
        await main.ImportFlow.StartCommand.ExecuteAsync();
        await main.ImportFlow.ConfirmCommand.ExecuteAsync();
        var game = Assert.Single(main.Scan.Games);
        Assert.True(game.IsAlreadyRegistered);
        var changed = ExeContent.ToArray();
        changed[10] ^= 0xFF;
        File.WriteAllBytes(Path.Combine(dir, "Game.exe"), changed);

        await main.CheckFilesCommand.ExecuteAsync(game);

        var check = main.FileCheck;
        Assert.True(check.IsRegisteredGame);
        Assert.Equal(FileProblemKind.DifferentContent, Assert.Single(check.ProblemGroups).Kind);
        Assert.Equal(UiText.FileCheckAdvice(isRegistered: true, hasMissingFiles: false, hasSizeMismatches: false, sizeMismatchBlocksImport: false), check.AdviceText);
    }

    [Fact]
    public async Task SettingThatSizesBlockTheImport_IsReflectedInTheAdvice()
    {
        using var fx = new PresentationFixture { ScanOptions = new ScanOptions { SizeMismatchBlocksImport = true } };
        var dir = CreateCheckedGame(fx);
        var main = await fx.CreateReadyMainAsync();
        var game = Assert.Single(main.Scan.Games);
        Assert.Equal(GameStatus.Ready, game.Status);
        File.WriteAllBytes(Path.Combine(dir, "readme.txt"), new byte[ReadmeContent.Length + 1]);

        await main.CheckFilesCommand.ExecuteAsync(game);

        var check = main.FileCheck;
        Assert.Equal(FileProblemKind.DifferentSize, Assert.Single(check.ProblemGroups).Kind);
        Assert.Equal(UiText.FileCheckAdvice(isRegistered: false, hasMissingFiles: false, hasSizeMismatches: true, sizeMismatchBlocksImport: true), check.AdviceText);
        Assert.Contains("block the import", check.AdviceText, StringComparison.Ordinal);
    }

    [Fact]
    public void GameWithoutAReadableInformationFile_CannotBeChecked()
    {
        using var fx = new PresentationFixture();
        var main = fx.CreateMain();
        var game = new GameItemViewModel(TestGames.Make(GameStatus.UnsupportedManifest));

        Assert.False(game.CanCheckFiles);
        Assert.False(main.CheckFilesCommand.CanExecute(game));
        Assert.False(main.CheckFilesCommand.CanExecute(null));
    }

    /// <summary>"Test Game" (Guid1) whose three files have real content and matching checksums.</summary>
    private static string CreateCheckedGame(PresentationFixture fx)
    {
        var builder = ScanFixture.GameManifest(withCatalogIds: true);
        builder.Files.Clear();
        builder.AddFileWithContent("Game.exe", ExeContent)
            .AddFileWithContent("Data/pak0.pak", PakContent)
            .AddFileWithContent("readme.txt", ReadmeContent);
        return fx.Import.Scan.CreateGame("Checked", builder, ScanFixture.Guid1);
    }

    /// <summary>Every file under the test folder with its size and last write time.</summary>
    private static string Snapshot(PresentationFixture fx) =>
        string.Join(
            Environment.NewLine,
            Directory.GetFiles(fx.Import.Scan.Root, "*", SearchOption.AllDirectories)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(f => $"{f} {new FileInfo(f).Length} {File.GetLastWriteTimeUtc(f).Ticks}"));
}
