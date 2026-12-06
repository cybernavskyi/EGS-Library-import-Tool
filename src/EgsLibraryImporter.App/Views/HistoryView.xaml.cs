using EgsLibraryImporter.Presentation;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Views;

/// <summary>The "Import history" section: earlier imports, their undo and the cleanup of their old folders.</summary>
public sealed partial class HistoryView : UserControl
{
    public HistoryView()
    {
        ViewModel = AppShell.Main;
        InitializeComponent();
    }

    public MainViewModel ViewModel { get; }
}
