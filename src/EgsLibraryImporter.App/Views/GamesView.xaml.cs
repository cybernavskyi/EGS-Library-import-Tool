using System.Collections.Specialized;
using System.ComponentModel;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Scanning;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace EgsLibraryImporter.App.Views;

/// <summary>
/// The "Games" section: folders, search, filters, found games with their details, import and undo. Its code only opens
/// the system folder picker, forwards explicit bulk-select clicks, names list rows for screen readers and arranges the
/// layout for the width.
/// </summary>
public sealed partial class GamesView : UserControl
{
    /// <summary>From this width on, the game details stand to the right of the list; below it they go under the list.</summary>
    private const double WideLayoutWidth = 860;

    private bool? _wide;
    private bool _operationPanelOpen;
    private string? _pendingSelectedDirectory;
    private bool _syncingFilterButtons;

    public GamesView()
    {
        ViewModel = AppShell.Main;
        InitializeComponent();

        ViewModel.Scan.PropertyChanged += OnScanPropertyChanged;
        ViewModel.Scan.FilteredGames.CollectionChanged += OnFilteredGamesChanged;
        Unloaded += OnUnloaded;

        SyncFilterRadioButtons();
        RestoreOrAutoSelectGame();
    }

    public MainViewModel ViewModel { get; }

    public string? SelectedGameDirectory => (GamesList.SelectedItem as GameItemViewModel)?.Directory;

    public void SelectGameByDirectory(string directory)
    {
        _pendingSelectedDirectory = directory;
        RestoreOrAutoSelectGame();
    }

    /// <summary>
    /// Set by the window while the operation panel is shown. The panel matters more than the details of a game:
    /// while any operation panel is open, the inspector is hidden on both wide and narrow windows so the screen
    /// never collapses into three cramped columns and the list keeps its height.
    /// </summary>
    public bool OperationPanelOpen
    {
        get => _operationPanelOpen;
        set
        {
            if (_operationPanelOpen != value)
            {
                _operationPanelOpen = value;
                UpdateDetailsLayout();
            }
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // Unsubscribe ViewModel events on language rebuild so previous GamesView instances are collected (B4).
        Unloaded -= OnUnloaded;
        ViewModel.Scan.PropertyChanged -= OnScanPropertyChanged;
        ViewModel.Scan.FilteredGames.CollectionChanged -= OnFilteredGamesChanged;
    }

    private void OnScanPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScanViewModel.ActiveFilter))
        {
            SyncFilterRadioButtons();
        }
    }

    private void OnFilteredGamesChanged(object? sender, NotifyCollectionChangedEventArgs e) => RestoreOrAutoSelectGame();

    private void RestoreOrAutoSelectGame()
    {
        if (ViewModel.Scan.FilteredGames.Count == 0)
        {
            return;
        }

        if (!string.IsNullOrEmpty(_pendingSelectedDirectory))
        {
            var match = ViewModel.Scan.FilteredGames.FirstOrDefault(
                g => string.Equals(g.Directory, _pendingSelectedDirectory, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                GamesList.SelectedItem = match;
                _pendingSelectedDirectory = null;
                return;
            }
        }

        if (GamesList.SelectedItem is null)
        {
            GamesList.SelectedIndex = 0;
        }
    }

    private void OnFilterAllChecked(object sender, RoutedEventArgs e)
    {
        if (!_syncingFilterButtons)
        {
            ViewModel.Scan.SetFilter(GameFilterKind.All);
        }
    }

    private void OnFilterReadyChecked(object sender, RoutedEventArgs e)
    {
        if (!_syncingFilterButtons)
        {
            ViewModel.Scan.SetFilter(GameFilterKind.Ready);
        }
    }

    private void OnFilterIssuesChecked(object sender, RoutedEventArgs e)
    {
        if (!_syncingFilterButtons)
        {
            ViewModel.Scan.SetFilter(GameFilterKind.Issues);
        }
    }

    private void OnFilterRegisteredChecked(object sender, RoutedEventArgs e)
    {
        if (!_syncingFilterButtons)
        {
            ViewModel.Scan.SetFilter(GameFilterKind.Registered);
        }
    }

    private void OnResetFiltersClick(object sender, RoutedEventArgs e) => ViewModel.Scan.ResetFilters();

    /// <summary>Explicit user click on "Select all ready" (A1: never triggered by OneWay binding updates; D2: Ready only).</summary>
    private void OnSelectAllReadyClick(object sender, RoutedEventArgs e) =>
        ViewModel.Scan.SetAllReadySelected(SelectAllReadyCheckBox.IsChecked == true);

    private void SyncFilterRadioButtons()
    {
        _syncingFilterButtons = true;
        try
        {
            var active = ViewModel.Scan.ActiveFilter;
            FilterAllButton.IsChecked = active == GameFilterKind.All;
            FilterReadyButton.IsChecked = active == GameFilterKind.Ready;
            FilterIssuesButton.IsChecked = active == GameFilterKind.Issues;
            FilterRegisteredButton.IsChecked = active == GameFilterKind.Registered;
        }
        finally
        {
            _syncingFilterButtons = false;
        }
    }

    /// <summary>Opens the system folder picker; the chosen folder is checked and added like a typed one.</summary>
    private async void OnPickFolderClick(object sender, RoutedEventArgs e)
    {
        var trigger = sender as Button;
        if (trigger is not null)
        {
            trigger.IsEnabled = false;
        }

        try
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, AppShell.WindowHandle);
            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                await ViewModel.Folders.AddFolderAsync(folder.Path);
            }
        }
        catch (Exception ex)
        {
            ViewModel.Notifications.ReportUnexpected(ex);
        }
        finally
        {
            if (trigger is not null)
            {
                trigger.IsEnabled = true;
            }
        }
    }

    /// <summary>A row of the list is read out by the game's name.</summary>
    private void OnGameContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Item is GameItemViewModel game)
        {
            AutomationProperties.SetName(args.ItemContainer, game.Title);
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var wide = e.NewSize.Width >= WideLayoutWidth;
        if (wide != _wide)
        {
            _wide = wide;
            VisualStateManager.GoToState(this, wide ? nameof(Wide) : nameof(Narrow), false);
            UpdateDetailsLayout();
        }
    }

    private void OnListAreaSizeChanged(object sender, SizeChangedEventArgs e) => UpdateDetailsLayout();

    private void OnGameSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateDetailsLayout();

    /// <summary>
    /// Below the list, the details take at most a part of the room, and only while a game is selected, so that the
    /// list stays in sight. To the right of the list they are always shown (with a hint while nothing is selected).
    /// While the operation panel is open (<see cref="OperationPanelOpen"/>), the inspector is hidden on both layouts.
    /// </summary>
    private void UpdateDetailsLayout()
    {
        if (_operationPanelOpen)
        {
            DetailsHost.Visibility = Visibility.Collapsed;
            return;
        }

        var narrow = _wide == false;
        DetailsHost.MaxHeight = narrow ? Math.Max(120, ListArea.ActualHeight * 0.45) : double.PositiveInfinity;
        DetailsHost.Visibility = narrow && GamesList.SelectedIndex < 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
