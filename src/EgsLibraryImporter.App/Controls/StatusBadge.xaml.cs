using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Controls;

/// <summary>A game's status as a small coloured label: ready, replaces an old entry, already in the launcher, or a problem.</summary>
public sealed partial class StatusBadge : UserControl
{
    private GameStatus _status;
    private MancpnState _mancpnState;

    public StatusBadge()
    {
        InitializeComponent();
        Apply();
    }

    /// <summary>Set by a binding; containers of a list are reused, so every change is applied again.</summary>
    public GameStatus Status
    {
        get => _status;
        set
        {
            _status = value;
            Apply();
        }
    }

    /// <summary>Distinguishes a locked/unreadable game-name file from a foreign one when <see cref="Status"/> is <see cref="GameStatus.MancpnConflict"/>.</summary>
    public MancpnState MancpnState
    {
        get => _mancpnState;
        set
        {
            _mancpnState = value;
            Apply();
        }
    }

    private void Apply()
    {
        Label.Text = UiText.StatusLabel(_status, _mancpnState);
        AutomationProperties.SetName(this, UiText.StatusBadgeName(_status, _mancpnState));
        ToolTipService.SetToolTip(this, UiText.StatusExplanation(_status, _mancpnState));

        var ready = Ui.IsReadyStatus(_status);
        var replace = Ui.IsReplaceStatus(_status);
        var registered = Ui.IsRegisteredStatus(_status);
        var problem = Ui.IsProblemStatus(_status);
        ReadyBack.Visibility = ReadyIcon.Visibility = Ui.Show(ready);
        ReplaceBack.Visibility = ReplaceIcon.Visibility = Ui.Show(replace);
        RegisteredBack.Visibility = RegisteredIcon.Visibility = Ui.Show(registered);
        ProblemBack.Visibility = ProblemIcon.Visibility = Ui.Show(problem);
    }
}
