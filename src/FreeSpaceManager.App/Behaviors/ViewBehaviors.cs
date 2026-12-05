using System.Windows.Input;

using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Storage;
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
        "ActivateCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(null, OnHookChanged));

    /// <summary>→ key → command (expand the folder in the tree).</summary>
    public static readonly DependencyProperty RightCommandProperty = DependencyProperty.RegisterAttached(
        "RightCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(null, OnHookChanged));

    /// <summary>← key → command (collapse the folder / go to the parent).</summary>
    public static readonly DependencyProperty LeftCommandProperty = DependencyProperty.RegisterAttached(
        "LeftCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(null, OnHookChanged));

    /// <summary>Scroll to the selected item when the selection changes (focus → tree synchronization).</summary>
    public static readonly DependencyProperty AutoScrollToSelectionProperty = DependencyProperty.RegisterAttached(
        "AutoScrollToSelection", typeof(bool), typeof(ListBehaviors), new PropertyMetadata(false, OnAutoScrollChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(ListBehaviors), new PropertyMetadata(false));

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

        element.SetValue(HookedProperty, true);
        element.DoubleTapped += (s, args) =>
        {
            if (Execute(GetActivateCommand((DependencyObject)s)))
            {
                args.Handled = true;
            }
        };
        element.KeyDown += OnKeyDown;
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
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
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

/// <summary><c>BreadcrumbBar.ItemClicked</c> → command with the item index.</summary>
public static class BreadcrumbBehaviors
{
    public static readonly DependencyProperty ItemClickCommandProperty = DependencyProperty.RegisterAttached(
        "ItemClickCommand", typeof(ICommand), typeof(BreadcrumbBehaviors), new PropertyMetadata(null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(BreadcrumbBehaviors), new PropertyMetadata(false));

    public static ICommand? GetItemClickCommand(DependencyObject o) => (ICommand?)o?.GetValue(ItemClickCommandProperty);

    public static void SetItemClickCommand(DependencyObject o, ICommand? value) => o?.SetValue(ItemClickCommandProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // Subscribe once: the command value may become null between scans (FallbackValue) and come back.
        if (d is BreadcrumbBar bar && !(bool)bar.GetValue(HookedProperty))
        {
            bar.SetValue(HookedProperty, true);
            bar.ItemClicked += (s, args) =>
            {
                var command = GetItemClickCommand(s);
                if (command?.CanExecute(args.Index) == true)
                {
                    command.Execute(args.Index);
                }
            };
        }
    }
}

/// <summary><c>ListViewBase.ItemClick</c> → command with the clicked item ("Types": click → files of the category, FR-LIST-03).</summary>
public static class ItemClickBehaviors
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(ItemClickBehaviors), new PropertyMetadata(null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(ItemClickBehaviors), new PropertyMetadata(false));

    public static ICommand? GetCommand(DependencyObject o) => (ICommand?)o?.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject o, ICommand? value) => o?.SetValue(CommandProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ListViewBase list && !(bool)list.GetValue(HookedProperty))
        {
            list.SetValue(HookedProperty, true);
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

/// <summary>
/// Dragging a folder onto the window (FR-SCAN-02): folder → scan, any other object → notification.
/// As admin, drag&amp;drop from File Explorer does not work (UIPI, ARC-17).
/// </summary>
public static class FolderDropBehavior
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.RegisterAttached(
        "Target", typeof(MainViewModel), typeof(FolderDropBehavior), new PropertyMetadata(null, OnChanged));

    public static MainViewModel? GetTarget(DependencyObject o) => (MainViewModel?)o?.GetValue(TargetProperty);

    public static void SetTarget(DependencyObject o, MainViewModel? value) => o?.SetValue(TargetProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element || e.OldValue is not null)
        {
            return;
        }

        element.AllowDrop = true;
        element.DragOver += (s, args) =>
        {
            var vm = GetTarget((DependencyObject)s);
            bool accept = vm is not null && !vm.IsScanning && args.DataView.Contains(StandardDataFormats.StorageItems);
            args.AcceptedOperation = accept ? DataPackageOperation.Link : DataPackageOperation.None;
            if (accept)
            {
                args.DragUIOverride.Caption = Services.Strings.Get("Drop_Caption");
            }
        };
        element.Drop += OnDrop;
    }

    private static async void OnDrop(object sender, DragEventArgs args)
    {
        var vm = GetTarget((DependencyObject)sender);
        if (vm is null || !args.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var deferral = args.GetDeferral();
        IReadOnlyList<IStorageItem> items;
        try
        {
            items = await args.DataView.GetStorageItemsAsync();
        }
        finally
        {
            deferral.Complete();
        }

        string? folder = items.Count > 0 && items[0] is IStorageFolder f && !string.IsNullOrEmpty(f.Path) ? f.Path : null;
        await vm.ScanDroppedAsync(folder);
    }
}

/// <summary>
/// Selection and activity of the result lists (I3.1, I4.1): selected "Contents" / "Large files" rows → model; receiving input focus →
/// active pane (the selection for actions depends on it); before the context menu, the row under the pointer is selected.
/// </summary>
public static class SelectionBehaviors
{
    /// <summary>A result list: selected ranges are passed to <see cref="IRowSelection.SetSelectedRanges"/>.</summary>
    public static readonly DependencyProperty RowsTargetProperty = DependencyProperty.RegisterAttached(
        "RowsTarget", typeof(IRowSelection), typeof(SelectionBehaviors), new PropertyMetadata(null, OnRowsTargetChanged));

    /// <summary>Result screen that is notified when the list receives focus.</summary>
    public static readonly DependencyProperty ResultsProperty = DependencyProperty.RegisterAttached(
        "Results", typeof(ResultsViewModel), typeof(SelectionBehaviors), new PropertyMetadata(null, OnResultsChanged));

    /// <summary>Which pane this is.</summary>
    public static readonly DependencyProperty PaneProperty = DependencyProperty.RegisterAttached(
        "Pane", typeof(ActivePane), typeof(SelectionBehaviors), new PropertyMetadata(ActivePane.Tree));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(SelectionBehaviors), new PropertyMetadata(false));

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
            list.SetValue(HookedProperty, true);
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
        list.AddHandler(UIElement.ContextRequestedEvent, new TypedEventHandler<UIElement, ContextRequestedEventArgs>(OnContextRequested), true);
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

/// <summary>
/// Details <c>SelectorBar</c> (UX-02): item index = <see cref="DetailsTab"/> ↔ <see cref="ResultsViewModel.SelectedTab"/>, both ways
/// (a click in "Types" opens "Large files", FR-LIST-03).
/// </summary>
public static class DetailsTabBehavior
{
    public static readonly DependencyProperty ResultsProperty = DependencyProperty.RegisterAttached(
        "Results", typeof(ResultsViewModel), typeof(DetailsTabBehavior), new PropertyMetadata(null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(DetailsTabBehavior), new PropertyMetadata(false));

    /// <summary>VM → bar handler of this bar (one instance, so it can be unsubscribed from the previous result screen).</summary>
    private static readonly DependencyProperty HandlerProperty = DependencyProperty.RegisterAttached(
        "Handler", typeof(object), typeof(DetailsTabBehavior), new PropertyMetadata(null));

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

        bar.SetValue(HookedProperty, true);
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

/// <summary>
/// Tables sorted by their view model (UX-07: "Large files", "Extensions"): header clicks sort in <see cref="ITableSort"/> (the
/// table's own sorting and filtering are off, so selected ranges are indices of the model's list); the column whose <c>Tag</c>
/// names the sort column shows the direction.
/// </summary>
public static class TableSortBehavior
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.RegisterAttached(
        "Target", typeof(ITableSort), typeof(TableSortBehavior), new PropertyMetadata(null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(TableSortBehavior), new PropertyMetadata(false));

    public static ITableSort? GetTarget(DependencyObject o) => (ITableSort?)o?.GetValue(TargetProperty);

    public static void SetTarget(DependencyObject o, ITableSort? value) => o?.SetValue(TargetProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not WinUI.TableView.TableView table)
        {
            return;
        }

        if (!(bool)table.GetValue(HookedProperty))
        {
            table.SetValue(HookedProperty, true);
            table.Sorting += (s, args) =>
            {
                args.Handled = true;
                if (s is DependencyObject o && GetTarget(o) is { } vm && args.Column.Tag is string tag)
                {
                    vm.SortBy(tag);
                }
            };
        }

        if (e.OldValue is ITableSort old)
        {
            old.PropertyChanged -= Handler(table);
        }

        if (e.NewValue is ITableSort vm)
        {
            vm.PropertyChanged += Handler(table);
            ShowDirection(table, vm);
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<WinUI.TableView.TableView, System.ComponentModel.PropertyChangedEventHandler> Handlers = [];

    private static System.ComponentModel.PropertyChangedEventHandler Handler(WinUI.TableView.TableView table) =>
        Handlers.GetValue(table, t => (sender, args) =>
        {
            if (args.PropertyName is "SortColumn" or "SortDescending" && sender is ITableSort vm)
            {
                ShowDirection(t, vm);
            }
            else if (args.PropertyName == "Items" && t.SelectionMode != ListViewSelectionMode.None)
            {
                // The view model resets the selection when the rows change (filter, sort, rebuild); the table would restore
                // rows that are still present, and the card and Del would then act on something other than what is
                // highlighted (UX-08). ListView ("Contents") clears it by itself.
                t.DeselectAll();
            }
        });

    private static void ShowDirection(WinUI.TableView.TableView table, ITableSort vm)
    {
        foreach (var column in table.Columns)
        {
            if (column.Tag as string != vm.SortKey)
            {
                column.SortDirection = null;
            }
            else
            {
                column.SortDirection = vm.SortDescending
                    ? WinUI.TableView.SortDirection.Descending
                    : WinUI.TableView.SortDirection.Ascending;
            }
        }
    }
}
