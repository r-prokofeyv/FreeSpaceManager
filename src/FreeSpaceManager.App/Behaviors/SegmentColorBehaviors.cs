using System.ComponentModel;

using FreeSpaceManager.App.Controls;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using Windows.UI.ViewManagement;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>
/// The share bar of a tree or "Contents" row (the element named <c>ShareBar</c> in its template) takes the color of the
/// item's segment in the current scheme; no segment of its own, or High Contrast — the neutral bar color (UX-07). Only
/// realized rows are painted: when they appear, and again on a new layout, scheme or theme — never on hover (NFR-PERF-04).
/// </summary>
public static class SegmentColorBehaviors
{
    private const string BarName = "ShareBar";
    private const string NeutralBrush = "ControlStrongStrokeColorDefaultBrush";

    public static readonly DependencyProperty ChartProperty = DependencyProperty.RegisterAttached(
        "Chart", typeof(ChartViewModel), typeof(SegmentColorBehaviors), new PropertyMetadata(defaultValue: null, OnChartChanged));

    private static readonly DependencyProperty PainterProperty = DependencyProperty.RegisterAttached(
        "Painter", typeof(object), typeof(SegmentColorBehaviors), new PropertyMetadata(defaultValue: null));

    public static ChartViewModel? GetChart(DependencyObject o) => (ChartViewModel?)o?.GetValue(ChartProperty);

    public static void SetChart(DependencyObject o, ChartViewModel? value) => o?.SetValue(ChartProperty, value);

    private static void OnChartChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListViewBase list)
        {
            return;
        }

        if (list.GetValue(PainterProperty) is not Painter painter)
        {
            painter = new Painter(list);
            list.SetValue(PainterProperty, painter);
        }

        painter.Attach((ChartViewModel?)e.NewValue);
    }

    private sealed class Painter
    {
        private readonly ListViewBase _list;
        private readonly UISettings _settings = new();
        private ChartViewModel? _chart;

        public Painter(ListViewBase list)
        {
            _list = list;
            list.ContainerContentChanging += OnContainerContentChanging;
            list.ActualThemeChanged += (_, _) => PaintAll();
            list.Loaded += (_, _) => _settings.ColorValuesChanged += OnColorValuesChanged; // High Contrast on or off
            list.Unloaded += (_, _) => _settings.ColorValuesChanged -= OnColorValuesChanged;
        }

        public void Attach(ChartViewModel? chart)
        {
            if (_chart is not null)
            {
                _chart.PropertyChanged -= OnChartPropertyChanged;
            }

            _chart = chart;
            if (chart is not null)
            {
                chart.PropertyChanged += OnChartPropertyChanged;
            }

            PaintAll();
        }

        private void OnColorValuesChanged(UISettings sender, object args) => _list.DispatcherQueue.TryEnqueue(PaintAll);

        private void OnChartPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ChartViewModel.Layout) || (e.PropertyName == nameof(ChartViewModel.Scheme) && CanPaintScheme()))
            {
                PaintAll();
            }
        }

        // A scheme that needs color keys the layout lacks is followed by a new layout: paint once, then (as the chart does).
        private bool CanPaintScheme() => _chart is { } chart && (chart.IsBranchScheme || chart.Layout.HasColorKeys);

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (!args.InRecycleQueue)
            {
                Paint(args.ItemContainer, args.Item);
            }
        }

        private void PaintAll()
        {
            if (_list.ItemsPanelRoot is not { } panel)
            {
                return;
            }

            foreach (var child in panel.Children)
            {
                if (child is SelectorItem container)
                {
                    Paint(container, _list.ItemFromContainer(container));
                }
            }
        }

        private void Paint(SelectorItem container, object? item)
        {
            var node = item switch
            {
                TreeRowViewModel folder => folder.Id,
                ContentRowViewModel content => content.Id,
                _ => NodeId.None,
            };
            if ((container.ContentTemplateRoot as FrameworkElement)?.FindName(BarName) is not Rectangle bar)
            {
                return;
            }

            bar.Fill = SegmentBrush(node) ?? (Brush)Application.Current.Resources[NeutralBrush];
        }

        private SolidColorBrush? SegmentBrush(NodeId node)
        {
            if (_chart is null || node.IsNone)
            {
                return null;
            }

            int index = _chart.SegmentOf(node);
            if (index < 0)
            {
                return null;
            }

            var palette = ChartPalettes.Current(_list.ActualTheme, _settings);
            return palette.IsHighContrast ? null : Visuals.Brush(palette.Fill(_chart.Layout[index], _chart.Scheme));
        }
    }
}
