using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using EgsLibraryImporter.Core.Importing.Interop;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>
/// Recycle Bin through the shell copy engine (<c>IFileOperation</c>) with <c>FOFX_RECYCLEONDELETE</c>, no UI.
/// A progress sink refuses every delete whose <c>PreDeleteItem</c> flags lack
/// <c>TSF_DELETE_RECYCLE_IF_POSSIBLE</c>, i.e. every delete that would destroy the object permanently;
/// the operation is then aborted and a <see cref="RecycleBinException"/> is thrown.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRecycleBin : IRecycleBin
{
    private const uint OperationFlags =
        ShellNative.FOF_SILENT
        | ShellNative.FOF_NOCONFIRMATION
        | ShellNative.FOF_ALLOWUNDO
        | ShellNative.FOF_NOCONFIRMMKDIR
        | ShellNative.FOF_NOERRORUI
        | ShellNative.FOFX_RECYCLEONDELETE
        | ShellNative.FOFX_EARLYFAILURE;

    /// <summary>Default time the shell operation may take before <see cref="RecycleBinErrorKind.Timeout"/> is reported.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    private readonly TimeSpan _timeout;

    public WindowsRecycleBin()
        : this(DefaultTimeout)
    {
    }

    /// <param name="timeout">How long to wait for the shell operation; zero or more.</param>
    public WindowsRecycleBin(TimeSpan timeout)
    {
        if (timeout < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "The timeout must not be negative.");
        }

        _timeout = timeout;
    }

    public void Recycle(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full;
        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new RecycleBinException(RecycleBinErrorKind.Failed, "Invalid path: " + ex.Message, ex);
        }

        if (PathComparison.AreEqual(Path.GetPathRoot(full), full))
        {
            throw new RecycleBinException(RecycleBinErrorKind.Failed, $"Refusing to recycle a drive root: {full}");
        }

        if (!File.Exists(full) && !Directory.Exists(full))
        {
            throw new RecycleBinException(RecycleBinErrorKind.NotFound, $"Path does not exist: {full}");
        }

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                RecycleOnStaThread(full);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        {
            IsBackground = true,
            Name = "egsli-recycle",
        };

        // IFileOperation is supported only in a single-threaded apartment.
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(_timeout))
        {
            throw new RecycleBinException(
                RecycleBinErrorKind.Timeout,
                $"The Recycle Bin operation did not finish within {_timeout.TotalSeconds:0} s; it may still complete later (then the object goes to the Recycle Bin): {full}");
        }

        if (failure is RecycleBinException recycleFailure)
        {
            throw recycleFailure;
        }

        if (failure is not null)
        {
            throw new RecycleBinException(RecycleBinErrorKind.Failed, $"Recycle Bin operation failed for {full}: {failure.Message}", failure);
        }

        if (File.Exists(full) || Directory.Exists(full))
        {
            throw new RecycleBinException(RecycleBinErrorKind.Failed, $"The object is still in place after the Recycle Bin operation: {full}");
        }
    }

    private static void RecycleOnStaThread(string path)
    {
        var type = Type.GetTypeFromCLSID(ShellNative.FileOperationClsid, throwOnError: true)!;
        var operation = (IFileOperation)Activator.CreateInstance(type)!;
        IShellItem? item = null;
        var sink = new RecycleOnlyProgressSink();
        uint cookie = 0;
        var advised = false;
        try
        {
            operation.SetOperationFlags(OperationFlags);
            operation.Advise(sink, out cookie);
            advised = true;

            var itemGuid = typeof(IShellItem).GUID;
            ShellNative.SHCreateItemFromParsingName(path, IntPtr.Zero, ref itemGuid, out item);
            operation.DeleteItem(item, null);
            var hr = operation.PerformOperations();
            operation.GetAnyOperationsAborted(out var aborted);

            if (sink.RefusedPermanentDelete)
            {
                throw new RecycleBinException(
                    RecycleBinErrorKind.CannotRecycle,
                    $"The system cannot move this object to the Recycle Bin and would delete it permanently; the operation was aborted and nothing was deleted: {path}");
            }

            if (hr < 0 || aborted)
            {
                throw new RecycleBinException(
                    RecycleBinErrorKind.Failed,
                    $"The Recycle Bin operation failed (HRESULT 0x{hr:X8}{(aborted ? ", aborted" : string.Empty)}): {path}");
            }

            if (sink.DeleteFailure is { } deleteHr)
            {
                throw new RecycleBinException(RecycleBinErrorKind.Failed, $"The Recycle Bin operation failed (HRESULT 0x{deleteHr:X8}): {path}");
            }

            if (sink.PostDeleteCalls == 0)
            {
                throw new RecycleBinException(RecycleBinErrorKind.Failed, $"The Recycle Bin operation reported no deleted item: {path}");
            }

            if (sink.DeletedWithoutRecycleItem)
            {
                throw new RecycleBinException(
                    RecycleBinErrorKind.DeletedUnconfirmed,
                    $"The object was removed, but the shell reported no Recycle Bin item for it; it may have been deleted permanently: {path}");
            }
        }
        finally
        {
            if (advised)
            {
                try
                {
                    operation.Unadvise(cookie);
                }
                catch (COMException)
                {
                    // Nothing useful to do.
                }
            }

            if (item is not null)
            {
                Marshal.ReleaseComObject(item);
            }

            Marshal.ReleaseComObject(operation);
        }
    }
}

