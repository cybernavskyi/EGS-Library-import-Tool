using System.Collections.ObjectModel;
using System.Globalization;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Recovery;

public enum InterruptedImportKind
{
    /// <summary>The journal says the import never reached a final state: it can be recovered.</summary>
    Interrupted,

    /// <summary>A backup folder whose journal cannot be read: it has to be inspected and moved away.</summary>
    UnreadableRecord,
}

public enum InterruptedCheckStatus
{
    /// <summary>No check has finished yet.</summary>
    NotChecked,
    Succeeded,

    /// <summary>The last check failed; whether an import is unfinished is unknown.</summary>
    Failed,
}

/// <summary>One unfinished import, or one backup folder without a readable record.</summary>
/// <param name="LocalTime">When it started (local time); null when unknown.</param>
public sealed record InterruptedImportItem(
    InterruptedImportKind Kind,
    string BackupId,
    string BackupFolder,
    DateTime? LocalTime,
    string TimeText,
    string Title,
    string Message,
    string Details)
{
    /// <summary>The import did not finish: it is sorted out by a recovery (<see cref="MainViewModel.RecoverCommand"/>).</summary>
    public bool CanRecover => Kind == InterruptedImportKind.Interrupted;

    /// <summary>The folder has no readable record: it is moved to the Recycle Bin (<see cref="MainViewModel.DismissBackupCommand"/>).</summary>
    public bool CanDismiss => Kind == InterruptedImportKind.UnreadableRecord;

    public string ActionButtonText => UiText.InterruptedActionButton(Kind);
}

/// <summary>Imports that did not finish and backups without a readable record (the actions are on <see cref="MainViewModel"/>).</summary>
public sealed class InterruptedImportsViewModel : ObservableObject
{
    private readonly ImportSettings _settings;
    private readonly ImportServices _services;
    private readonly BusyTracker _busy;
    private readonly NotificationCenter _notifications;
    private InterruptedCheckStatus _checkStatus = InterruptedCheckStatus.NotChecked;
    private IReadOnlyList<BackupInfo> _lastIncomplete = [];
    private IReadOnlyList<BackupInfo> _lastUnreadable = [];

    public InterruptedImportsViewModel(ImportSettings settings, ImportServices services, BusyTracker busy, NotificationCenter notifications)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(notifications);
        _settings = settings;
        _services = services;
        _busy = busy;
        _notifications = notifications;

        RefreshCommand = new AsyncCommand(RefreshAsync, () => !_busy.IsBusy, notifications.ReportUnexpected);
        Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasItems));
        _busy.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BusyTracker.IsBusy))
            {
                RefreshCommand.RaiseCanExecuteChanged();
            }
        };
    }

    /// <summary>
    /// Creates the import service of one check; by default <c>new ImportService(settings, services)</c>. The window
    /// model sets the common seam of <see cref="AppDependencies"/>, so that every operation gets its service the same way.
    /// </summary>
    internal Func<ImportService>? CreateService { get; init; }

    public ObservableCollection<InterruptedImportItem> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    /// <summary>Whether the backups were checked successfully. Only <see cref="InterruptedCheckStatus.Succeeded"/> makes an empty list meaningful.</summary>
    public InterruptedCheckStatus CheckStatus
    {
        get => _checkStatus;
        private set
        {
            if (SetProperty(ref _checkStatus, value))
            {
                OnPropertyChanged(nameof(CheckFailed));
                OnPropertyChanged(nameof(HasSucceededCheck));
            }
        }
    }

    /// <summary>The last check could not look at the backups.</summary>
    public bool CheckFailed => _checkStatus == InterruptedCheckStatus.Failed;

    /// <summary>The last check succeeded (the list is complete).</summary>
    public bool HasSucceededCheck => _checkStatus == InterruptedCheckStatus.Succeeded;

    public AsyncCommand RefreshCommand { get; }

    /// <summary>Reads the backups again. Does nothing while another operation runs. Never throws.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            using var operation = _busy.TryBegin(UiText.ActivityCheckingInterrupted);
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

    /// <summary>The check itself; the caller holds the busy state. Never throws.</summary>
    internal async Task RefreshCoreAsync()
    {
        try
        {
            var (incomplete, unreadable) = await Task.Run(() =>
            {
                var service = CreateService?.Invoke() ?? new ImportService(_settings, _services);
                return (service.FindIncompleteImports(), service.FindPossiblyInterruptedImports());
            });

            _lastIncomplete = incomplete;
            _lastUnreadable = unreadable;
            RebuildItems();

            CheckStatus = InterruptedCheckStatus.Succeeded;
        }
        catch (Exception ex)
        {
            // The status changes first, so that an empty list never looks like a successful check.
            CheckStatus = InterruptedCheckStatus.Failed;
            Items.Clear();
            _notifications.Add(UiText.InterruptedCheckFailed(ex));
        }
    }

    /// <summary>Rebuilds localized items from the last check after a live language switch.</summary>
    public void RefreshLocalizedTexts()
    {
        if (_checkStatus == InterruptedCheckStatus.Succeeded)
        {
            RebuildItems();
        }
    }

    private void RebuildItems()
    {
        var zone = _services.Time.LocalTimeZone;
        var items = _lastIncomplete
            .Select(b => ToItem(b, InterruptedImportKind.Interrupted, ToLocal(b.CreatedAt, zone)))
            .Concat(_lastUnreadable.Select(b => ToItem(b, InterruptedImportKind.UnreadableRecord, TimeFromId(b.Id))))
            .ToList();

        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(item);
        }
    }

    private static InterruptedImportItem ToItem(BackupInfo backup, InterruptedImportKind kind, DateTime? localTime)
    {
        var timeText = localTime is { } t ? UiText.FormatTime(t) : UiText.UnknownTime;
        return new InterruptedImportItem(
            kind,
            backup.Id,
            backup.Path,
            localTime,
            timeText,
            UiText.InterruptedTitle(kind),
            UiText.InterruptedText(kind, timeText),
            UiText.InterruptedDetails(backup.Path, backup.Error));
    }

    /// <summary>The journal time in the local zone; null when it is missing or out of range (a damaged journal).</summary>
    internal static DateTime? ToLocal(DateTimeOffset? time, TimeZoneInfo zone)
    {
        if (time is not { } value || value == default)
        {
            return null;
        }

        try
        {
            return TimeZoneInfo.ConvertTime(value, zone).DateTime;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A backup id is the local time it was made: <c>yyyyMMdd-HHmmss</c>, optionally with <c>-N</c>.</summary>
    internal static DateTime? TimeFromId(string id) =>
        id.Length >= 15
        && DateTime.TryParseExact(id[..15], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;
}
