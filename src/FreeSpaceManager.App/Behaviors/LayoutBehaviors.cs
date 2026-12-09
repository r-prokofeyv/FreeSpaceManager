using Microsoft.UI.Xaml;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>Layout rules that XAML cannot express.</summary>
public static class LayoutBehaviors
{
    private const double Gap = 8; // the gap between cards (UX-01)

    /// <summary>
    /// A gap below the element only while it takes room: closed InfoBars have no height, and the cards stay right under the
    /// title bar (UX-02).
    /// </summary>
    public static readonly DependencyProperty GapBelowWhenShownProperty = DependencyProperty.RegisterAttached(
        "GapBelowWhenShown", typeof(bool), typeof(LayoutBehaviors), new PropertyMetadata(defaultValue: false, OnGapBelowWhenShownChanged));

    public static bool GetGapBelowWhenShown(DependencyObject o) => o is not null && (bool)o.GetValue(GapBelowWhenShownProperty);

    public static void SetGapBelowWhenShown(DependencyObject o, bool value) => o?.SetValue(GapBelowWhenShownProperty, value);

    private static void OnGapBelowWhenShownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element)
        {
            element.SizeChanged -= OnSizeChanged;
            if (e.NewValue is true)
            {
                element.SizeChanged += OnSizeChanged;
            }
        }
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        var margin = element.Margin;
        margin.Bottom = e.NewSize.Height > 0 ? Gap : 0;
        element.Margin = margin;
    }
}
