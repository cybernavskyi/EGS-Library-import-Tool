using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Controls;

/// <summary>A label over a value (a path is shown smaller, wrapped); hidden while the value is empty.</summary>
public sealed partial class LabeledText : UserControl
{
    private string? _text;
    private bool _isPath;

    public LabeledText()
    {
        InitializeComponent();
    }

    public string? Label
    {
        get => LabelBlock.Text;
        set => LabelBlock.Text = value ?? string.Empty;
    }

    /// <summary>Set by a binding; it is applied on every change, also when the value becomes null.</summary>
    public string? Text
    {
        get => _text;
        set
        {
            _text = value;
            ValueBlock.Text = value ?? string.Empty;
            Visibility = string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>The value is a path: shown in the smaller, wrapped style of paths.</summary>
    public bool IsPath
    {
        get => _isPath;
        set
        {
            _isPath = value;
            if (value && Application.Current.Resources.TryGetValue("WrappedPathTextStyle", out var style) && style is Style pathStyle)
            {
                ValueBlock.Style = pathStyle;
            }
        }
    }
}
