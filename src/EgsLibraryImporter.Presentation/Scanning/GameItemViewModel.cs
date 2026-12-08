using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Scanning;

/// <summary>A launcher entry of the same game that points at another folder.</summary>
public sealed record RegistryEntryItem(string Folder, string StateText, string FolderText, bool FolderExists, bool CanBeReplaced);

/// <summary>An add-on (DLC) found in the game's folder.</summary>
public sealed record AddOnItem(string Name, string SizeText, bool IsRegistered, string RegistrationText);

/// <summary>
/// One found game in the list: what it is, what its status means, and whether it is selected for import. Built from a
/// <see cref="ScannedGame"/>; only <see cref="IsSelected"/> changes afterwards.
/// </summary>
public sealed class GameItemViewModel : ObservableObject
{
    private bool _isSelected;

    /// <param name="launcher">
    /// The launcher the search found. When none was found, a game the scan calls importable is shown as
    /// <see cref="GameStatus.LauncherListUnavailable"/> ("launcher not found") and cannot be selected.
    /// </param>
    public GameItemViewModel(ScannedGame game, LauncherKind launcher = LauncherKind.Eosh)
    {
        ArgumentNullException.ThrowIfNull(game);
        Game = game;
        Launcher = launcher;
        Status = launcher == LauncherKind.None && IsImportable(game.Status) ? GameStatus.LauncherListUnavailable : game.Status;
        CanImport = IsImportable(Status);
        _isSelected = IsSelectedByDefault(Status);

        var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(game.Directory));
        Title = !string.IsNullOrWhiteSpace(game.Title) ? game.Title
            : !string.IsNullOrWhiteSpace(folderName) ? folderName
            : game.Directory;
        HasCatalogTitle = !string.IsNullOrWhiteSpace(game.Title);

        var version = game.SelectedManifest?.BuildVersion;
        Version = string.IsNullOrWhiteSpace(version) ? null : version;
        SizeBytes = game.SelectedManifest?.BuildSize ?? 0;
        SizeText = SizeBytes > 0 ? UiText.FormatSize(SizeBytes) : null;
        FilesSummary = game.Files is null ? null : UiText.FilesSummary(game.Files);
        FilesShortSummary = UiText.FilesShortSummary(game.Files);

        ConflictingEntries = game.ConflictingEntries
            .Select(c => new RegistryEntryItem(
                c.Dir,
                UiText.RegistryEntryState(c.State),
                UiText.RegistryEntryFolder(c),
                c.DirExists && !c.DirIsUntrusted,
                c.IsReplaceable))
            .ToList();
        ReplacementNote = game.Status == GameStatus.ConflictReplaceable && game.ConflictingEntries.Count > 0
            ? UiText.ReplacementNote(game.ConflictingEntries.Select(c => c.Dir).ToList())
            : null;

        AddOns = game.AddOns
            .Select(a => new AddOnItem(
                a.Title ?? UiText.AddOnUnknownName,
                UiText.FormatSize(a.BuildSize),
                a.IsRegistered,
                a.IsRegistered ? UiText.AddOnRegistered : UiText.AddOnNotRegistered))
            .ToList();
        AddOnHint = game.AddOns.Any(a => !a.IsRegistered) ? UiText.AddOnHint : null;