/// <summary>Progress sink that cancels any delete that would not go to the Recycle Bin.</summary>
[SupportedOSPlatform("windows")]
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class RecycleOnlyProgressSink : IFileOperationProgressSink
{
    public bool RefusedPermanentDelete { get; private set; }

    public int PreDeleteCalls { get; private set; }

    public int PostDeleteCalls { get; private set; }

    public int? DeleteFailure { get; private set; }

    public bool DeletedWithoutRecycleItem { get; private set; }

    public string? RecycledLocation { get; private set; }

    public int PreDeleteItem(uint dwFlags, IShellItem? psiItem)
    {
        PreDeleteCalls++;
        if ((dwFlags & ShellNative.TSF_DELETE_RECYCLE_IF_POSSIBLE) == 0)
        {
            RefusedPermanentDelete = true;
            return ShellNative.HResultCancelled;
        }

        return ShellNative.S_OK;
    }

    public int PostDeleteItem(uint dwFlags, IShellItem? psiItem, int hrDelete, IShellItem? psiNewlyCreated)
    {
        PostDeleteCalls++;
        if (hrDelete < 0)
        {
            DeleteFailure ??= hrDelete;
        }
        else if (psiNewlyCreated is null)
        {
            DeletedWithoutRecycleItem = true;
        }
        else
        {
            RecycledLocation ??= ShellNative.TryGetFileSystemPath(psiNewlyCreated);
        }

        return ShellNative.S_OK;
    }

    public int StartOperations() => ShellNative.S_OK;

    public int FinishOperations(int hrResult) => ShellNative.S_OK;

    public int PreRenameItem(uint dwFlags, IShellItem psiItem, string? pszNewName) => ShellNative.S_OK;

    public int PostRenameItem(uint dwFlags, IShellItem psiItem, string? pszNewName, int hrRename, IShellItem? psiNewlyCreated) => ShellNative.S_OK;

    public int PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName) => ShellNative.S_OK;

    public int PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName, int hrMove, IShellItem? psiNewlyCreated) => ShellNative.S_OK;

    public int PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName) => ShellNative.S_OK;

    public int PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string? pszNewName, int hrCopy, IShellItem? psiNewlyCreated) => ShellNative.S_OK;

    public int PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, string? pszNewName) => ShellNative.S_OK;

    public int PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, string? pszNewName, string? pszTemplateName, uint dwFileAttributes, int hrNew, IShellItem? psiNewItem) => ShellNative.S_OK;

    public int UpdateProgress(uint iWorkTotal, uint iWorkSoFar) => ShellNative.S_OK;

    public int ResetTimer() => ShellNative.S_OK;

    public int PauseTimer() => ShellNative.S_OK;

    public int ResumeTimer() => ShellNative.S_OK;
}
