using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Behaviors;

/// <summary><c>BreadcrumbBar.ItemClicked</c> → command with the item index.</summary>
public static class BreadcrumbBehaviors
{
    public static readonly DependencyProperty ItemClickCommandProperty = DependencyProperty.RegisterAttached(
        "ItemClickCommand", typeof(ICommand), typeof(BreadcrumbBehaviors), new PropertyMetadata(defaultValue: null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(BreadcrumbBehaviors), new PropertyMetadata(defaultValue: false));

    public static ICommand? GetItemClickCommand(DependencyObject o) => (ICommand?)o?.GetValue(ItemClickCommandProperty);

    public static void SetItemClickCommand(DependencyObject o, ICommand? value) => o?.SetValue(ItemClickCommandProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // Subscribe once: the command value may become null between scans (FallbackValue) and come back.
        if (d is BreadcrumbBar bar && !(bool)bar.GetValue(HookedProperty))
        {
            bar.SetValue(HookedProperty, value: true);
            bar.ItemClicked += (s, args) =>
            {
                var command = GetItemClickCommand(s);
                if (command?.CanExecute(args.Index) == true)
                {
                    command.Execute(args.Index);
                }
            };
        }
    }
}
