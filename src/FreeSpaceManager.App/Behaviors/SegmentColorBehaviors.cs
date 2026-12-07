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
/// Colors of the rows of the tree and the Details lists (UX-07): the share bar and the tile (elements named <c>ShareBar</c>,
/// <c>Tile</c>, <c>TileGlyph</c>, <c>TileLabel</c> in the template) take the row's category color, or the color of the item's
/// segment in the current scheme; no segment of its own, or High Contrast — neutral. Only realized rows are painted: when they
/// appear, and again on a new layout, scheme or theme — never on hover (NFR-PERF-04).
/// </summary>
public static class SegmentColorBehaviors
{
    private const string NeutralBar = "ControlStrongStrokeColorDefaultBrush";
    private const string NeutralTile = "SubtleFillColorSecondaryBrush";
    private const string SecondaryText = "TextFillColorSecondaryBrush";
    private const uint LightTintAlpha = 0x29; // the color mixed ~84% toward the card background
    private const uint DarkTintAlpha = 0x47; // ~72%
    private const int GraySpread = 24; // channels this close read as gray: a glyph in it would be too faint on its tint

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

        private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];

        private static bool IsGray(uint argb)
        {
            int r = (int)(argb >> 16) & 0xFF;
            int g = (int)(argb >> 8) & 0xFF;
            int b = (int)argb & 0xFF;
            return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= GraySpread;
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
            if (container.ContentTemplateRoot is not FrameworkElement root)
            {
                return;
            }

            var palette = ChartPalettes.Current(_list.ActualTheme, _settings);
            uint? color = palette.IsHighContrast ? null : RowColor(palette, item);

            if (root.FindName("ShareBar") is Rectangle bar)
            {
                bar.Fill = color is { } fill ? Visuals.Brush(fill) : Resource(NeutralBar);
            }

            if (root.FindName("Tile") is Border tile)
            {
                PaintTile(root, tile, color, palette.IsHighContrast);
            }
        }

        /// <summary>The row's own category color, or the color of its node's segment; <see langword="null"/> — neutral.</summary>
        private uint? RowColor(Core.Charts.ChartPalette palette, object? item) => item switch
        {
            TreeRowViewModel folder => SegmentColor(palette, folder.Id),
            ContentRowViewModel content => SegmentColor(palette, content.Id),
            IDetailsRow row => row.TileColor,
            CategoryExtensionRowViewModel extension => extension.Color,
            _ => null,
        };

        /// <summary>A tint of the color with the glyph in it; High Contrast — no fill and the row's text color.</summary>
        private void PaintTile(FrameworkElement root, Border tile, uint? color, bool highContrast)
        {
            Brush? foreground = null;
            if (highContrast)
            {
                tile.Background = null;
            }
            else if (color is { } argb)
            {
                uint alpha = _list.ActualTheme == ElementTheme.Dark ? DarkTintAlpha : LightTintAlpha;
                tile.Background = Visuals.Brush((alpha << 24) | (argb & 0x00FFFFFF));
                foreground = IsGray(argb) ? Resource(SecondaryText) : Visuals.Brush(argb);
            }
            else
            {
                tile.Background = Resource(NeutralTile);
                foreground = Resource(SecondaryText);
            }

            if (root.FindName("TileGlyph") is FontIcon glyph)
            {
                Apply(glyph, IconElement.ForegroundProperty, foreground);
            }

            if (root.FindName("TileLabel") is TextBlock text)
            {
                Apply(text, TextBlock.ForegroundProperty, foreground);
            }
        }

        private static void Apply(DependencyObject element, DependencyProperty property, Brush? brush)
        {
            if (brush is null)
            {
                element.ClearValue(property); // inherit
            }
            else
            {
                element.SetValue(property, brush);
            }
        }

        private uint? SegmentColor(Core.Charts.ChartPalette palette, NodeId node)
        {
            if (_chart is null || node.IsNone)
            {
                return null;
            }

            int index = _chart.SegmentOf(node);
            return index < 0 ? null : palette.Fill(_chart.Layout[index], _chart.Scheme);
        }
    }
}
