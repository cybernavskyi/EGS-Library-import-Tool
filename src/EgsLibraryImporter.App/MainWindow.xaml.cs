using System.ComponentModel;
using System.Runtime.InteropServices;
using EgsLibraryImporter.App.Views;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace EgsLibraryImporter.App;

/// <summary>
/// The one window. Its code only does what a binding can't: the start of the window model, the launcher check on a
/// timer and on activation, the window size, and refusing to close while files are being changed.
/// </summary>
public sealed partial class MainWindow : Window
{
    private const int StartWidth = 1280;
    private const int StartHeight = 840;
    private const int MinimumWidth = 760;
    private const int MinimumHeight = 640;

    private static readonly TimeSpan LauncherCheckInterval = TimeSpan.FromMilliseconds(2500);

    private readonly MainViewModel? _main;
    private readonly MainView? _view;
    private DispatcherQueueTimer? _launcherTimer;
    private bool _launcherCheckRunning;
    private bool _started;

    public MainWindow(StartupResult startup)
    {
        ArgumentNullException.ThrowIfNull(startup);
        InitializeComponent();
        Title = UiText.AppTitle;
        AppShell.WindowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        SetUpSize();
        if (AppShell.ForcedTheme is { } theme)
        {
            // The title bar follows the forced theme too, not only the content.
            AppWindow.TitleBar.PreferredTheme = theme == ApplicationTheme.Light ? TitleBarTheme.Light : TitleBarTheme.Dark;
        }

        if (startup.Main is { } main)
        {
            _main = main;
            _view = new MainView();
            Host.Children.Add(_view);
            _view.Loaded += OnViewLoaded;
            Activated += OnActivated;
            AppWindow.Closing += OnClosing;
            main.ImportFlow.PropertyChanged += OnWritingFlowChanged;
            main.RollbackFlow.PropertyChanged += OnWritingFlowChanged;
            main.RecoveryFlow.PropertyChanged += OnWritingFlowChanged;
            main.DismissFlow.PropertyChanged += OnWritingFlowChanged;
            main.CleanupFlow.PropertyChanged += OnWritingFlowChanged;
        }
        else
        {
            Host.Children.Add(new StartupErrorView(startup));
        }
    }

    /// <summary>A writing operation runs: closing now could leave the launcher's list or a folder half-changed.</summary>
    private static bool IsWriting(MainViewModel main) =>
        main.ImportFlow.IsRunning
        || main.RollbackFlow.IsRunning
        || main.RecoveryFlow.IsRunning
        || main.DismissFlow.IsRunning
        || main.CleanupFlow.IsRunning;

    private async void OnViewLoaded(object sender, RoutedEventArgs e)
    {
        if (_started || _main is null)
        {
            return;
        }

        _started = true;
        try
        {
            await _main.InitializeCommand.ExecuteAsync();
        }
        catch (Exception ex)
        {
            _main.Notifications.ReportUnexpected(ex);
        }

        _launcherTimer = DispatcherQueue.CreateTimer();
        _launcherTimer.Interval = LauncherCheckInterval;
        _launcherTimer.IsRepeating = true;
        _launcherTimer.Tick += (_, _) => _ = CheckLauncherAsync();
        _launcherTimer.Start();
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            _ = CheckLauncherAsync();
        }
    }

    /// <summary>Checks the launcher again, unless the previous check still runs or the start isn't finished.</summary>
    private async Task CheckLauncherAsync()
    {
        if (_main is null || !_main.IsInitialized || _launcherCheckRunning)
        {
            return;
        }

        _launcherCheckRunning = true;
        try
        {
            await _main.RefreshLauncherAsync();
        }
        catch (Exception ex)
        {
            _main.Notifications.ReportUnexpected(ex);
        }
        finally
        {
            _launcherCheckRunning = false;
        }
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_main is null)
        {
            return;
        }

        try
        {
            if (IsWriting(_main))
            {
                args.Cancel = true;
                _view?.ShowCloseBlocked(true);
                return;
            }

            // A search or a check of files only reads: it is stopped and the window closes.
            _launcherTimer?.Stop();
            _main.Scan.Cancel();
            _main.FileCheck.Cancel();
        }
        catch (Exception ex)
        {
            _main.Notifications.ReportUnexpected(ex);
        }
    }

    /// <summary>As soon as no flow writes any more, the "can't close yet" message goes (the refresh afterwards only reads).</summary>
    private void OnWritingFlowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OperationFlowViewModel.IsRunning) && _main is not null && !IsWriting(_main))
        {
            _view?.ShowCloseBlocked(false);
        }
    }

    /// <summary>Start size in device-independent pixels (within the screen), centred, and the smallest size allowed.</summary>
    private void SetUpSize()
    {
        var dpi = GetDpiForWindow(AppShell.WindowHandle);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var maxWidth = (int)(area.Width * 0.94);
        var maxHeight = (int)(area.Height * 0.94);
        var width = Math.Min((int)(StartWidth * scale), maxWidth);
        var height = Math.Min((int)(StartHeight * scale), maxHeight);
        AppWindow.MoveAndResize(new RectInt32(area.X + ((area.Width - width) / 2), area.Y + ((area.Height - height) / 2), width, height));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Math.Min((int)(MinimumWidth * scale), maxWidth);
            presenter.PreferredMinimumHeight = Math.Min((int)(MinimumHeight * scale), maxHeight);
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
