using FreeSpaceManager.Core.Settings;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.Foundation;

namespace FreeSpaceManager.App.Views;

/// <summary>
/// Result screen. Code-behind is only visual layout logic (pane widths and collapsing, command labels);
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

    /// <summary>New result after each scan (<see langword="null"/> until the first one).</summary>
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
        // Synchronous layout: a ListView does not release its containers and source until it is laid out.
        if (d is ResultsView view)
        {
            view.Bindings.Update();
            if (e.NewValue is null)
            {
                view.UpdateLayout();
            }
        }
    }

    /// <summary>Command bar labels hide when they do not fit; icons, names and tooltips stay (UX-02).</summary>
    private void OnCommandBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) < 0.5)
        {
            return;
        }

        SetCommandLabels(Visibility.Visible);
        CommandPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var chrome = CommandCard.Padding.Left + CommandCard.Padding.Right + CommandCard.BorderThickness.Left + CommandCard.BorderThickness.Right;
        if (CommandPanel.DesiredSize.Width > e.NewSize.Width - chrome)
        {
            SetCommandLabels(Visibility.Collapsed);
        }
    }

    private void SetCommandLabels(Visibility visibility)
    {
        foreach (var label in (TextBlock[])[BrowseLabel, RescanLabel, OpenLabel, ShowInExplorerLabel, CopyPathLabel, PropertiesLabel, DeleteLabel])
        {
            label.Visibility = visibility;
        }
    }

    /// <summary>Collapsible Folders pane (UX-02); while hidden, the chart header has the button that brings it back.</summary>
    private void OnToggleTreePane(object sender, RoutedEventArgs e)
    {
        var hide = TreeColumn.Width.Value > 0;
        if (hide)
        {
            _treeWidthBeforeCollapse = TreeColumn.ActualWidth;
        }

        TreeColumn.Width = new GridLength(hide ? 0 : _treeWidthBeforeCollapse);
        FoldersCard.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        TreeSplitter.Visibility = FoldersCard.Visibility;
        TreeShowButton.Visibility = hide ? Visibility.Visible : Visibility.Collapsed;
    }
}
