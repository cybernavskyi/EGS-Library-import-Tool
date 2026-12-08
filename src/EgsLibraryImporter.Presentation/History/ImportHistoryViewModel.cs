using System.Collections.ObjectModel;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.History;

public enum HistoryLoadStatus
{
    /// <summary>No load has finished yet.</summary>
    NotLoaded,
    Loaded,

    /// <summary>The last load failed; the list is empty and says nothing.</summary>
    Failed,
}

/// <summary>One game of an earlier import.</summary>
/// <param name="UndoneText">When it was undone, as text; null when it was not undone.</param>
public sealed record HistoryGameItem(
    string Title,
    string Folder,
    JournalGameStatus Status,
    string StatusText,
    bool IsUndone,
    string? UndoneText);

/// <summary>One earlier import (one backup of the launcher's list), newest first in the list.</summary>
/// <param name="Outcome">The recorded outcome; null when the record cannot be read.</param>
/// <param name="CanUndo">
/// The record is readable, the import is not interrupted and at least one of its games is added (and not undone) or
/// failed with partial changes that still need to be undone.
/// </param>
/// <param name="LeftoversText">How many old folders were left over and whether they were moved away; null when none.</param>
public sealed record ImportHistoryItem(
    string BackupId,
    string BackupFolder,
    DateTime? LocalTime,
    string TimeText,
    string Title,
    JournalOutcome? Outcome,
    string OutcomeText,
    bool IsUnreadable,
    bool IsInterrupted,
    bool CanUndo,
    IReadOnlyList<HistoryGameItem> Games,
    string? GamesSummary,
    int AddedNotUndoneCount,
    int LeftoverCount,
    int CleanedUpLeftoverCount,
    string? LeftoversText,
    string? Note,
    string Details)
{
    /// <summary>Failed games whose partial changes could not be undone during the import and have not been undone since.</summary>
    public int FailedNeedsUndoCount { get; init; }

    /// <summary>
    /// Old folders recorded for games that are still added (not undone) and not moved to the Recycle Bin yet: the
    /// ones a cleanup may move.
    /// </summary>
    public int CleanableLeftoverCount { get; init; }

    /// <summary>The old folders can be offered for moving to the Recycle Bin (readable, finished import with such folders).</summary>
    public bool CanCleanUp => !IsUnreadable && !IsInterrupted && CleanableLeftoverCount > 0;
}

/// <summary>The imports made before (from the backups), whether each can be undone, and the undo of one of them.</summary>
public sealed class ImportHistoryViewModel : ObservableObject
{
    private readonly Func<ImportService> _createService;
    private readonly TimeProvider _time;
    private readonly BusyTracker _busy;
    private readonly NotificationCenter _notifications;
    private readonly Func<string, Task> _startUndo;
    private readonly Func<bool> _canStartUndo;
    private readonly Func<string, Task>? _startCleanup;
    private readonly Func<bool>? _canStartCleanup;

    private HistoryLoadStatus _loadStatus = HistoryLoadStatus.NotLoaded;
    private ImportHistoryItem? _latestUndoable;
    private IReadOnlyList<BackupInfo> _lastBackups = [];

