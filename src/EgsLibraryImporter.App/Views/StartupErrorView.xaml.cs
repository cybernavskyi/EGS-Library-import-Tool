using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Views;

/// <summary>Why the program can't start (settings it doesn't understand, or an unexpected problem).</summary>
public sealed partial class StartupErrorView : UserControl
{
    public StartupErrorView(StartupResult startup)
    {
        ArgumentNullException.ThrowIfNull(startup);
        Startup = startup;
        InitializeComponent();
    }

    public StartupResult Startup { get; }
}
