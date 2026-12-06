using System.Numerics;

using FreeSpaceManager.App.Behaviors;
using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;

using Windows.UI;

namespace FreeSpaceManager.App.Controls;

/// <summary>
/// Draws a <see cref="SunburstLayout"/> into a command list (ARC-09): segments with a 1 DIP gap, "N small items" hatched,
/// incomplete and not-downloaded cloud folders with a dashed outline (UX-06); segments below 0.3 px along the arc are skipped
/// (FR-VIZ-02); a label is drawn where it fits (FR-VIZ-06).
/// </summary>
internal sealed partial class SunburstRenderer : IDisposable
{
    private const float Gap = 1f;
    private const double MinArcPixels = 0.3;
    private const float LabelPadding = 8f;
    private const float LabelFontSize = 12f;
    private const int HatchTile = 8;
    private const uint Black = 0xFF000000;

    /// <summary>One line of a label: centered on <c>Angle</c>, its vertical center on <c>Radius</c>.</summary>
    private readonly record struct ArcLine(double Angle, double Radius, bool Lower);

    /// <summary>Labels are only tried where the inner arc is at least this long: cheap rejection before measuring text.</summary>
    private const double MinLabelArc = 24;

    private readonly ICanvasResourceCreator _creator;
    private readonly ChartViewModel _labels;
    private readonly SunburstGeometry _geometry;
    private readonly ChartPalette _palette;
    private readonly float _lineHeight;
    private readonly CanvasCommandList _hatchTile;
    private readonly CanvasImageBrush _hatch;
    private readonly CanvasStrokeStyle _dashes = new() { DashStyle = CanvasDashStyle.Dash };
    private readonly CanvasSolidColorBrush _blackText; // ChartPalette.TextOn gives only black or white
    private readonly CanvasSolidColorBrush _whiteText;
    private readonly GlyphCollector _glyphs = new();
    private readonly CanvasGlyph[] _single = new CanvasGlyph[1];
    private readonly CanvasTextFormat _format = new()
    {
        FontSize = LabelFontSize,
        FontFamily = "Segoe UI",
        WordWrapping = CanvasWordWrapping.NoWrap,
        HorizontalAlignment = CanvasHorizontalAlignment.Center,
        VerticalAlignment = CanvasVerticalAlignment.Center,
    };

    private SunburstRenderer(ICanvasResourceCreator creator, ChartViewModel labels, SunburstGeometry geometry, ChartPalette palette)
    {
        _creator = creator;
        _labels = labels;
        _geometry = geometry;
        _palette = palette;
        using (var probe = new CanvasTextLayout(creator, "Ag", _format, 0, 0))
        {
            _lineHeight = (float)probe.LayoutBounds.Height;
        }

        _blackText = new CanvasSolidColorBrush(creator, ToColor(Black));
        _whiteText = new CanvasSolidColorBrush(creator, ToColor(0xFFFFFFFF));
        _hatchTile = CreateHatchTile(creator, palette);
        _hatch = new CanvasImageBrush(creator, _hatchTile)
        {
            ExtendX = CanvasEdgeBehavior.Wrap,
            ExtendY = CanvasEdgeBehavior.Wrap,
            SourceRectangle = new global::Windows.Foundation.Rect(0, 0, HatchTile, HatchTile),
        };
    }

