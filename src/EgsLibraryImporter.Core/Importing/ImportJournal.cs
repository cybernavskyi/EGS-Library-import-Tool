using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Importing;

public enum JournalOutcome
{
    /// <summary>The journal was written; the registry copy is being made.</summary>
    BackingUp,

    /// <summary>The registry copy failed or did not verify; nothing was imported.</summary>
    BackupFailed,

    /// <summary>Entries are being written.</summary>
    Applying,

    /// <summary>Every planned game was imported.</summary>
    Completed,

    /// <summary>A game failed; its partial changes were rolled back and later games were not started.</summary>
    Failed,
}

public enum JournalGameStatus
{
    Planned,
    Imported,
    Failed,
    NotStarted,

    /// <summary>Writing of this game started; <see cref="JournalGame.Intent"/> names the step that was about to run.</summary>
    Applying,
}

/// <summary>The write step that was about to run, recorded (and flushed) before the step.</summary>
public sealed class JournalIntent
{
    public ImportStep Step { get; set; }

    /// <summary>The file the step creates, replaces or moves to the Recycle Bin.</summary>
    public string Path { get; set; } = string.Empty;
}

public sealed class JournalRevision
{
    public long Timestamp { get; set; }

    public long Number { get; set; }

    public static JournalRevision From(EoshRevision revision) => new() { Timestamp = revision.Timestamp, Number = revision.Number };

    public EoshRevision ToRevision() => new(Timestamp, Number);
}

/// <summary>A file of the registry copy (<c>registry\</c> folder of the backup) with its checksum.</summary>
public sealed class JournalBackupFile
{
    public string FileName { get; set; } = string.Empty;

    public long Length { get; set; }

    public string Sha256 { get; set; } = string.Empty;
}

public sealed class JournalReplacedEntry
{
    /// <summary>File name of the replaced <c>.egi</c>; its copy is in the backup.</summary>
    public string EgiFileName { get; set; } = string.Empty;

    public string InstallationId { get; set; } = string.Empty;

    public string Dir { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    public bool DirExisted { get; set; }
}

/// <summary>Folder of a replaced installation that still exists after the import (cleanup candidate).</summary>
public sealed class JournalLeftover
{
    public string Path { get; set; } = string.Empty;

    public int FileCount { get; set; }

    public long TotalBytes { get; set; }

    /// <summary>The count stopped at the measuring limit: the numbers are lower bounds.</summary>
    public bool IsLowerBound { get; set; }
}

public sealed class JournalGame
{
    public string Directory { get; set; } = string.Empty;

    public string? Title { get; set; }

    public string InstallationId { get; set; } = string.Empty;

    public string SandboxId { get; set; } = string.Empty;

    public string ItemId { get; set; } = string.Empty;

    public string ArtifactId { get; set; } = string.Empty;

    /// <summary>Full path of the <c>.egi</c> the import creates (with the new launcher: the <c>.item</c> in the <c>Manifests</c> folder).</summary>
    public string EgiPath { get; set; } = string.Empty;

    /// <summary>New launcher only: lower-case hex SHA-256 of the <c>.item</c> the import writes (to recognize it later).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ItemSha256 { get; set; }

    public long RevisionNumber { get; set; }

    public string MancpnPath { get; set; } = string.Empty;

    /// <summary>True when the plan creates the <c>.mancpn</c>.</summary>
    public bool MancpnPlanned { get; set; }

    public List<JournalReplacedEntry> Replaces { get; set; } = [];

    public JournalGameStatus Status { get; set; } = JournalGameStatus.Planned;

    /// <summary>True only when this import created the <c>.mancpn</c> and it was kept.</summary>
    public bool MancpnCreated { get; set; }

    public List<string> CreatedFiles { get; set; } = [];

    public List<string> RecycledFiles { get; set; } = [];

    public ImportStep? FailedStep { get; set; }

    public string? Error { get; set; }

    public List<string> RollbackProblems { get; set; } = [];

    /// <summary>Notes about undoing a failed game that are not problems (for example an unreadable <c>.mancpn</c> left in the Recycle Bin).</summary>
    public List<string> Warnings { get; set; } = [];

