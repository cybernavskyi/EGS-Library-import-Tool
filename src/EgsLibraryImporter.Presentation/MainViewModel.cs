using System.ComponentModel;
using System.Globalization;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Cleanup;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.History;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Scanning;
using EgsLibraryImporter.Presentation.Text;
using EgsLibraryImporter.Presentation.Verification;

namespace EgsLibraryImporter.Presentation;

/// <summary>
/// The window's root model: launcher state, folder list, search, unfinished imports, messages, whether the import
/// is available, the operations (import, undo, recovery of an unfinished import, removal of a backup without a
/// readable record, cleanup of old folders, full check of a game's files) and the import history. One operation runs
/// at a time, and one operation panel is shown at a time. Create and use it on the interface thread.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private IReadOnlyList<GameItemViewModel> _selectedGames = [];
    private int _importableCount;
    private int _hiddenSelectedCount;
    private ImportBlocker _importBlocker = ImportBlocker.Busy;
    private bool _isInitialized;
    private bool _initializing;

    public MainViewModel(AppDependencies dependencies)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        ArgumentNullException.ThrowIfNull(dependencies.ImportSettings);
        ArgumentNullException.ThrowIfNull(dependencies.Services);
        ArgumentNullException.ThrowIfNull(dependencies.SettingsStore);
        Dependencies = dependencies;

        // The flows below refer to each other only through these lambdas, which run after the constructor.
        Busy = new BusyTracker();
        Notifications = new NotificationCenter();
        Launcher = new LauncherViewModel(
            dependencies.Services.Launcher,
            Busy,
            Notifications,
            () => LauncherListBackup.SaveBeforeClose(dependencies.ImportSettings.Paths, dependencies.ImportSettings.BackupRoot, dependencies.Services.Time));
        Folders = new ScanFoldersViewModel(dependencies.SettingsStore, dependencies.Paths, Notifications);
        Scan = new ScanViewModel(dependencies.Paths, dependencies.ScanOptions ?? new(), Folders, Busy, Notifications);
        InterruptedImports = new InterruptedImportsViewModel(dependencies.ImportSettings, dependencies.Services, Busy, Notifications)
        {
            CreateService = dependencies.CreateImportService,
        };
        ImportFlow = new ImportFlowViewModel(
            dependencies.CreateImportService,
            Busy,
            Notifications,
            () => CanImport && !IsAnotherFlowConfirming(ImportFlow),
            GetImportSelection,
            () => ImportAvailability.EvaluateConfirmation(Busy.IsBusy, InterruptedImports.HasItems, InterruptedImports.CheckStatus, Launcher.State),
            () => Scan.LastResult,
            RefreshAfterOperationAsync,
            StartRollbackAsync,
            dependencies.ImportSettings.BackupsToKeep,
            StartCleanupAsync,
            CanStartCleanup);
        RollbackFlow = new RollbackFlowViewModel(
            dependencies.CreateImportService,
            Busy,
            Notifications,
            () => !Busy.IsBusy && !IsAnotherFlowConfirming(RollbackFlow),
            () => ImportAvailability.EvaluateUndoConfirmation(Busy.IsBusy, Launcher.State),
            RefreshAfterOperationAsync);
        RecoveryFlow = new RecoveryFlowViewModel(
            dependencies.CreateImportService,
            Busy,
            Notifications,
            () => !IsAnotherFlowConfirming(RecoveryFlow),
            () => ImportAvailability.EvaluateUndoConfirmation(Busy.IsBusy, Launcher.State),
            RefreshAfterOperationAsync);
        DismissFlow = new DismissBackupFlowViewModel(
            dependencies.CreateImportService,
            Busy,
            Notifications,
            () => !IsAnotherFlowConfirming(DismissFlow),
            () => ImportAvailability.EvaluateDismissConfirmation(Busy.IsBusy),
            RefreshAfterOperationAsync);
        CleanupFlow = new CleanupFlowViewModel(
            dependencies.CreateImportService,
            Busy,
            Notifications,
            () => !IsAnotherFlowConfirming(CleanupFlow),
            () => ImportAvailability.EvaluateUndoConfirmation(Busy.IsBusy, Launcher.State),
            RefreshAfterOperationAsync);
        FileCheck = new FileCheckViewModel(
            Busy,
            Notifications,
            () => !IsAnotherFlowConfirming(FileCheck),
            (dependencies.ScanOptions ?? new()).SizeMismatchBlocksImport);
        History = new ImportHistoryViewModel(
            dependencies.CreateImportService,
            dependencies.Services.Time,
            Busy,
            Notifications,
            StartRollbackAsync,
            () => CanStartRollback,
            StartCleanupAsync,
            CanStartCleanup);

        InitializeCommand = new AsyncCommand(InitializeAsync, () => !_isInitialized && !Busy.IsBusy, Notifications.ReportUnexpected);
        RescanCommand = new AsyncCommand(RescanAsync, () => Scan.CanScan, Notifications.ReportUnexpected);
        RefreshLauncherCommand = new AsyncCommand(RefreshLauncherAsync, null, Notifications.ReportUnexpected);
        UndoLatestImportCommand = new AsyncCommand(UndoLatestImportAsync, () => History.LatestUndoable is not null && CanStartRollback, Notifications.ReportUnexpected);
        RecoverCommand = new AsyncCommand(
            p => p is InterruptedImportItem item ? StartRecoveryAsync(item.BackupId) : Task.CompletedTask,
            p => p is InterruptedImportItem { CanRecover: true } && RecoveryFlow.CanStart,
            Notifications.ReportUnexpected);
        DismissBackupCommand = new AsyncCommand(
            p => p is InterruptedImportItem item ? StartDismissAsync(item.BackupId) : Task.CompletedTask,
            p => p is InterruptedImportItem { CanDismiss: true } && DismissFlow.CanStart,
            Notifications.ReportUnexpected);
        CheckFilesCommand = new AsyncCommand(
            p => StartFileCheckAsync(p as GameItemViewModel),
            p => FileCheck.CanStartFor(p as GameItemViewModel),
            Notifications.ReportUnexpected);

        Busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(CanChangeLanguage));
                InitializeCommand.RaiseCanExecuteChanged();
                RescanCommand.RaiseCanExecuteChanged();
                UpdateImportAvailability();
                RaiseOperationCommands();
            }
            else if (e.PropertyName == nameof(BusyTracker.CurrentActivity))
            {
                OnPropertyChanged(nameof(CurrentActivity));
                OnPropertyChanged(nameof(StatusLine));
            }
        };
        Scan.PropertyChanged += OnPartChanged;
        Scan.SelectionChanged += (_, _) =>
        {
            UpdateImportAvailability();
            ImportFlow.CheckPlanIsCurrent();
        };
        Scan.FilterChanged += (_, _) => UpdateHiddenSelected();
        Launcher.PropertyChanged += OnPartChanged;
        InterruptedImports.PropertyChanged += OnPartChanged;
        Folders.FoldersChanged += (_, _) => RescanCommand.RaiseCanExecuteChanged();
        ImportFlow.PropertyChanged += OnFlowChanged;
        RollbackFlow.PropertyChanged += OnFlowChanged;
        RecoveryFlow.PropertyChanged += OnFlowChanged;
        DismissFlow.PropertyChanged += OnFlowChanged;
        CleanupFlow.PropertyChanged += OnFlowChanged;
        FileCheck.PropertyChanged += OnFlowChanged;
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ImportHistoryViewModel.LatestUndoable))
            {
                UndoLatestImportCommand.RaiseCanExecuteChanged();
            }
        };

        UpdateImportAvailability();
    }

    public AppDependencies Dependencies { get; }

    public BusyTracker Busy { get; }

    public NotificationCenter Notifications { get; }

    public LauncherViewModel Launcher { get; }

    public ScanFoldersViewModel Folders { get; }

    public ScanViewModel Scan { get; }

    public InterruptedImportsViewModel InterruptedImports { get; }

    /// <summary>Importing the selected games: plan, confirmation, the import and its result.</summary>
    public ImportFlowViewModel ImportFlow { get; }

    /// <summary>Undoing an import: check, confirmation, the undo and its result.</summary>
    public RollbackFlowViewModel RollbackFlow { get; }

    /// <summary>Recovering an import that did not finish: check, confirmation, the recovery and its result.</summary>
    public RecoveryFlowViewModel RecoveryFlow { get; }

    /// <summary>Moving a backup folder without a readable record to the Recycle Bin: check, confirmation, the move and its result.</summary>
    public DismissBackupFlowViewModel DismissFlow { get; }

    /// <summary>Moving the old folders left by an import to the Recycle Bin: check, confirmation, the move and its result.</summary>
    public CleanupFlowViewModel CleanupFlow { get; }

    /// <summary>The full check of a game's files (reads only).</summary>
    public FileCheckViewModel FileCheck { get; }

    /// <summary>Earlier imports and whether each can be undone.</summary>
    public ImportHistoryViewModel History { get; }

    public bool IsBusy => Busy.IsBusy;

    /// <summary>What the program does right now; null when idle.</summary>
    public string? CurrentActivity => Busy.CurrentActivity;

    /// <summary>The status line: what the program does right now, or that it is ready. Never null.</summary>
    public string StatusLine => Busy.CurrentActivity ?? UiText.StatusReady;

    public bool IsInitialized
    {
        get => _isInitialized;
        private set => SetProperty(ref _isInitialized, value);
    }

    /// <summary>Games selected for import (only importable games can be selected).</summary>
    public IReadOnlyList<GameItemViewModel> SelectedGames
    {
        get => _selectedGames;
        private set => SetProperty(ref _selectedGames, value);
    }

    public int SelectedCount => _selectedGames.Count;

    /// <summary>Number of games in the list that can be imported.</summary>
    public int ImportableCount
    {
        get => _importableCount;
        private set => SetProperty(ref _importableCount, value);
    }

    public string SelectionSummary => UiText.SelectionSummary(SelectedCount, ImportableCount);

    public long SelectedTotalBytes => _selectedGames.Sum(g => g.SizeBytes);

    public string SelectedSummaryText => UiText.SelectionSummaryWithSize(SelectedCount, SelectedTotalBytes);

    /// <summary>D3: selected games currently hidden by the active status filter or search query.</summary>
    public int HiddenSelectedCount
    {
        get => _hiddenSelectedCount;
        private set
        {
            if (SetProperty(ref _hiddenSelectedCount, value))
            {
                OnPropertyChanged(nameof(HasHiddenSelected));
                OnPropertyChanged(nameof(HiddenSelectedText));
            }
        }
    }

    public bool HasHiddenSelected => _hiddenSelectedCount > 0;

    public string? HiddenSelectedText => _hiddenSelectedCount > 0 ? UiText.HiddenByFilterText(_hiddenSelectedCount) : null;

    public string ImportButtonText => UiText.ImportSelectedButtonWithCount(SelectedCount);

    public ImportBlocker ImportBlocker
    {
        get => _importBlocker;
        private set
        {
            if (SetProperty(ref _importBlocker, value))
            {
                OnPropertyChanged(nameof(CanImport));
                OnPropertyChanged(nameof(ImportUnavailableReason));
                OnPropertyChanged(nameof(HasImportUnavailableReason));
                OnPropertyChanged(nameof(IsLauncherBlocker));
            }
        }
    }

    public bool CanImport => _importBlocker == ImportBlocker.None;

    /// <summary>Importing is unavailable and <see cref="ImportUnavailableReason"/> says why.</summary>
    public bool HasImportUnavailableReason => _importBlocker != ImportBlocker.None;

    /// <summary>True when Epic Games Launcher running is the active blocker for import.</summary>
    public bool IsLauncherBlocker => _importBlocker == ImportBlocker.LauncherRunning;

    /// <summary>True when any operation panel (import, undo, recovery, dismiss, cleanup, file check) is active.</summary>
    public bool IsOperationActive =>
        ImportFlow.IsActive
        || RollbackFlow.IsActive
        || RecoveryFlow.IsActive
        || DismissFlow.IsActive
        || CleanupFlow.IsActive
        || FileCheck.IsActive;

    /// <summary>Language can be switched live while idle and no operation panel is open.</summary>
    public bool CanChangeLanguage => !IsBusy && !IsOperationActive;

    /// <summary>Applies an explicit language, persists it, and refreshes all ViewModel texts under Busy lock (B3).</summary>
    public Task ChangeLanguageAsync(AppLanguage language) => ChangeLanguageAsync((AppLanguage?)language, null);

    /// <summary>
    /// Applies an explicit language or Auto (null -> system UI culture), persists it while respecting damaged settings
    /// files (A2), and refreshes all ViewModel texts under Busy lock so no operation or duplicate switch can race (B3).
    /// </summary>
    public async Task ChangeLanguageAsync(AppLanguage? explicitLanguage, CultureInfo? systemUiCulture)
    {
        if (!CanChangeLanguage)
        {
            return;
        }

        using var operation = Busy.TryBegin(UiText.ActivityChangingLanguage);
        if (operation is null)
        {
            return;
        }

        var target = explicitLanguage ?? AppLanguages.DetectFromCulture(systemUiCulture ?? CultureInfo.CurrentUICulture);
        UiText.SetLanguage(target);
        await Folders.SaveLanguageAsync(explicitLanguage);
        RefreshLocalizedTexts();
    }

    /// <summary>Refreshes every ViewModel's localized text after a language change.</summary>
    public void RefreshLocalizedTexts()
    {
        Folders.RefreshLocalizedTexts();
        Launcher.RefreshLocalizedTexts();
        Scan.RefreshLocalizedTexts();
        InterruptedImports.RefreshLocalizedTexts();
        History.RefreshLocalizedTexts();
        UpdateHiddenSelected();
        OnPropertyChanged(nameof(StatusLine));
        OnPropertyChanged(nameof(SelectionSummary));
        OnPropertyChanged(nameof(SelectedSummaryText));
        OnPropertyChanged(nameof(HiddenSelectedText));
        OnPropertyChanged(nameof(ImportButtonText));
        OnPropertyChanged(nameof(ImportUnavailableReason));
    }

    /// <summary>One plain reason why importing is unavailable; null when it is available.</summary>
    public string? ImportUnavailableReason => UiText.ImportBlockedReason(_importBlocker);

    public AsyncCommand InitializeCommand { get; }

    public AsyncCommand RescanCommand { get; }

    public AsyncCommand RefreshLauncherCommand { get; }

    /// <summary>Undo of the newest import that can be undone, with one button on the main screen (asks for confirmation first).</summary>
    public AsyncCommand UndoLatestImportCommand { get; }

    /// <summary>Parameter: an <see cref="InterruptedImportItem"/> of an import that did not finish; starts its recovery (confirmation first).</summary>
    public AsyncCommand RecoverCommand { get; }

    /// <summary>
    /// Parameter: an <see cref="InterruptedImportItem"/> of a backup folder without a readable record; starts moving it to
    /// the Recycle Bin (confirmation first).
    /// </summary>
    public AsyncCommand DismissBackupCommand { get; }

    /// <summary>Parameter: the <see cref="GameItemViewModel"/> whose files are checked in full (reads only).</summary>
    public AsyncCommand CheckFilesCommand { get; }

    /// <summary>An undo can be started now: nothing runs and no other operation waits for confirmation.</summary>
    public bool CanStartRollback => RollbackFlow.CanStart;

    /// <summary>
    /// Start of the window: loads the folder list, checks the launcher and unfinished imports, and searches right away
    /// when folders were saved. Runs once. Never throws.
    /// </summary>
    public async Task InitializeAsync()
    {
        if (_isInitialized || _initializing)
        {
            return;
        }

        using var operation = Busy.TryBegin(UiText.ActivityStarting);
        if (operation is null)
        {
            return;
        }

        _initializing = true;
        try
        {
            Busy.Update(UiText.ActivityLoadingSettings);
            await Folders.LoadAsync();

            Busy.Update(UiText.ActivityCheckingLauncher);
            await Launcher.RefreshAsync();

            Busy.Update(UiText.ActivityCheckingInterrupted);
            await InterruptedImports.RefreshCoreAsync();

            Busy.Update(UiText.ActivityLoadingHistory);
            await History.RefreshCoreAsync();

            IsInitialized = true;
            if (Folders.HasFolders)
            {
                Busy.Update(UiText.ActivityScanning);
                await Scan.RunScanCoreAsync();
            }
        }
        catch (Exception ex)
        {
            Notifications.ReportUnexpected(ex);
        }
        finally
        {
            _initializing = false;
            IsInitialized = true;
            InitializeCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Searches the folders again. Never throws.</summary>
    public Task RescanAsync() => Scan.ScanAsync();

    /// <summary>Checks the launcher again. Never throws.</summary>
    public Task RefreshLauncherAsync() => Launcher.RefreshAsync();

    /// <summary>
    /// Starts the undo of an import: a trial run, then the confirmation. Closes a shown result first. Never throws.
    /// </summary>
    public async Task StartRollbackAsync(string backupId)
    {
        try
        {
            if (!CanStartRollback)
            {
                return;
            }

            await RollbackFlow.StartAsync(backupId);
        }
        catch (Exception ex)
        {
            Notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Starts the undo of the newest import that can be undone (asks for confirmation first). Never throws.</summary>
    public Task UndoLatestImportAsync() =>
        History.LatestUndoable is { } latest ? StartRollbackAsync(latest.BackupId) : Task.CompletedTask;

    /// <summary>Starts the recovery of an import that did not finish: a trial run, then the confirmation. Never throws.</summary>
    public Task StartRecoveryAsync(string backupId) => RecoveryFlow.StartAsync(backupId);

    /// <summary>Starts moving a backup folder without a readable record to the Recycle Bin: a check, then the confirmation. Never throws.</summary>
    public Task StartDismissAsync(string backupId) => DismissFlow.StartAsync(backupId);

    /// <summary>Starts moving the old folders left by an import to the Recycle Bin: a trial run, then the confirmation. Never throws.</summary>
    public Task StartCleanupAsync(string backupId) => CleanupFlow.StartAsync(backupId);

    /// <summary>Checks every file of a game in full (reads only; can be stopped). Never throws.</summary>
    public Task StartFileCheckAsync(GameItemViewModel? game) => FileCheck.StartAsync(game);

    /// <summary>
    /// After an operation that changed something (whatever its outcome): the launcher state, the unfinished imports,
    /// the history and the game list are read again, so that every status matches the disk. When no folders are left,
    /// the previous search results are cleared. The caller holds the busy state. Never throws.
    /// </summary>
    internal async Task RefreshAfterOperationAsync()
    {
        try
        {
            Busy.Update(UiText.ActivityCheckingLauncher);
            await Launcher.RefreshAsync();

            Busy.Update(UiText.ActivityCheckingInterrupted);
            await InterruptedImports.RefreshCoreAsync();

            Busy.Update(UiText.ActivityLoadingHistory);
            await History.RefreshCoreAsync();

            if (Folders.HasFolders)
            {
                Busy.Update(UiText.ActivityScanning);
                await Scan.RunScanCoreAsync();
            }
            else
            {
                Scan.ResetResults();
            }
        }
        catch (Exception ex)
        {
            Notifications.ReportUnexpected(ex);
        }
    }

    private bool CanStartCleanup() => CleanupFlow.CanStart;

    private ImportSelection? GetImportSelection() =>
        Scan.LastResult is { } result && SelectedGames.Count > 0 ? new ImportSelection(SelectedGames, result) : null;

    /// <summary>Another flow than <paramref name="self"/> shows a plan that waits for the user's decision.</summary>
    private bool IsAnotherFlowConfirming(object? self)
    {
        foreach (var flow in Flows())
        {
            if (!ReferenceEquals(flow, self) && flow switch
                {
                    ImportFlowViewModel f => f.IsConfirming,
                    RollbackFlowViewModel f => f.IsConfirming,
                    OperationFlowViewModel f => f.IsConfirming,
                    _ => false,
                })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Every operation panel; during construction the ones not created yet are left out.</summary>
    private IEnumerable<ObservableObject> Flows()
    {
        ObservableObject?[] flows = [ImportFlow, RollbackFlow, RecoveryFlow, DismissFlow, CleanupFlow, FileCheck];
        return flows.OfType<ObservableObject>();
    }

    private void OnFlowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ImportFlowViewModel.State))
        {
            return;
        }

        // One operation panel at a time: an operation that starts closes a shown result of any other.
        var started = sender switch
        {
            ImportFlowViewModel f => f.State == ImportFlowState.Planning,
            RollbackFlowViewModel f => f.State == RollbackFlowState.Checking,
            OperationFlowViewModel f => f.State == OperationFlowState.Checking,
            FileCheckViewModel f => f.State == FileCheckState.Running,
            _ => false,
        };
        if (started)
        {
            foreach (var flow in Flows().Where(f => !ReferenceEquals(f, sender)))
            {
                switch (flow)
                {
                    case ImportFlowViewModel f:
                        f.Close();
                        break;
                    case RollbackFlowViewModel f:
                        f.Close();
                        break;
                    case OperationFlowViewModel f:
                        f.Close();
                        break;
                    case FileCheckViewModel f:
                        f.Close();
                        break;
                }
            }
        }

        RaiseOperationCommands();
        OnPropertyChanged(nameof(IsOperationActive));
        OnPropertyChanged(nameof(CanChangeLanguage));

        // An operation waiting for confirmation stands in the way of the import (with its own reason).
        UpdateImportAvailability();
    }

    private void RaiseOperationCommands()
    {
        ImportFlow.RaiseCommands();
        RollbackFlow.RaiseCommands();
        RecoveryFlow.RaiseCommands();
        DismissFlow.RaiseCommands();
        CleanupFlow.RaiseCommands();
        FileCheck.RaiseCommands();
        History.RaiseCommands();
        OnPropertyChanged(nameof(CanStartRollback));
        UndoLatestImportCommand.RaiseCanExecuteChanged();
        RecoverCommand.RaiseCanExecuteChanged();
        DismissBackupCommand.RaiseCanExecuteChanged();
        CheckFilesCommand.RaiseCanExecuteChanged();
    }

    private void OnPartChanged(object? sender, PropertyChangedEventArgs e)
    {
        // A plan waiting for confirmation was built from one search result; a new search makes it out of date.
        if (ReferenceEquals(sender, Scan) && e.PropertyName is nameof(ScanViewModel.State) or nameof(ScanViewModel.LastResult))
        {
            ImportFlow.CheckPlanIsCurrent();
        }

        if (e.PropertyName is nameof(ScanViewModel.State)
            or nameof(ScanViewModel.LastResult)
            or nameof(LauncherViewModel.State)
            or nameof(InterruptedImportsViewModel.HasItems)
            or nameof(InterruptedImportsViewModel.CheckStatus))
        {
            UpdateImportAvailability();
        }

        if (e.PropertyName == nameof(ScanViewModel.CanScan))
        {
            RescanCommand.RaiseCanExecuteChanged();
        }
    }

    private void UpdateImportAvailability()
    {
        var selected = Scan.Games.Where(g => g.CanImport && g.IsSelected).ToList();
        var countChanged = selected.Count != _selectedGames.Count;
        if (countChanged || !selected.SequenceEqual(_selectedGames))
        {
            SelectedGames = selected;
            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(SelectedTotalBytes));
            OnPropertyChanged(nameof(SelectedSummaryText));
            OnPropertyChanged(nameof(ImportButtonText));
        }

        var importable = Scan.Games.Count(g => g.CanImport);
        if (countChanged || importable != _importableCount)
        {
            ImportableCount = importable;
            OnPropertyChanged(nameof(SelectionSummary));
        }

        ImportBlocker = ImportAvailability.Evaluate(
            Busy.IsBusy,
            Scan.State,
            Scan.LastResult,
            InterruptedImports.HasItems,
            InterruptedImports.CheckStatus,
            Launcher.State,
            selected.Count,
            IsAnotherFlowConfirming(ImportFlow));

        // The confirmations depend on the same states (launcher, unfinished imports, busy).
        UpdateHiddenSelected();
        ImportFlow.RaiseCommands();
        RollbackFlow.RaiseCommands();
        RecoveryFlow.RaiseCommands();
        DismissFlow.RaiseCommands();
        CleanupFlow.RaiseCommands();
        CheckFilesCommand.RaiseCanExecuteChanged();
    }

    private void UpdateHiddenSelected()
    {
        if (_selectedGames.Count == 0)
        {
            HiddenSelectedCount = 0;
            return;
        }

        var visible = Scan.FilteredGames.ToHashSet();
        HiddenSelectedCount = _selectedGames.Count(g => !visible.Contains(g));
    }
}
