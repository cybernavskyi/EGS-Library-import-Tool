using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EgsLibraryImporter.App;

/// <summary>
/// Compares folders as the file system resolves them: short (8.3) names, junctions and symbolic links are followed,
/// so that two spellings of one folder are recognised as the same. Only opens folders to read their final path;
/// nothing is created or changed.
/// </summary>
internal static class FolderIdentity
{
    private const uint FileShareAll = 0x1 | 0x2 | 0x4;
    private const uint OpenExisting = 3;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const string ExtendedPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";

    /// <summary>One folder is the other, contains it, or lies inside it.</summary>
    public static bool Overlap(string first, string second)
    {
        var a = Resolve(first);
        var b = Resolve(second);
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || IsInside(a, b) || IsInside(b, a);
    }

    /// <summary>
    /// The full path as the file system resolves it. For a folder that does not exist, its nearest existing parent is
    /// resolved and the rest of the path appended.
    /// </summary>
    internal static string Resolve(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var existing = full;
        var rest = string.Empty;
        while (!Directory.Exists(existing))
        {
            var parent = Path.GetDirectoryName(existing);
            if (string.IsNullOrEmpty(parent))
            {
                return full;
            }

            rest = Path.Combine(Path.GetFileName(existing), rest);
            existing = parent;
        }

        var resolved = FinalPath(existing) ?? existing;
        return Path.TrimEndingDirectorySeparator(rest.Length == 0 ? resolved : Path.Combine(resolved, rest));
    }

    private static bool IsInside(string child, string parent)
    {
        var prefix = parent.EndsWith(Path.DirectorySeparatorChar) ? parent : parent + Path.DirectorySeparatorChar;
        return child.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string? FinalPath(string folder)
    {
        using var handle = CreateFile(folder, 0, FileShareAll, IntPtr.Zero, OpenExisting, FileFlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new char[1024];
        var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length)
        {
            return null;
        }

        var result = new string(buffer, 0, (int)length);
        if (result.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return @"\\" + result[ExtendedUncPrefix.Length..];
        }

        return result.StartsWith(ExtendedPrefix, StringComparison.Ordinal) ? result[ExtendedPrefix.Length..] : result;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint pathLength, uint flags);
}
