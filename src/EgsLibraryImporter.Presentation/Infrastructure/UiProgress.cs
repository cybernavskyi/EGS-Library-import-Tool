namespace EgsLibraryImporter.Presentation.Infrastructure;

/// <summary>
/// Progress reporter for background work. It remembers <see cref="SynchronizationContext.Current"/> when it is created
/// (the interface thread) and posts every report there; without a context (tests) the handler runs at once on the
/// reporting thread. An exception thrown by the handler is handed to <c>onError</c> and never reaches the reporter.
/// </summary>
public sealed class UiProgress<T> : IProgress<T>
{
    private readonly SynchronizationContext? _context;
    private readonly Action<T> _handler;
    private readonly Action<Exception>? _onError;

    public UiProgress(Action<T> handler, Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handler = handler;
        _onError = onError;
        _context = SynchronizationContext.Current;
    }

    public void Report(T value)
    {
        if (_context is null)
        {
            Invoke(value);
            return;
        }

        _context.Post(static state =>
        {
            var (self, item) = ((UiProgress<T>, T))state!;
            self.Invoke(item);
        }, (this, value));
    }

    private void Invoke(T value)
    {
        try
        {
            _handler(value);
        }
        catch (Exception ex)
        {
            if (_onError is not null)
            {
                CommandErrors.Report(_onError, ex);
            }
        }
    }
}
