using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;

using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// Dragging a folder onto the window (FR-SCAN-02): folder → scan, any other object → notification.
/// As admin, drag&amp;drop from File Explorer does not work (UIPI, ARC-17).
/// </summary>
public static class FolderDropBehavior
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.RegisterAttached(
        "Target", typeof(MainViewModel), typeof(FolderDropBehavior), new PropertyMetadata(defaultValue: null, OnChanged));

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

#pragma warning disable VSTHRD100 // An event handler must return void; exceptions reach UnhandledException (ARC-15).
    private static async void OnDrop(object sender, DragEventArgs args)
#pragma warning restore VSTHRD100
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
