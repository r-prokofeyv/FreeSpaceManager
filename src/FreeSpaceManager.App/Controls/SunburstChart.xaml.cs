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
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace FreeSpaceManager.App.Controls;

/// <summary>
/// Sunburst control (FR-VIZ-01, ARC-09): the static rings of the current layout are drawn once into a
/// <see cref="CanvasCommandList"/> (rebuilt on a new layout, size, theme or device); a frame only replays it.
/// <c>FSM_FRAME_PROBE=1</c> draws the frame and scene times in the corner (NFR-PERF-05, Release builds too).
/// Hover (FR-VIZ-03): the pointer is hit-tested (ARC-08) and handed to <see cref="ChartViewModel"/>; the highlight is drawn on
/// top of the replayed scene, so a hover frame costs a replay plus a few geometries (NFR-PERF-05).
/// Clicks (FR-VIZ-04): <c>Tapped</c> is hit-tested and handed to <see cref="ChartViewModel.ClickAt"/> — the second click of a
/// double click raises <c>DoubleTapped</c>, not <c>Tapped</c>, so it never zooms twice; it opens a file (UX-06). A new layout
/// whose focus is inside the old one or contains it is reached by a 250 ms zoom (<see cref="SunburstTransition"/>), driven by
/// <c>CompositionTarget.Rendering</c>, unless Windows animations are off. A right click selects the segment for the page's
/// object menu (FR-VIZ-08); Narrator hears every selection change (FR-VIZ-07).
/// Code-behind is rendering, UI Automation and pointer events only (fsm-code); keys — <c>ChartBehaviors</c>.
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
    private readonly UISettings _uiSettings = new();
    private readonly AccessibilitySettings _accessibility = new();
    private Point _pointer;
    private ChartPalette? _palette; // of the current theme or High Contrast colors; dropped by Reset
    private CanvasCommandList? _scene;
    private double _sceneMs;
    private double _frameMs;
    private int _sceneSegments;
    private SunburstLayout _shown = SunburstLayout.Empty; // the layout the picture shows (the start of a transition)
    private SunburstTransition? _transition;
    private SunburstRenderer? _frames;
    private long _transitionStart;

    public SunburstChart()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Reset();
        ActualThemeChanged += (_, _) => Reset();
        Loaded += (_, _) => _uiSettings.ColorValuesChanged += OnColorValuesChanged;
        Unloaded += (_, _) =>
        {
            _uiSettings.ColorValuesChanged -= OnColorValuesChanged;
            StopTransition();
            DropScene();
        };
    }

    /// <summary>
    /// System colors changed — High Contrast turned on or off, another contrast theme (UX-06): redraw with the new colors, no
    /// restart. Raised off the UI thread. (<c>AccessibilitySettings.HighContrastChanged</c> fails to subscribe in a desktop app.)
    /// </summary>
    private void OnColorValuesChanged(UISettings sender, object args) => DispatcherQueue.TryEnqueue(Reset);

    /// <summary>Light or dark palette (FR-VIZ-05), or one from the system High Contrast colors (UX-06).</summary>
    private ChartPalette CurrentPalette()
    {
        if (_palette is not null)
        {
            return _palette;
        }

        if (!_accessibility.HighContrast)
        {
            return _palette = ChartPalette.For(ActualTheme == ElementTheme.Dark);
        }

        uint System(UIElementType type)
        {
            var c = _uiSettings.UIElementColor(type);
            return ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        }

        return _palette = ChartPalette.HighContrast(
            System(UIElementType.Window), System(UIElementType.WindowText), System(UIElementType.GrayText), System(UIElementType.Highlight));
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
            old.Announced -= chart.OnAnnounced;
        }

        chart.StopTransition();
        chart._shown = (e.NewValue as ChartViewModel)?.Layout ?? SunburstLayout.Empty;
        if (e.NewValue is ChartViewModel model)
        {
            model.PropertyChanged += chart.OnViewModelPropertyChanged;
            model.Announced += chart.OnAnnounced;
            AutomationProperties.SetName(chart.Canvas, model.AutomationName);
            AutomationProperties.SetName(chart, model.AutomationName); // the control is a tab stop (focus on click): FR-VIZ-07
        }

        chart.Reset();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ChartViewModel.Layout):
                OnLayoutChanged();
                break;
            case nameof(ChartViewModel.HoveredIndex):
            case nameof(ChartViewModel.SelectedIndex):
                Canvas.Invalidate(); // only the overlay changes: the scene is replayed
                break;
            case nameof(ChartViewModel.Hover):
                UpdateTip();
                break;
            case nameof(ChartViewModel.Scheme):
                // FR-VIZ-05: the same layout in other colors; one without the color keys the scheme needs is rebuilt and redraws.
                if (ViewModel is { } model && (model.IsBranchScheme || model.Layout.HasColorKeys))
                {
                    Reset();
                }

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
        if (_transition is not null)
        {
            return; // the picture is moving: hit tests of the new layout would not match it
        }

        model.HoverAt(HitTest(model, _pointer));
        PlaceTip();
    }

    private void OnPointerLeft(object sender, PointerRoutedEventArgs e) => ViewModel?.ClearHover();

    /// <summary>A click (FR-VIZ-04): left button, touch or pen; the right button opens the menu (<see cref="OnContextRequested"/>).</summary>
    private void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        var model = ViewModel;
        if (model is null || _transition is not null) // the picture is moving: a double click on a folder makes one transition
        {
            return;
        }

        if (model.ClickAt(HitTest(model, e.GetPosition(Canvas))))
        {
            // Keyboard focus moves here, so a later click in a list raises its GotFocus and takes the selection (UX-06).
            Focus(FocusState.Pointer);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Double click (UX-06): opens the file its first click selected (ADR-018); a folder's first click already zoomed into it,
    /// so a double click makes one transition (FR-VIZ-04).
    /// </summary>
    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        var model = ViewModel;
        if (model is null || _transition is not null)
        {
            return;
        }

        e.Handled = model.DoubleClickAt(HitTest(model, e.GetPosition(Canvas)));
    }

    /// <summary>
    /// Right click (FR-VIZ-08): selects the folder or file under the pointer (the center — the focus) before the object menu —
    /// the control's <see cref="UIElement.ContextFlyout"/>, set by the page — opens for it. Handled on the canvas, so it runs
    /// before the control shows the flyout, and marking it handled suppresses the menu: none on "N small items", unaccounted
    /// space, outside the rings or during a transition. Menu and Shift+F10 reach the focused control, not the canvas: the menu
    /// opens for the current selection.
    /// </summary>
    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        var model = ViewModel;
        if (model is null || _transition is not null)
        {
            args.Handled = true;
            return;
        }

        if (args.TryGetPosition(Canvas, out var point))
        {
            if (!model.SelectAt(HitTest(model, point)))
            {
                args.Handled = true; // nothing to act on: no menu
                return;
            }

            Focus(FocusState.Pointer); // the chart is the active pane, as after a click (UX-06)
        }
    }

    /// <summary>The user changed the chart selection (click, right click, keys): Narrator reads its name and size (FR-VIZ-07 P1, ARC-09).</summary>
    private void OnAnnounced(object? sender, ChartAnnouncementEventArgs e)
    {
        var peer = FrameworkElementAutomationPeer.FromElement(this) ?? FrameworkElementAutomationPeer.CreatePeerForElement(this);
        peer.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, e.Text, "ChartSelection");
    }

    /// <summary>
    /// A new layout: zoom to it from the shown one if one focus is inside the other (FR-VIZ-04), otherwise replace it at once.
    /// Off when Windows animations are off (FR-VIZ-04 AC1) and after a deletion (another model version).
    /// </summary>
    private void OnLayoutChanged()
    {
        var model = ViewModel;
        StopTransition();
        if (model is null)
        {
            return;
        }

        var layout = model.Layout;
        var transition = _uiSettings.AnimationsEnabled && !CurrentGeometry().IsEmpty ? SunburstTransition.Between(_shown, layout) : null;
        _shown = layout;
        if (transition is not null)
        {
            _transition = transition;
            _transitionStart = Stopwatch.GetTimestamp();
            model.ClearHover();
            CompositionTarget.Rendering += OnRendering;
        }

        Reset();
    }

    private void OnRendering(object? sender, object e)
    {
        if (Stopwatch.GetElapsedTime(_transitionStart) >= SunburstTransition.Duration)
        {
            StopTransition();
        }

        Canvas.Invalidate();
    }

    private void StopTransition()
    {
        if (_transition is null)
        {
            return;
        }

        CompositionTarget.Rendering -= OnRendering;
        _transition = null;
        _frames?.Dispose();
        _frames = null;

        Canvas.Invalidate();
    }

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

    /// <summary>The <see cref="SunburstHitTest"/> result for a point of the canvas.</summary>
    private int HitTest(ChartViewModel model, Point point) => SunburstHitTest.Find(model.Layout, CurrentGeometry(), point.X, point.Y);

    private SunburstGeometry CurrentGeometry() =>
        SunburstGeometry.Fit(ActualWidth, ActualHeight, ViewModel?.Options.Rings ?? SunburstOptions.DefaultRings);

    /// <summary>The scene and the transition renderer (its geometry, palette and device) are out of date.</summary>
    private void DropScene()
    {
        _palette = null;
        _scene?.Dispose();
        _scene = null;
        _frames?.Dispose();
        _frames = null;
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
        var palette = CurrentPalette();
        if (_transition is { } transition)
        {
            _frames ??= SunburstRenderer.ForFrames(sender, model, geometry, palette);
            double t = Stopwatch.GetElapsedTime(_transitionStart) / SunburstTransition.Duration;
            _frames.DrawTransition(args.DrawingSession, transition, SunburstTransition.Ease(t), sender.Dpi / 96f);
            if (FrameProbe)
            {
                _frameMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                DrawProbe(args.DrawingSession, "transition");
            }

            return;
        }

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
        SunburstRenderer.DrawSelection(ds, model.Layout, geometry, palette, model.SelectedIndex);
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

            DrawProbe(ds, "replay");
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

    private void DrawProbe(CanvasDrawingSession ds, string kind)
    {
        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"frame {_frameMs:F2} ms ({kind}) · scene {_sceneMs:F1} ms · {_sceneSegments} segments");
        using var format = new CanvasTextFormat { FontSize = 11, FontFamily = "Consolas" };
        ds.DrawText(text, new Vector2(4, 4), ActualTheme == ElementTheme.Dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black, format);
    }
}
