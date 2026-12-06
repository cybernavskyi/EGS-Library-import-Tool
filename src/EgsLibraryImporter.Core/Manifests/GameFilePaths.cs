namespace EgsLibraryImporter.Core.Manifests;

/// <summary>Validates and resolves manifest-relative file paths inside a game folder.</summary>
internal static class GameFilePaths
{
    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM" + (char)0xB9, "COM" + (char)0xB2, "COM" + (char)0xB3,
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT" + (char)0xB9, "LPT" + (char)0xB2, "LPT" + (char)0xB3,
    };

    /// <summary>Full path of the game folder with a trailing separator.</summary>
    public static string RootWithSeparator(string gameDirectory)
    {
        var root = Path.GetFullPath(gameDirectory);
        return Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
    }

    /// <summary>
    /// Returns null when <paramref name="relativePath"/> is a safe relative Windows path, otherwise the reason: empty,
    /// rooted, control characters, invalid characters, a colon (alternate data stream), an empty, "." or ".." component,
    /// a component ending with a dot or a space, or a Windows device name (CON, NUL, COM1, ... with or without extension).
    /// </summary>
    public static string? Validate(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return "the name is empty";
        }

        foreach (var c in relativePath)
        {
            if (c < 0x20 || c == 0x7F)
            {
                return "the name contains a control character";
            }
        }

        var relative = relativePath.Replace('/', '\\');
        if (relative.StartsWith('\\') || Path.IsPathRooted(relative))
        {
            return "the name is an absolute path";
        }

        foreach (var component in relative.Split('\\'))
        {
            if (component.Length == 0)
            {
                return "the name has an empty path component";
            }

            if (component.Contains(':'))
            {
                return "a path component contains a colon (alternate data stream)";
            }

            if (component.AsSpan().IndexOfAny("<>\"|?*") >= 0)
            {
                return "a path component contains a character that is invalid in Windows file names";
            }

            if (component.EndsWith('.') || component.EndsWith(' '))
            {
                return "a path component ends with a dot or a space (this includes \".\" and \"..\")";
            }

            var dot = component.IndexOf('.');
            var stem = (dot < 0 ? component : component[..dot]).TrimEnd(' ');
            if (DeviceNames.Contains(stem))
            {
                return "a path component is a Windows device name";
            }
        }

        return null;
    }

    /// <summary>Resolves a manifest-relative path; returns null when it is not a valid name or would escape the game folder.</summary>
    public static string? ResolveInside(string rootWithSeparator, string relativePath)
    {
        if (Validate(relativePath) is not null)
        {
            return null;
        }

        try
        {
            var full = Path.GetFullPath(Path.Combine(rootWithSeparator, relativePath.Replace('/', '\\')));
            return full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
