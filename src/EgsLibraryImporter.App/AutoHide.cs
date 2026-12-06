using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace EgsLibraryImporter.App;

/// <summary>
/// Hides controls that have nothing to show, so that they take no room:
/// <list type="bullet">
/// <item><c>AutoHide.WhenEmpty="True"</c>: a text block is hidden while its text is empty; an info bar is closed while
/// its message is empty. It reacts to the control's own text, which a binding sets even when the value becomes null
/// (a compiled function binding would not run then; see <see cref="Ui"/>).</item>
/// <item><c>AutoHide.WhenClosed="True"</c>: an info bar is hidden while it is closed (a closed info bar would still take
/// the spacing of its panel).</item>
/// </list>
/// </summary>
public sealed partial class AutoHide : DependencyObject
{
    public static readonly DependencyProperty WhenEmptyProperty = DependencyProperty.RegisterAttached(
        "WhenEmpty",
        typeof(bool),
        typeof(AutoHide),
        new PropertyMetadata(false, OnWhenEmptyChanged));

    public static readonly DependencyProperty WhenClosedProperty = DependencyProperty.RegisterAttached(
        "WhenClosed",
        typeof(bool),
        typeof(AutoHide),
        new PropertyMetadata(false, OnWhenClosedChanged));

    public static bool GetWhenEmpty(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(WhenEmptyProperty);
    }

    public static void SetWhenEmpty(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(WhenEmptyProperty, value);
    }

    public static bool GetWhenClosed(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(WhenClosedProperty);
    }

    public static void SetWhenClosed(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(WhenClosedProperty, value);
    }

    private static void OnWhenEmptyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
        {
            return;
        }

        switch (d)
        {
            case TextBlock text:
                text.RegisterPropertyChangedCallback(TextBlock.TextProperty, (s, _) => ApplyText((TextBlock)s));
                ApplyText(text);
                break;
            case InfoBar bar:
                bar.RegisterPropertyChangedCallback(InfoBar.MessageProperty, (s, _) => ApplyMessage((InfoBar)s));
                bar.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (s, _) => ApplyOpen((InfoBar)s));
                ApplyMessage(bar);
                break;
        }
    }

    private static void OnWhenClosedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && d is InfoBar bar)
        {
            bar.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (s, _) => ApplyOpen((InfoBar)s));
            ApplyOpen(bar);
        }
    }

    private static void ApplyText(TextBlock text) =>
        text.Visibility = string.IsNullOrWhiteSpace(text.Text) ? Visibility.Collapsed : Visibility.Visible;

    private static void ApplyMessage(InfoBar bar)
    {
        bar.IsOpen = !string.IsNullOrWhiteSpace(bar.Message);
        ApplyOpen(bar);
    }

    private static void ApplyOpen(InfoBar bar) => bar.Visibility = bar.IsOpen ? Visibility.Visible : Visibility.Collapsed;
}
