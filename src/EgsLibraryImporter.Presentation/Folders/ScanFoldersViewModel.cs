using System.Collections.ObjectModel;
using EgsLibraryImporter.Core;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Settings;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Folders;

public enum FolderAddOutcome
{
    Added,

    /// <summary>Added; folders of the list that lie inside it were removed from the list.</summary>
    AddedReplacingNested,
    Empty,

    /// <summary>Relative or otherwise not fully qualified path.</summary>
    NotFullPath,
    InvalidPath,
    NotFound,
    NotAFolder,
    AlreadyAdded,

    /// <summary>The folder lies inside a folder of the list.</summary>
    CoveredByExisting,

    /// <summary>The check itself failed unexpectedly.</summary>
    CheckFailed,
}

/// <param name="Path">The folder as it was added or checked (full path), when it could be determined.</param>
/// <param name="CoveringFolder">For <see cref="FolderAddOutcome.CoveredByExisting"/> and <see cref="FolderAddOutcome.AlreadyAdded"/>: the folder of the list.</param>
/// <param name="RemovedFolders">For <see cref="FolderAddOutcome.AddedReplacingNested"/>: the folders removed from the list.</param>
public sealed record FolderAddResult(
    FolderAddOutcome Outcome,
    string Message,
    string? Path = null,
    string? CoveringFolder = null,
    IReadOnlyList<string>? RemovedFolders = null)
{
    public bool IsAdded => Outcome is FolderAddOutcome.Added or FolderAddOutcome.AddedReplacingNested;
}

/// <summary>
/// The folders searched for games: adding with checks, removing, saving between runs, and suggestions taken from the
/// games the launcher already knows. Not tied to the busy state: editing the list never changes anything on the disk.
/// </summary>
public sealed class ScanFoldersViewModel : ObservableObject
{
    private readonly IUserSettingsStore _store;
    private readonly EpicPaths _paths;
    private readonly NotificationCenter _notifications;
    private readonly SemaphoreSlim _saveGate = new(1, 1);

    private string _newFolderText = string.Empty;
    private string? _lastMessage;
    private NotificationSeverity _lastMessageSeverity = NotificationSeverity.Info;
    private bool _isLoaded;
    private string? _savedLanguage;
    private bool _preserveDamagedFile;

    public ScanFoldersViewModel(IUserSettingsStore store, EpicPaths paths, NotificationCenter notifications)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(notifications);
        _store = store;
        _paths = paths;
        _notifications = notifications;

        AddFolderCommand = new AsyncCommand(AddNewFolderTextAsync, null, notifications.ReportUnexpected);
        RemoveFolderCommand = new AsyncCommand(p => RemoveFolderAsync(p as string), p => p is string, notifications.ReportUnexpected);
        AddSuggestionCommand = new AsyncCommand(p => AddSuggestionAsync(p as string), p => p is string, notifications.ReportUnexpected);
        AddAllSuggestionsCommand = new AsyncCommand(AddAllSuggestionsAsync, () => Suggestions.Count > 0, notifications.ReportUnexpected);

