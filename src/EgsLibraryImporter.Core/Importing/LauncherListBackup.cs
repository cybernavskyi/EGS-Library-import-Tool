using System.Globalization;
using EgsLibraryImporter.Core.Eglv2;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>Outcome of <see cref="LauncherListBackup.SaveBeforeClose"/>.</summary>
public sealed record LauncherListBackupResult
{
    /// <summary>The folder the copies went to; null when nothing had to be copied.</summary>
    public string? Folder { get; init; }

    /// <summary>Full paths of the copies that were written and checked.</summary>
    public IReadOnlyList<string> CopiedFiles { get; init; } = [];

    /// <summary>Why the copy failed; null on success. On failure the launcher must not be closed.</summary>
    public string? Error { get; init; }

    public bool Succeeded => Error is null;
}

/// <summary>
/// Before the program closes the new launcher, it keeps a copy of the launcher's list of installations
/// (<c>installations.jsonl</c>, and <c>installations.jsonl.prev</c> when present) in
/// <c>&lt;backup root&gt;\launcher-close-&lt;yyyyMMdd-HHmmss&gt;\</c>: a launcher stopped from outside may leave the list
/// half rewritten. These folders are not import backups: the backup list and its rotation do not see them.
/// </summary>
public static class LauncherListBackup
{
    public const string FolderPrefix = "launcher-close-";

    /// <summary>
    /// Copies the list files that exist (new files, flushed, read back and compared). With another launcher than the new
    /// one, or when no list file exists, nothing is copied and the result is a success. Never throws for file problems.
    /// </summary>
    public static LauncherListBackupResult SaveBeforeClose(EpicPaths paths, string backupRoot, TimeProvider time) =>
        SaveBeforeClose(paths, backupRoot, time, null);

    /// <param name="afterCopy">Test hook: called with each copy right after it is written.</param>
    internal static LauncherListBackupResult SaveBeforeClose(EpicPaths paths, string backupRoot, TimeProvider time, Action<string>? afterCopy)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrWhiteSpace(backupRoot);
        ArgumentNullException.ThrowIfNull(time);

        if (paths.DetectLauncher() != LauncherKind.Eglv2
            || paths.Eglv2InstallationsPath is not { } list
            || paths.Eglv2PreviousInstallationsPath is not { } previous)
        {
            return new LauncherListBackupResult();
        }

        var sources = new[] { list, previous }.Where(File.Exists).ToList();
        if (sources.Count == 0)
        {
            return new LauncherListBackupResult();
        }

        string? folder = null;
        var copied = new List<string>();
        try
        {
            folder = CreateNewFolder(backupRoot, FolderPrefix + time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            foreach (var source in sources)
            {
                var bytes = BoundedFile.ReadAllBytes(source, Eglv2InstallationsReader.MaxFileSize);
                var copy = Path.Combine(folder, Path.GetFileName(source));
                DurableFile.WriteNew(copy, bytes);
                afterCopy?.Invoke(copy);
                var reread = BoundedFile.ReadAllBytes(copy, Eglv2InstallationsReader.MaxFileSize);
                if (!reread.AsSpan().SequenceEqual(bytes))
                {
                    return new LauncherListBackupResult
                    {
                        Folder = folder,
                        CopiedFiles = copied,
                        Error = $"The copy of {Path.GetFileName(source)} in {folder} does not match the original.",
                    };
                }

                copied.Add(copy);
            }

            return new LauncherListBackupResult { Folder = folder, CopiedFiles = copied };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new LauncherListBackupResult
            {
                Folder = folder,
                CopiedFiles = copied,
                Error = "The launcher's list could not be copied to the backup folder: " + ex.Message,
            };
        }
    }

    /// <summary>Creates <c>&lt;root&gt;\&lt;name&gt;</c>, or <c>&lt;name&gt;-2</c>, <c>-3</c>... when it already exists.</summary>
    private static string CreateNewFolder(string root, string name)
    {
        Directory.CreateDirectory(root);
        for (var n = 1; n <= 99; n++)
        {
            var folder = Path.Combine(root, n == 1 ? name : name + "-" + n.ToString(CultureInfo.InvariantCulture));
            if (!Directory.Exists(folder) && !File.Exists(folder))
            {
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        throw new IOException($"No free folder name for {name} in {root}.");
    }
}
