using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using Windows.Foundation;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Selection and activity of the result lists (I3.1, I4.1): selected "Contents" / "Large files" rows → model; receiving input focus →
/// active pane (the selection for actions depends on it); before the context menu, the row under the pointer is selected.
/// </summary>
public static class SelectionBehaviors
{
    /// <summary>A result list: selected ranges are passed to <see cref="IRowSelection.SetSelectedRanges"/>.</summary>
    public static readonly DependencyProperty RowsTargetProperty = DependencyProperty.RegisterAttached(
        "RowsTarget", typeof(IRowSelection), typeof(SelectionBehaviors), new PropertyMetadata(defaultValue: null, OnRowsTargetChanged));

    /// <summary>Result screen that is notified when the list receives focus.</summary>
    public static readonly DependencyProperty ResultsProperty = DependencyProperty.RegisterAttached(
        "Results", typeof(ResultsViewModel), typeof(SelectionBehaviors), new PropertyMetadata(defaultValue: null, OnResultsChanged));

    /// <summary>Which pane this is.</summary>
    public static readonly DependencyProperty PaneProperty = DependencyProperty.RegisterAttached(
        "Pane", typeof(ActivePane), typeof(SelectionBehaviors), new PropertyMetadata(ActivePane.Tree));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(SelectionBehaviors), new PropertyMetadata(defaultValue: false));

    public static IRowSelection? GetRowsTarget(DependencyObject o) => (IRowSelection?)o?.GetValue(RowsTargetProperty);

    public static void SetRowsTarget(DependencyObject o, IRowSelection? value) => o?.SetValue(RowsTargetProperty, value);

    public static ResultsViewModel? GetResults(DependencyObject o) => (ResultsViewModel?)o?.GetValue(ResultsProperty);

    public static void SetResults(DependencyObject o, ResultsViewModel? value) => o?.SetValue(ResultsProperty, value);

    public static ActivePane GetPane(DependencyObject o) => o is null ? ActivePane.Tree : (ActivePane)o.GetValue(PaneProperty);

    public static void SetPane(DependencyObject o, ActivePane value) => o?.SetValue(PaneProperty, value);

    private static void OnRowsTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ListViewBase list && e.OldValue is null && e.NewValue is not null && !(bool)list.GetValue(HookedProperty))
        {
            list.SetValue(HookedProperty, value: true);
            list.SelectionChanged += (_, _) =>
                GetRowsTarget(list)?.SetSelectedRanges(list.SelectedRanges.Select(r => (r.FirstIndex, r.LastIndex)));
        }
    }

    private static void OnResultsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListViewBase list || e.OldValue is not null)
        {
            return;
        }

        list.GotFocus += (_, _) => GetResults(list)?.ActivatePane(GetPane(list));
        // handledEventsToo: the list's ContextFlyout marks the event handled first, so "+=" would never be called.
        list.AddHandler(UIElement.ContextRequestedEvent, new TypedEventHandler<UIElement, ContextRequestedEventArgs>(OnContextRequested), handledEventsToo: true);
    }

    /// <summary>Right click, Menu, Shift+F10: the menu applies to the row under the pointer (as in File Explorer).</summary>
    private static void OnContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (sender is not ListViewBase list)
        {
            return;
        }

        var container = FindContainer(args.OriginalSource as DependencyObject, list);
        // SelectedRanges, not SelectedItems: thousands of selected rows must not stall the UI (NFR-PERF-04).
        int index = container is null ? -1 : list.IndexFromContainer(container);
        if (index >= 0 && !list.SelectedRanges.Any(r => index >= r.FirstIndex && index <= r.LastIndex))
        {
            list.SelectedItem = list.ItemFromContainer(container);
        }

        GetResults(list)?.ActivatePane(GetPane(list));
    }

    private static SelectorItem? FindContainer(DependencyObject? source, ListViewBase list)
    {
        for (var d = source; d is not null && !ReferenceEquals(d, list); d = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(d))
        {
            if (d is SelectorItem item)
            {
                return item;
            }
        }

        return null;
    }
}
