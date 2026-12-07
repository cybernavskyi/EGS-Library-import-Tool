using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Presentation.Cleanup;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Text;
using EgsLibraryImporter.Presentation.Verification;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class OperationTextTests
{
    [Fact]
    public void EveryValueOfTheCoreEnums_HasAPlainText()
    {
        AssertTexts<ImportRefusalKind>(UiText.ImportRefusalText);
        AssertTexts<ImportRejectionKind>(UiText.RejectionText);
        AssertTexts<ImportPlanningErrorKind>(UiText.ImportPlanningErrorText);
        AssertTexts<GameImportStatus>(UiText.GameImportStatusLabel);
        AssertTexts<ImportOutcome>(UiText.ImportOutcomeTitle);
        AssertTexts<ImportOutcome>(o => UiText.ImportOutcomeText(o, canUndo: true));
        AssertTexts<ImportOutcome>(o => UiText.ImportOutcomeText(o, canUndo: true, anyImported: false));
        AssertTexts<ImportOutcome>(o => UiText.ImportOutcomeText(o, canUndo: false));
        AssertTexts<ImportPhase>(UiText.ImportPhaseText);
        AssertTexts<ImportStep>(UiText.ImportStepText);
        AssertTexts<RollbackRefusalKind>(UiText.RollbackRefusalText);
        AssertTexts<RollbackOutcome>(UiText.RollbackOutcomeTitle);
        AssertTexts<RollbackOutcome>(UiText.RollbackOutcomeText);
        AssertTexts<RollbackPhase>(UiText.RollbackPhaseText);
        AssertTexts<RollbackActionKind>(UiText.RollbackActionText);
        AssertTexts<RollbackActionStatus>(UiText.RollbackActionStatusText);
        AssertTexts<JournalOutcome>(UiText.JournalOutcomeText);
        AssertTexts<JournalGameStatus>(UiText.JournalGameStatusText);
    }

    [Fact]
    public void EveryValueUsedByTheMaintenanceFlows_HasAPlainText()
    {
        AssertTexts<CleanupRefusalKind>(UiText.CleanupRefusalText);
        AssertTexts<CleanupItemStatus>(UiText.CleanupItemStatusText);
        AssertTexts<CleanupPhase>(UiText.CleanupPhaseText);
        AssertTexts<CleanupSummaryKind>(UiText.CleanupSummaryTitle);
        AssertTexts<CleanupSummaryKind>(UiText.CleanupSummaryText);
        AssertTexts<DismissOutcome>(o => UiText.DismissOutcomeTitle(o, unconfirmed: false));
        AssertTexts<DismissOutcome>(o => UiText.DismissOutcomeTitle(o, unconfirmed: true));
        AssertTexts<DismissOutcome>(o => UiText.DismissOutcomeText(o, unconfirmed: false));
        AssertTexts<DismissOutcome>(o => UiText.DismissOutcomeText(o, unconfirmed: true));
        AssertTexts<DismissRefusalKind>(UiText.DismissRefusalText);
        AssertTexts<RollbackRefusalKind>(UiText.RecoveryRefusalText);
        AssertTexts<RollbackPhase>(UiText.RecoveryPhaseText);
        AssertTexts<RollbackOutcome>(UiText.RecoveryOutcomeTitle);
        AssertTexts<RollbackOutcome>(UiText.RecoveryOutcomeText);
        AssertTexts<RecoveryGameRole>(r => UiText.RecoveryGameSummary(r, [RollbackActionStatus.Planned], isPlan: true));
        AssertTexts<RecoveryGameRole>(r => UiText.RecoveryGameSummary(r, [RollbackActionStatus.Done], isPlan: false));
        AssertTexts<InterruptedImportKind>(UiText.InterruptedActionButton);
        AssertTexts<FileProblemKind>(k => UiText.FileProblemTitle(k, 2));
        AssertTexts<FileProblemKind>(UiText.FileProblemExplanation);
        AssertTexts<ManifestErrorKind>(UiText.FileCheckManifestErrorText);

        AssertDistinct<CleanupRefusalKind>(UiText.CleanupRefusalText);
        AssertDistinct<CleanupItemStatus>(UiText.CleanupItemStatusText);
        AssertDistinct<CleanupSummaryKind>(UiText.CleanupSummaryText);
        AssertDistinct<DismissRefusalKind>(UiText.DismissRefusalText);
        AssertDistinct<DismissOutcome>(o => UiText.DismissOutcomeText(o, unconfirmed: false));
        AssertDistinct<RollbackRefusalKind>(UiText.RecoveryRefusalText);
        AssertDistinct<FileProblemKind>(UiText.FileProblemExplanation);
        AssertDistinct<ManifestErrorKind>(UiText.FileCheckManifestErrorText);

        // The recovery speaks of the recovery, not of undoing an import.
        Assert.All(Enum.GetValues<RollbackRefusalKind>(), k => Assert.NotEqual(UiText.RollbackRefusalText(k), UiText.RecoveryRefusalText(k)));
        Assert.All(Enum.GetValues<RollbackOutcome>(), o => Assert.NotEqual(UiText.RollbackOutcomeText(o), UiText.RecoveryOutcomeText(o)));
        Assert.NotEqual(UiText.RollbackConfirmText, UiText.RecoveryConfirmText);

        // An unconfirmed move has texts of its own.
        Assert.NotEqual(UiText.DismissOutcomeText(DismissOutcome.Recycled, unconfirmed: false), UiText.DismissOutcomeText(DismissOutcome.Recycled, unconfirmed: true));
        Assert.NotEqual(UiText.CleanupItemStatusText(CleanupItemStatus.Recycled), UiText.CleanupUnconfirmedStatusText);
    }

    [Fact]
    public void MaintenanceProgressTexts_NameTheFolderAndTheCounter()
    {
        foreach (var phase in Enum.GetValues<CleanupPhase>())
        {
            var progress = new CleanupProgress(phase) { FolderNumber = 1, FolderCount = 2, Path = @"X:\Old\Sample" };
            var text = UiText.CleanupProgressText(progress);
            Assert.False(string.IsNullOrWhiteSpace(text));
            if (phase != CleanupPhase.Checking)
            {
                Assert.Contains("1 of 2", text, StringComparison.Ordinal);
                Assert.Contains(@"X:\Old\Sample", text, StringComparison.Ordinal);
            }
        }

        Assert.Equal(UiText.RecycleBinMayTakeTime, UiText.CleanupProgressNote(new CleanupProgress(CleanupPhase.MovingFolderToRecycleBin)));
        Assert.Null(UiText.CleanupProgressNote(new CleanupProgress(CleanupPhase.CheckingFolder)));

        foreach (var phase in Enum.GetValues<RollbackPhase>())
        {
            var progress = new RollbackProgress(phase) { GameNumber = 1, GameCount = 1, Title = "Sample Game" };
            var text = UiText.RecoveryProgressText(progress with { Action = RollbackActionKind.RecycleMancpn });
            Assert.False(string.IsNullOrWhiteSpace(text));
            if (phase == RollbackPhase.UndoingGame)
            {
                Assert.Contains("Sample Game (1 of 1)", text, StringComparison.Ordinal);
            }
        }

        Assert.Equal("File 1 of 3", UiText.FileCheckProgressText(0, 3));
        Assert.NotEqual(UiText.FileCheckProgressText(2, 3), UiText.FileCheckProgressText(3, 3));
        Assert.Contains("at least", UiText.CleanupSizeText(3, 2048, isLowerBound: true), StringComparison.Ordinal);
        Assert.DoesNotContain("at least", UiText.CleanupSizeText(3, 2048, isLowerBound: false), StringComparison.Ordinal);
        Assert.NotEqual(UiText.FileCheckAdvice(true, false, false, false), UiText.FileCheckAdvice(false, false, false, false));
        Assert.NotEqual(UiText.FileCheckAdvice(false, true, false, false), UiText.FileCheckAdvice(false, false, false, false));

        // With the setting that makes files of a different size block the import, the advice says so.
        Assert.NotEqual(UiText.FileCheckAdvice(false, false, true, true), UiText.FileCheckAdvice(false, false, true, false));
        Assert.Contains("block the import with the current settings", UiText.FileCheckAdvice(false, false, true, true), StringComparison.Ordinal);
        Assert.DoesNotContain("Files with a different size or content", UiText.FileCheckAdvice(false, false, true, true), StringComparison.Ordinal);
        Assert.Contains("Files with a different size or content", UiText.FileCheckAdvice(false, false, true, false), StringComparison.Ordinal);

        // The advice names no menu item of the launcher (not checked against the live launcher).
        foreach (var registered in new[] { true, false })
        {
            foreach (var missing in new[] { true, false })
            {
                foreach (var sizes in new[] { true, false })
                {
                    foreach (var sizesBlock in new[] { true, false })
                    {
                        var advice = UiText.FileCheckAdvice(registered, missing, sizes, sizesBlock);
                        Assert.DoesNotContain("Verify", advice, StringComparison.Ordinal);
                        Assert.DoesNotContain("Manage", advice, StringComparison.Ordinal);
                    }
                }
            }
        }

        // The cleanup notes have one and many forms.
        Assert.NotEqual(UiText.CleanupUnconfirmedNote(1), UiText.CleanupUnconfirmedNote(2));
        Assert.NotEqual(UiText.CleanupPendingNote(1), UiText.CleanupPendingNote(2));
        Assert.NotEqual(UiText.CleanupShownButNotMovedNote(1), UiText.CleanupShownButNotMovedNote(2));
        Assert.NotEqual(UiText.CleanupNotShownButHandledNote(1), UiText.CleanupNotShownButHandledNote(2));
        Assert.NotEqual(UiText.CleanupPendingStatusText, UiText.CleanupItemStatusText(CleanupItemStatus.Failed));
        Assert.NotEqual(UiText.CleanupPendingText, UiText.CleanupFailedText);
    }

    [Fact]
    public void RefusalsAndRejections_HaveTheirOwnTexts()
    {
        AssertDistinct<ImportRefusalKind>(UiText.ImportRefusalText);
        AssertDistinct<ImportRejectionKind>(UiText.RejectionText);
        AssertDistinct<ImportPlanningErrorKind>(UiText.ImportPlanningErrorText);
        AssertDistinct<RollbackRefusalKind>(UiText.RollbackRefusalText);
        AssertDistinct<ImportStep>(UiText.ImportStepText);
        AssertDistinct<RollbackActionKind>(UiText.RollbackActionText);
    }

    [Fact]
    public void ProgressTexts_NameTheGameAndTheCounter_ForEveryStage()
    {
        foreach (var phase in Enum.GetValues<ImportPhase>())
        {
            var progress = new ImportProgress(phase) { GameNumber = 1, GameCount = 3, Title = "Sample Game", Directory = @"X:\Library\Sample" };
            var text = UiText.ImportProgressText(progress);
            Assert.False(string.IsNullOrWhiteSpace(text));
            if (phase is ImportPhase.WritingGame or ImportPhase.UndoingGame)
            {
                Assert.Contains("Sample Game (1 of 3)", text, StringComparison.Ordinal);
            }

            foreach (var step in Enum.GetValues<ImportStep>())
            {
                var withStep = UiText.ImportProgressText(progress with { Step = step });
                Assert.False(string.IsNullOrWhiteSpace(withStep));
            }
        }

        foreach (var phase in Enum.GetValues<RollbackPhase>())
        {
            var progress = new RollbackProgress(phase) { GameNumber = 2, GameCount = 2, Directory = @"X:\Library\Sample" };
            Assert.False(string.IsNullOrWhiteSpace(UiText.RollbackProgressText(progress)));
            foreach (var action in Enum.GetValues<RollbackActionKind>())
            {
                var text = UiText.RollbackProgressText(progress with { Action = action });
                Assert.False(string.IsNullOrWhiteSpace(text));
                if (phase == RollbackPhase.UndoingGame)
                {
                    // Without a title, the folder name stands for the game.
                    Assert.Contains("Sample (2 of 2)", text, StringComparison.Ordinal);
                }
            }
        }

        // Stages that move files to the Recycle Bin say that it can take a while.
        Assert.Equal(UiText.RecycleBinMayTakeTime, UiText.ImportProgressNote(new ImportProgress(ImportPhase.WritingGame) { Step = ImportStep.RecycleReplacedEntry }));
        Assert.Equal(UiText.RecycleBinMayTakeTime, UiText.ImportProgressNote(new ImportProgress(ImportPhase.RotatingBackups)));
        Assert.Null(UiText.ImportProgressNote(new ImportProgress(ImportPhase.WritingGame) { Step = ImportStep.WriteEgiTemp }));
        Assert.Equal(UiText.RecycleBinMayTakeTime, UiText.RollbackProgressNote(new RollbackProgress(RollbackPhase.UndoingGame) { Action = RollbackActionKind.RecycleEntry }));
        Assert.Null(UiText.RollbackProgressNote(new RollbackProgress(RollbackPhase.UndoingGame) { Action = RollbackActionKind.RestoreReplacedEntry }));
    }

    [Fact]
    public void FailedGame_SaysWhereItStopped_AndWhetherItWasUndone()
    {
        var undone = UiText.GameFailedText(ImportStep.RenameEgi, fullyUndone: true);
        var notUndone = UiText.GameFailedText(ImportStep.RenameEgi, fullyUndone: false);
        Assert.Contains(UiText.ImportStepText(ImportStep.RenameEgi), undone, StringComparison.Ordinal);
        Assert.NotEqual(undone, notUndone);
        Assert.Contains(UiText.UndoThisImportButton.ToLowerInvariant(), notUndone.ToLowerInvariant(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(UiText.GameFailedText(null, fullyUndone: true)));
        Assert.NotEqual(UiText.GameNotStartedText(ImportOutcome.Refused), UiText.GameNotStartedText(ImportOutcome.Failed));
    }

    [Fact]
    public void FailedImportWithOnlyPartialChanges_HasAccurateOutcomeAndHistoryTexts()
    {
        var withAdded = UiText.ImportOutcomeText(ImportOutcome.Failed, canUndo: true, anyImported: true);
        var onlyPartial = UiText.ImportOutcomeText(ImportOutcome.Failed, canUndo: true, anyImported: false);
        var nothingLeft = UiText.ImportOutcomeText(ImportOutcome.Failed, canUndo: false, anyImported: false);

        Assert.NotEqual(withAdded, onlyPartial);
        Assert.NotEqual(nothingLeft, onlyPartial);
        Assert.DoesNotContain("Games added before it", onlyPartial, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no game was added", onlyPartial, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("undo", onlyPartial, StringComparison.OrdinalIgnoreCase);

        var latest = UiText.LatestUndoableText("2026-10-02 12:00", 0, partialChangeCount: 1);
        Assert.DoesNotContain("0 games", latest, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("partial changes", latest, StringComparison.OrdinalIgnoreCase);

        var summary = UiText.HistoryGamesSummary(0, 1, 0, failedNeedsUndo: 1);
        Assert.DoesNotContain("0 of", summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0 games", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("partial changes", summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Leftovers_SayAtLeast_WhenCountingStopped()
    {
        Assert.DoesNotContain("at least", UiText.LeftoverText(@"X:\Old", 3, 2048, isLowerBound: false), StringComparison.Ordinal);
        var lowerBound = UiText.LeftoverText(@"X:\Old", 3, 2048, isLowerBound: true);
        Assert.Contains("at least 3 files, at least " + UiText.FormatSize(2048), lowerBound, StringComparison.Ordinal);
        Assert.Null(UiText.HistoryLeftoversText(0, 0));
        Assert.NotEqual(UiText.HistoryLeftoversText(2, 0), UiText.HistoryLeftoversText(2, 2));
    }

    [Fact]
    public void TextFiles_HaveNoConsoleCommandsOrInternalNames()
    {
        var files = Directory.GetFiles(TextFolder(), "UiText*.cs");
        Assert.True(files.Length >= 2, "text files not found");
        foreach (var file in files)
        {
            // Every string literal (the namespace "EgsLibraryImporter" itself contains "EgsLi").
            var literals = Regex.Matches(File.ReadAllText(file), "\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"").Select(m => m.Value).ToList();
            Assert.All(literals, l => Assert.DoesNotContain("egsli", l, StringComparison.OrdinalIgnoreCase));
            Assert.All(literals, l => Assert.DoesNotContain("EOSH", l, StringComparison.Ordinal));
            Assert.All(literals, l => Assert.DoesNotContain(".egi", l, StringComparison.OrdinalIgnoreCase));
            Assert.All(literals, l => Assert.DoesNotContain("--yes", l, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(@"Importing\ImportFlowViewModel.cs")]
    [InlineData(@"Importing\RollbackFlowViewModel.cs")]
    [InlineData(@"History\ImportHistoryViewModel.cs")]
    [InlineData(@"Infrastructure\OperationFlowViewModel.cs")]
    [InlineData(@"Infrastructure\ThrottledProgress.cs")]
    [InlineData(@"Recovery\RecoveryFlowViewModel.cs")]
    [InlineData(@"Recovery\DismissBackupFlowViewModel.cs")]
    [InlineData(@"Cleanup\CleanupFlowViewModel.cs")]
    [InlineData(@"Verification\FileCheckViewModel.cs")]
    [InlineData(@"MainViewModel.cs")]
    public void OperationModels_HaveNoTextsOfTheirOwn(string relativePath)
    {
        // Every text, technical labels included, comes from UiText: no string literal outside comments.
        var path = Path.Combine(Path.GetDirectoryName(TextFolder())!, relativePath);
        Assert.True(File.Exists(path), "not found: " + path);
        var offending = File.ReadAllLines(path)
            .Select((line, index) => (Line: line, Number: index + 1))
            .Where(l => !l.Line.TrimStart().StartsWith("//", StringComparison.Ordinal) && l.Line.Contains('"'))
            .Select(l => $"{l.Number}: {l.Line.Trim()}")
            .ToList();
        Assert.Empty(offending);
    }

    private static void AssertTexts<T>(Func<T, string> text)
        where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            var result = text(value);
            Assert.False(string.IsNullOrWhiteSpace(result), $"{typeof(T).Name}.{value} has no text");
            Assert.NotEqual(value.ToString(), result);
        }
    }

    private static void AssertDistinct<T>(Func<T, string> text)
        where T : struct, Enum
    {
        var texts = Enum.GetValues<T>().Select(text).ToList();
        Assert.Equal(texts.Count, texts.Distinct(StringComparer.Ordinal).Count());
    }

    private static string TextFolder([CallerFilePath] string thisFile = "")
    {
        var testsProject = Path.GetDirectoryName(Path.GetDirectoryName(thisFile))!;
        var repo = Path.GetDirectoryName(Path.GetDirectoryName(testsProject))!;
        return Path.Combine(repo, "src", "EgsLibraryImporter.Presentation", "Text");
    }
}
