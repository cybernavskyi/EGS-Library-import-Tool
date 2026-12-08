using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App.Controls;

/// <summary>
/// Displays a nullable status line colored by <see cref="NotificationSeverity"/> (Success, Warning, Error, Info)
/// using WCAG AA theme tokens and collapses automatically when <see cref="Text"/> is empty.
/// </summary>
public sealed partial class SeverityText : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(SeverityText), new PropertyMetadata(null, OnStateChanged));

    public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
        nameof(Severity), typeof(NotificationSeverity), typeof(SeverityText), new PropertyMetadata(NotificationSeverity.Info, OnStateChanged));

    public SeverityText()
    {
        InitializeComponent();
        UpdateState();
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public NotificationSeverity Severity
    {
        get => (NotificationSeverity)GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SeverityText control)
        {
            control.UpdateState();
        }
    }

    private void UpdateState()
    {
        var hasText = !string.IsNullOrWhiteSpace(Text);
        Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        if (hasText)
        {
            AutomationProperties.SetName(RootGrid, $"{UiText.SeverityLabel(Severity)}. {Text}");
            FrameworkElementAutomationPeer.FromElement(RootGrid)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
