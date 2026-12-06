using EgsLibraryImporter.Presentation.Cleanup;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Views;

/// <summary>The operation panel of moving old folders to the Recycle Bin.</summary>
public sealed partial class CleanupPanel : UserControl
{
    public CleanupPanel()
    {
        Flow = AppShell.Main.CleanupFlow;
        InitializeComponent();
    }

    public CleanupFlowViewModel Flow { get; }
}
