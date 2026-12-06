namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// Zoom between two layouts of the same tree (FR-VIZ-04, ARC-08): one of them is drawn while the angles and rings are
/// mapped so that a segment of it — the folder the focus moves into, or the old focus seen from its ancestor — grows from
/// its own arc to the whole circle (or back), and the rings move by its ring number. Segments outside that arc are squeezed
/// to its edges, the ones inside the center disappear into it. At the end the new layout replaces the drawn one.
/// </summary>
/// <remarks>A pure function of two layouts; drawing — App (ARC-09).</remarks>
public sealed class SunburstTransition
{
    /// <summary>Duration of the transition (FR-VIZ-04).</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(250);

    private readonly double _start;
    private readonly double _end;
    private readonly int _ring;

    private SunburstTransition(SunburstLayout source, bool zoomIn, in SunburstSegment target)
    {
        Source = source;
        ZoomIn = zoomIn;
        _start = target.StartAngle;
        _end = target.EndAngle;
        _ring = target.Ring;
    }

    /// <summary>The layout that is drawn during the transition: the old one when zooming in, the new one when zooming out.</summary>
    public SunburstLayout Source { get; }

    /// <summary>Into a folder of the old layout (<see langword="true"/>) or out to an ancestor of the old focus.</summary>
    public bool ZoomIn { get; }

    /// <summary>
    /// The transition from <paramref name="from"/> to <paramref name="to"/>, or <see langword="null"/> if there is none to
    /// show: a layout is empty or built from another model version (deletion — FR-MODEL-01), the focus did not change, or
    /// neither focus has a folder segment in the other layout (a jump to an unrelated or a deeper folder).
    /// </summary>
    public static SunburstTransition? Between(SunburstLayout from, SunburstLayout to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (from.Focus.IsNone || to.Focus.IsNone || from.Focus == to.Focus || from.ModelVersion != to.ModelVersion)
        {
            return null;
        }

        int inside = from.IndexOf(to.Focus);
        if (inside >= 0 && from[inside].Kind == SegmentKind.Folder)
        {
            return new SunburstTransition(from, zoomIn: true, from[inside]);
        }

        int outside = to.IndexOf(from.Focus);
        if (outside >= 0 && to[outside].Kind == SegmentKind.Folder)
        {
            return new SunburstTransition(to, zoomIn: false, to[outside]);
        }

        return null;
    }

    /// <summary>Ease-out (cubic) of the linear time share <paramref name="t"/> ∈ [0, 1].</summary>
    public static double Ease(double t)
    {
        double rest = 1 - Math.Clamp(t, 0, 1);
        return 1 - (rest * rest * rest);
    }

    /// <summary>
    /// Where <paramref name="segment"/> of <see cref="Source"/> is drawn at <paramref name="progress"/> (eased, 0 — start,
    /// 1 — end): angles in degrees, radii in rings from the center circle (0 — its edge; ring <c>k</c> normally spans
    /// [k − 1, k]). <see langword="false"/> — nothing to draw (squeezed to an edge or inside the center).
    /// </summary>
    public bool Map(in SunburstSegment segment, double progress, out double start, out double sweep, out double inner, out double outer)
    {
        double zoom = ZoomIn ? Math.Clamp(progress, 0, 1) : 1 - Math.Clamp(progress, 0, 1);
        double low = _start * zoom;
        double high = 360 + ((_end - 360) * zoom);
        double scale = 360 / (high - low);
        start = Math.Clamp((segment.StartAngle - low) * scale, 0, 360);
        double end = Math.Clamp((segment.EndAngle - low) * scale, 0, 360);
        sweep = end - start;
        double shift = _ring * zoom;
        outer = segment.Ring - shift;
        inner = Math.Max(0, outer - 1);
        return sweep > SunburstLayout.AngleEpsilon && outer > SunburstLayout.AngleEpsilon;
    }
}
