using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using Windows.System;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Attached behaviors: bind control events to ViewModel commands without page code-behind
/// (AGENTS.md: code-behind is only rendering and the chart's pointer events).
/// </summary>
public static class ListBehaviors
{
    /// <summary>Double click and Enter → command (FR-LIST-01: double click on a folder focuses it; UX-09: Enter).</summary>
    public static readonly DependencyProperty ActivateCommandProperty = DependencyProperty.RegisterAttached(
        "ActivateCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(defaultValue: null, OnHookChanged));

    /// <summary>→ key → command (expand the folder in the tree).</summary>
    public static readonly DependencyProperty RightCommandProperty = DependencyProperty.RegisterAttached(
        "RightCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(defaultValue: null, OnHookChanged));

    /// <summary>← key → command (collapse the folder / go to the parent).</summary>
    public static readonly DependencyProperty LeftCommandProperty = DependencyProperty.RegisterAttached(
        "LeftCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(defaultValue: null, OnHookChanged));

    /// <summary>Scroll to the selected item when the selection changes (focus → tree synchronization).</summary>
    public static readonly DependencyProperty AutoScrollToSelectionProperty = DependencyProperty.RegisterAttached(
        "AutoScrollToSelection", typeof(bool), typeof(ListBehaviors), new PropertyMetadata(defaultValue: false, OnAutoScrollChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(ListBehaviors), new PropertyMetadata(defaultValue: false));

    public static ICommand? GetActivateCommand(DependencyObject o) => (ICommand?)o?.GetValue(ActivateCommandProperty);

    public static void SetActivateCommand(DependencyObject o, ICommand? value) => o?.SetValue(ActivateCommandProperty, value);

    public static ICommand? GetRightCommand(DependencyObject o) => (ICommand?)o?.GetValue(RightCommandProperty);

    public static void SetRightCommand(DependencyObject o, ICommand? value) => o?.SetValue(RightCommandProperty, value);

    public static ICommand? GetLeftCommand(DependencyObject o) => (ICommand?)o?.GetValue(LeftCommandProperty);

    public static void SetLeftCommand(DependencyObject o, ICommand? value) => o?.SetValue(LeftCommandProperty, value);

    public static bool GetAutoScrollToSelection(DependencyObject o) => o is not null && (bool)o.GetValue(AutoScrollToSelectionProperty);

    public static void SetAutoScrollToSelection(DependencyObject o, bool value) => o?.SetValue(AutoScrollToSelectionProperty, value);

    private static void OnHookChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element || (bool)element.GetValue(HookedProperty))
        {
            return;
        }

        element.SetValue(HookedProperty, value: true);

        // A TableView ("Large files") marks double click and Enter as handled by its cells: the behavior must see them anyway.
        bool handledToo = element is WinUI.TableView.TableView;
        element.AddHandler(UIElement.DoubleTappedEvent, new DoubleTappedEventHandler(OnDoubleTapped), handledToo);
        element.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnKeyDown), handledToo);
    }

    private static void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (Execute(GetActivateCommand((DependencyObject)sender)))
        {
            e.Handled = true;
        }
    }

    private static void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var d = (DependencyObject)sender;
        var command = e.Key switch
        {
            VirtualKey.Enter => GetActivateCommand(d),
            VirtualKey.Right => GetRightCommand(d),
            VirtualKey.Left => GetLeftCommand(d),
            _ => null,
        };
        if (Execute(command))
        {
            e.Handled = true;
        }
    }

    private static bool Execute(ICommand? command)
    {
        if (command?.CanExecute(parameter: null) == true)
        {
            command.Execute(parameter: null);
            return true;
        }

        return false;
    }

    private static void OnAutoScrollChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ListViewBase list && e.NewValue is true)
        {
            list.SelectionChanged += (_, _) =>
            {
                if (list.SelectedItem is { } item)
                {
                    list.ScrollIntoView(item);
                }
            };
        }
    }
}