    public List<JournalLeftover> Leftovers { get; set; } = [];

    /// <summary>Set before every write step of this game (crash diagnosis and recovery).</summary>
    public JournalIntent? Intent { get; set; }

    /// <summary>An unreadable <c>.mancpn</c> was moved to the Recycle Bin before the new one was written.</summary>
    public bool RecycledUnreadableMancpn { get; set; }

    /// <summary>Set when a rollback or recovery of this journal fully undid this game; it is never undone again.</summary>
    public DateTimeOffset? UndoneAt { get; set; }
}

public sealed class JournalRollback
{
    public DateTimeOffset At { get; set; }

    public string Outcome { get; set; } = string.Empty;

    public List<string> Actions { get; set; } = [];

    public JournalRevision? RevisionAfter { get; set; }
}

public sealed class JournalCleanup
{
    public DateTimeOffset At { get; set; }

    public string Path { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string? Reason { get; set; }
}

/// <summary>
/// <c>journal.json</c> of a backup: the plan of an import run and what really happened. It never contains
/// <c>manifestUris</c> or any other content of existing registry entries besides ids, folders and states.
/// </summary>
public sealed class ImportJournal
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; set; } = CurrentFormatVersion;

    public string BackupId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public string AppVersion { get; set; } = string.Empty;

    /// <summary>
    /// The registry folder (EOSH), or with the new launcher (<see cref="Launcher"/>) its <c>Manifests</c> folder where the
    /// <c>.item</c> files are written.
    /// </summary>
    public string RegistryDirectory { get; set; } = string.Empty;

    /// <summary>
    /// <see cref="LauncherKind.Eglv2"/> for an import for the new launcher (its <c>registry\</c> copy holds
    /// <c>installations.jsonl</c>); null (not written) for EOSH, as in journals written before the new launcher.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LauncherKind? Launcher { get; set; }

    /// <summary>True for an import for the new launcher.</summary>
    [JsonIgnore]
    public bool IsEglv2 => Launcher == LauncherKind.Eglv2;

    public JournalRevision? RevisionBefore { get; set; }

    public JournalRevision? RevisionAfter { get; set; }

    public JournalOutcome Outcome { get; set; } = JournalOutcome.BackingUp;

    public List<JournalBackupFile> BackupFiles { get; set; } = [];

    public List<string> RecycledTempFiles { get; set; } = [];

    public List<JournalGame> Games { get; set; } = [];

    public List<string> Warnings { get; set; } = [];

    public List<JournalRollback> Rollbacks { get; set; } = [];

    /// <summary>Recoveries of this journal after an interrupted import.</summary>
    public List<JournalRollback> Recoveries { get; set; } = [];

    public List<JournalCleanup> Cleanups { get; set; } = [];

    /// <summary>True while the import has not reached a final state (it was interrupted if no process runs it).</summary>
    [JsonIgnore]
    public bool IsIncomplete => Outcome is JournalOutcome.BackingUp or JournalOutcome.Applying;

