using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.History;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App;

/// <summary>
/// Small conversions for compiled bindings (visibility, severity, a text chosen by a flag).
/// </summary>
/// <remarks>
/// Every function here takes only values that are never null: <c>bool</c>, enumerations and numbers (counts of lists
/// that are never null). The generated code of a compiled binding skips a function call when the new value of an
/// argument is null (<c>if (obj != null)</c> before the call), and the target keeps its previous value; so no binding
/// passes a reference that can be null. Whether there is something to show is read from flags of the models
/// (<c>HasCloseResult</c>, <c>HasImportUnavailableReason</c>, <c>OffersUndo</c>, ...); texts that may be null are bound
/// directly, and a text block or info bar that must disappear with its text uses <see cref="AutoHide"/>.
/// </remarks>
public static class Ui
{
    public static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Hide(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static bool Not(bool value) => !value;

    public static Visibility ShowCount(int count) => Show(count > 0);

    public static Visibility ShowNone(int count) => Show(count == 0);

    public static Visibility ShowEither(bool first, bool second) => Show(first || second);

    public static Visibility ShowBoth(bool first, bool second) => Show(first && second);

    public static Visibility ShowFirstWithoutSecond(bool first, bool second) => Show(first && !second);

    public static Visibility ShowAny(bool a, bool b, bool c, bool d, bool e, bool f) => Show(Any(a, b, c, d, e, f));

    public static bool Any(bool a, bool b, bool c, bool d, bool e, bool f) => a || b || c || d || e || f;

    /// <summary>A list's selected index: something is selected.</summary>
    public static Visibility ShowIfSelected(int selectedIndex) => Show(selectedIndex >= 0);

    public static Visibility ShowIfNotSelected(int selectedIndex) => Show(selectedIndex < 0);

    public static double Dim(bool dimmed) => dimmed ? 0.58 : 1.0;

    public static InfoBarSeverity Severity(NotificationSeverity severity) => severity switch
    {
        NotificationSeverity.Success => InfoBarSeverity.Success,
        NotificationSeverity.Warning => InfoBarSeverity.Warning,
        NotificationSeverity.Error => InfoBarSeverity.Error,
        _ => InfoBarSeverity.Informational,
    };

    public static Visibility ShowSeveritySuccess(NotificationSeverity severity) => Show(severity == NotificationSeverity.Success);

    public static Visibility ShowSeverityWarning(NotificationSeverity severity) => Show(severity == NotificationSeverity.Warning);

    public static Visibility ShowSeverityError(NotificationSeverity severity) => Show(severity == NotificationSeverity.Error);

    public static Visibility ShowSeverityInfo(NotificationSeverity severity) => Show(severity == NotificationSeverity.Info);

    public static string SeverityLabel(NotificationSeverity severity) => UiText.SeverityLabel(severity);

    public static Visibility ShowInterruptedError(InterruptedImportKind kind) => Show(kind == InterruptedImportKind.Interrupted);

    public static Visibility ShowInterruptedWarning(InterruptedImportKind kind) => Show(kind != InterruptedImportKind.Interrupted);

    /// <summary>The explanation of the search state is needed only before a search, or after a stopped or failed one.</summary>
    public static Visibility ShowScanExplanation(ScanState state) => Show(state is not (ScanState.Running or ScanState.Completed));

    /// <summary>The messages of the search go behind a button while games are listed (otherwise they stand in the list's place).</summary>
    public static Visibility ShowMessagesButton(int gameCount, int noticeCount) => Show(gameCount > 0 && noticeCount > 0);

    public static Visibility ShowEmptyOnboarding(bool isLoaded, bool hasFolders) => Show(isLoaded && !hasFolders);

    public static Visibility ShowFoldersWorkspace(bool hasFolders) => Show(hasFolders);

    public static string FoldersButtonText(int count) => UiText.FoldersButtonLabel(count);

    public static string SelectTip(bool canImport) => canImport ? UiText.SelectGameTip : UiText.CannotSelectGameTip;

    /// <summary>An import of the history whose games are all undone already (readable and finished).</summary>
    public static Visibility ShowNothingToUndo(bool isUnreadable, bool isInterrupted, bool canUndo, int gameCount) =>
        Show(!isUnreadable && !isInterrupted && !canUndo && gameCount > 0);

    public static Visibility ShowHistoryLoading(HistoryLoadStatus status) => Show(status == HistoryLoadStatus.NotLoaded);

    // ---------------------------------------------------------------- Status of a found game (used in code and flat bindings)

    public static Visibility ShowIfReplaceStatus(GameStatus status) => Show(IsReplaceStatus(status));

    public static bool IsReadyStatus(GameStatus status) => status == GameStatus.Ready;

    public static bool IsReplaceStatus(GameStatus status) => status == GameStatus.ConflictReplaceable;

    public static bool IsRegisteredStatus(GameStatus status) => status == GameStatus.AlreadyRegistered;

    public static bool IsProblemStatus(GameStatus status) => !GameItemViewModel.IsImportable(status) && status != GameStatus.AlreadyRegistered;
}
