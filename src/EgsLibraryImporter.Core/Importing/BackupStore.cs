using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>Backup folders <c>&lt;root&gt;\yyyyMMdd-HHmmss[-N]\</c> with <c>registry\</c> and <c>journal.json</c>.</summary>
internal sealed partial class BackupStore
{
    public const string JournalFileName = "journal.json";
    public const string RegistryFolderName = "registry";

    /// <summary>Largest <c>journal.json</c> that is read.</summary>
    public const int MaxJournalSize = 16 * 1024 * 1024;

    public BackupStore(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }

    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    public string FolderOf(string id) => Path.Combine(Root, id);

    public string RegistryCopyOf(string id) => Path.Combine(Root, id, RegistryFolderName);

    public string JournalOf(string id) => Path.Combine(Root, id, JournalFileName);

    /// <summary>
    /// Creates a new, empty backup folder named after <paramref name="localNow"/>. The folder is created with a call
    /// that fails when the name exists, so two processes never get the same folder.
    /// </summary>
    public string CreateFolder(DateTimeOffset localNow)
    {
        Directory.CreateDirectory(Root);
        var baseName = localNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        for (var n = 1; n < 1000; n++)
        {
            var id = n == 1 ? baseName : string.Create(CultureInfo.InvariantCulture, $"{baseName}-{n}");
            var folder = FolderOf(id);
            if (Directory.Exists(folder) || File.Exists(folder))
            {
                continue;
            }

            try
            {
                DurableFile.CreateNewDirectory(folder);
            }
            catch (IOException) when (Directory.Exists(folder) || File.Exists(folder))
            {
                continue; // taken by another process meanwhile
            }

            DurableFile.CreateNewDirectory(Path.Combine(folder, RegistryFolderName));
            return id;
        }

        throw new IOException($"Too many backups for {baseName}.");
    }

    public void WriteJournal(string id, ImportJournal journal) => DurableFile.WriteReplace(JournalOf(id), journal.ToUtf8());

    /// <summary>
    /// Reads and validates a journal; returns null with an error when it is missing, too large, not valid JSON, of an
    /// unknown format, or when its paths and names are not consistent (<see cref="ImportJournal.Validate"/>).
    /// </summary>
    public ImportJournal? TryReadJournal(string id, out string? error)
    {
        error = null;
        if (!IsValidId(id))
        {
            error = $"'{id}' is not a backup id.";
            return null;
        }

        var path = JournalOf(id);
        if (!File.Exists(path))
        {
            error = Directory.Exists(FolderOf(id)) ? "The backup has no journal." : "The backup does not exist.";
            return null;
        }

        try
        {
            var journal = ImportJournal.Parse(BoundedFile.ReadAllBytes(path, MaxJournalSize));
            if (journal.FormatVersion != ImportJournal.CurrentFormatVersion)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"Unsupported journal format version {journal.FormatVersion}.");
                return null;
            }

            if (journal.Validate(id) is { } problem)
            {
                error = "The journal is not consistent: " + problem;
                return null;
            }

