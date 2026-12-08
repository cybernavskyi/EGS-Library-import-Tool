using System.ComponentModel;
using System.Windows.Input;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EgsLibraryImporter.App.Views;

/// <summary>
/// The window's content: header (navigation tabs, launcher indicator, language menu), banners, the two sections, the
/// operation panel and the status line. Its code only sizes the banners and the panel for the window, shows the "can't
/// close yet" message, tells the games section when the operation panel is open and keeps the keyboard focus in the
/// panel while an operation needs the user.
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

    /// <summary>
    /// Minimum height reserved outside <see cref="BannersScroll"/>: integrated title bar (44 px), status footer
    /// (28 px), and the active section's minimum usable height (364 px: 49 px toolbar, 85 px narrow filter bar,
    /// 175 px list + narrow details split keeping one full 54 px game row above the 120 px details pane, and 55 px
    /// bottom action bar).
    /// </summary>
    private const double ReservedChromeAndSectionHeight = 436;
    private const double MinBannersHeight = 72;

    private readonly List<Action> _unsubscribers = [];
    private long _panelVisibilityToken;
    private bool _historySelected;
    private bool _isInitialized;

    public MainView()
        : this(showHistory: false, selectedGameDirectory: null)
    {
    }

    public MainView(bool showHistory, string? selectedGameDirectory)
    {
        ViewModel = AppShell.Main;
        InitializeComponent();

        _historySelected = showHistory;
        GamesNavButton.IsChecked = !_historySelected;
        HistoryNavButton.IsChecked = _historySelected;
        ApplySectionVisibility();
        UpdateLanguageMenuState();
        _isInitialized = true;

        if (!string.IsNullOrEmpty(selectedGameDirectory))
        {
            GamesSection.SelectGameByDirectory(selectedGameDirectory);
        }

        _panelVisibilityToken = OperationPanelHost.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => UpdatePanelOpen());
        UpdatePanelOpen();

        PropertyChangedEventHandler foldersHandler = OnFoldersChanged;
        ViewModel.Folders.PropertyChanged += foldersHandler;
        _unsubscribers.Add(() => ViewModel.Folders.PropertyChanged -= foldersHandler);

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

        Unloaded += OnUnloaded;
    }

    public MainViewModel ViewModel { get; }

    public UIElement DragRegion => TitleBarDragRegion;

    public bool IsHistorySelected => _historySelected;

    public string? SelectedGameDirectory => GamesSection.SelectedGameDirectory;

    /// <summary>Shows or hides the message that the window can't be closed while an operation changes files.</summary>
    public void ShowCloseBlocked(bool show) => CloseBlockedBar.Visibility = Ui.Show(show);

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // Unsubscribe all ViewModel handlers on language rebuild so previous MainView instances are collected (B4).
        Unloaded -= OnUnloaded;
        if (_panelVisibilityToken != 0)
        {
            OperationPanelHost.UnregisterPropertyChangedCallback(VisibilityProperty, _panelVisibilityToken);
            _panelVisibilityToken = 0;
        }

        foreach (var unsubscribe in _unsubscribers)
        {
            unsubscribe();
        }

        _unsubscribers.Clear();
    }

    private void OnFoldersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ScanFoldersViewModel.SavedLanguage) or nameof(ScanFoldersViewModel.IsAutoLanguage))
        {
            UpdateLanguageMenuState();
        }
    }

    private void OnDismissCloseBlockedClick(object sender, RoutedEventArgs e) => ShowCloseBlocked(false);

    private void OnGamesTabChecked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized)
        {
            return;
        }

        _historySelected = false;
        ApplySectionVisibility();
    }

    private void OnHistoryTabChecked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized)
        {
            return;
        }

        _historySelected = true;
        ApplySectionVisibility();
    }

    private void ApplySectionVisibility()
    {
        GamesSection.Visibility = Ui.Hide(_historySelected);
        HistorySection.Visibility = Ui.Show(_historySelected);
    }

    private void OnLangAutoClick(object sender, RoutedEventArgs e) => TriggerLanguageSwitch(null);

    private void OnLangRuClick(object sender, RoutedEventArgs e) => TriggerLanguageSwitch(AppLanguage.Ru);

    private void OnLangUkClick(object sender, RoutedEventArgs e) => TriggerLanguageSwitch(AppLanguage.Uk);

    private void OnLangEnClick(object sender, RoutedEventArgs e) => TriggerLanguageSwitch(AppLanguage.En);

    private static async void TriggerLanguageSwitch(AppLanguage? explicitLanguage)
    {
        try
        {
            if (AppShell.SwitchLanguageAsync is { } switcher)
            {
                await switcher(explicitLanguage);
            }
        }
        catch (Exception ex)
        {
            AppShell.Main?.Notifications.ReportUnexpected(ex);
        }
    }

    private void UpdateLanguageMenuState()
    {
        var isAuto = ViewModel.Folders.IsAutoLanguage;
        var current = UiText.CurrentLanguage;
        LanguageMenuButton.Content = UiText.LanguageMenuButtonText(isAuto, current);
        LangAutoItem.IsChecked = isAuto;
        LangRuItem.IsChecked = !isAuto && current == AppLanguage.Ru;
        LangUkItem.IsChecked = !isAuto && current == AppLanguage.Uk;
        LangEnItem.IsChecked = !isAuto && current == AppLanguage.En;
    }

    /// <summary>
    /// Sizes the banner scroll cap by reserving a fixed minimum height for the window chrome and active section
    /// (so a single blocker banner fits without scrolling at 760×620 while keeping filters, a game row and the
    /// bottom bar in sight); sizes the operation panel to the right and hides the title-bar version on narrow widths.
    /// </summary>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        BannersScroll.MaxHeight = Math.Max(MinBannersHeight, e.NewSize.Height - ReservedChromeAndSectionHeight);
        OperationPanelHost.Width = Math.Clamp(e.NewSize.Width * 0.36, 320, 440);
        TitleVersionText.Visibility = Ui.Show(e.NewSize.Width >= 920);
    }

    private void UpdatePanelOpen() => GamesSection.OperationPanelOpen = OperationPanelHost.Visibility == Visibility.Visible;

    /// <summary>
    /// After every change of the flow's state (all its flags are raised together with <c>IsActive</c>) the focus is
    /// moved once the panel shows the new state: to the panel itself while a decision is waiting or the operation runs,
    /// to the flow's Close button once there is a result.
    /// </summary>
    private void Watch(INotifyPropertyChanged flow, ICommand close, Func<PanelFocus> target)
    {
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(OperationFlowViewModel.IsActive))
            {
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => MoveFocus(target(), close, retry: true));
            }
        };
        flow.PropertyChanged += handler;
        _unsubscribers.Add(() => flow.PropertyChanged -= handler);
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

            if (!moved && retry)
            {
                // The panel may not be laid out yet: one more try after the next layout pass.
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
