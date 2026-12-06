using System.ComponentModel;
using System.Windows.Input;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Infrastructure;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EgsLibraryImporter.App.Views;

/// <summary>
/// The window's content: header, banners, the two sections, the operation panel and the status line. Its code only
/// sizes the banners and the panel for the window, shows the "can't close yet" message, tells the games section when
/// the operation panel is open and keeps the keyboard focus in the panel while an operation needs the user.
/// </summary>
public sealed partial class MainView : UserControl
{
    /// <summary>Where the focus goes after a change of an operation's state.</summary>
    private enum PanelFocus
    {
        None,
        Panel,
        Close,
    }

    public MainView()
    {
        ViewModel = AppShell.Main;
        InitializeComponent();

        OperationPanelHost.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => UpdatePanelOpen());
        UpdatePanelOpen();

        var import = ViewModel.ImportFlow;
        Watch(import, import.CloseCommand, () =>
            import.IsPlanning || import.IsConfirming || import.IsRunning ? PanelFocus.Panel
            : import.IsFinished || import.IsPlanFailed ? PanelFocus.Close
            : PanelFocus.None);
        var rollback = ViewModel.RollbackFlow;
        Watch(rollback, rollback.CloseCommand, () =>
            rollback.IsChecking || rollback.IsConfirming || rollback.IsRunning ? PanelFocus.Panel
            : rollback.IsFinished || rollback.IsRefused ? PanelFocus.Close
            : PanelFocus.None);
        foreach (var flow in new OperationFlowViewModel[] { ViewModel.RecoveryFlow, ViewModel.DismissFlow, ViewModel.CleanupFlow })
        {
            Watch(flow, flow.CloseCommand, () =>
                flow.IsChecking || flow.IsConfirming || flow.IsRunning ? PanelFocus.Panel
                : flow.IsFinished || flow.IsRefused ? PanelFocus.Close
                : PanelFocus.None);
        }

        var check = ViewModel.FileCheck;
        Watch(check, check.CloseCommand, () =>
            check.IsRunning ? PanelFocus.Panel
            : check.IsCompleted || check.IsCancelled || check.IsFailed ? PanelFocus.Close
            : PanelFocus.None);
    }

    public MainViewModel ViewModel { get; }

    /// <summary>Shows or hides the message that the window can't be closed while an operation changes files.</summary>
    public void ShowCloseBlocked(bool show) => CloseBlockedBar.IsOpen = show;

    /// <summary>
    /// The banners take at most a quarter of the height (they scroll), so that the sections keep most of it; the
    /// operation panel stands to the right and takes at most two fifths of the width.
    /// </summary>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // In a short window the banners get less, so that the list of games stays in sight.
        BannersScroll.MaxHeight = Math.Max(80, e.NewSize.Height * (e.NewSize.Height < 760 ? 0.18 : 0.25));
        OperationPanelHost.Width = Math.Clamp((e.NewSize.Width - 32) * 0.4, 290, 460);
    }

    private void UpdatePanelOpen() => GamesSection.OperationPanelOpen = OperationPanelHost.Visibility == Visibility.Visible;

    /// <summary>
    /// After every change of the flow's state (all its flags are raised together with <c>IsActive</c>) the focus is
    /// moved once the panel shows the new state: to the panel itself while a decision is waiting or the operation runs,
    /// to the flow's Close button once there is a result.
    /// </summary>
    private void Watch(INotifyPropertyChanged flow, ICommand close, Func<PanelFocus> target)
    {
        flow.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OperationFlowViewModel.IsActive))
            {
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => MoveFocus(target(), close, retry: true));
            }
        };
    }

    private void MoveFocus(PanelFocus target, ICommand close, bool retry)
    {
        try
        {
            var moved = target switch
            {
                PanelFocus.Panel => OperationPanelHost.Visibility == Visibility.Visible && FocusPanel(),
                PanelFocus.Close => FindVisibleButton(OperationPanelHost, close) is { } button && FocusAndShow(button),
                _ => true,
            };

            // The panel may not be laid out yet: one more try after the next layout pass.
            if (!moved && retry)
            {
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => MoveFocus(target, close, retry: false));
            }
        }
        catch (Exception ex)
        {
            ViewModel.Notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>Focuses the panel and shows its top, where the panel says what it waits for or what runs.</summary>
    private bool FocusPanel()
    {
        if (!OperationScroll.Focus(FocusState.Programmatic))
        {
            return false;
        }

        OperationScroll.ChangeView(null, 0, null, true);
        return true;
    }

    /// <summary>Focuses the button and scrolls the panel to it (a long result puts it far below).</summary>
    private static bool FocusAndShow(Button button)
    {
        if (!button.Focus(FocusState.Programmatic))
        {
            return false;
        }

        button.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        return true;
    }

    /// <summary>The shown, enabled button of the panel that runs <paramref name="command"/>; null when there is none.</summary>
    private static Button? FindVisibleButton(DependencyObject parent, ICommand command)
    {
        if (parent is UIElement { Visibility: not Visibility.Visible })
        {
            return null;
        }

        if (parent is Button button && ReferenceEquals(button.Command, command) && button.IsEnabled)
        {
            return button;
        }

        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            if (FindVisibleButton(VisualTreeHelper.GetChild(parent, i), command) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
