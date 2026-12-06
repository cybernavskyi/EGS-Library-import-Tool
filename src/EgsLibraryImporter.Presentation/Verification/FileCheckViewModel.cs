using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Verification;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Verification;

public enum FileCheckState
{
    /// <summary>No check is running or shown.</summary>
    None,

    /// <summary>The files are being read; the check can be stopped at any time.</summary>
    Running,

    /// <summary>Every file was checked; the result is shown.</summary>
    Completed,

    /// <summary>The user stopped the check; no result is shown (not every file was checked).</summary>
    Cancelled,

    /// <summary>The check could not run (for example the game's information file can't be read).</summary>
    Failed,
}

/// <summary>A kind of difference between the game's files and its information file (manifest).</summary>
public enum FileProblemKind
{
    Missing,
    DifferentSize,
    DifferentContent,
    Unreadable,
}

/// <summary>Files with one kind of problem: the first <see cref="FileCheckViewModel.MaxListedFiles"/> and the total number.</summary>
/// <param name="MoreText">How many more files are not listed; null when all are listed.</param>
public sealed record FileProblemGroup(
    FileProblemKind Kind,
    string Title,
    string Explanation,
    int TotalCount,
    IReadOnlyList<string> Files,
    string? MoreText);

/// <summary>
/// The full check of a game's files: every file listed in the game's information file is read and compared with it.
/// Reads only, changes nothing. Holds the common busy state while it runs and can be stopped at any time; stopping is
/// not an error. No method throws. Used from the interface thread.
/// </summary>
public sealed class FileCheckViewModel : ObservableObject
{
    /// <summary>How many files of each kind of problem are listed.</summary>
    public const int MaxListedFiles = 20;

    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(100);

    private readonly BusyTracker _busy;
    private readonly NotificationCenter _notifications;
    private readonly Func<bool> _canStart;
    private readonly bool _sizeMismatchBlocksImport;

    private FileCheckState _state = FileCheckState.None;
    private string? _gameTitle;
    private string? _gameFolder;
    private bool _isRegisteredGame;
    private string? _statusTitle;
    private string? _statusText;
    private string? _statusDetails;
    private NotificationSeverity _statusSeverity = NotificationSeverity.Info;
    private double _progressFraction;
    private string? _progressText;
    private string? _currentFile;
    private string? _processedText;
    private HashVerificationResult? _result;
    private IReadOnlyList<FileProblemGroup> _problemGroups = [];
    private string? _adviceText;
    private CancellationTokenSource? _cancellation;
    private int _runId;

