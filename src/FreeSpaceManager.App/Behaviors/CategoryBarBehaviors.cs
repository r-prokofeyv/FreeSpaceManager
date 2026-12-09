using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Windows.UI.ViewManagement;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// The stacked bar above "Types → Categories" (UX-07): one segment per category, as wide as its share. High Contrast — the text
/// color, the gaps separate the segments. The list below says the same in words, so UI Automation skips the bar.
/// </summary>
public static class CategoryBarBehaviors
{
    private const double Radius = 5;
    private static readonly AccessibilitySettings Accessibility = new();

    public static readonly DependencyProperty ItemsProperty = DependencyProperty.RegisterAttached(
        "Items", typeof(object), typeof(CategoryBarBehaviors), new PropertyMetadata(defaultValue: null, OnItemsChanged));

    public static object? GetItems(DependencyObject o) => o?.GetValue(ItemsProperty);

    public static void SetItems(DependencyObject o, object? value) => o?.SetValue(ItemsProperty, value);

    private static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Grid bar)
        {
            return;
        }

        bar.Children.Clear();
        bar.ColumnDefinitions.Clear();
        if (e.NewValue is not IReadOnlyList<CategoryRowViewModel> categories)
        {
            return;
        }

        for (int i = 0; i < categories.Count; i++)
        {
            var category = categories[i];
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(category.Fraction, GridUnitType.Star), MinWidth = 1 });
            double left = i == 0 ? Radius : 0;
            double right = i == categories.Count - 1 ? Radius : 0;
            var segment = new Border
            {
                Background = Accessibility.HighContrast
                    ? (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
                    : Visuals.Brush(category.Color),
                CornerRadius = new CornerRadius(left, right, right, left),
            };
            Grid.SetColumn(segment, i);
            AutomationProperties.SetAccessibilityView(segment, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            ToolTipService.SetToolTip(segment, category.Name + " · " + category.PercentText);
            bar.Children.Add(segment);
        }
    }
}
