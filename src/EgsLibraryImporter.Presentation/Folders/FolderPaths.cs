using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Presentation.Folders;

/// <summary>Path checks for the folder list. Pure string checks unless the name says otherwise.</summary>
internal static class FolderPaths
{
    /// <summary>True when <paramref name="child"/> lies strictly inside <paramref name="parent"/> (compared with <see cref="PathComparison"/>).</summary>
    public static bool IsInside(string child, string parent)
    {
        var c = PathComparison.Normalize(child);
        var p = PathComparison.Normalize(parent);
        if (c.Length == 0 || p.Length == 0 || string.Equals(c, p, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var prefix = p.EndsWith('\\') ? p : p + "\\";
        return c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A fully qualified path on a drive letter (<c>X:\...</c>) without wildcards or device prefixes. Does not touch the
    /// file system.
    /// </summary>
    public static bool IsLocalDrivePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length < 3)
        {
            return false;
        }

        if (!char.IsAsciiLetter(path[0]) || path[1] != ':' || (path[2] != '\\' && path[2] != '/'))
        {
            return false;
        }

        if (path.AsSpan(2).IndexOfAny(":*?\"<>|\0") >= 0 || path.Any(c => c < 0x20))
        {
            return false;
        }

        return Path.IsPathFullyQualified(path);
    }

    /// <summary>True for <c>X:\</c> (any spelling: <c>x:/</c>, <c>X:\\</c>).</summary>
    public static bool IsDriveRoot(string path)
    {
        var normalized = PathComparison.Normalize(path);
        return normalized.Length == 3 && char.IsAsciiLetter(normalized[0]) && normalized[1] == ':' && normalized[2] == '\\';
    }

    /// <summary>The drive of a local path is not a network drive (touches the system; false when it cannot be told).</summary>
    public static bool IsOnLocalDrive(string path)
    {
        try
        {
            var drive = new DriveInfo(path[..1]);
            return drive.DriveType is not (DriveType.Network or DriveType.NoRootDirectory or DriveType.Unknown);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Parent folders of the games registered in the launcher's list: local, existing, without repeats and without
    /// folders that lie inside another suggestion. Reads the registry only. Runs on a background thread.
    /// </summary>
    public static IReadOnlyList<string> FindSuggestions(EpicPaths paths)
    {
        if (paths.DetectLauncher() == LauncherKind.Eglv2 && paths.Eglv2InstallationsPath is { } list)
        {
            // The new launcher: games (not add-ons) of its installations list.
            var installations = Eglv2InstallationsReader.Read(list);
            return FindSuggestions(installations.Installations.Where(i => !i.IsAddOn).Select(i => i.Dir), Directory.Exists, IsOnLocalDrive);
        }

        var snapshot = EoshRegistryReader.Read(paths.EoshInstalledItemsDir);
        return FindSuggestions(snapshot.ValidEntries.Select(e => e.Record!.Dir), Directory.Exists, IsOnLocalDrive);
    }

    /// <summary>
    /// The suggestion rules on given game folders. A drive root is never suggested: for a game that lies directly
    /// in a drive root (<c>D:\Game</c>) the game folder itself is suggested instead.
    /// </summary>
    internal static IReadOnlyList<string> FindSuggestions(
        IEnumerable<string?> gameFolders,
        Func<string, bool> directoryExists,
        Func<string, bool> isOnLocalDrive)
    {
        var candidates = new List<string>();
        foreach (var dir in gameFolders)
        {
            if (!IsLocalDrivePath(dir))
            {
                continue;
            }

            string game;
            string? parent;
            try
            {
                game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir!));
                parent = Path.GetDirectoryName(game);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (string.IsNullOrEmpty(parent))
            {
                continue; // the game folder is a drive root itself
            }

            var suggestion = PathComparison.Normalize(IsDriveRoot(parent) ? game : parent);
            if (IsDriveRoot(suggestion)
                || candidates.Any(c => PathComparison.AreEqual(c, suggestion))
                || !isOnLocalDrive(suggestion)
                || !directoryExists(suggestion))
            {
                continue;
            }

            candidates.Add(suggestion);
        }

        return candidates
            .Where(c => !candidates.Any(other => IsInside(c, other)))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
