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

namespace FreeSpaceManager.App.Controls;

/// <summary>
/// Sunburst control (FR-VIZ-01, ARC-09): the static rings of the current layout are drawn once into a
/// <see cref="CanvasCommandList"/> (rebuilt on a new layout, size, theme or device); a frame only replays it.
/// <c>FSM_FRAME_PROBE=1</c> draws the frame and scene times in the corner (NFR-PERF-05, Release builds too).
/// Code-behind is rendering only (AGENTS.md); interaction comes with I5.2–I5.5.
/// </summary>
public sealed partial class SunburstChart : UserControl
{
    public const string FrameProbeVariable = "FSM_FRAME_PROBE";

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(ChartViewModel), typeof(SunburstChart), new PropertyMetadata(defaultValue: null, OnViewModelChanged));

    public static readonly DependencyProperty CenterContentProperty = DependencyProperty.Register(
        nameof(CenterContent), typeof(object), typeof(SunburstChart), new PropertyMetadata(defaultValue: null));

    private static readonly bool FrameProbe = Environment.GetEnvironmentVariable(FrameProbeVariable) == "1";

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
        if (e.PropertyName == nameof(ChartViewModel.Layout))
        {
            Reset();
        }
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
        if (_scene is null)
        {
            var layout = model.Layout;
            _scene = SunburstRenderer.Render(sender, layout, model, CurrentGeometry(), ChartPalette.For(ActualTheme == ElementTheme.Dark), sender.Dpi / 96f);
            _sceneMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _sceneSegments = layout.Count;
            rebuilt = true;
        }

        var ds = args.DrawingSession;
        ds.DrawImage(_scene);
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

    private void DrawProbe(CanvasDrawingSession ds)
    {
        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"frame {_frameMs:F2} ms (replay) · scene {_sceneMs:F1} ms · {_sceneSegments} segments");
        using var format = new CanvasTextFormat { FontSize = 11, FontFamily = "Consolas" };
        ds.DrawText(text, new Vector2(4, 4), ActualTheme == ElementTheme.Dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black, format);
    }
}
