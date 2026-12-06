using System.Windows.Input;

namespace EgsLibraryImporter.Presentation.Infrastructure;

/// <summary>
/// Synchronous command. An exception thrown by the action or by the availability check never leaves the command: it
/// is handed to <c>onError</c>.
/// </summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;
    private readonly Action<Exception> _onError;

    public RelayCommand(Action execute, Func<bool>? canExecute, Action<Exception> onError)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute(), onError)
    {
        ArgumentNullException.ThrowIfNull(execute);
    }

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute, Action<Exception> onError)
    {
        ArgumentNullException.ThrowIfNull(execute);
        ArgumentNullException.ThrowIfNull(onError);
        _execute = execute;
        _canExecute = canExecute;
        _onError = onError;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter)
    {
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

    public void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        try
        {
            _execute(parameter);
        }
        catch (Exception ex)
        {
            CommandErrors.Report(_onError, ex);
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

internal static class CommandErrors
{
    /// <summary>Hands the exception to the handler; a handler that throws itself is ignored (last line of defence).</summary>
    public static void Report(Action<Exception> onError, Exception ex)
    {
        try
        {
            onError(ex);
        }
        catch (Exception)
        {
            // Nothing else can be done without risking the application.
        }
    }
}
