using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>
/// File writes that are flushed to the disk before returning, and renames that are atomic on the same volume.
/// The machine this tool targets may reboot suddenly; unflushed files then turn into zeros.
/// </summary>
internal static class DurableFile
{
    /// <summary>Suffix of temporary files; EOSH does not treat <c>*.egi.egsli-tmp</c> as an entry.</summary>
    public const string TempSuffix = ".egsli-tmp";

    private const uint MOVEFILE_REPLACE_EXISTING = 0x1;
    private const uint MOVEFILE_WRITE_THROUGH = 0x8;

    /// <summary>Creates a new file (fails if it exists), writes the content and flushes it to the disk.</summary>
    public static void WriteNew(string path, ReadOnlySpan<byte> content)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        stream.Write(content);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Renames a file; fails if the destination exists. Write-through on Windows.</summary>
    public static void MoveNoOverwrite(string source, string destination)
    {
        if (OperatingSystem.IsWindows())
        {
            Move(source, destination, MOVEFILE_WRITE_THROUGH);
        }
        else
        {
            File.Move(source, destination, overwrite: false);
        }
    }

    /// <summary>Atomically replaces <paramref name="destination"/> with <paramref name="source"/>. Write-through on Windows.</summary>
    public static void MoveReplace(string source, string destination)
    {
        if (OperatingSystem.IsWindows())
        {
            Move(source, destination, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
        }
        else
        {
            File.Move(source, destination, overwrite: true);
        }
    }

    /// <summary>
    /// Writes <paramref name="content"/> to <c>path + suffix</c> with a flush, then atomically replaces <paramref name="path"/>.
    /// Used for files of this tool only (journal).
    /// </summary>
    public static void WriteReplace(string path, ReadOnlySpan<byte> content)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + TempSuffix;
        WriteNew(temp, content);
        MoveReplace(temp, path);
    }

    /// <summary>
    /// Creates a new folder; fails with <see cref="IOException"/> if anything with that name exists already
    /// (unlike <see cref="Directory.CreateDirectory(string)"/>, which silently succeeds). The parent must exist.
    /// </summary>
    public static void CreateNewDirectory(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            if (Directory.Exists(path) || File.Exists(path))
            {
                throw new IOException($"Already exists: {path}");
            }

            Directory.CreateDirectory(path);
            return;
        }

        if (!CreateDirectory(NativePath.ToExtendedPath(path), IntPtr.Zero))
        {
            var error = Marshal.GetLastPInvokeError();
            throw new IOException($"Cannot create the folder '{path}': {new Win32Exception(error).Message}", HResultFromWin32(error));
        }
    }

    private static void Move(string source, string destination, uint flags)
    {
        if (!MoveFileEx(NativePath.ToExtendedPath(source), NativePath.ToExtendedPath(destination), flags))
        {
            var error = Marshal.GetLastPInvokeError();
            throw new IOException(
                $"Cannot rename '{source}' to '{destination}': {new Win32Exception(error).Message}",
                HResultFromWin32(error));
        }
    }

    internal static int HResultFromWin32(int error) => error <= 0 ? error : unchecked((int)(((uint)error & 0x0000FFFF) | 0x80070000));

    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, uint dwFlags);

    [DllImport("kernel32.dll", EntryPoint = "CreateDirectoryW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectory(string lpPathName, IntPtr lpSecurityAttributes);
}

/// <summary>
/// Checks write access by opening existing objects with the needed access rights. Nothing is created,
/// changed or deleted, so the check leaves no trace.
/// </summary>
internal static class WriteAccessProbe
{
    private const uint FILE_ADD_FILE = 0x0002;
    private const uint FILE_ADD_SUBDIRECTORY = 0x0004;
    private const uint FILE_WRITE_DATA = 0x0002;
    private const uint DELETE = 0x00010000;
    private const uint FILE_SHARE_ALL = 0x1 | 0x2 | 0x4;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

    /// <summary>Returns null when files can be created in <paramref name="directory"/>, otherwise the reason.</summary>
    public static string? CanCreateFiles(string directory) =>
        Directory.Exists(directory)
            ? Open(directory, FILE_ADD_FILE, isDirectory: true)
            : $"Folder does not exist: {directory}";

    /// <summary>Returns null when <paramref name="path"/> can be overwritten and replaced, otherwise the reason.</summary>
    public static string? CanReplaceFile(string path) =>
        File.Exists(path)
            ? Open(path, FILE_WRITE_DATA | DELETE, isDirectory: false)
            : $"File does not exist: {path}";

    /// <summary>Returns null when <paramref name="path"/> can be moved away (to the Recycle Bin), otherwise the reason.</summary>
    public static string? CanDeleteFile(string path) =>
        File.Exists(path)
            ? Open(path, DELETE, isDirectory: false)
            : $"File does not exist: {path}";

    /// <summary>
    /// Returns null when <paramref name="directory"/> exists and sub-folders can be created in it, or when it does not
    /// exist and can be created under its nearest existing ancestor; otherwise the reason.
    /// </summary>
    public static string? CanCreateSubdirectories(string directory)
    {
        var current = Path.GetFullPath(directory);
        while (true)
        {
            if (File.Exists(current))
            {
                return $"A file is in the way of the folder: {current}";
            }

            if (Directory.Exists(current))
            {
                return Open(current, FILE_ADD_SUBDIRECTORY, isDirectory: true);
            }

            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent))
            {
                return $"No existing parent folder for: {directory}";
            }

            current = parent;
        }
    }

    private static string? Open(string path, uint access, bool isDirectory)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        using var handle = CreateFile(
            NativePath.ToExtendedPath(path),
            access,
            FILE_SHARE_ALL,
            IntPtr.Zero,
            OPEN_EXISTING,
            isDirectory ? FILE_FLAG_BACKUP_SEMANTICS : 0,
            IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            return $"No write access to '{path}': {new Win32Exception(error).Message}";
        }

        return null;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);
}
