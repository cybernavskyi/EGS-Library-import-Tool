namespace EgsLibraryImporter.Presentation.Settings;

/// <summary>What the window remembers between runs.</summary>
public sealed record UserSettings
{
    public static UserSettings Default { get; } = new();

    /// <summary>Folders searched for games, in the order the user added them.</summary>
    public IReadOnlyList<string> ScanFolders { get; init; } = [];

    /// <summary>Explicit interface language code ("en", "ru", "uk"), or null to follow the Windows UI language.</summary>
    public string? Language { get; init; }
}

public enum SettingsLoadStatus
{
    Loaded,

    /// <summary>No settings were saved yet; defaults are used.</summary>
    NotFound,

    /// <summary>The file exists but its content is damaged or of an unknown format; defaults are used and the file is left as it is.</summary>
    Corrupt,

    /// <summary>The file could not be read (access denied, locked, I/O error); defaults are used and the file is left as it is.</summary>
    Unreadable,
}

/// <param name="Error">Technical reason (English) for <see cref="SettingsLoadStatus.Corrupt"/> and <see cref="SettingsLoadStatus.Unreadable"/>.</param>
public sealed record SettingsLoadResult(UserSettings Settings, SettingsLoadStatus Status, string? Error = null);

/// <param name="Error">Technical reason (English) when saving failed.</param>
public sealed record SettingsSaveResult(bool Succeeded, string? Error = null)
{
    public static SettingsSaveResult Success { get; } = new(true);
}

/// <summary>
/// Storage of <see cref="UserSettings"/>. Implementations report problems through the results instead of throwing;
/// callers still guard against exceptions. Called from a background thread.
/// </summary>
public interface IUserSettingsStore
{
    SettingsLoadResult Load();

    SettingsSaveResult Save(UserSettings settings);
}
