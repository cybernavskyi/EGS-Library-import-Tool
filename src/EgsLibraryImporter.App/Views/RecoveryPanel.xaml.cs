using EgsLibraryImporter.Presentation.Recovery;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Views;

/// <summary>The operation panel of the recovery of an unfinished import.</summary>
public sealed partial class RecoveryPanel : UserControl
{
    public RecoveryPanel()
    {
        Flow = AppShell.Main.RecoveryFlow;
        InitializeComponent();
    }

    public RecoveryFlowViewModel Flow { get; }
}