    /// <summary>The static scene of <paramref name="layout"/>; the caller owns (disposes) it.</summary>
    public static CanvasCommandList Render(
        ICanvasResourceCreator creator, SunburstLayout layout, ChartViewModel labels, SunburstGeometry geometry, ChartPalette palette, float dpiScale)
    {
        var scene = new CanvasCommandList(creator);
        try
        {
            if (!geometry.IsEmpty && !layout.IsEmpty)
            {
                using var renderer = new SunburstRenderer(creator, labels, geometry, palette);
                using var ds = scene.CreateDrawingSession();
                renderer.Draw(ds, layout, dpiScale);
            }

            return scene;
        }
        catch
        {
            scene.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _blackText.Dispose();
        _whiteText.Dispose();
        _hatch.Dispose();
        _hatchTile.Dispose();
        _dashes.Dispose();
        _format.Dispose();
    }

    private void Draw(CanvasDrawingSession ds, SunburstLayout layout, float dpiScale)
    {
        // The geometry has as many rings as the options the layout was built with (ChartViewModel.Options).
        foreach (ref readonly var segment in layout.Segments)
        {
            if (IsVisible(segment.Sweep, _geometry.OuterRadius(segment.Ring), dpiScale))
            {
                uint fill = _palette.Fill(segment);
                DrawSegment(ds, segment, fill);
                DrawLabel(ds, segment, fill);
            }
        }
    }

    private void DrawSegment(CanvasDrawingSession ds, in SunburstSegment segment, uint fill)
    {
        using var shape = CreateSegment(_creator, _geometry, segment);
        FillShape(ds, shape, segment, fill);

        if ((segment.Traits & (NodeTraits.Incomplete | NodeTraits.CloudNotLoaded)) != NodeTraits.None)
        {
            ds.DrawGeometry(shape, ToColor(_palette.Outline), 1f, _dashes);
        }
    }

    /// <summary>
    /// Hover overlay (FR-VIZ-03, ARC-09), drawn every frame on top of the cached scene: a veil and an outline on the hovered
    /// segment (<paramref name="path"/>[0]), a thinner outline on its ancestors down to ring 1; the center — an outline of the
    /// center circle. A handful of geometries: well within the frame budget (NFR-PERF-05).
    /// </summary>
    public static void DrawHover(
        CanvasDrawingSession ds, SunburstLayout layout, SunburstGeometry geometry, ChartPalette palette, int hovered, ReadOnlySpan<int> path)
    {
        if (geometry.IsEmpty)
        {
            return;
        }

        var outline = ToColor(palette.HoverOutline);
        if (hovered == SunburstHitTest.Center)
        {
            ds.DrawCircle(Center(geometry), (float)geometry.CenterRadius - 1, outline, 2f);
            return;
        }

        for (int i = path.Length - 1; i >= 0; i--)
        {
            using var shape = CreateSegment(ds, geometry, layout[path[i]]);
            if (i == 0)
            {
                ds.FillGeometry(shape, ToColor(palette.HoverVeil));
                ds.DrawGeometry(shape, outline, 2f);
            }
            else
            {
                ds.DrawGeometry(shape, outline, 1f);
            }
        }
    }

    /// <summary>
    /// The file selected on the chart (FR-VIZ-04, UX-06): a thick outline over the cached scene. Provisional look — I5.4.
    /// </summary>
    public static void DrawSelection(CanvasDrawingSession ds, SunburstLayout layout, SunburstGeometry geometry, ChartPalette palette, int selected)
    {
        if (geometry.IsEmpty || selected < 0 || selected >= layout.Count)
        {
            return;
        }

        using var shape = CreateSegment(ds, geometry, layout[selected]);
        ds.DrawGeometry(shape, ToColor(palette.HoverOutline), 3f);
    }

    /// <summary>
    /// One frame of a zoom (FR-VIZ-04, ARC-09): the transition's source layout with mapped angles and radii, fills and the
    /// small-items hatching only — labels come back with the scene of the new layout. Segments below 0.3 px are skipped.
    /// </summary>
    public void DrawTransition(CanvasDrawingSession ds, SunburstTransition transition, double progress, float dpiScale)
    {
        foreach (ref readonly var segment in transition.Source.Segments)
        {
            if (transition.Map(segment, progress) is not { } sector)
            {
                continue;
            }

            var (start, sweep, inner, outer) = sector;

            double innerRadius = _geometry.RadiusAt(inner) + (Gap / 2);
            double outerRadius = Math.Min(_geometry.Radius, _geometry.RadiusAt(outer)) - (Gap / 2);
            if (outerRadius - innerRadius < MinArcPixels || !IsVisible(sweep, outerRadius, dpiScale))
            {
                continue;
            }

            using var shape = CreateSector(_creator, _geometry, start, sweep, innerRadius, outerRadius);
            FillShape(ds, shape, segment, _palette.Fill(segment));
        }
    }

    /// <summary>An arc of <paramref name="sweep"/> degrees at <paramref name="radius"/> is at least 0.3 px long.</summary>
    private static bool IsVisible(double sweep, double radius, float dpiScale) => sweep * Math.PI / 180 * radius * dpiScale >= MinArcPixels;

    /// <summary>A segment's fill, hatched for "N small items" (FR-VIZ-02).</summary>
    private void FillShape(CanvasDrawingSession ds, CanvasGeometry shape, in SunburstSegment segment, uint fill)
    {
        ds.FillGeometry(shape, ToColor(fill));
        if (segment.Kind == SegmentKind.SmallItems)
        {
            ds.FillGeometry(shape, _hatch);
        }
    }

    /// <summary>A renderer for transition frames (<see cref="DrawTransition"/>); the caller disposes it.</summary>
    public static SunburstRenderer ForFrames(ICanvasResourceCreator creator, ChartViewModel labels, SunburstGeometry geometry, ChartPalette palette) =>
        new(creator, labels, geometry, palette);

    /// <summary>
    /// A ring sector, or a whole ring for a full circle (FR-MODEL-02: a single child), inset by half the gap on each edge — the
    /// same shape for the scene and the hover overlay.
    /// </summary>
    private static CanvasGeometry CreateSegment(ICanvasResourceCreator creator, SunburstGeometry geometry, in SunburstSegment segment) =>
        CreateSector(
            creator,
            geometry,
            segment.StartAngle,
            segment.Sweep,
            geometry.InnerRadius(segment.Ring) + (Gap / 2),
            geometry.OuterRadius(segment.Ring) - (Gap / 2));

    /// <summary>A sector between two radii (DIP), or a whole ring for a full circle; the angular gap is applied here.</summary>
    private static CanvasGeometry CreateSector(
        ICanvasResourceCreator creator, SunburstGeometry geometry, double start, double sweep, double inner, double outer)
    {
        if (sweep >= 360 - SunburstLayout.AngleEpsilon)
        {
            var center = Center(geometry);
            using var outside = CanvasGeometry.CreateCircle(creator, center, (float)outer);
            using var inside = CanvasGeometry.CreateCircle(creator, center, (float)inner);
            return outside.CombineWith(inside, Matrix3x2.Identity, CanvasGeometryCombine.Exclude);
        }

        // Angular gap of about one DIP at the inner edge, unless the segment is too narrow for it.
        double gap = Gap / inner * 180 / Math.PI;
        if (sweep > gap * 3)
        {
            start += gap / 2;
            sweep -= gap;
        }

        double end = start + sweep;
        var arcSize = sweep > 180 ? CanvasArcSize.Large : CanvasArcSize.Small;
        using var path = new CanvasPathBuilder(creator);
        path.BeginFigure(Point(geometry, start, outer));
        path.AddArc(Point(geometry, end, outer), (float)outer, (float)outer, 0, CanvasSweepDirection.Clockwise, arcSize);
        path.AddLine(Point(geometry, end, inner));
        path.AddArc(Point(geometry, start, inner), (float)inner, (float)inner, 0, CanvasSweepDirection.CounterClockwise, arcSize);
        path.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(path);
    }

    /// <summary>
    /// The name, and the size below it if the ring is tall enough, written along the arc (FR-VIZ-06): a line is drawn only if
    /// the arc at the line's inner edge is at least the text width + 8 px, so the text never leaves its segment. In the lower
    /// half the text runs the other way round the circle to stay upright.
    /// </summary>
    private void DrawLabel(CanvasDrawingSession ds, in SunburstSegment segment, uint fill)
    {
        double inner = _geometry.InnerRadius(segment.Ring);
        double ringHeight = _geometry.RingWidth - Gap;
        double sweep = segment.Sweep * Math.PI / 180;
        if (ringHeight < _lineHeight + 2 || sweep * inner < MinLabelArc)
        {
            return;
        }

        double mid = inner + (_geometry.RingWidth / 2);
        var (angle, lower) = LabelDirection(segment);
        uint color = _palette.TextOn(fill);
        using var name = new CanvasTextLayout(_creator, _labels.Label(segment), _format, 0, 0);
        if (ringHeight >= (2 * _lineHeight) + 2)
        {
            // Two lines: the name above the size as read — farther from the center in the upper half, nearer in the lower.
            double shift = _lineHeight / 2 * (lower ? -1 : 1);
            if (Fits(name, sweep, mid + shift))
            {
                using var size = new CanvasTextLayout(_creator, _labels.SizeText(segment), _format, 0, 0);
                if (Fits(size, sweep, mid - shift))
                {
                    DrawOnArc(ds, name, new ArcLine(angle, mid + shift, lower), color);
                    DrawOnArc(ds, size, new ArcLine(angle, mid - shift, lower), color);
                    return;
                }
            }
        }

        if (Fits(name, sweep, mid))
        {
            DrawOnArc(ds, name, new ArcLine(angle, mid, lower), color);
        }
    }

    /// <summary>Where a label is centered, and whether it is in the lower half (written counterclockwise to stay upright).</summary>
    private static (double Angle, bool Lower) LabelDirection(in SunburstSegment segment)
    {
        if (segment.IsFullCircle)
        {
            return (0, false);
        }

        double angle = segment.StartAngle + (segment.Sweep / 2);
        return (angle, angle is > 90 and < 270);
    }

    /// <summary>The text fits the arc of <paramref name="sweep"/> radians at its inner edge (a line centered on <paramref name="radius"/>).</summary>
    private bool Fits(CanvasTextLayout text, double sweep, double radius) =>
        text.LayoutBounds.Width + LabelPadding <= sweep * (radius - (_lineHeight / 2));

    /// <summary>
    /// Bends one line of text round the circle: every glyph is placed at its own angle on <paramref name="radius"/> (the line's
    /// vertical center), turned to the tangent; the line is centered on <paramref name="angle"/>.
    /// </summary>
    private void DrawOnArc(CanvasDrawingSession ds, CanvasTextLayout text, ArcLine line, uint color)
    {
        var (angle, radius, lower) = line;
        var glyphs = _glyphs;
        glyphs.Clear();
        text.DrawToTextRenderer(glyphs, 0, 0);
        if (glyphs.Glyphs.Count == 0)
        {
            return;
        }

        float middle = (glyphs.Left + glyphs.Right) / 2;
        var brush = color == Black ? _blackText : _whiteText;
        var saved = ds.Transform;
        var single = _single;
        foreach (var g in glyphs.Glyphs)
        {
            // Arc length from the line's center to the glyph's center → angle; the lower half runs counterclockwise.
            double offset = (g.Left + (g.Glyph.Advance / 2) - middle) / radius * 180 / Math.PI;
            double at = lower ? angle - offset : angle + offset;
            var point = Point(_geometry, at, radius);
            double turn = lower ? at + 180 : at;
            ds.Transform = Matrix3x2.CreateRotation((float)(turn * Math.PI / 180), point) * saved;
            single[0] = g.Glyph;
            float baseline = point.Y + (g.Face.CapHeight * g.FontSize / 2); // cap height centered on the radius
            // A run's origin is its left edge, or its right edge for a right-to-left run (odd bidi level, DirectWrite).
            float half = (g.BidiLevel & 1) != 0 ? g.Glyph.Advance / 2 : -g.Glyph.Advance / 2;
            ds.DrawGlyphRun(new Vector2(point.X + half, baseline), g.Face, g.FontSize, single, g.IsSideways, g.BidiLevel, brush);
        }

        ds.Transform = saved;
    }


    /// <summary>An 8 × 8 tile of diagonal hatching for "N small items" (UX-06).</summary>
    private static CanvasCommandList CreateHatchTile(ICanvasResourceCreator creator, ChartPalette palette)
    {
        var tile = new CanvasCommandList(creator);
        try
        {
            using (var ds = tile.CreateDrawingSession())
            {
                var color = ToColor(palette.Hatch);
                ds.DrawLine(0, HatchTile, HatchTile, 0, color, 1f);
                ds.DrawLine(-1, 1, 1, -1, color, 1f);
                ds.DrawLine(HatchTile - 1, HatchTile + 1, HatchTile + 1, HatchTile - 1, color, 1f);
            }

            return tile;
        }
        catch
        {
            tile.Dispose();
            throw;
        }
    }

    private static Vector2 Center(SunburstGeometry geometry) => new((float)geometry.CenterX, (float)geometry.CenterY);

    private static Vector2 Point(SunburstGeometry geometry, double angle, double radius)
    {
        var (x, y) = geometry.PointAt(angle, radius);
        return new Vector2((float)x, (float)y);
    }

    private static Color ToColor(uint argb) => Visuals.Color(argb);
}