    /// <param name="canStart">Whether a check can start now (nothing else waits for a confirmation).</param>
    /// <param name="sizeMismatchBlocksImport">The search's setting: files of a different size block the import (for the advice).</param>
    internal FileCheckViewModel(BusyTracker busy, NotificationCenter notifications, Func<bool> canStart, bool sizeMismatchBlocksImport)
    {
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(canStart);
        _busy = busy;
        _notifications = notifications;
        _canStart = canStart;
        _sizeMismatchBlocksImport = sizeMismatchBlocksImport;

        StartCommand = new AsyncCommand(p => StartAsync(p as GameItemViewModel), p => CanStartFor(p as GameItemViewModel), notifications.ReportUnexpected);
        CancelCommand = new RelayCommand(Cancel, () => _state == FileCheckState.Running, notifications.ReportUnexpected);
        CloseCommand = new RelayCommand(Close, () => _state is FileCheckState.Completed or FileCheckState.Cancelled or FileCheckState.Failed, notifications.ReportUnexpected);

        _busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                RaiseCommands();
            }
        };
    }

    public FileCheckState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsActive));
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(IsCompleted));
                OnPropertyChanged(nameof(IsCancelled));
                OnPropertyChanged(nameof(IsFailed));
                RaiseCommands();
            }
        }
    }

    public bool IsActive => _state != FileCheckState.None;

    public bool IsRunning => _state == FileCheckState.Running;

    public bool IsCompleted => _state == FileCheckState.Completed;

    public bool IsCancelled => _state == FileCheckState.Cancelled;

    public bool IsFailed => _state == FileCheckState.Failed;

    /// <summary>A check can start now: none runs, no operation runs and nothing waits for a confirmation.</summary>
    public bool CanStart => _state != FileCheckState.Running && !_busy.IsBusy && SafeCanStart();

    /// <summary>What the user should know before starting a check.</summary>
    public string StartNote => UiText.FileCheckStartNote;

    public string StartButtonText => UiText.FileCheckButton;

    public string CancelButtonText => UiText.FileCheckStopButton;

    public string CloseButtonText => UiText.CloseButton;

    public string? GameTitle
    {
        get => _gameTitle;
        private set => SetProperty(ref _gameTitle, value);
    }

    public string? GameFolder
    {
        get => _gameFolder;
        private set => SetProperty(ref _gameFolder, value);
    }

    /// <summary>The checked game is already in the launcher's list (the advice differs).</summary>
    public bool IsRegisteredGame
    {
        get => _isRegisteredGame;
        private set => SetProperty(ref _isRegisteredGame, value);
    }

    public string? StatusTitle
    {
        get => _statusTitle;
        private set => SetProperty(ref _statusTitle, value);
    }

    public string? StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Technical details (texts of the core, file names, checksums); shown only on request.</summary>
    public string? StatusDetails
    {
        get => _statusDetails;
        private set => SetProperty(ref _statusDetails, value);
    }

    public NotificationSeverity StatusSeverity
    {
        get => _statusSeverity;
        private set => SetProperty(ref _statusSeverity, value);
    }

    /// <summary>Done part of the check, 0 to 1, counted by bytes.</summary>
    public double ProgressFraction
    {
        get => _progressFraction;
        private set => SetProperty(ref _progressFraction, value);
    }

    /// <summary>"File N of M" while the check runs.</summary>
    public string? ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    /// <summary>The file being read now (relative to the game folder).</summary>
    public string? CurrentFile
    {
        get => _currentFile;
        private set => SetProperty(ref _currentFile, value);
    }

    /// <summary>How much has been checked of how much, in plain units.</summary>
    public string? ProcessedText
    {
        get => _processedText;
        private set => SetProperty(ref _processedText, value);
    }

    /// <summary>The result of a completed check; null otherwise.</summary>
    public HashVerificationResult? Result
    {
        get => _result;
        private set
        {
            if (SetProperty(ref _result, value))
            {
                OnPropertyChanged(nameof(IsAllGood));
            }
        }
    }

    /// <summary>The check completed and every file matches.</summary>
    public bool IsAllGood => _result is { IsValid: true };

    /// <summary>The kinds of problems found, each with its files (only kinds that occurred).</summary>
    public IReadOnlyList<FileProblemGroup> ProblemGroups
    {
        get => _problemGroups;
        private set => SetProperty(ref _problemGroups, value);
    }

    /// <summary>What the problems mean for this game and what can be done; null when there are none.</summary>
    public string? AdviceText
    {
        get => _adviceText;
        private set => SetProperty(ref _adviceText, value);
    }

    /// <summary>Parameter: the <see cref="GameItemViewModel"/> whose files are checked.</summary>
    public AsyncCommand StartCommand { get; }

    /// <summary>Stops a running check; nothing was changed, so nothing has to be undone.</summary>
    public RelayCommand CancelCommand { get; }

    public RelayCommand CloseCommand { get; }

    /// <summary>A check of <paramref name="game"/> can start now: it has a readable information file and <see cref="CanStart"/>.</summary>
    public bool CanStartFor(GameItemViewModel? game) => game is { CanCheckFiles: true } && CanStart;

    /// <summary>Checks every file of <paramref name="game"/>. Reads only. Never throws.</summary>
    public async Task StartAsync(GameItemViewModel? game)
    {
        try
        {
            if (!CanStartFor(game) || game!.Game.SelectedManifest is not { IsReadable: true } manifest)
            {
                return;
            }

            using var operation = _busy.TryBegin(UiText.ActivityCheckingFiles(game.Title));
            if (operation is null)
            {
                return;
            }

            Reset();
            var run = ++_runId;
            GameTitle = game.Title;
            GameFolder = game.Directory;
            IsRegisteredGame = game.IsAlreadyRegistered;
            ProgressText = UiText.FileCheckReadingManifest;
            SetStatus(UiText.FileCheckRunningTitle(game.Title), UiText.FileCheckRunningText, null, NotificationSeverity.Info);
            State = FileCheckState.Running;

            using var cancellation = new CancellationTokenSource();
            _cancellation = cancellation;
            var token = cancellation.Token;
            var directory = game.Directory;
            var manifestPath = manifest.FilePath;
            var progress = new ThrottledProgress<HashVerificationProgress>(
                new UiProgress<HashVerificationProgress>(
                    p =>
                    {
                        if (run == _runId && _state == FileCheckState.Running)
                        {
                            ApplyProgress(p);
                        }
                    },
                    _notifications.ReportUnexpected),
                ProgressInterval,
                p => p.FilesProcessed >= p.FilesTotal);

            try
            {
                BuildManifest built;
                try
                {
                    built = await ManifestReader.ReadFileAsync(manifestPath, token);
                }
                catch (ManifestFormatException ex)
                {
                    Fail(UiText.FileCheckManifestErrorText(ex.Kind), ex.ToString());
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Fail(UiText.FileCheckManifestUnreadableText, ex.ToString());
                    return;
                }

                var result = await Task.Run(() => ManifestHashVerifier.VerifyAsync(directory, built, progress, token), token);
                ApplyResult(result);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                ApplyCancelled();
            }
            catch (Exception ex)
            {
                Fail(UiText.FileCheckUnexpectedText, ex.ToString());
            }
            finally
            {
                _cancellation = null;
            }
        }
        catch (Exception ex)
        {
            if (_state == FileCheckState.Running)
            {
                Fail(UiText.FileCheckUnexpectedText, ex.ToString());
            }
            else
            {
                _notifications.ReportUnexpected(ex);
            }
        }
    }

    /// <summary>Stops a running check. Never throws.</summary>
    public void Cancel()
    {
        try
        {
            _cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The check has just finished.
        }
    }

    /// <summary>Closes a shown result.</summary>
    public void Close()
    {
        if (_state is FileCheckState.Completed or FileCheckState.Cancelled or FileCheckState.Failed)
        {
            Reset();
            State = FileCheckState.None;
        }
    }

    internal void RaiseCommands()
    {
        OnPropertyChanged(nameof(CanStart));
        StartCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        CloseCommand.RaiseCanExecuteChanged();
    }

    private bool SafeCanStart()
    {
        try
        {
            return _canStart();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
            return false;
        }
    }

    private void ApplyProgress(HashVerificationProgress progress)
    {
        ProgressFraction = progress.BytesTotal > 0
            ? Math.Clamp(progress.BytesProcessed / (double)progress.BytesTotal, 0, 1)
            : progress.FilesTotal > 0 ? Math.Clamp(progress.FilesProcessed / (double)progress.FilesTotal, 0, 1) : 1;
        ProgressText = UiText.FileCheckProgressText(progress.FilesProcessed, progress.FilesTotal);
        CurrentFile = string.IsNullOrEmpty(progress.CurrentFile) ? null : progress.CurrentFile;
        ProcessedText = UiText.FileCheckProcessedText(progress.BytesProcessed, progress.BytesTotal);
    }

    private void ApplyResult(HashVerificationResult result)
    {
        Result = result;
        ProgressFraction = 1;
        ProgressText = UiText.FileCheckProgressText(result.TotalFiles, result.TotalFiles);
        CurrentFile = null;

        var groups = new List<FileProblemGroup>();
        AddGroup(groups, FileProblemKind.Missing, result.Missing);
        AddGroup(groups, FileProblemKind.DifferentSize, result.SizeMismatches.Select(m => UiText.FileCheckSizeLine(m.RelativePath, m.ExpectedSize, m.ActualSize)).ToList());
        AddGroup(groups, FileProblemKind.DifferentContent, result.HashMismatches.Select(m => m.RelativePath).ToList());
        AddGroup(groups, FileProblemKind.Unreadable, result.Unreadable.Select(u => u.Path).ToList());
        ProblemGroups = groups;

        if (result.IsValid)
        {
            AdviceText = null;
            SetStatus(UiText.FileCheckAllGoodTitle, UiText.FileCheckAllGoodText(result.TotalFiles, result.TotalBytes), null, NotificationSeverity.Success);
        }
        else
        {
            AdviceText = UiText.FileCheckAdvice(_isRegisteredGame, result.Missing.Count > 0, result.SizeMismatches.Count > 0, _sizeMismatchBlocksImport);
            SetStatus(
                UiText.FileCheckProblemsTitle,
                UiText.FileCheckProblemsText(result.TotalFiles, result.Missing.Count, result.SizeMismatches.Count, result.HashMismatches.Count, result.Unreadable.Count),
                Details(result),
                NotificationSeverity.Warning);
        }

        State = FileCheckState.Completed;
    }

    private static void AddGroup(List<FileProblemGroup> groups, FileProblemKind kind, IReadOnlyList<string> files)
    {
        if (files.Count == 0)
        {
            return;
        }

        groups.Add(new FileProblemGroup(
            kind,
            UiText.FileProblemTitle(kind, files.Count),
            UiText.FileProblemExplanation(kind),
            files.Count,
            files.Take(MaxListedFiles).ToList(),
            files.Count > MaxListedFiles ? UiText.FileCheckMoreFiles(files.Count - MaxListedFiles) : null));
    }

    private static string Details(HashVerificationResult result)
    {
        var lines = new List<string>();
        lines.AddRange(result.Missing.Take(MaxListedFiles).Select(f => UiText.TechnicalLine(UiText.DetailMissingFile, f)));
        lines.AddRange(result.SizeMismatches.Take(MaxListedFiles).Select(m => UiText.TechnicalLine(UiText.DetailDifferentSize, UiText.DetailSizes(m.RelativePath, m.ExpectedSize, m.ActualSize))));
        lines.AddRange(result.HashMismatches.Take(MaxListedFiles).Select(m => UiText.TechnicalLine(UiText.DetailDifferentContent, UiText.DetailChecksums(m.RelativePath, m.ExpectedSha1, m.ActualSha1))));
        lines.AddRange(result.Unreadable.Take(MaxListedFiles).Select(u => UiText.TechnicalLine(UiText.DetailUnreadableFile, UiText.DetailPathAndReason(u.Path, u.Reason))));
        return string.Join(Environment.NewLine, lines);
    }

    private void ApplyCancelled()
    {
        Result = null;
        ProblemGroups = [];
        AdviceText = null;
        ProgressText = null;
        CurrentFile = null;
        SetStatus(UiText.FileCheckCancelledTitle, UiText.FileCheckCancelledText, null, NotificationSeverity.Info);
        State = FileCheckState.Cancelled;
    }

    private void Fail(string text, string details)
    {
        Result = null;
        ProblemGroups = [];
        AdviceText = null;
        ProgressText = null;
        CurrentFile = null;
        SetStatus(UiText.FileCheckFailedTitle, text, details, NotificationSeverity.Error);
        State = FileCheckState.Failed;
    }

    private void SetStatus(string title, string text, string? details, NotificationSeverity severity)
    {
        StatusTitle = title;
        StatusText = text;
        StatusDetails = details;
        StatusSeverity = severity;
    }

    private void Reset()
    {
        _runId++;
        GameTitle = null;
        GameFolder = null;
        IsRegisteredGame = false;
        ProgressFraction = 0;
        ProgressText = null;
        CurrentFile = null;
        ProcessedText = null;
        Result = null;
        ProblemGroups = [];
        AdviceText = null;
        StatusTitle = null;
        StatusText = null;
        StatusDetails = null;
        StatusSeverity = NotificationSeverity.Info;
    }
}
