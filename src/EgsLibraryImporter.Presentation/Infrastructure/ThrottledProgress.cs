namespace EgsLibraryImporter.Presentation.Infrastructure;

/// <summary>
/// Forwards progress reports of background work at most once per interval (the first report and every report that
/// <c>always</c> accepts, such as the final one, are always forwarded), so that a long run of small steps does not
/// flood the interface thread. Meant for one reporting thread.
/// </summary>
internal sealed class ThrottledProgress<T> : IProgress<T>
{
    private readonly IProgress<T> _inner;
    private readonly long _intervalMs;
    private readonly Func<T, bool> _always;
    private long? _lastForwarded;

    public ThrottledProgress(IProgress<T> inner, TimeSpan interval, Func<T, bool> always)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(always);
        _inner = inner;
        _intervalMs = (long)interval.TotalMilliseconds;
        _always = always;
    }

    public void Report(T value)
    {
        var now = Environment.TickCount64;
        if (_lastForwarded is { } last && now - last < _intervalMs && !_always(value))
        {
            return;
        }

        _lastForwarded = now;
        _inner.Report(value);
    }
}
