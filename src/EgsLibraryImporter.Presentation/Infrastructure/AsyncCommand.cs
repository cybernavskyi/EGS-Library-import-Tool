using System.ComponentModel;
using System.Windows.Input;

namespace EgsLibraryImporter.Presentation.Infrastructure;

/// <summary>
/// Asynchronous command. It cannot be started again while it runs (<see cref="CanExecute"/> is false meanwhile), and
/// an exception thrown by the action never leaves it: it is handed to <c>onError</c> and <see cref="IsRunning"/> is
/// reset.
/// </summary>
public sealed class AsyncCommand : ICommand, INotifyPropertyChanged
{
    private readonly Func<object?, Task> _execute;
    private readonly Func<object?, bool>? _canExecute;
    private readonly Action<Exception> _onError;
    private bool _isRunning;

    public AsyncCommand(Func<Task> execute, Func<bool>? canExecute, Action<Exception> onError)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute(), onError)
    {
        ArgumentNullException.ThrowIfNull(execute);
    }

    public AsyncCommand(Func<object?, Task> execute, Func<object?, bool>? canExecute, Action<Exception> onError)
    {
        ArgumentNullException.ThrowIfNull(execute);
        ArgumentNullException.ThrowIfNull(onError);
        _execute = execute;
        _canExecute = canExecute;
        _onError = onError;
    }

    public event EventHandler? CanExecuteChanged;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (_isRunning != value)
            {
                _isRunning = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
            }
        }
    }

    public bool CanExecute(object? parameter)
    {
        if (_isRunning)
        {
            return false;
        }

        try
        {
            return _canExecute?.Invoke(parameter) ?? true;
        }
        catch (Exception ex)
        {
            CommandErrors.Report(_onError, ex);
            return false;
        }
    }

    public void Execute(object? parameter) => _ = ExecuteAsync(parameter);

    /// <summary>Runs the action unless it is already running or not available. The returned task never fails.</summary>
    public async Task ExecuteAsync(object? parameter = null)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        IsRunning = true;
        RaiseCanExecuteChanged();
        try
        {
            await _execute(parameter);
        }
        catch (Exception ex)
        {
            CommandErrors.Report(_onError, ex);
        }
        finally
        {
            IsRunning = false;
            RaiseCanExecuteChanged();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
