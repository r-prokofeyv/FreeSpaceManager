using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// A key bound to a command apart from its button (UX-02, UX-09): a button moved into "⋯" is collapsed and would lose its
/// own accelerator, so the title bar declares the keys on containers that stay shown and enabled with their commands.
/// </summary>
public static class AcceleratorBehaviors
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(AcceleratorBehaviors), new PropertyMetadata(defaultValue: null, OnCommandChanged));

    public static ICommand? GetCommand(DependencyObject o) => (ICommand?)o?.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject o, ICommand? value) => o?.SetValue(CommandProperty, value);

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is KeyboardAccelerator accelerator)
        {
            accelerator.Invoked -= OnInvoked;
            accelerator.Invoked += OnInvoked;
        }
    }

    private static void OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        // As a disabled button: a command that cannot run leaves the key to others.
        if (GetCommand(sender) is { } command && command.CanExecute(parameter: null))
        {
            command.Execute(parameter: null);
            args.Handled = true;
        }
    }
}
