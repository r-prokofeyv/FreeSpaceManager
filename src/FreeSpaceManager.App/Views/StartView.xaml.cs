using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FreeSpaceManager.App.Views;

/// <summary>Start screen. Code-behind is only layout (room for "Browse…" inside the folder field); behavior lives in <see cref="StartViewModel"/>.</summary>
public sealed partial class StartView : UserControl
{
    private double _browseWidth;

    public StartView()
    {
        InitializeComponent();
    }

    /// <summary>Set once from the main window before loading.</summary>
    public StartViewModel ViewModel { get; set; } = null!;

    public MainViewModel Main { get; set; } = null!;

    private static FrameworkElement? FindByName(DependencyObject parent, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement element && element.Name == name)
            {
                return element;
            }

            if (FindByName(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void OnBrowseButtonSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _browseWidth = e.NewSize.Width + ((FrameworkElement)sender).Margin.Right;
        ReserveBrowseSpace();
    }

    private void OnPathBoxLoaded(object sender, RoutedEventArgs e) => ReserveBrowseSpace();

    /// <summary>The typed text and the template's clear button stay left of "Browse…".</summary>
    private void ReserveBrowseSpace()
    {
        var padding = PathBox.Padding;
        PathBox.Padding = new Thickness(padding.Left, padding.Top, _browseWidth, padding.Bottom);
        if (FindByName(PathBox, "DeleteButton") is { } clear)
        {
            clear.Margin = new Thickness(-_browseWidth, 0, _browseWidth, 0);
        }
    }
}
