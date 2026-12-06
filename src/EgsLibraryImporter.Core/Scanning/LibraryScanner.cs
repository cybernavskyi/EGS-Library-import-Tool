namespace EgsLibraryImporter.Core.Scanning;

/// <summary>
/// Read-only scanner: finds game folders (containing <c>.egstore\*.manifest</c>), identifies them and
/// classifies them against the EOSH registry and the launcher catalog. Never writes anything.
/// </summary>
public sealed class LibraryScanner
{
    private readonly EpicPaths _paths;
    private readonly ScanOptions _options;

    public LibraryScanner(EpicPaths paths, ScanOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
        _options = options ?? new ScanOptions();
        if (_options.MaxDepth < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxDepth must not be negative.");
        }
    }

    /// <summary>
    /// Runs the scan on a single background thread (sequential walk, no parallelism) so the caller is never blocked.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public Task<ScanResult> ScanAsync(
        IEnumerable<string> roots,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var rootList = roots.ToList();
        return Task.Run(
            () => new ScanSession(_paths, _options, progress, cancellationToken).Run(rootList),
            cancellationToken);
    }
}
