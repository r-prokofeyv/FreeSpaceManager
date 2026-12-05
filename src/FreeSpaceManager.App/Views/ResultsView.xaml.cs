using FreeSpaceManager.Core.Settings;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>
/// Result screen. Code-behind is only visual layout logic (pane widths and collapsing);
/// behavior lives in <see cref="ResultsViewModel"/>.
/// </summary>
public sealed partial class ResultsView : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(ResultsViewModel), typeof(ResultsView), new PropertyMetadata(defaultValue: null, OnViewModelChanged));

    private double _treeWidthBeforeCollapse = WindowSettings.DefaultTreePaneWidth;

    public ResultsView()
    {
        InitializeComponent();
    }

    /// <summary>New result after each scan (<see langword="null"/> outside the result screen).</summary>
    public ResultsViewModel? ViewModel
    {
        get => (ResultsViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public MainViewModel Main { get; set; } = null!;

    /// <summary>Tree width in DIP (FR-SET-01); 0 means the pane is collapsed, the width before collapsing is kept.</summary>
    public double TreePaneWidth
    {
        get => TreeColumn.ActualWidth > 0 ? TreeColumn.ActualWidth : _treeWidthBeforeCollapse;
        set => TreeColumn.Width = new GridLength(Math.Max(120, value));
    }

    /// <summary>Details pane width in DIP (FR-SET-01).</summary>
    public double DetailsPaneWidth
    {
        get => DetailsColumn.ActualWidth > 0 ? DetailsColumn.ActualWidth : DetailsColumn.Width.Value;
        set => DetailsColumn.Width = new GridLength(Math.Max(DetailsColumn.MinWidth, value));
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // Update on null too: otherwise the lists hold rows of the old tree during the next scan,
        // and the post-scan memory collection does not free it (Private Bytes 345 → 633 MB on the second scan of C:\).
        // Synchronous layout while the screen is still visible (Results is reset before the screen changes): a collapsed ListView
        // skips layout and does not release its containers and source until it is shown again.
        if (d is ResultsView view)
        {
            view.Bindings.Update();
            if (e.NewValue is null)
            {
                view.UpdateLayout();
            }
        }
    }

    /// <summary>Collapsible tree pane (UX-02).</summary>
    private void OnToggleTreePane(object sender, RoutedEventArgs e)
    {
        if (TreeColumn.Width.Value > 0)
        {
            _treeWidthBeforeCollapse = TreeColumn.ActualWidth;
            TreeColumn.Width = new GridLength(0);
            TreeList.Visibility = Visibility.Collapsed;
            TreeSplitter.Visibility = Visibility.Collapsed;
        }
        else
        {
            TreeColumn.Width = new GridLength(_treeWidthBeforeCollapse);
            TreeList.Visibility = Visibility.Visible;
            TreeSplitter.Visibility = Visibility.Visible;
        }
    }
}
