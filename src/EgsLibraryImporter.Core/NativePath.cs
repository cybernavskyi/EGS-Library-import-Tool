using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EgsLibraryImporter.Core;

/// <summary>
/// Path helpers that need the file system or the Win32 API: local-path checks, long-path prefixes,
/// real names (case, long names instead of 8.3) and reparse point detection on every path component.
/// </summary>
internal static class NativePath
{
    private const uint FILE_SHARE_ALL = 0x1 | 0x2 | 0x4;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
    private const uint FILE_READ_ATTRIBUTES = 0x80;

    /// <summary>
    /// True for a fully qualified path on a drive letter (<c>X:\...</c>). UNC paths, device paths
    /// (<c>\\?\</c>, <c>\\.\</c>), relative paths and paths with wildcards, NUL or extra colons are not local.
    /// Does not touch the file system.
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

        if (path.AsSpan(2).IndexOfAny(":*?\"<>|\0") >= 0)
        {
            return false;
        }

        foreach (var c in path)
        {
            if (c < 0x20)
            {
                return false;
            }
        }

        return Path.IsPathFullyQualified(path);
    }

    /// <summary>Full path with the <c>\\?\</c> prefix, for Win32 calls that must accept paths longer than 260 characters.</summary>
    public static string ToExtendedPath(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return path;
        }

        var full = Path.GetFullPath(path);
        return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;
    }

    /// <summary>
    /// Returns the path with the real case and long names of every existing component (as stored on disk), an upper-case
    /// drive letter and no trailing separator. Components that cannot be looked up are kept as given. Junctions are not
    /// resolved. Non-local paths are only normalized.
    /// </summary>
    public static string Canonicalize(string path)
    {
        var full = Path.GetFullPath(path);
        if (!IsLocalDrivePath(full))
        {
            return Path.TrimEndingDirectorySeparator(full);
        }

        var current = char.ToUpperInvariant(full[0]) + @":\";
        foreach (var part in full[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = part;
            if (OperatingSystem.IsWindows() && part is not ("." or ".."))
            {
                name = FindRealName(Path.Combine(current, part)) ?? part;
            }

            current = Path.Combine(current, name);
        }

        return current;
    }

    /// <summary>
    /// Final path of an existing file or folder through an open handle (resolves case, 8.3 names and links), with an
    /// upper-case drive letter; null with <paramref name="error"/> when it cannot be determined.
    /// </summary>
    public static string? TryGetFinalPath(string path, out string? error)
    {
        error = null;
        if (!OperatingSystem.IsWindows())
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }

        using var handle = CreateFile(ToExtendedPath(path), FILE_READ_ATTRIBUTES, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            error = new Win32Exception(Marshal.GetLastPInvokeError()).Message;
            return null;
        }

        var buffer = new char[1024];
        while (true)
        {
            var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
            if (length == 0)
            {
                error = new Win32Exception(Marshal.GetLastPInvokeError()).Message;
                return null;
            }

            if (length < buffer.Length)
            {
                var text = new string(buffer, 0, (int)length);
                if (text.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                {
                    text = @"\\" + text[8..];
                }
                else if (text.StartsWith(@"\\?\", StringComparison.Ordinal))
                {
                    text = text[4..];
                }

                if (text.Length >= 2 && text[1] == ':')
                {
                    text = char.ToUpperInvariant(text[0]) + text[1..];
                }

                return text.Length > 3 ? Path.TrimEndingDirectorySeparator(text) : text;
            }

            buffer = new char[length + 1];
        }
    }

    /// <summary>
    /// Checks every component of a local path from the drive root down. Returns the first component that is a
    /// reparse point (junction, symbolic link, mount point), or null when there is none.
    /// </summary>
    /// <exception cref="IOException">A component does not exist or its attributes cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to a component is denied.</exception>
    public static string? FindReparseComponent(string localPath)
    {
        var full = Path.GetFullPath(localPath);
        var root = Path.GetPathRoot(full) ?? string.Empty;
        var current = root;
        foreach (var part in full[root.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>True when the object itself is a reparse point; false when it is not or cannot be read.</summary>
    public static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static string? FindRealName(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Length == 0 || name.AsSpan().IndexOfAny('*', '?') >= 0)
        {
            return null;
        }

        var handle = FindFirstFile(ToExtendedPath(path), out var data);
        if (handle == InvalidHandle)
        {
            return null;
        }

        FindClose(handle);
        return string.IsNullOrEmpty(data.cFileName) ? null : data.cFileName;
    }

    private static readonly IntPtr InvalidHandle = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Win32FindData
    {
        public uint dwFileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        public uint dwReserved0;
        public uint dwReserved1;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string cFileName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
        public string cAlternateFileName;
    }

    [DllImport("kernel32.dll", EntryPoint = "FindFirstFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstFile(string lpFileName, out Win32FindData lpFindFileData);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindClose(IntPtr hFindFile);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle hFile, [Out] char[] lpszFilePath, uint cchFilePath, uint dwFlags);
}

/// <summary>A file is larger than the reader accepts.</summary>
public sealed class FileTooLargeException(string path, long limit)
    : IOException($"The file is larger than the accepted {limit} bytes: {path}")
{
    public string FilePath { get; } = path;

    public long Limit { get; } = limit;
}

/// <summary>Reads whole files with an upper size limit, without trusting the size reported up front.</summary>
internal static class BoundedFile
{
    /// <exception cref="FileTooLargeException">The file is larger than <paramref name="maxBytes"/>.</exception>
    public static byte[] ReadAllBytes(string path, long maxBytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
        var declared = stream.Length;
        if (declared > maxBytes)
        {
            throw new FileTooLargeException(path, maxBytes);
        }

        var buffer = new byte[(int)Math.Max(declared, 0)];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = stream.Read(buffer, total, buffer.Length - total);
            if (read == 0)
            {
                Array.Resize(ref buffer, total);
                return buffer;
            }

            total += read;
        }

        // The file may have grown since its length was read.
        var chunk = new byte[64 * 1024];
        while (true)
        {
            var read = stream.Read(chunk, 0, chunk.Length);
            if (read == 0)
            {
                return buffer;
            }

            if ((long)buffer.Length + read > maxBytes)
            {
                throw new FileTooLargeException(path, maxBytes);
            }

            var start = buffer.Length;
            Array.Resize(ref buffer, start + read);
            Array.Copy(chunk, 0, buffer, start, read);
        }
    }
}