    /// <param name="startCleanup">Starts moving the old folders of an import to the Recycle Bin (by its backup id); null: not offered.</param>
    /// <param name="canStartCleanup">Whether such a cleanup can be started now.</param>
    internal ImportHistoryViewModel(
        Func<ImportService> createService,
        TimeProvider time,
        BusyTracker busy,
        NotificationCenter notifications,
        Func<string, Task> startUndo,
        Func<bool> canStartUndo,
        Func<string, Task>? startCleanup = null,
        Func<bool>? canStartCleanup = null)
    {
        ArgumentNullException.ThrowIfNull(createService);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(startUndo);
        ArgumentNullException.ThrowIfNull(canStartUndo);
        _createService = createService;
        _time = time;
        _busy = busy;
        _notifications = notifications;
        _startUndo = startUndo;
        _canStartUndo = canStartUndo;
        _startCleanup = startCleanup;
        _canStartCleanup = canStartCleanup;

        RefreshCommand = new AsyncCommand(RefreshAsync, () => !_busy.IsBusy, notifications.ReportUnexpected);
        UndoCommand = new AsyncCommand(p => UndoAsync(p as ImportHistoryItem), p => p is ImportHistoryItem { CanUndo: true } && CanStartUndo(), notifications.ReportUnexpected);
        CleanUpCommand = new AsyncCommand(p => CleanUpAsync(p as ImportHistoryItem), p => p is ImportHistoryItem { CanCleanUp: true } && CanStartCleanup(), notifications.ReportUnexpected);
        Items.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasItems));
            OnPropertyChanged(nameof(IsEmpty));
        };
        _busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                RaiseCommands();
            }
        };
    }

    /// <summary>Earlier imports, newest first.</summary>
    public ObservableCollection<ImportHistoryItem> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    /// <summary>The history was loaded and has no imports.</summary>
    public bool IsEmpty => Items.Count == 0 && _loadStatus == HistoryLoadStatus.Loaded;

    public string Title => UiText.HistoryTitle;

    public string EmptyText => UiText.HistoryEmptyText;

    public HistoryLoadStatus LoadStatus
    {
        get => _loadStatus;
        private set
        {
            if (SetProperty(ref _loadStatus, value))
            {
                OnPropertyChanged(nameof(LoadFailed));
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    public bool LoadFailed => _loadStatus == HistoryLoadStatus.Failed;

    /// <summary>The newest import that can be undone (for the button on the main screen); null when none.</summary>
    public ImportHistoryItem? LatestUndoable
    {
        get => _latestUndoable;
        private set
        {
            if (SetProperty(ref _latestUndoable, value))
            {
                OnPropertyChanged(nameof(HasUndoable));
                OnPropertyChanged(nameof(LatestUndoableText));
            }
        }
    }

    public bool HasUndoable => _latestUndoable is not null;

    public string? LatestUndoableText =>
        _latestUndoable is { } item ? UiText.LatestUndoableText(item.TimeText, item.AddedNotUndoneCount, item.FailedNeedsUndoCount) : null;

    public string UndoButtonText => UiText.UndoButton;

    public AsyncCommand RefreshCommand { get; }

    /// <summary>Parameter: the <see cref="ImportHistoryItem"/> to undo (only when its <see cref="ImportHistoryItem.CanUndo"/>).</summary>
    public AsyncCommand UndoCommand { get; }

    public string CleanUpButtonText => UiText.CleanUpLeftoversButton;

    /// <summary>
    /// Parameter: the <see cref="ImportHistoryItem"/> whose old folders are moved to the Recycle Bin (only when its
    /// <see cref="ImportHistoryItem.CanCleanUp"/>; asks for confirmation first).
    /// </summary>
    public AsyncCommand CleanUpCommand { get; }

    /// <summary>Starts moving the old folders of an import from the list to the Recycle Bin (confirmation first). Never throws.</summary>
    public async Task CleanUpAsync(ImportHistoryItem? item)
    {
        try
        {
            if (item is { CanCleanUp: true } && _startCleanup is not null && CanStartCleanup())
            {
                await _startCleanup(item.BackupId);
            }
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Reads the backups again. Does nothing while another operation runs. Never throws.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            using var operation = _busy.TryBegin(UiText.ActivityLoadingHistory);
            if (operation is null)
            {
                return;
            }

            await RefreshCoreAsync();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Starts the undo of an import from the list. Never throws.</summary>
    public async Task UndoAsync(ImportHistoryItem? item)
    {
        try
        {
            if (item is { CanUndo: true } && CanStartUndo())
            {
                await _startUndo(item.BackupId);
            }
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>The load itself; the caller holds the busy state. Never throws.</summary>
    internal async Task RefreshCoreAsync()
    {
        try
        {
            var backups = await Task.Run(() => _createService().ListBackups());
            _lastBackups = backups;
            RebuildItems();
            LoadStatus = HistoryLoadStatus.Loaded;
        }
        catch (Exception ex)
        {
            // The status changes first, so that an empty list never looks like a successful load.
            LoadStatus = HistoryLoadStatus.Failed;
            Items.Clear();
            LatestUndoable = null;
            _notifications.Add(UiText.HistoryLoadFailed(ex));
        }

        RaiseCommands();
    }

    /// <summary>Rebuilds localized history rows after a live language switch without re-reading disk.</summary>
    public void RefreshLocalizedTexts()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(UndoButtonText));
        OnPropertyChanged(nameof(CleanUpButtonText));
        if (_loadStatus == HistoryLoadStatus.Loaded)
        {
            RebuildItems();
        }
        else
        {
            OnPropertyChanged(nameof(LatestUndoableText));
        }
    }

    private void RebuildItems()
    {
        var zone = _time.LocalTimeZone;
        var items = _lastBackups.Select(b => ToItem(b, zone)).ToList();
        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(item);
        }

        LatestUndoable = items.FirstOrDefault(i => i.CanUndo);
        OnPropertyChanged(nameof(LatestUndoableText));
    }

    internal void RaiseCommands()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        UndoCommand.RaiseCanExecuteChanged();
        CleanUpCommand.RaiseCanExecuteChanged();
    }

    private bool CanStartUndo()
    {
        try
        {
            return _canStartUndo();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
            return false;
        }
    }

    private bool CanStartCleanup()
    {
        if (_startCleanup is null || _canStartCleanup is null)
        {
            return false;
        }

        try
        {
            return _canStartCleanup();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
            return false;
        }
    }

    internal static ImportHistoryItem ToItem(BackupInfo backup, TimeZoneInfo zone)
    {
        var localTime = InterruptedImportsViewModel.ToLocal(backup.CreatedAt, zone) ?? InterruptedImportsViewModel.TimeFromId(backup.Id);
        var timeText = localTime is { } t ? UiText.FormatTime(t) : UiText.UnknownTime;
        var unreadable = backup.Error is not null;
        var details = new List<string> { UiText.TechnicalLine(UiText.DetailBackupFolder, backup.Path) };
        if (backup.Error is { } error)
        {
            details.Add(UiText.TechnicalLine(UiText.DetailReason, error));
        }

        if (unreadable)
        {
            return new ImportHistoryItem(
                backup.Id,
                backup.Path,
                localTime,
                timeText,
                UiText.HistoryItemTitle(timeText),
                null,
                UiText.HistoryUnreadableTitle,
                IsUnreadable: true,
                IsInterrupted: false,
                CanUndo: false,
                [],
                null,
                0,
                0,
                0,
                null,
                UiText.HistoryUnreadableText,
                string.Join(Environment.NewLine, details));
        }

        var games = backup.GameEntries
            .Select(g =>
            {
                var undoneLocal = InterruptedImportsViewModel.ToLocal(g.UndoneAt, zone);
                return new HistoryGameItem(
                    UiText.GameName(g.Title, g.Directory),
                    g.Directory,
                    g.Status,
                    UiText.JournalGameStatusText(g.Status),
                    g.IsUndone,
                    g.IsUndone ? UiText.HistoryUndoneText(undoneLocal is { } u ? UiText.FormatTime(u) : UiText.UnknownTime) : null);
            })
            .ToList();
        details.AddRange(backup.GameEntries.Select(UiText.DetailHistoryGame));

        var addedNotUndone = backup.GameEntries.Count(g => g.Status == JournalGameStatus.Imported && !g.IsUndone);
        var failedNeedsUndo = backup.GameEntries.Count(g => g.Status == JournalGameStatus.Failed && !g.IsUndone && g.HasRollbackProblems);
        var leftovers = backup.GameEntries.SelectMany(g => g.Leftovers).ToList();
        var cleaned = leftovers.Count(l => l.IsCleanedUp);
        var cleanable = backup.GameEntries
            .Where(g => g.Status == JournalGameStatus.Imported && !g.IsUndone)
            .SelectMany(g => g.Leftovers)
            .Count(l => !l.IsCleanedUp);
        var added = backup.GameEntries.Count(g => g.Status == JournalGameStatus.Imported);
        var undone = backup.GameEntries.Count(g => g.Status == JournalGameStatus.Imported && g.IsUndone);
        return new ImportHistoryItem(
            backup.Id,
            backup.Path,
            localTime,
            timeText,
            UiText.HistoryItemTitle(timeText),
            backup.Outcome,
            backup.Outcome is { } outcome ? UiText.JournalOutcomeText(outcome) : UiText.HistoryUnreadableTitle,
            IsUnreadable: false,
            IsInterrupted: backup.IsIncomplete,
            CanUndo: !backup.IsIncomplete && (addedNotUndone > 0 || failedNeedsUndo > 0),
            games,
            games.Count == 0 ? null : UiText.HistoryGamesSummary(added, games.Count, undone, failedNeedsUndo),
            addedNotUndone,
            leftovers.Count,
            cleaned,
            UiText.HistoryLeftoversText(leftovers.Count, cleaned),
            backup.IsIncomplete ? UiText.HistoryInterruptedText : null,
            string.Join(Environment.NewLine, details))
        {
            CleanableLeftoverCount = cleanable,
            FailedNeedsUndoCount = failedNeedsUndo,
        };
    }
}
