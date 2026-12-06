using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Row click → command with the clicked item ("Types": click → files of the category, FR-LIST-03; "Extensions": click →
/// files of the extension, FR-LIST-04). A <c>ListViewBase.ItemClick</c>; a TableView never raises it (its cells handle the
/// pointer), so there a tap on a row is used.
/// </summary>
public static class ItemClickBehaviors
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(ItemClickBehaviors), new PropertyMetadata(defaultValue: null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(ItemClickBehaviors), new PropertyMetadata(defaultValue: false));

    public static ICommand? GetCommand(DependencyObject o) => (ICommand?)o?.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject o, ICommand? value) => o?.SetValue(CommandProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListViewBase list || (bool)list.GetValue(HookedProperty))
        {
            return;
        }

        list.SetValue(HookedProperty, value: true);
        if (list is WinUI.TableView.TableView)
        {
            list.AddHandler(UIElement.TappedEvent, new TappedEventHandler(OnTableTapped), handledEventsToo: true);
            return;
        }

        list.IsItemClickEnabled = true;
        list.ItemClick += (s, args) => Execute((DependencyObject)s, args.ClickedItem);
    }

    /// <summary>A tap on a data row: its cells carry the row item as DataContext; a header has no row container, so it is skipped.</summary>
    private static void OnTableTapped(object sender, TappedRoutedEventArgs e)
    {
        var list = (ListViewBase)sender;
        if (e.OriginalSource is FrameworkElement { DataContext: { } item } && list.ContainerFromItem(item) is not null)
        {
            Execute(list, item);
        }
    }

    private static void Execute(DependencyObject list, object item)
    {
        var command = GetCommand(list);
        if (command?.CanExecute(item) == true)
        {
            command.Execute(item);
        }
    }
}