    /// <summary>
    /// Checks the fields that are used as paths or names before anything is done with them. Returns null when the
    /// journal is consistent, otherwise the first problem.
    /// </summary>
    internal string? Validate(string folderId)
    {
        if (MissingPart() is { } missing)
        {
            return $"The journal has null in place of {missing}.";
        }

        if (!string.Equals(BackupId, folderId, StringComparison.Ordinal))
        {
            return $"The journal names backup '{BackupId}', not its folder '{folderId}'.";
        }

        if (!NativePath.IsLocalDrivePath(RegistryDirectory))
        {
            return "The journal's registry folder is not a local drive path.";
        }

        if (Launcher is not (null or LauncherKind.Eosh or LauncherKind.Eglv2))
        {
            return "The journal names an unknown launcher.";
        }

        foreach (var file in BackupFiles)
        {
            if (IsEglv2)
            {
                if (!string.Equals(file.FileName, EpicPaths.Eglv2InstallationsFileName, StringComparison.OrdinalIgnoreCase))
                {
                    return $"The journal lists a backup file with an invalid name: '{file.FileName}'.";
                }

                continue;
            }

            if (!IsPlainFileName(file.FileName)
                || !(file.FileName.EndsWith(".egi", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(file.FileName, EpicPaths.RevisionFileName, StringComparison.OrdinalIgnoreCase)))
            {
                return $"The journal lists a backup file with an invalid name: '{file.FileName}'.";
            }
        }

        foreach (var game in Games)
        {
            if (!Identifiers.IsInstallationId(game.InstallationId))
            {
                return $"The journal has an installation id that is not 32 hexadecimal characters: '{game.InstallationId}'.";
            }

            if (!Identifiers.IsCatalogId(game.SandboxId) || !Identifiers.IsCatalogId(game.ItemId) || !Identifiers.IsCatalogId(game.ArtifactId))
            {
                return $"The journal has catalog ids with an unsupported format for {game.InstallationId}.";
            }

            if (!NativePath.IsLocalDrivePath(game.Directory))
            {
                return $"The journal has a game folder that is not a local drive path for {game.InstallationId}.";
            }

            var expectedEgi = System.IO.Path.Combine(RegistryDirectory, game.InstallationId + (IsEglv2 ? Eglv2.ItemSerializer.FileExtension : ".egi"));
            if (!string.Equals(game.EgiPath, expectedEgi, StringComparison.OrdinalIgnoreCase))
            {
                return IsEglv2
                    ? $"The journal's launcher file path of {game.InstallationId} is not <Manifests>\\{game.InstallationId}.item."
                    : $"The journal's entry path of {game.InstallationId} is not <registry>\\{game.InstallationId}.egi.";
            }

            if (IsEglv2 && (game.Replaces.Count > 0 || game.ItemSha256 is not { Length: 64 }))
            {
                return $"The journal's launcher file record of {game.InstallationId} is inconsistent.";
            }

            var expectedMancpn = System.IO.Path.Combine(game.Directory, ".egstore", game.InstallationId + ".mancpn");
            if (!string.Equals(game.MancpnPath, expectedMancpn, StringComparison.OrdinalIgnoreCase))
            {
                return $"The journal's .mancpn path of {game.InstallationId} is not <folder>\\.egstore\\{game.InstallationId}.mancpn.";
            }

            foreach (var replaced in game.Replaces)
            {
                if (!Identifiers.IsEgiFileName(replaced.EgiFileName))
                {
                    return $"The journal lists a replaced entry with an invalid name: '{replaced.EgiFileName}'.";
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The journal never writes null for a list, a list item or a leftover path; one edited by hand may. Returns the
    /// first such part, or null when there is none, so that nothing reads through a null.
    /// </summary>
    private string? MissingPart()
    {
        static bool Bad<T>(List<T>? list) => list is null || list.Any(item => item is null);

        if (Bad(BackupFiles))
        {
            return "the list of backup files or one of its items";
        }

        if (Bad(RecycledTempFiles) || Bad(Warnings))
        {
            return "a list of notes or one of its items";
        }

        if (Bad(Rollbacks) || Bad(Recoveries) || Rollbacks.Concat(Recoveries).Any(r => Bad(r.Actions)))
        {
            return "the list of rollbacks or recoveries, one of its items or its actions";
        }

        if (Bad(Cleanups))
        {
            return "the list of cleanups or one of its items";
        }

        if (Bad(Games))
        {
            return "the list of games or one of its items";
        }

        foreach (var game in Games)
        {
            if (Bad(game.Replaces) || Bad(game.CreatedFiles) || Bad(game.RecycledFiles) || Bad(game.RollbackProblems) || Bad(game.Warnings)
                || Bad(game.Leftovers) || game.Leftovers.Any(l => l.Path is null))
            {
                return $"a list of the game {game.InstallationId}, one of its items or a leftover path";
            }
        }

        return null;
    }

    private static bool IsPlainFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.IndexOfAny(['\\', '/', ':']) < 0
        && name is not ("." or "..")
        && Manifests.GameFilePaths.Validate(name) is null;

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    internal byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions);

    /// <exception cref="JsonException">Invalid journal.</exception>
    internal static ImportJournal Parse(byte[] utf8) =>
        JsonSerializer.Deserialize<ImportJournal>(utf8, JsonOptions) ?? throw new JsonException("Journal is empty.");
}
