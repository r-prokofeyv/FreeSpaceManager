using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Behaviors;

/// <summary><c>ListViewBase.ItemClick</c> → command with the clicked item ("Types": click → files of the category, FR-LIST-03).</summary>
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
        if (d is ListViewBase list && !(bool)list.GetValue(HookedProperty))
        {
            list.SetValue(HookedProperty, value: true);
            list.IsItemClickEnabled = true;
            list.ItemClick += (s, args) =>
            {
                var command = GetCommand((DependencyObject)s);
                if (command?.CanExecute(args.ClickedItem) == true)
                {
                    command.Execute(args.ClickedItem);
                }
            };
        }
    }
}
