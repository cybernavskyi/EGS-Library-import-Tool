namespace EgsLibraryImporter.Presentation.Infrastructure;

/// <summary>
/// The one operation that runs at a time: busy flag and the text of what is being done. Used from the interface thread.
/// </summary>
public sealed class BusyTracker : ObservableObject
{
    private bool _isBusy;
    private string? _currentActivity;

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    /// <summary>What the program does right now (for the status line); null when idle.</summary>
    public string? CurrentActivity
    {
        get => _currentActivity;
        private set => SetProperty(ref _currentActivity, value);
    }

    /// <summary>Starts an operation; null when another one runs. Disposing the scope ends the operation.</summary>
    public IDisposable? TryBegin(string activity)
    {
        if (_isBusy)
        {
            return null;
        }

        IsBusy = true;
        CurrentActivity = activity;
        return new Scope(this);
    }

    /// <summary>Changes the text of the running operation (no effect when idle).</summary>
    public void Update(string activity)
    {
        if (_isBusy)
        {
            CurrentActivity = activity;
        }
    }

    private void End()
    {
        CurrentActivity = null;
        IsBusy = false;
    }

    private sealed class Scope(BusyTracker owner) : IDisposable
    {
        private BusyTracker? _owner = owner;

        public void Dispose()
        {
            var current = Interlocked.Exchange(ref _owner, null);
            current?.End();
        }
    }
}
