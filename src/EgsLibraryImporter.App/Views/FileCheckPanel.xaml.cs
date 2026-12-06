using EgsLibraryImporter.Presentation.Verification;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Views;

/// <summary>The operation panel of the full check of a game's files.</summary>
public sealed partial class FileCheckPanel : UserControl
{
    public FileCheckPanel()
    {
        Flow = AppShell.Main.FileCheck;
        InitializeComponent();
    }

    public FileCheckViewModel Flow { get; }
}
