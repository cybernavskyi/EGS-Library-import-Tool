using EgsLibraryImporter.Presentation.Importing;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Views;

/// <summary>The operation panel of an import.</summary>
public sealed partial class ImportPanel : UserControl
{
    public ImportPanel()
    {
        Flow = AppShell.Main.ImportFlow;
        InitializeComponent();
    }

    public ImportFlowViewModel Flow { get; }
}
