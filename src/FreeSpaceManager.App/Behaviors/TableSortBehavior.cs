using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Tables sorted by their view model (UX-07: "Large files", "Extensions"): header clicks sort in <see cref="ITableSort"/> (the
/// table's own sorting and filtering are off, so selected ranges are indices of the model's list); the column whose <c>Tag</c>
/// names the sort column shows the direction.
/// </summary>
public static class TableSortBehavior
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.RegisterAttached(
        "Target", typeof(ITableSort), typeof(TableSortBehavior), new PropertyMetadata(defaultValue: null, OnChanged));

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(TableSortBehavior), new PropertyMetadata(defaultValue: false));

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
            table.SetValue(HookedProperty, value: true);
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