        Folders.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasFolders));
            OnPropertyChanged(nameof(FoldersSummary));
        };
        Suggestions.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasSuggestions));
            AddAllSuggestionsCommand.RaiseCanExecuteChanged();
        };
    }

    /// <summary>Raised after the list changed (added, removed, loaded).</summary>
    public event EventHandler? FoldersChanged;

    public ObservableCollection<string> Folders { get; } = [];

    public bool HasFolders => Folders.Count > 0;

    /// <summary>The list in one line (how many folders and which), for a collapsed view of it. Never null.</summary>
    public string FoldersSummary => UiText.FoldersSummary(Folders);

    /// <summary>Offered only while the list is empty; the user adds them explicitly.</summary>
    public ObservableCollection<string> Suggestions { get; } = [];

    public bool HasSuggestions => Suggestions.Count > 0;

    public string Title => UiText.FoldersTitle;

    public string Explanation => UiText.FoldersText;

    public string SuggestionsTitle => UiText.SuggestionsTitle;

    public string SuggestionsText => UiText.SuggestionsText;

    /// <summary>Text box for a folder typed or pasted by the user.</summary>
    public string NewFolderText
    {
        get => _newFolderText;
        set => SetProperty(ref _newFolderText, value ?? string.Empty);
    }

    /// <summary>Result of the last add or remove, in plain words.</summary>
    public string? LastMessage
    {
        get => _lastMessage;
        private set => SetProperty(ref _lastMessage, value);
    }

    public NotificationSeverity LastMessageSeverity
    {
        get => _lastMessageSeverity;
        private set => SetProperty(ref _lastMessageSeverity, value);
    }

    public bool IsLoaded
    {
        get => _isLoaded;
        private set => SetProperty(ref _isLoaded, value);
    }

    /// <summary>Explicit language code saved in settings ("en", "ru", "uk"), or null for auto-detect.</summary>
    public string? SavedLanguage
    {
        get => _savedLanguage;
        private set
        {
            if (SetProperty(ref _savedLanguage, value))
            {
                OnPropertyChanged(nameof(IsAutoLanguage));
            }
        }
    }

    public bool IsAutoLanguage => string.IsNullOrWhiteSpace(_savedLanguage);

    public AsyncCommand AddFolderCommand { get; }

    /// <summary>Parameter: the folder (string) to remove.</summary>
    public AsyncCommand RemoveFolderCommand { get; }

    /// <summary>Parameter: the suggested folder (string) to add.</summary>
    public AsyncCommand AddSuggestionCommand { get; }

    public AsyncCommand AddAllSuggestionsCommand { get; }

    /// <summary>
    /// Loads the saved folders. A damaged or unreadable settings file gives an empty list and a message; the file is
    /// not touched until the list changes. With an empty list, suggestions are prepared. Never throws.
    /// </summary>
    public async Task LoadAsync()
    {
        try
        {
            SettingsLoadResult result;
            try
            {
                result = await Task.Run(_store.Load) ?? new SettingsLoadResult(UserSettings.Default, SettingsLoadStatus.NotFound);
            }
            catch (Exception ex)
            {
                result = new SettingsLoadResult(UserSettings.Default, SettingsLoadStatus.Unreadable, ex.ToString());
            }

            _preserveDamagedFile = result.Status is SettingsLoadStatus.Corrupt or SettingsLoadStatus.Unreadable;
            if (_preserveDamagedFile)
            {
                _notifications.Add(UiText.SettingsLoadProblem(result.Error));
            }

            Folders.Clear();
            foreach (var folder in result.Settings?.ScanFolders ?? [])
            {
                if (!string.IsNullOrWhiteSpace(folder) && !Folders.Any(f => PathComparison.AreEqual(f, folder)))
                {
                    Folders.Add(folder);
                }
            }

            SavedLanguage = result.Settings?.Language;
            IsLoaded = true;
            FoldersChanged?.Invoke(this, EventArgs.Empty);
            if (Folders.Count == 0)
            {
                await RefreshSuggestionsAsync();
            }
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Checks and adds a folder; the outcome is also shown in <see cref="LastMessage"/>. Never throws.</summary>
    public async Task<FolderAddResult> AddFolderAsync(string? input)
    {
        FolderAddResult result;
        try
        {
            result = await CheckAndAddAsync(input);
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
            result = Result(FolderAddOutcome.CheckFailed, input?.Trim());
        }

        LastMessage = result.Message;
        LastMessageSeverity = result.IsAdded ? NotificationSeverity.Success : NotificationSeverity.Warning;

        // However the folder was added (typed, chosen, suggested), a suggestion it covers is no longer offered.
        if (result.IsAdded)
        {
            RemoveCoveredSuggestions();
        }

        return result;
    }

    /// <summary>Adds the folder typed in <see cref="NewFolderText"/>; the text box is cleared when it was added.</summary>
    public async Task<FolderAddResult> AddNewFolderTextAsync()
    {
        var result = await AddFolderAsync(NewFolderText);
        if (result.IsAdded)
        {
            NewFolderText = string.Empty;
        }

        return result;
    }

    /// <summary>Removes a folder from the list (nothing on the disk is touched) and saves. Never throws.</summary>
    public async Task RemoveFolderAsync(string? folder)
    {
        try
        {
            var existing = folder is null ? null : Folders.FirstOrDefault(f => PathComparison.AreEqual(f, folder));
            if (existing is null)
            {
                return;
            }

            Folders.Remove(existing);
            _preserveDamagedFile = false;
            LastMessage = UiText.FolderRemoved(existing);
            LastMessageSeverity = NotificationSeverity.Info;
            FoldersChanged?.Invoke(this, EventArgs.Empty);
            await SaveAsync();
            if (Folders.Count == 0)
            {
                await RefreshSuggestionsAsync();
            }
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    public async Task<FolderAddResult?> AddSuggestionAsync(string? folder)
    {
        if (folder is null || !Suggestions.Contains(folder))
        {
            return null;
        }

        var result = await AddFolderAsync(folder);
        RemoveCoveredSuggestions();
        return result;
    }

    public async Task AddAllSuggestionsAsync()
    {
        foreach (var folder in Suggestions.ToList())
        {
            await AddFolderAsync(folder);
        }

        RemoveCoveredSuggestions();
    }

    private async Task<FolderAddResult> CheckAndAddAsync(string? input)
    {
        var text = input?.Trim().Trim('"').Trim();
        if (string.IsNullOrEmpty(text))
        {
            return Result(FolderAddOutcome.Empty, null);
        }

        if (!Path.IsPathFullyQualified(text))
        {
            return Result(FolderAddOutcome.NotFullPath, text);
        }

        string full;
        try
        {
            full = Path.GetFullPath(text);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Result(FolderAddOutcome.InvalidPath, text);
        }

        if (full.AsSpan().IndexOfAny("*?\"<>|\0") >= 0)
        {
            return Result(FolderAddOutcome.InvalidPath, text);
        }

        full = PathComparison.Normalize(full);
        var kind = await Task.Run(() => File.Exists(full) ? PathKind.File : Directory.Exists(full) ? PathKind.Folder : PathKind.Missing);
        if (kind == PathKind.File)
        {
            return Result(FolderAddOutcome.NotAFolder, full);
        }

        if (kind == PathKind.Missing)
        {
            return Result(FolderAddOutcome.NotFound, full);
        }

        // The list is read only now, after the check, on the interface thread.
        if (Folders.FirstOrDefault(f => PathComparison.AreEqual(f, full)) is { } same)
        {
            return Result(FolderAddOutcome.AlreadyAdded, same, same);
        }

        if (Folders.FirstOrDefault(f => FolderPaths.IsInside(full, f)) is { } covering)
        {
            return Result(FolderAddOutcome.CoveredByExisting, full, covering);
        }

        var nested = Folders.Where(f => FolderPaths.IsInside(f, full)).ToList();
        foreach (var folder in nested)
        {
            Folders.Remove(folder);
        }

        Folders.Add(full);
        _preserveDamagedFile = false;
        FoldersChanged?.Invoke(this, EventArgs.Empty);
        await SaveAsync();
        return nested.Count > 0
            ? Result(FolderAddOutcome.AddedReplacingNested, full, null, nested)
            : Result(FolderAddOutcome.Added, full);
    }

    /// <summary>
    /// Persists the user's chosen language while keeping the current folder list. When settings have not been loaded yet
    /// or the settings file failed to load (corrupt or unreadable) and folders haven't been changed yet, the file is left
    /// untouched and the language stays in memory until the user edits the folder list. Never throws.
    /// </summary>
    public async Task SaveLanguageAsync(AppLanguage? language)
    {
        try
        {
            SavedLanguage = language is { } lang ? AppLanguages.ToCode(lang) : null;
            if (_preserveDamagedFile || !IsLoaded)
            {
                return;
            }

            await SaveAsync();
        }
        catch (Exception ex)
        {
            _notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Refreshes localized headers after a live language switch and clears stale feedback.</summary>
    public void RefreshLocalizedTexts()
    {
        LastMessage = null;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Explanation));
        OnPropertyChanged(nameof(SuggestionsTitle));
        OnPropertyChanged(nameof(SuggestionsText));
        OnPropertyChanged(nameof(FoldersSummary));
    }

    private async Task SaveAsync()
    {
        var settings = new UserSettings { ScanFolders = Folders.ToList(), Language = _savedLanguage };
        await _saveGate.WaitAsync();
        try
        {
            SettingsSaveResult result;
            try
            {
                result = await Task.Run(() => _store.Save(settings)) ?? new SettingsSaveResult(false);
            }
            catch (Exception ex)
            {
                result = new SettingsSaveResult(false, ex.ToString());
            }

            if (!result.Succeeded)
            {
                _notifications.Add(UiText.SettingsSaveFailed(result.Error));
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private async Task RefreshSuggestionsAsync()
    {
        IReadOnlyList<string> found;
        try
        {
            found = await Task.Run(() => FolderPaths.FindSuggestions(_paths));
        }
        catch (Exception)
        {
            // Suggestions are a convenience: without the registry there are simply none.
            found = [];
        }

        Suggestions.Clear();
        foreach (var folder in found)
        {
            Suggestions.Add(folder);
        }

        RemoveCoveredSuggestions();
    }

    private void RemoveCoveredSuggestions()
    {
        foreach (var suggestion in Suggestions.ToList())
        {
            if (Folders.Any(f => PathComparison.AreEqual(f, suggestion) || FolderPaths.IsInside(suggestion, f)))
            {
                Suggestions.Remove(suggestion);
            }
        }
    }

    private static FolderAddResult Result(
        FolderAddOutcome outcome,
        string? path,
        string? covering = null,
        IReadOnlyList<string>? removed = null) =>
        new(outcome, UiText.FolderAddMessage(outcome, path, covering, removed ?? []), path, covering, removed ?? []);

    private enum PathKind
    {
        Missing,
        File,
        Folder,
    }
}
