using FreeSpaceManager.App.Controls;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;

using Windows.System;
using Windows.UI.Core;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Keys of the sunburst (UX-09, FR-VIZ-07) bound to its <see cref="ChartViewModel"/> without code-behind (fsm-code: the
/// control's code-behind is rendering, pointer events and UI Automation): arrows move the selection, Enter enters a folder or
/// opens a file. Keyboard focus makes the chart the active pane through <see cref="SelectionBehaviors"/>, as for the lists.
/// </summary>
public static class ChartBehaviors
{
    public static readonly DependencyProperty IsKeyboardEnabledProperty = DependencyProperty.RegisterAttached(
        "IsKeyboardEnabled", typeof(bool), typeof(ChartBehaviors), new PropertyMetadata(defaultValue: false, OnKeyboardChanged));

    public static bool GetIsKeyboardEnabled(DependencyObject o) => o is not null && (bool)o.GetValue(IsKeyboardEnabledProperty);

    public static void SetIsKeyboardEnabled(DependencyObject o, bool value) => o?.SetValue(IsKeyboardEnabledProperty, value);

    private static void OnKeyboardChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not SunburstChart chart || e.NewValue is not true || e.OldValue is true)
        {
            return;
        }

        chart.KeyDown += OnKeyDown;
    }

    private static void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not SunburstChart { ViewModel: { } model } || IsDown(VirtualKey.Menu) || IsDown(VirtualKey.Control))
        {
            return; // Alt+↑ (up) and other shortcuts are the page's accelerators (UX-09)
        }

        switch (e.Key)
        {
            case VirtualKey.Left:
                model.Move(ChartMove.Previous);
                break;
            case VirtualKey.Right:
                model.Move(ChartMove.Next);
                break;
            case VirtualKey.Up:
                model.Move(ChartMove.Parent);
                break;
            case VirtualKey.Down:
                model.Move(ChartMove.Child);
                break;
            case VirtualKey.Enter:
                model.ActivateCommand.Execute(parameter: null);
                break;
            default:
                return;
        }

        e.Handled = true; // an arrow that does not move (a file has no children) must not move keyboard focus out of the chart
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
}
