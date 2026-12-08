using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Controls;

/// <summary>
/// Editorial status header for operation panels: reflects <see cref="Severity"/> via a 3px bar, WCAG AA colored kicker
/// and severity label, and announces state changes to screen readers via <see cref="AutomationProperties.LiveSettingProperty"/>.
/// </summary>
public sealed partial class OperationStatusHeader : UserControl
{
    public static readonly DependencyProperty KickerProperty = DependencyProperty.Register(
        nameof(Kicker), typeof(string), typeof(OperationStatusHeader), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(OperationStatusHeader), new PropertyMetadata(string.Empty, OnStatusChanged));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(OperationStatusHeader), new PropertyMetadata(string.Empty, OnStatusChanged));

    public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
        nameof(Severity), typeof(NotificationSeverity), typeof(OperationStatusHeader), new PropertyMetadata(NotificationSeverity.Info, OnStatusChanged));

    public OperationStatusHeader()
    {
        InitializeComponent();
        UpdateAutomation();
    }

    public string Kicker
    {
        get => (string)GetValue(KickerProperty);
        set => SetValue(KickerProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public NotificationSeverity Severity
    {
        get => (NotificationSeverity)GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    private static void OnStatusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is OperationStatusHeader header)
        {
            header.UpdateAutomation();
        }
    }

    private void UpdateAutomation()
    {
        var label = UiText.SeverityLabel(Severity);
        var parts = new List<string>(3) { label };
        if (!string.IsNullOrWhiteSpace(Title))
        {
            parts.Add(Title);
        }

        if (!string.IsNullOrWhiteSpace(Message))
        {
            parts.Add(Message);
        }

        AutomationProperties.SetName(StatusBanner, string.Join(". ", parts));
        if (!string.IsNullOrWhiteSpace(Title))
        {
            FrameworkElementAutomationPeer.FromElement(StatusBanner)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