        Warnings = game.Warnings;
        TechnicalDetails = BuildTechnicalDetails(game);
    }

    /// <summary>The scan result this item shows.</summary>
    public ScannedGame Game { get; }

    public string Title { get; }

    /// <summary>False when <see cref="Title"/> is only the folder name (the launcher's game list did not name the game).</summary>
    public bool HasCatalogTitle { get; }

    public string Directory => Game.Directory;

    /// <summary>The status shown: the scan's status, except for games that cannot be imported because no launcher was found.</summary>
    public GameStatus Status { get; }

    /// <summary>The launcher the search found.</summary>
    public LauncherKind Launcher { get; }

    public MancpnState MancpnState => Game.MancpnState;

    public string StatusLabel => UiText.StatusLabel(Status, MancpnState, Launcher);

    public string StatusExplanation => UiText.StatusExplanation(Status, MancpnState, Launcher);

    public string WhatYouCanDo => UiText.StatusAction(Status, MancpnState, Launcher);

    public bool CanImport { get; }

    /// <summary>The selection can be changed only for importable games.</summary>
    public bool CanChangeSelection => CanImport;

    /// <summary>Selected for import. Ignored (stays false) for games that cannot be imported.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!CanImport)
            {
                // Tell a two-way binding that the value did not change.
                OnPropertyChanged();
                return;
            }

            SetProperty(ref _isSelected, value);
        }
    }

    public bool IsAlreadyRegistered => Status == GameStatus.AlreadyRegistered;

    /// <summary>The new launcher adds the game at its next start: nothing to do here (not a problem).</summary>
    public bool IsPendingInLauncher => Status == GameStatus.PendingLauncherImport;

    /// <summary>In the launcher already, or waiting for its next start.</summary>
    public bool IsInLauncherOrPending => IsAlreadyRegistered || IsPendingInLauncher;

    public bool IsProblem => !CanImport && !IsInLauncherOrPending;

    /// <summary>The game's information file was read, so all of its files can be checked in full.</summary>
    public bool CanCheckFiles => Game.SelectedManifest is { IsReadable: true };

    /// <summary>Shown dimmed in the list (already registered: nothing to do).</summary>
    public bool IsDimmed => IsAlreadyRegistered;

    public string? Version { get; }

    public string VersionDisplay => Version ?? "-";

    public long SizeBytes { get; }

    public string? SizeText { get; }

    public string SizeDisplay => SizeText ?? "-";

    public string? FilesSummary { get; }

    public string FilesShortSummary { get; }

    public bool HasFilesIssue => Game.Files is { IsComplete: false };

    public IReadOnlyList<RegistryEntryItem> ConflictingEntries { get; }

    /// <summary>For <see cref="GameStatus.ConflictReplaceable"/>: what the import replaces.</summary>
    public string? ReplacementNote { get; }

    public IReadOnlyList<AddOnItem> AddOns { get; }

    public bool HasAddOns => AddOns.Count > 0;

    /// <summary>Set when an add-on is not registered yet: how to turn it on in the launcher.</summary>
    public string? AddOnHint { get; }

    /// <summary>Warnings of the scan for this game (technical, English).</summary>
    public IReadOnlyList<string> Warnings { get; }

    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>Technical details: the scanner's reason, identifiers and paths.</summary>
    public string TechnicalDetails { get; }

    /// <summary>Group in the list: importable first, then problems, then already registered.</summary>
    internal int SortGroup => Status switch
    {
        GameStatus.Ready => 0,
        GameStatus.ConflictReplaceable => 1,
        GameStatus.PendingLauncherImport => 3,
        GameStatus.AlreadyRegistered => 3,
        _ => 2,
    };

    public static bool IsImportable(GameStatus status) => status is GameStatus.Ready or GameStatus.ConflictReplaceable;

    /// <summary>Ready games start selected; replacing an existing entry must be chosen deliberately.</summary>
    public static bool IsSelectedByDefault(GameStatus status) => status == GameStatus.Ready;

    /// <summary>Order of the list: <see cref="SortGroup"/>, then title, then folder.</summary>
    public static IReadOnlyList<GameItemViewModel> Sort(IEnumerable<GameItemViewModel> games) =>
        games
            .OrderBy(g => g.SortGroup)
            .ThenBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(g => g.Directory, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string BuildTechnicalDetails(ScannedGame game)
    {
        var lines = new List<string>
        {
            UiText.TechnicalLine(UiText.DetailFolder, game.Directory),
            UiText.TechnicalLine(UiText.DetailReason, game.Reason),
        };

        if (game.Identity is { } id)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailCatalogIds, $"{id.CatalogNamespace} / {id.CatalogItemId} / {id.AppName}"));
            lines.Add(UiText.TechnicalLine(UiText.DetailIdentifiedBy, game.IdentitySource.ToString()));
        }

        if (game.SelectedManifest is { } manifest)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailInstallationId, manifest.InstallationGuid));
            lines.Add(UiText.TechnicalLine(UiText.DetailInformationFile, manifest.FilePath));
            if (game.Status == GameStatus.MancpnConflict)
            {
                var mancpn = Path.Combine(Path.GetDirectoryName(manifest.FilePath) ?? game.Directory, manifest.InstallationGuid + ".mancpn");
                var label = game.MancpnState == MancpnState.Unreadable
                    ? UiText.DetailUnreadableInfoFile
                    : UiText.DetailConflictingInfoFile;
                lines.Add(UiText.TechnicalLine(label, mancpn));
            }
        }

        if (game.RegisteredEntry is { } registered)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailRegisteredEntry, $"{registered.InstallationId} ({registered.State}) {registered.EgiFilePath}"));
        }

        foreach (var conflict in game.ConflictingEntries)
        {
            lines.Add(UiText.TechnicalLine(UiText.DetailOtherEntry, $"{conflict.InstallationId} ({conflict.State}) {conflict.Dir} - {conflict.EgiFilePath}"));
        }

        foreach (var addOn in game.AddOns)
        {
            lines.Add(UiText.TechnicalLine(
                UiText.DetailAddOn,
                $"{addOn.CatalogNamespace} / {addOn.CatalogItemId}, {string.Join(", ", addOn.InstallationGuids)}"
                + (addOn.IsRegistered ? " -> " + string.Join(", ", addOn.RegisteredInstallationIds) : string.Empty)));
        }

        return string.Join(Environment.NewLine, lines);
    }
}
