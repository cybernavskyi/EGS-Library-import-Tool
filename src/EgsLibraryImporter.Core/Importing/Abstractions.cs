namespace EgsLibraryImporter.Core.Importing;

/// <summary>A running Epic process that can change the EOSH registry.</summary>
public sealed record EpicProcessInfo(string Name, int ProcessId);

public enum LauncherCloseStatus
{
    /// <summary>No registry-changing process is running any more (or none was running).</summary>
    Closed,

    /// <summary>Some processes were still running when the timeout elapsed.</summary>
    Timeout,

    /// <summary>The launcher process could not be terminated because access was denied.</summary>
    AccessDenied,

    /// <summary>Another error prevented terminating the launcher.</summary>
    Failed,

    /// <summary>
    /// Processes other than the known Epic service processes run in the launcher's process tree (probably a game):
    /// nothing was terminated. See <see cref="LauncherCloseResult.OtherProcesses"/>.
    /// </summary>
    OtherProcessesRunning,
}

public sealed record LauncherCloseResult(
    LauncherCloseStatus Status,
    IReadOnlyList<EpicProcessInfo> Remaining,
    string? Error = null)
{
    /// <summary>For <see cref="LauncherCloseStatus.OtherProcessesRunning"/>: the processes that are not Epic services.</summary>
    public IReadOnlyList<EpicProcessInfo> OtherProcesses { get; init; } = [];
}

/// <summary>
/// Access to the Epic Games Launcher processes. Listing is read-only; <see cref="CloseLauncherAsync"/>
/// terminates processes and must only be called on an explicit user request.
/// </summary>
public interface IEpicLauncher
{
    /// <summary>Running processes that change the EOSH registry (launcher and EOS user helper).</summary>
    IReadOnlyList<EpicProcessInfo> GetRegistryProcesses();

    /// <summary>
    /// Terminates the launcher and the known Epic service processes in its process tree (nothing at all when another
    /// program, such as a game, runs in that tree) and waits until neither the launcher nor the EOS user helper is
    /// running, up to <paramref name="timeout"/> (default 20 seconds).
    /// </summary>
    Task<LauncherCloseResult> CloseLauncherAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default);
}

public enum RecycleBinErrorKind
{
    /// <summary>The path does not exist.</summary>
    NotFound,

    /// <summary>The system would delete the object permanently (no Recycle Bin for this drive, object too large, ...); nothing was deleted.</summary>
    CannotRecycle,

    /// <summary>The shell operation failed or was aborted; the object is left in place.</summary>
    Failed,

    /// <summary>
    /// The object is gone but the shell did not report a Recycle Bin item for it: it may have been deleted
    /// permanently. Nothing can be promised about it.
    /// </summary>
    DeletedUnconfirmed,

    /// <summary>
    /// The shell operation did not finish in time. It may still complete later (the object then goes to the
    /// Recycle Bin); the caller must not assume either outcome.
    /// </summary>
    Timeout,
}

/// <summary>
/// Moving an object to the Recycle Bin failed. Unless <see cref="Kind"/> is <see cref="RecycleBinErrorKind.DeletedUnconfirmed"/>
/// or <see cref="RecycleBinErrorKind.Timeout"/>, the object is left in place.
/// </summary>
public sealed class RecycleBinException : IOException
{
    public RecycleBinException(RecycleBinErrorKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    public RecycleBinErrorKind Kind { get; }
}

/// <summary>Moves files and folders to the Recycle Bin. Implementations must never delete permanently.</summary>
public interface IRecycleBin
{
    /// <summary>Moves a file or folder (with its content) to the Recycle Bin.</summary>
    /// <exception cref="RecycleBinException">The object could not be recycled; it is left in place.</exception>
    void Recycle(string path);
}
