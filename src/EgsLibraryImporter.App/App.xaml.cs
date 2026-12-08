using System.Reflection;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace EgsLibraryImporter.App;

public partial class App : Application
{
    private Window? _window;
    private DispatcherQueue? _dispatcher;

    public App()
    {
        InitializeComponent();

        // A theme given at start-up (--theme light|dark) replaces the Windows setting; it can only be set here, before
        // any window exists. Wrong settings are reported by the start-up check in OnLaunched.
        if (AppStartup.Parse(StartupArguments(), out _, out _, out var theme) is null && theme is { } forced)
        {
            RequestedTheme = forced;
            AppShell.ForcedTheme = forced;
        }

        UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        var startupArgs = StartupArguments();
        UiText.SetLanguage(AppStartup.ResolveInitialLanguage(startupArgs));

        AppShell.RawDisplayVersion = DisplayVersion();
        AppShell.VersionText = UiText.VersionText(AppShell.RawDisplayVersion);

        var startup = AppStartup.Create(startupArgs, JournalVersion());
        if (startup.Main is { } main)
        {
            AppShell.Main = main;
            AppShell.TestModeEpicData = startup.TestModeEpicData;
            AppShell.TestModeDataDir = startup.TestModeDataDir;
            AppShell.RefreshTestModeText();
        }

        var window = new MainWindow(startup);
        window.Activate();
        _window = window;
    }

    private static List<string> StartupArguments() => Environment.GetCommandLineArgs().Skip(1).ToList();

    /// <summary>The version shown in the window: major.minor.patch of the assembly version.</summary>
    private static string DisplayVersion() =>
        typeof(App).Assembly.GetName().Version is { } version ? version.ToString(3) : "0.0.0";

    /// <summary>
    /// The version written to the journal of an import: the informational version of the application (with the commit
    /// hash when the SDK added one, for example <c>2.0.0+abc123</c>), otherwise the shown version.
    /// </summary>
    private static string JournalVersion() =>
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion is { Length: > 0 } informational
            ? informational
            : DisplayVersion();

    /// <summary>
    /// Once the window is shown, an exception that no part of it caught becomes a message instead of closing the
    /// program. Before that there is nowhere to show it: the exception is left alone and the program ends normally.
    /// </summary>
    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        if (_window is null || AppShell.Main is null)
        {
            return;
        }

        e.Handled = true;
        Report(e.Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        if (_window is null || AppShell.Main is null)
        {
            return;
        }

        e.SetObserved();
        _dispatcher?.TryEnqueue(() => Report(e.Exception));
    }

    private static void Report(Exception exception)
    {
        try
        {
            AppShell.Main?.Notifications.ReportUnexpected(exception);
        }
        catch (Exception)
        {
            // Reporting must never take the program down.
        }
    }
}
