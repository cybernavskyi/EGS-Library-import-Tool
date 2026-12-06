using EgsLibraryImporter.Presentation;

namespace EgsLibraryImporter.App;

/// <summary>
/// The one window's model and start-up facts, reachable from compiled bindings inside item templates (a template
/// can't reach the view that holds it). Set once at start-up, before the window is created.
/// </summary>
public static class AppShell
{
    public static MainViewModel Main { get; internal set; } = null!;

    /// <summary>The test-mode line; empty for a normal run (never null, so that it can be bound directly).</summary>
    public static string TestModeText { get; internal set; } = string.Empty;

    public static bool IsTestMode { get; internal set; }

    public static string VersionText { get; internal set; } = string.Empty;

    /// <summary>The theme given at start-up with --theme; null when the window follows Windows.</summary>
    internal static Microsoft.UI.Xaml.ApplicationTheme? ForcedTheme { get; set; }

    /// <summary>The window handle, for the system folder picker.</summary>
    internal static IntPtr WindowHandle { get; set; }
}
