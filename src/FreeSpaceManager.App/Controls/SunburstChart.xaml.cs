using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;

using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.Foundation;

namespace FreeSpaceManager.App.Controls;

/// <summary>
/// Sunburst control (FR-VIZ-01, ARC-09): the static rings of the current layout are drawn once into a
/// <see cref="CanvasCommandList"/> (rebuilt on a new layout, size, theme or device); a frame only replays it.
/// <c>FSM_FRAME_PROBE=1</c> draws the frame and scene times in the corner (NFR-PERF-05, Release builds too).
/// Hover (FR-VIZ-03): the pointer is hit-tested (ARC-08) and handed to <see cref="ChartViewModel"/>; the highlight is drawn on
/// top of the replayed scene, so a hover frame costs a replay plus a few geometries (NFR-PERF-05).
/// Code-behind is rendering and pointer events only (fsm-code); clicks, menu and keys come with I5.3–I5.5.
/// </summary>
public sealed partial class SunburstChart : UserControl
{
    public const string FrameProbeVariable = "FSM_FRAME_PROBE";

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(ChartViewModel), typeof(SunburstChart), new PropertyMetadata(defaultValue: null, OnViewModelChanged));

    public static readonly DependencyProperty CenterContentProperty = DependencyProperty.Register(
        nameof(CenterContent), typeof(object), typeof(SunburstChart), new PropertyMetadata(defaultValue: null));

    private static readonly bool FrameProbe = Environment.GetEnvironmentVariable(FrameProbeVariable) == "1";

    /// <summary>Tooltip offset from the pointer, DIP.</summary>
    private const double TipOffset = 16;

    private readonly int[] _path = new int[SunburstOptions.MaxRings];
    private Point _pointer;
    private CanvasCommandList? _scene;
    private double _sceneMs;
    private double _frameMs;
    private int _sceneSegments;

    public SunburstChart()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Reset();
        ActualThemeChanged += (_, _) => Reset();
        Unloaded += (_, _) => DropScene();
    }

    public ChartViewModel? ViewModel
    {
        get => (ChartViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <summary>Shown in the center circle, scaled down to fit it (UX-06).</summary>
    public object? CenterContent
    {
        get => GetValue(CenterContentProperty);
        set => SetValue(CenterContentProperty, value);
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var chart = (SunburstChart)d;
        if (e.OldValue is ChartViewModel old)
        {
            old.PropertyChanged -= chart.OnViewModelPropertyChanged;
        }

        if (e.NewValue is ChartViewModel model)
        {
            model.PropertyChanged += chart.OnViewModelPropertyChanged;
            AutomationProperties.SetName(chart.Canvas, model.AutomationName);
        }

        chart.Reset();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ChartViewModel.Layout):
                Reset();
                break;
            case nameof(ChartViewModel.HoveredIndex):
                Canvas.Invalidate(); // only the overlay changes: the scene is replayed
                break;
            case nameof(ChartViewModel.Hover):
                UpdateTip();
                break;
            default:
                break; // other properties do not change the picture
        }
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var model = ViewModel;
        if (model is null)
        {
            return;
        }

        _pointer = e.GetCurrentPoint(Canvas).Position;
        model.HoverAt(SunburstHitTest.Find(model.Layout, CurrentGeometry(), _pointer.X, _pointer.Y));
        PlaceTip();
    }

    private void OnPointerLeft(object sender, PointerRoutedEventArgs e) => ViewModel?.ClearHover();

    private void UpdateTip()
    {
        if (ViewModel?.Hover is not { } hover)
        {
            HoverTip.Visibility = Visibility.Collapsed;
            return;
        }

        HoverTipTitle.Text = hover.Title;
        HoverTipDetails.Text = hover.Details;
        HoverTip.Visibility = Visibility.Visible;
        PlaceTip();
    }

    private void OnHoverTipSizeChanged(object sender, SizeChangedEventArgs e) => PlaceTip();

    /// <summary>Below and to the right of the pointer; flipped to the other side where it would leave the control.</summary>
    private void PlaceTip()
    {
        if (HoverTip.Visibility != Visibility.Visible)
        {
            return;
        }

        double width = HoverTip.ActualWidth;
        double height = HoverTip.ActualHeight;
        double x = _pointer.X + TipOffset;
        double y = _pointer.Y + TipOffset;
        if (x + width > ActualWidth)
        {
            x = _pointer.X - TipOffset - width;
        }

        if (y + height > ActualHeight)
        {
            y = _pointer.Y - TipOffset - height;
        }

        HoverTipShift.X = Math.Max(0, x);
        HoverTipShift.Y = Math.Max(0, y);
    }

    /// <summary>The scene is out of date: drop it, place the center and redraw.</summary>
    private void Reset()
    {
        DropScene();
        var geometry = CurrentGeometry();
        double side = Math.Max(0, geometry.CenterRadius * 2 * 0.72); // a square inside the center circle
        CenterBox.Width = side;
        CenterBox.Height = side;
        // Too small to read: hidden by opacity, not collapsed, so the center texts stay in the UI Automation tree.
        CenterBox.Opacity = side >= 24 ? 1 : 0;
        CenterHost.MaxWidth = Math.Max(1, side);

        Canvas.Invalidate();
    }

    private SunburstGeometry CurrentGeometry() =>
        SunburstGeometry.Fit(ActualWidth, ActualHeight, ViewModel?.Options.Rings ?? SunburstOptions.DefaultRings);

    private void DropScene()
    {
        _scene?.Dispose();
        _scene = null;
    }

    private void OnCreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args) => DropScene(); // new device

    private void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        long start = Stopwatch.GetTimestamp();
        var model = ViewModel;
        if (model is null)
        {
            return;
        }

        bool rebuilt = false;
        var geometry = CurrentGeometry();
        var palette = ChartPalette.For(ActualTheme == ElementTheme.Dark);
        if (_scene is null)
        {
            var layout = model.Layout;
            _scene = SunburstRenderer.Render(sender, layout, model, geometry, palette, sender.Dpi / 96f);
            _sceneMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _sceneSegments = layout.Count;
            rebuilt = true;
        }

        var ds = args.DrawingSession;
        ds.DrawImage(_scene);
        DrawHover(ds, model, geometry, palette);
        if (FrameProbe)
        {
            if (rebuilt)
            {
                // One more frame that only replays the scene: that is what a hover or animation frame costs (NFR-PERF-05).
                sender.Invalidate();
            }
            else
            {
                _frameMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds; // the probe's own text is not part of the frame
            }

            DrawProbe(ds);
        }
    }

    /// <summary>The hovered segment and its path to the center, or the center circle (FR-VIZ-03).</summary>
    private void DrawHover(CanvasDrawingSession ds, ChartViewModel model, SunburstGeometry geometry, ChartPalette palette)
    {
        int hovered = model.HoveredIndex;
        if (hovered == SunburstHitTest.None)
        {
            return;
        }

        var layout = model.Layout;
        int count = hovered == SunburstHitTest.Center ? 0 : SunburstHighlight.PathToCenter(layout, hovered, _path);
        SunburstRenderer.DrawHover(ds, layout, geometry, palette, hovered, _path.AsSpan(0, count));
    }

    private void DrawProbe(CanvasDrawingSession ds)
    {
        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"frame {_frameMs:F2} ms (replay) · scene {_sceneMs:F1} ms · {_sceneSegments} segments");
        using var format = new CanvasTextFormat { FontSize = 11, FontFamily = "Consolas" };
        ds.DrawText(text, new Vector2(4, 4), ActualTheme == ElementTheme.Dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black, format);
    }
}
