using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Controls;

/// <summary>A small "Technical details" button whose flyout shows the details; hidden when there are none.</summary>
public sealed partial class DetailsButton : UserControl
{
    private string? _text;

    public DetailsButton()
    {
        InitializeComponent();
    }

    /// <summary>Set by a binding; it is applied on every change, also when the value becomes null.</summary>
    public string? Text
    {
        get => _text;
        set
        {
            _text = value;
            Body.Text = value ?? string.Empty;
            Visibility = string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
