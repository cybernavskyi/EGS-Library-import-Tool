using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Scanning;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace EgsLibraryImporter.App.Views;

/// <summary>
/// The "Games" section: folders, search, found games with their details, import and undo. Its code only opens the
/// system folder picker, names list rows for screen readers and arranges the layout for the width.
/// </summary>
public sealed partial class GamesView : UserControl
{
    /// <summary>From this width on, the game details stand to the right of the list; below it they go under the list.</summary>
    private const double WideLayoutWidth = 900;

    private bool? _wide;
    private bool _operationPanelOpen;

    public GamesView()
    {
        ViewModel = AppShell.Main;
        InitializeComponent();
    }

    public MainViewModel ViewModel { get; }

    /// <summary>
    /// Set by the window while the operation panel is shown. The panel matters more than the details of a game: when
    /// the details would have to go under the list, they are left out until the panel closes, so the list keeps its
    /// height.
    /// </summary>
    public bool OperationPanelOpen
    {
        get => _operationPanelOpen;
        set
        {
            if (_operationPanelOpen != value)
            {
                _operationPanelOpen = value;
                UpdateDetailsHeight();
            }
        }
    }

    /// <summary>Opens the system folder picker; the chosen folder is checked and added like a typed one.</summary>
    private async void OnPickFolderClick(object sender, RoutedEventArgs e)
    {
        PickFolderButton.IsEnabled = false;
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
            PickFolderButton.IsEnabled = true;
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
            UpdateDetailsHeight();
        }

        // Folders and search never push the list out of sight: they scroll themselves beyond this share.
        TopScroll.MaxHeight = Math.Max(80, e.NewSize.Height * 0.45);
    }

    private void OnListAreaSizeChanged(object sender, SizeChangedEventArgs e) => UpdateDetailsHeight();

    private void OnGameSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateDetailsHeight();

    /// <summary>
    /// Below the list, the details take at most a part of the room, and only while a game is selected, so that the
    /// list stays in sight. To the right of the list they are always shown (with a hint while nothing is selected).
    /// Below the list they are also left out while the operation panel is open (<see cref="OperationPanelOpen"/>).
    /// </summary>
    private void UpdateDetailsHeight()
    {
        var narrow = _wide == false;
        DetailsHost.MaxHeight = narrow ? Math.Max(100, ListArea.ActualHeight * 0.45) : double.PositiveInfinity;
        DetailsHost.Visibility = narrow && (GamesList.SelectedIndex < 0 || _operationPanelOpen) ? Visibility.Collapsed : Visibility.Visible;
    }
}
