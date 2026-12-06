using EgsLibraryImporter.Presentation.Importing;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Views;

/// <summary>The operation panel of an undo.</summary>
public sealed partial class RollbackPanel : UserControl
{
    public RollbackPanel()
    {
        Flow = AppShell.Main.RollbackFlow;
        InitializeComponent();
    }

    public RollbackFlowViewModel Flow { get; }
}
