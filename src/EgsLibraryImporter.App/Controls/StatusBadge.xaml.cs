using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EgsLibraryImporter.App.Controls;

/// <summary>
/// A game's status indicator: sharp 6x6 semantic dot + label. Compact (borderless) in list rows; 1px bordered
/// mono tag in the inspector header when <see cref="IsCompact"/> is false.
/// </summary>
public sealed partial class StatusBadge : UserControl
{
    private GameStatus _status;
    private MancpnState _mancpnState;
    private bool _isCompact = true;

    public StatusBadge()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Apply();
        Apply();
    }

    public GameStatus Status
    {
        get => _status;
        set
        {
            _status = value;
            Apply();
        }
    }

    public MancpnState MancpnState
    {
        get => _mancpnState;
        set
        {
            _mancpnState = value;
            Apply();
        }
    }

    public bool IsCompact
    {
        get => _isCompact;
        set
        {
            _isCompact = value;
            Apply();
        }
    }

    private void Apply()
    {
        var label = UiText.StatusLabel(_status, _mancpnState);
        Label.Text = _isCompact ? label : label.ToUpperInvariant();
        AutomationProperties.SetName(this, UiText.StatusBadgeName(_status, _mancpnState));
        ToolTipService.SetToolTip(this, UiText.StatusExplanation(_status, _mancpnState));

        var dotKey = Ui.IsReadyStatus(_status) ? "HcOkBrush"
            : Ui.IsReplaceStatus(_status) ? "HcWarnBrush"
            : Ui.IsRegisteredStatus(_status) ? "HcMutedBrush"
            : "HcRedBrush";

        var dotBrush = ResolveBrush(dotKey);
        Dot.Fill = dotBrush;

        if (_isCompact)
        {
            Frame.BorderThickness = new Thickness(0);
            Frame.BorderBrush = null;
            Frame.Padding = new Thickness(0);
            Label.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Label.FontSize = 12;
            Label.CharacterSpacing = 0;
            Label.Foreground = ResolveBrush(Ui.IsRegisteredStatus(_status) ? "HcMutedBrush" : "HcInkBrush");
        }
        else
        {
            Frame.BorderThickness = new Thickness(1);
            Frame.BorderBrush = dotBrush;
            Frame.Padding = new Thickness(8, 3, 8, 3);
            Label.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            Label.FontSize = 11;
            Label.CharacterSpacing = 30;
            Label.Foreground = ResolveBrush("HcInkBrush");
        }
    }

    private Brush? ResolveBrush(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value) ? value as Brush : null;
}
