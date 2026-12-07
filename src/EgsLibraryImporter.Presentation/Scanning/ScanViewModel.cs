using System.Collections.ObjectModel;
using System.ComponentModel;
using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Scanning;

public enum ScanState
{
    NotStarted,
    Running,
    Completed,

    /// <summary>Stopped by the user. The list is empty: results of an unfinished search are never shown.</summary>
    Cancelled,

    /// <summary>Failed unexpectedly. The list is empty and a message explains it.</summary>
    Failed,
}

/// <summary>
/// The search for games in the folder list: progress, cancel, the found games in list order and the messages about
/// the result. The list is emptied when a search starts; a cancelled or failed search leaves it empty.
/// </summary>
public sealed class ScanViewModel : ObservableObject
{
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(100);

    private readonly EpicPaths _paths;
    private readonly ScanOptions _options;
    private readonly ScanFoldersViewModel _folders;
    private readonly BusyTracker _busy;
    private readonly NotificationCenter _notifications;

    private ScanState _state = ScanState.NotStarted;
    private ScanResult? _lastResult;
    private string? _progressText;
    private string? _progressPath;
    private string? _summary;
    private string? _errorDetails;
    private bool _foldersChangedSinceScan;
    private volatile bool _foldersChangedDuringScan;
    private CancellationTokenSource? _cancellation;
    private int _runId;

    public ScanViewModel(
        EpicPaths paths,
        ScanOptions options,
        ScanFoldersViewModel folders,
        BusyTracker busy,
        NotificationCenter notifications)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(notifications);
        _paths = paths;
        _options = options;
        _folders = folders;
        _busy = busy;
        _notifications = notifications;

        ScanCommand = new AsyncCommand(ScanAsync, () => CanScan, notifications.ReportUnexpected);
        CancelCommand = new RelayCommand(Cancel, () => _state == ScanState.Running, notifications.ReportUnexpected);

