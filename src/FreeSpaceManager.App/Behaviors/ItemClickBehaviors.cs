using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Row click or Enter → command with the clicked item ("Types": expand a category or open the files of an extension,
/// FR-LIST-03, FR-LIST-04). A <c>ListViewBase.ItemClick</c>.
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
        list.IsItemClickEnabled = true;
        list.ItemClick += (s, args) => Execute((DependencyObject)s, args.ClickedItem);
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