            return journal;
        }
        catch (FileTooLargeException)
        {
            error = $"The journal is larger than {MaxJournalSize} bytes.";
            return null;
        }
        catch (JsonException ex)
        {
            error = "The journal is not valid: " + ex.Message;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "The journal cannot be read: " + ex.Message;
            return null;
        }
    }

    /// <summary>Folders with a backup-id name, newest first (whether or not they are backups of this tool).</summary>
    public IReadOnlyList<string> ListIds()
    {
        if (!Directory.Exists(Root))
        {
            return [];
        }

        return new DirectoryInfo(Root)
            .EnumerateDirectories("*", SearchOption.TopDirectoryOnly)
            .Select(d => d.Name)
            .Where(IsValidId)
            .OrderByDescending(SortKey, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Backups made by this tool, newest first: a backup-id folder (not a junction) with a <c>registry</c> sub-folder
    /// and a readable, valid <c>journal.json</c> whose <c>backupId</c> equals the folder name. Nothing else is ever
    /// counted, rotated or used.
    /// </summary>
    public IReadOnlyList<(string Id, ImportJournal Journal)> ListOwn()
    {
        var result = new List<(string, ImportJournal)>();
        foreach (var id in ListIds())
        {
            if (!IsBackupShaped(id))
            {
                continue;
            }

            if (TryReadJournal(id, out _) is { } journal)
            {
                result.Add((id, journal));
            }
        }

        return result;
    }

    /// <summary>
    /// Backup-id folders (not junctions) with a <c>registry</c> sub-folder (not a junction) whose <c>journal.json</c> is
    /// missing, unreadable or invalid, newest first: an import may have been interrupted there (for example before the
    /// first journal write, or the journal was damaged). They are never repaired, counted or rotated automatically.
    /// </summary>
    public IReadOnlyList<(string Id, string Error)> ListPossiblyInterrupted()
    {
        var result = new List<(string, string)>();
        foreach (var id in ListIds())
        {
            if (IsBackupShaped(id) && TryReadJournal(id, out var error) is null)
            {
                result.Add((id, error ?? "The journal cannot be read."));
            }
        }

        return result;
    }

    /// <summary>The backup folder is not a junction and has a <c>registry</c> sub-folder that is not a junction.</summary>
    public bool IsBackupShaped(string id) =>
        IsValidId(id)
        && Directory.Exists(FolderOf(id))
        && !NativePath.IsReparsePoint(FolderOf(id))
        && Directory.Exists(RegistryCopyOf(id))
        && !NativePath.IsReparsePoint(RegistryCopyOf(id));

    /// <summary>True when backup <paramref name="a"/> was created after backup <paramref name="b"/>.</summary>
    public static bool IsNewer(string a, string b) => string.CompareOrdinal(SortKey(a), SortKey(b)) > 0;

    public IReadOnlyList<BackupInfo> List()
    {
        var result = new List<BackupInfo>();
        foreach (var id in ListIds())
        {
            var journal = TryReadJournal(id, out var error);
            if (journal is null)
            {
                result.Add(new BackupInfo { Id = id, Path = FolderOf(id), Error = error, IsPossiblyInterrupted = IsBackupShaped(id) });
                continue;
            }

            result.Add(new BackupInfo
            {
                Id = id,
                Path = FolderOf(id),
                Launcher = journal.Launcher ?? LauncherKind.Eosh,
                CreatedAt = journal.CreatedAt,
                AppVersion = journal.AppVersion,
                RevisionNumberBefore = journal.RevisionBefore?.Number,
                Outcome = journal.Outcome,
                GameCount = journal.Games.Count,
                ImportedCount = journal.Games.Count(g => g.Status == JournalGameStatus.Imported),
                Games = journal.Games.Select(g => $"{g.Title ?? g.ArtifactId} [{g.Status}{(g.UndoneAt is null ? string.Empty : ", undone")}] {g.Directory}").ToList(),
                GameEntries = journal.Games.Select(g => ToGameInfo(g, journal.Cleanups)).ToList(),
                LeftoverCount = journal.Games.Sum(g => g.Leftovers.Count),
                RollbackCount = journal.Rollbacks.Count,
                RecoveryCount = journal.Recoveries.Count,
                IsIncomplete = journal.IsIncomplete,
            });
        }

        return result;
    }

    /// <summary>
    /// A journal game as an immutable record. A leftover counts as cleaned up when a cleanup record of the journal
    /// for the same folder says it was moved to the Recycle Bin.
    /// </summary>
    /// <remarks>Only for a validated journal: its lists, list items and leftover paths are not null.</remarks>
    private static BackupGameInfo ToGameInfo(JournalGame game, IReadOnlyList<JournalCleanup> cleanups) => new()
    {
        Directory = game.Directory,
        Title = game.Title,
        ArtifactId = game.ArtifactId,
        InstallationId = game.InstallationId,
        Status = game.Status,
        UndoneAt = game.UndoneAt,
        HasRollbackProblems = game.RollbackProblems.Count > 0,
        Leftovers = game.Leftovers
            .Select(l => new BackupLeftoverInfo(l.Path, l.FileCount, l.TotalBytes)
            {
                IsLowerBound = l.IsLowerBound,
                CleanedUpAt = cleanups
                    .FirstOrDefault(c => string.Equals(c.Status, nameof(CleanupItemStatus.Recycled), StringComparison.Ordinal)
                                         && PathComparison.AreEqual(c.Path, l.Path))
                    ?.At,
            })
            .ToList(),
    };

    /// <summary>Lower-case hex SHA-256 of a byte array.</summary>
    public static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>"20261002-101500" sorts before "20261002-101500-2"; pad the suffix so "-10" sorts after "-9".</summary>
    private static string SortKey(string id)
    {
        var dash = id.IndexOf('-', 9);
        return dash < 0 ? id + "-0000" : id[..dash] + "-" + id[(dash + 1)..].PadLeft(4, '0');
    }

    [GeneratedRegex("^[0-9]{8}-[0-9]{6}(-[0-9]{1,3})?$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}
