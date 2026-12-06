using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Pointer over a list row → command with the row item; off the rows → command with <see langword="null"/> (FR-VIZ-03:
/// hovering a list row highlights its chart segment). The command runs only when the hovered row changes; a new chart
/// layout finds the kept row again itself (<c>ChartViewModel.HoverNode</c>).
/// A TableView's cells handle the pointer themselves, so handled events are listened to as well.
/// </summary>
public static class HoverBehaviors
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(HoverBehaviors), new PropertyMetadata(defaultValue: null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(HoverBehaviors), new PropertyMetadata(defaultValue: false));

    /// <summary>The row item last sent to the command.</summary>
    private static readonly DependencyProperty CurrentProperty = DependencyProperty.RegisterAttached(
        "Current", typeof(object), typeof(HoverBehaviors), new PropertyMetadata(defaultValue: null));

    public static ICommand? GetCommand(DependencyObject o) => (ICommand?)o?.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject o, ICommand? value) => o?.SetValue(CommandProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListViewBase list || (bool)list.GetValue(HookedProperty))
        {
            return;
        }

        list.SetValue(HookedProperty, value: true);
        list.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnPointerMoved), handledEventsToo: true);
        list.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler(OnPointerExited), handledEventsToo: true);
        list.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(OnPointerExited), handledEventsToo: true);
        // Scrolling moves other rows under a still pointer without a PointerMoved: drop the old row's highlight; the next
        // move reports the row that is under the pointer now.
        list.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler(OnPointerExited), handledEventsToo: true);
    }

    /// <summary>A row's elements carry the row item as DataContext; a header or empty space has no row container.</summary>
    private static void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var list = (ListViewBase)sender;
        object? context = (e.OriginalSource as FrameworkElement)?.DataContext;
        if (context is not null && ReferenceEquals(list.GetValue(CurrentProperty), context))
        {
            return; // still the same row: skip ContainerFromItem, a linear search over the items, on every move
        }

        Send(list, context is not null && list.ContainerFromItem(context) is not null ? context : null);
    }

    private static void OnPointerExited(object sender, PointerRoutedEventArgs e) => Send((ListViewBase)sender, item: null);

    private static void Send(ListViewBase list, object? item)
    {
        if (ReferenceEquals(list.GetValue(CurrentProperty), item))
        {
            return;
        }

        list.SetValue(CurrentProperty, item);
        var command = GetCommand(list);
        if (command?.CanExecute(item) == true)
        {
            command.Execute(item);
        }
    }
}
