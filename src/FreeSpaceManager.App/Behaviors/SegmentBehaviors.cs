using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// A segment of a segmented switch (UX-01) → command, when it becomes checked: a click, a key and Narrator's "select" all
/// check it, while only a click would run a <c>Button.Command</c>. The commands change nothing when their segment is current.
/// </summary>
public static class SegmentBehaviors
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(SegmentBehaviors), new PropertyMetadata(defaultValue: null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(SegmentBehaviors), new PropertyMetadata(defaultValue: false));

    public static ICommand? GetCommand(DependencyObject o) => (ICommand?)o?.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject o, ICommand? value) => o?.SetValue(CommandProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RadioButton segment || (bool)segment.GetValue(HookedProperty))
        {
            return;
        }

        segment.SetValue(HookedProperty, value: true);
        segment.Checked += OnChecked;
    }

    private static void OnChecked(object sender, RoutedEventArgs e)
    {
        var segment = (RadioButton)sender;
        var command = GetCommand(segment);
        if (command?.CanExecute(segment.CommandParameter) == true)
        {
            command.Execute(segment.CommandParameter);
        }
    }
}
