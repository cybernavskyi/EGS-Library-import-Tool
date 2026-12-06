using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Controls;

/// <summary>Technical details behind an expander; hidden when there are none.</summary>
public sealed partial class TechnicalDetails : UserControl
{
    private string? _text;
    private string _header = UiText.TechnicalDetailsHeader;

    public TechnicalDetails()
    {
        InitializeComponent();
        ApplyHeader();
    }

    /// <summary>
    /// The expander's caption, which is also its name for screen readers. Inside an operation panel it says what the
    /// details belong to (a game, a folder, a step or the whole operation); elsewhere the plain caption is enough.
    /// </summary>
    public string Header
    {
        get => _header;
        set
        {
            _header = string.IsNullOrWhiteSpace(value) ? UiText.TechnicalDetailsHeader : value;
            ApplyHeader();
        }
    }

    /// <summary>Set by a binding; containers of a list are reused, so every change is applied again.</summary>
    public string? Text
    {
        get => _text;
        set
        {
            _text = value;
            Body.Text = value ?? string.Empty;
            Visibility = string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;
            if (string.IsNullOrWhiteSpace(value))
            {
                Box.IsExpanded = false;
            }
        }
    }

    private void ApplyHeader()
    {
        // A text block that wraps: in a narrow operation panel the longer captions would otherwise be cut off.
        Box.Header = new TextBlock { Text = _header, TextWrapping = TextWrapping.WrapWholeWords };
        AutomationProperties.SetName(Box, _header);
    }
}
