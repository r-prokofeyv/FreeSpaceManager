using System.Windows.Input;

using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.System;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Присоединённые поведения: связывают события контролов с командами ViewModel без code-behind страниц
/// (AGENTS.md: code-behind — только рендер и pointer-события диаграммы).
/// </summary>
public static class ListBehaviors
{
    /// <summary>Двойной клик и Enter → команда (FR-LIST-01: двойной клик по папке — фокус; 04 §6: Enter).</summary>
    public static readonly DependencyProperty ActivateCommandProperty = DependencyProperty.RegisterAttached(
        "ActivateCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(null, OnHookChanged));

    /// <summary>→ — команда (раскрыть папку в дереве).</summary>
    public static readonly DependencyProperty RightCommandProperty = DependencyProperty.RegisterAttached(
        "RightCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(null, OnHookChanged));

    /// <summary>← — команда (свернуть папку / к родителю).</summary>
    public static readonly DependencyProperty LeftCommandProperty = DependencyProperty.RegisterAttached(
        "LeftCommand", typeof(ICommand), typeof(ListBehaviors), new PropertyMetadata(null, OnHookChanged));

    /// <summary>Прокручивать к выбранному элементу при смене выбора (синхронизация фокус → дерево).</summary>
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

/// <summary><c>BreadcrumbBar.ItemClicked</c> → команда с индексом элемента.</summary>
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
        // Подписка один раз: значение команды может становиться null между сканами (FallbackValue) и возвращаться.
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

/// <summary>
/// Перетаскивание папки на окно (FR-SCAN-02): папка → скан, иной объект → уведомление.
/// Под админом drag&amp;drop из Проводника не работает (UIPI, 03 §7).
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
