using FreeSpaceManager.Core.Settings;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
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

    /// <summary>A choice in the size menu of "Files" closes it, as a menu item would.</summary>
    private void OnSizePresetClick(object sender, RoutedEventArgs e) => SizeFlyout.Hide();

    private void OnFooterSizeChanged(object sender, SizeChangedEventArgs e) => FitVolume();

    /// <summary>
    /// Narrow window (UX-02): when Used, Free and Total do not all fit next to the scheme switch, only Free and the bar stay;
    /// the other two go to the tooltip and, for Narrator, to the help text of Free. The switch never shrinks.
    /// </summary>
    private void FitVolume()
    {
        VolumeUsedColumn.Visibility = Visibility.Visible;
        VolumeTotalColumn.Visibility = Visibility.Visible;
        VolumePanel.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        double room = ChartFooter.ActualWidth - ChartFooter.Padding.Left - ChartFooter.Padding.Right
            - ChartFooter.ColumnSpacing - SchemeSwitch.ActualWidth;
        bool all = VolumePanel.DesiredSize.Width <= room;
        var visibility = all ? Visibility.Visible : Visibility.Collapsed;
        VolumeUsedColumn.Visibility = visibility;
        VolumeTotalColumn.Visibility = visibility;
        VolumePanel.InvalidateMeasure();

        string? hidden = all
            ? null
            : $"{VolumeUsedLabel.Text} {VolumeUsedValue.Text}{Environment.NewLine}{VolumeTotalLabel.Text} {VolumeTotalValue.Text}";
        ToolTipService.SetToolTip(VolumePanel, hidden);
        AutomationProperties.SetHelpText(VolumeFreeValue, hidden ?? string.Empty);
    }

    /// <summary>Hides or shows the Folders card (UX-02, the title bar button).</summary>
    /// <returns>Whether the card is shown now.</returns>
    public bool ToggleTreePane()
    {
        var hide = TreeColumn.Width.Value > 0;
        if (hide)
        {
            _treeWidthBeforeCollapse = TreeColumn.ActualWidth;
        }

        TreeColumn.Width = new GridLength(hide ? 0 : _treeWidthBeforeCollapse);
        FoldersCard.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        TreeSplitter.Visibility = FoldersCard.Visibility;
        return !hide;
    }
}
