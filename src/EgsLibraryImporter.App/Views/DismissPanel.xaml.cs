using EgsLibraryImporter.Presentation.Recovery;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Views;

/// <summary>The operation panel of moving a backup folder without a readable record to the Recycle Bin.</summary>
public sealed partial class DismissPanel : UserControl
{
    public DismissPanel()
    {
        Flow = AppShell.Main.DismissFlow;
        InitializeComponent();
    }

    public DismissBackupFlowViewModel Flow { get; }
}
