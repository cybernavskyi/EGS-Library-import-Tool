using System.Collections.ObjectModel;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation;

public enum NotificationSeverity
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>
/// A message for the user: a short title, a plain-language text and optional technical details (English texts of the
/// core, paths, identifiers) that the window shows only on request.
/// </summary>
public sealed record Notification(NotificationSeverity Severity, string Title, string Message, string? Details = null)
{
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
}

/// <summary>Messages that stay until the user dismisses them. The same message is never listed twice.</summary>
public sealed class NotificationCenter : ObservableObject
{
    /// <summary>Oldest messages are dropped beyond this number.</summary>
    public const int MaxItems = 50;

    public NotificationCenter()
    {
        DismissCommand = new RelayCommand(p => Dismiss(p as Notification), p => p is Notification, ReportUnexpected);
        ClearCommand = new RelayCommand(Clear, () => Items.Count > 0, ReportUnexpected);
        Items.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasItems));
            ClearCommand.RaiseCanExecuteChanged();
        };
    }

    public ObservableCollection<Notification> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    /// <summary>Parameter: the <see cref="Notification"/> to remove.</summary>
    public RelayCommand DismissCommand { get; }

    public RelayCommand ClearCommand { get; }

    public void Add(Notification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (Items.Contains(notification))
        {
            return;
        }

        Items.Add(notification);
        while (Items.Count > MaxItems)
        {
            Items.RemoveAt(0);
        }
    }

    public void Dismiss(Notification? notification)
    {
        if (notification is not null)
        {
            Items.Remove(notification);
        }
    }

    public void Clear() => Items.Clear();

    /// <summary>Turns an unexpected exception into a message; never throws.</summary>
    public void ReportUnexpected(Exception exception)
    {
        try
        {
            Add(UiText.UnexpectedError(exception));
        }
        catch (Exception)
        {
            // Reporting must never break the caller.
        }
    }
}
