using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Details <c>SelectorBar</c> (UX-02): item index = <see cref="DetailsTab"/> ↔ <see cref="ResultsViewModel.SelectedTab"/>, both ways
/// (a click in "Types" opens "Large files", FR-LIST-03).
/// </summary>
public static class DetailsTabBehavior
{
    public static readonly DependencyProperty ResultsProperty = DependencyProperty.RegisterAttached(
        "Results", typeof(ResultsViewModel), typeof(DetailsTabBehavior), new PropertyMetadata(defaultValue: null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(DetailsTabBehavior), new PropertyMetadata(defaultValue: false));

    /// <summary>VM → bar handler of this bar (one instance, so it can be unsubscribed from the previous result screen).</summary>
    private static readonly DependencyProperty HandlerProperty = DependencyProperty.RegisterAttached(
        "Handler", typeof(object), typeof(DetailsTabBehavior), new PropertyMetadata(defaultValue: null));

    public static ResultsViewModel? GetResults(DependencyObject o) => (ResultsViewModel?)o?.GetValue(ResultsProperty);

    public static void SetResults(DependencyObject o, ResultsViewModel? value) => o?.SetValue(ResultsProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not SelectorBar bar)
        {
            return;
        }

        HookSelection(bar);
        var handler = GetTabHandler(bar);
        if (e.OldValue is ResultsViewModel old)
        {
            old.PropertyChanged -= handler;
        }

        // A new result screen starts on the tab the user left open.
        if (e.NewValue is ResultsViewModel results && bar.Items.Count > 1)
        {
            results.SelectedTab = (DetailsTab)Math.Max(0, bar.Items.IndexOf(bar.SelectedItem));
            results.PropertyChanged += handler;
        }
    }

    /// <summary>Bar → VM, subscribed once per bar.</summary>
    private static void HookSelection(SelectorBar bar)
    {
        if ((bool)bar.GetValue(HookedProperty))
        {
            return;
        }

        bar.SetValue(HookedProperty, value: true);
        bar.SelectionChanged += (s, _) =>
        {
            if (GetResults(s) is { } results && s.Items.IndexOf(s.SelectedItem) is >= 0 and var index)
            {
                results.SelectedTab = (DetailsTab)index;
            }
        };
    }

    /// <summary>The VM → bar handler of this bar, created on first use.</summary>
    private static System.ComponentModel.PropertyChangedEventHandler GetTabHandler(SelectorBar bar)
    {
        if (bar.GetValue(HandlerProperty) is System.ComponentModel.PropertyChangedEventHandler existing)
        {
            return existing;
        }

        System.ComponentModel.PropertyChangedEventHandler handler = (sender, args) =>
        {
            if (args.PropertyName == nameof(ResultsViewModel.SelectedTab) && sender is ResultsViewModel r
                && (int)r.SelectedTab < bar.Items.Count && bar.SelectedItem != bar.Items[(int)r.SelectedTab])
            {
                bar.SelectedItem = bar.Items[(int)r.SelectedTab];
            }
        };
        bar.SetValue(HandlerProperty, handler);
        return handler;
    }
}
