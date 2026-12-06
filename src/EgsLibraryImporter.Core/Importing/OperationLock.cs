using System.Security.Cryptography;
using System.Text;

namespace EgsLibraryImporter.Core.Importing;

internal enum OperationLockStatus
{
    Acquired,

    /// <summary>Another operation holds the lock.</summary>
    Busy,

    /// <summary>The global mutex cannot be created or opened (access denied, another session's object).</summary>
    Unavailable,
}

/// <summary>
/// Inter-process lock for writing operations on one EOSH registry folder (named mutex). Held for the whole
/// import, rollback, recovery or cleanup; a second process gets no lock instead of waiting.
/// </summary>
internal sealed class OperationLock : IDisposable
{
    /// <summary>
    /// Names of the locks this thread holds. A Windows mutex can be taken again by its owner thread; this set makes a
    /// nested call on the same thread (for example from a progress handler) get <see cref="OperationLockStatus.Busy"/>.
    /// </summary>
    [ThreadStatic]
    private static HashSet<string>? _heldByThisThread;

    private readonly Mutex _mutex;
    private readonly string _name;
    private readonly HashSet<string> _heldBy;
    private bool _released;

    private OperationLock(Mutex mutex, string name, HashSet<string> heldBy)
    {
        _mutex = mutex;
        _name = name;
        _heldBy = heldBy;
    }

    /// <summary>Name of the mutex for a registry folder (without the namespace prefix).</summary>
    public static string NameFor(string registryDirectory)
    {
        var key = PathComparison.Normalize(registryDirectory).ToUpperInvariant();
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24];
        return "EgsLibraryImporter-" + hash;
    }

    /// <summary>Takes the lock without waiting; returns null when another operation holds it or the lock is unavailable.</summary>
    public static OperationLock? TryAcquire(string registryDirectory) => TryAcquire(registryDirectory, out _);

    /// <summary>
    /// Takes the lock without waiting. <paramref name="status"/> tells why there is no lock: another operation holds
    /// it (<see cref="OperationLockStatus.Busy"/>), or the global mutex cannot be opened, for example because a process
    /// of another user or session created it (<see cref="OperationLockStatus.Unavailable"/>). There is no fallback to a
    /// session-local mutex: it would not exclude an operation in another session. A thread that holds the lock already
    /// gets <see cref="OperationLockStatus.Busy"/> as well (no nested operation inside a running one).
    /// </summary>
    /// <param name="openMutex">Test seam: creates or opens the named mutex (default <c>new Mutex(false, name)</c>).</param>
    public static OperationLock? TryAcquire(string registryDirectory, out OperationLockStatus status, Func<string, Mutex>? openMutex = null)
    {
        var name = @"Global\" + NameFor(registryDirectory);
        var heldBy = _heldByThisThread ??= new HashSet<string>(StringComparer.Ordinal);
        if (heldBy.Contains(name))
        {
            status = OperationLockStatus.Busy;
            return null;
        }

        Mutex mutex;
        try
        {
            mutex = openMutex is null ? new Mutex(false, name) : openMutex(name);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException)
        {
            status = OperationLockStatus.Unavailable;
            return null;
        }

        bool acquired;
        try
        {
            acquired = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // The previous holder ended without releasing it (crash): the lock is ours now.
            acquired = true;
        }

        if (!acquired)
        {
            mutex.Dispose();
            status = OperationLockStatus.Busy;
            return null;
        }

        status = OperationLockStatus.Acquired;
        heldBy.Add(name);
        return new OperationLock(mutex, name, heldBy);
    }

    /// <summary>Refusal text for a lock that was not acquired.</summary>
    public static string Describe(OperationLockStatus status) => status == OperationLockStatus.Unavailable
        ? "The operation lock is not available: an import, rollback, recovery or cleanup may run in another Windows session, or access to the lock is denied. Try again later or from the session that runs it."
        : "Another import, rollback, recovery or cleanup of this registry is running.";

    public void Dispose()
    {
        if (_released)
        {
            return;
        }

        _released = true;
        _heldBy.Remove(_name);
        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not owned by this thread any more; nothing to release.
        }

        _mutex.Dispose();
    }
}