        _busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                RaiseCommands();
            }
        };
        _folders.FoldersChanged += (_, _) =>
        {
            if (_state == ScanState.Running)
            {
                _foldersChangedDuringScan = true;
            }
            else if (_state == ScanState.Completed)
            {
                FoldersChangedSinceScan = true;
            }

            RaiseStatusChanged();
            RaiseCommands();
        };
    }

    /// <summary>Raised when the selection of a game in <see cref="Games"/> changes.</summary>
    public event EventHandler? SelectionChanged;

    public ScanState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsRunning));
                RaiseStatusChanged();
                RaiseCommands();
            }
        }
    }

    public bool IsRunning => _state == ScanState.Running;

    public bool CanScan => !_busy.IsBusy && _folders.HasFolders;

    public string StatusTitle => UiText.ScanStateTitle(_state, _folders.HasFolders);

    public string StatusText => UiText.ScanStateText(_state, _folders.HasFolders);

    /// <summary>Progress in plain words while the search runs; the summary afterwards.</summary>
    public string? ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    /// <summary>The folder being looked at right now.</summary>
    public string? ProgressPath
    {
        get => _progressPath;
        private set => SetProperty(ref _progressPath, value);
    }

    /// <summary>After a finished search: how many games were found and what they need.</summary>
    public string? Summary
    {
        get => _summary;
        private set => SetProperty(ref _summary, value);
    }

    /// <summary>Technical details of a failed search.</summary>
    public string? ErrorDetails
    {
        get => _errorDetails;
        private set => SetProperty(ref _errorDetails, value);
    }

    /// <summary>The folder list changed after the last finished search.</summary>
    public bool FoldersChangedSinceScan
    {
        get => _foldersChangedSinceScan;
        private set
        {
            if (SetProperty(ref _foldersChangedSinceScan, value))
            {
                OnPropertyChanged(nameof(OutdatedText));
            }
        }
    }

    public string? OutdatedText => _foldersChangedSinceScan ? UiText.ScanResultOutdated : null;

    /// <summary>Result of the last finished search; null when none finished (or the last one was cancelled or failed).</summary>
    public ScanResult? LastResult
    {
        get => _lastResult;
        private set => SetProperty(ref _lastResult, value);
    }

    public ObservableCollection<GameItemViewModel> Games { get; } = [];

    /// <summary>Messages about the last finished search (folders, the launcher's lists, notes).</summary>
    public ObservableCollection<Notification> Notices { get; } = [];

    public AsyncCommand ScanCommand { get; }

    public RelayCommand CancelCommand { get; }

    /// <summary>Searches the folders of the list. Does nothing while another operation runs. Never throws.</summary>
    public async Task ScanAsync()
    {
        try
        {
            if (!_folders.HasFolders)
            {
                RaiseStatusChanged();
                return;
            }

            using var operation = _busy.TryBegin(UiText.ActivityScanning);
            if (operation is null)
            {
                return;
            }

            await RunScanCoreAsync();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Stops a running search; the list stays empty.</summary>
    public void Cancel()
    {
        try
        {
            _cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The search has just finished.
        }
    }

    /// <summary>The search itself; the caller holds the busy state. Never throws.</summary>
    internal async Task RunScanCoreAsync()
    {
        _foldersChangedDuringScan = false;
        var roots = _folders.Folders.ToList();
        if (roots.Count == 0)
        {
            RaiseStatusChanged();
            return;
        }

        var run = ++_runId;
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        ClearResults();
        ErrorDetails = null;
        Summary = null;
        FoldersChangedSinceScan = false;
        ProgressText = UiText.ScanStarting;
        ProgressPath = null;
        State = ScanState.Running;

        var progress = new ThrottledProgress<ScanProgress>(
            new UiProgress<ScanProgress>(
                p =>
                {
                    if (run == _runId && _state == ScanState.Running)
                    {
                        ProgressText = UiText.ScanProgressText(p);
                        ProgressPath = p.CurrentPath;
                    }
                },
                _notifications.ReportUnexpected),
            ProgressInterval,
            IsImportantProgress);

        try
        {
            var result = await new LibraryScanner(_paths, _options).ScanAsync(roots, progress, cancellation.Token);
            ApplyResult(result);

            // The list may have changed while the search ran: then the result does not cover the current list.
            FoldersChangedSinceScan = _foldersChangedDuringScan || !SameFolders(roots, _folders.Folders);
            State = ScanState.Completed;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            ClearResults();
            ProgressText = null;
            ProgressPath = null;
            State = ScanState.Cancelled;
        }
        catch (Exception ex)
        {
            ClearResults();
            ProgressText = null;
            ProgressPath = null;
            ErrorDetails = ex.ToString();
            State = ScanState.Failed;
            _notifications.Add(UiText.ScanFailed(ex.ToString()));
        }
        finally
        {
            _cancellation = null;
        }
    }

    private void ApplyResult(ScanResult result)
    {
        var items = GameItemViewModel.Sort(result.Games.Select(g => new GameItemViewModel(g)));
        foreach (var item in items)
        {
            item.PropertyChanged += OnGamePropertyChanged;
            Games.Add(item);
        }

        foreach (var notice in ScanNotices.Build(result))
        {
            Notices.Add(notice);
        }

        LastResult = result;
        ProgressText = null;
        ProgressPath = null;
        Summary = UiText.ScanSummary(
            items.Count,
            items.Count(g => g.CanImport),
            items.Count(g => g.IsAlreadyRegistered),
            items.Count(g => !g.CanImport && !g.IsAlreadyRegistered));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Key phase transitions (entering analysis and its final game) bypass throttling.</summary>
    internal static bool IsImportantProgress(ScanProgress progress) =>
        progress.Phase == ScanPhase.Analyzing && (progress.GamesAnalyzed == 0 || progress.GamesAnalyzed + 1 >= progress.GamesFound);

    /// <summary>Both lists hold the same folders (compared with <see cref="PathComparison"/>; order does not matter).</summary>
    internal static bool SameFolders(IReadOnlyCollection<string> scanned, IReadOnlyCollection<string> current) =>
        scanned.Count == current.Count
        && scanned.All(s => current.Any(c => PathComparison.AreEqual(s, c)))
        && current.All(c => scanned.Any(s => PathComparison.AreEqual(s, c)));

    private void ClearResults()
    {
        foreach (var item in Games)
        {
            item.PropertyChanged -= OnGamePropertyChanged;
        }

        var hadSelection = Games.Any(g => g.IsSelected);
        Games.Clear();
        Notices.Clear();
        LastResult = null;
        if (hadSelection)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnGamePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameItemViewModel.IsSelected))
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RaiseStatusChanged()
    {
        OnPropertyChanged(nameof(StatusTitle));
        OnPropertyChanged(nameof(StatusText));
    }

    private void RaiseCommands()
    {
        OnPropertyChanged(nameof(CanScan));
        ScanCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
    }
}
