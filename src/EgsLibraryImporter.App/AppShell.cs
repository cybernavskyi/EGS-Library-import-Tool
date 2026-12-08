using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.App;

/// <summary>
/// The one window's model and start-up facts, reachable from compiled bindings inside item templates (a template
/// can't reach the view that holds it).
/// </summary>
public static class AppShell
{
    public static MainViewModel Main { get; internal set; } = null!;

    /// <summary>The test-mode line; empty for a normal run (never null, so that it can be bound directly).</summary>
    public static string TestModeText { get; internal set; } = string.Empty;

    public static bool IsTestMode { get; internal set; }

    internal static string? TestModeEpicData { get; set; }

    internal static string? TestModeDataDir { get; set; }

    public static string VersionText { get; internal set; } = string.Empty;

    internal static string RawDisplayVersion { get; set; } = "0.0.0";

    /// <summary>The theme given at start-up with --theme; null when the window follows Windows.</summary>
    internal static Microsoft.UI.Xaml.ApplicationTheme? ForcedTheme { get; set; }

    /// <summary>The window handle, for the system folder picker.</summary>
    internal static IntPtr WindowHandle { get; set; }

    /// <summary>Wired by MainWindow so the title bar language menu triggers a clean view rebuild (null = Auto).</summary>
    internal static Func<AppLanguage?, Task>? SwitchLanguageAsync { get; set; }

    /// <summary>Recomputes the localized test-mode banner after a live language switch (B5).</summary>
    internal static void RefreshTestModeText()
    {
        TestModeText = TestModeEpicData is not null && TestModeDataDir is not null
            ? UiText.TestModeText(TestModeEpicData, TestModeDataDir)
            : string.Empty;
        IsTestMode = TestModeText.Length > 0;
    }
}
