namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// Keyboard moves across a <see cref="SunburstLayout"/> (UX-09, FR-VIZ-07): only folder and file segments can be selected —
/// "N small items" and unaccounted space stand for no single object to act on. Results are segment indices,
/// <see cref="SunburstHitTest.Center"/> (the focus) or <see cref="SunburstHitTest.None"/>.
/// </summary>
public static class SunburstNavigation
{
    /// <summary>A folder or a file: an object the menu and the actions can apply to.</summary>
    public static bool IsSelectable(in SunburstSegment segment) => segment.Kind is SegmentKind.Folder or SegmentKind.File;

    /// <summary>The first selectable segment of ring 1 (the largest child of the focus), or <see cref="SunburstHitTest.None"/>.</summary>
    public static int First(SunburstLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var ring = layout.Ring(1);
        for (int i = 0; i < ring.Length; i++)
        {
            if (IsSelectable(ring[i]))
            {
                return layout.RingStart(1) + i;
            }
        }

        return SunburstHitTest.None;
    }

    /// <summary>
    /// The next (<paramref name="step"/> = 1, clockwise) or previous (-1) selectable segment on the same ring, wrapping around;
    /// <paramref name="index"/> itself if it is the only one; <see cref="SunburstHitTest.None"/> for an index outside the layout.
    /// </summary>
    public static int Adjacent(SunburstLayout layout, int index, int step)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (index < 0 || index >= layout.Count || step == 0)
        {
            return SunburstHitTest.None;
        }

        int ringNumber = layout[index].Ring;
        int start = layout.RingStart(ringNumber);
        var ring = layout.Ring(ringNumber);
        int position = index - start;
        int direction = Math.Sign(step);
        for (int i = 1; i <= ring.Length; i++)
        {
            int candidate = (((position + (direction * i)) % ring.Length) + ring.Length) % ring.Length;
            if (IsSelectable(ring[candidate]))
            {
                return start + candidate;
            }
        }

        return SunburstHitTest.None;
    }

    /// <summary>The folder segment that contains <paramref name="index"/>; <see cref="SunburstHitTest.Center"/> for ring 1.</summary>
    public static int Parent(SunburstLayout layout, int index)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (index < 0 || index >= layout.Count)
        {
            return SunburstHitTest.None;
        }

        ref readonly var segment = ref layout[index];
        return segment.Ring <= 1
            ? SunburstHitTest.Center
            : SunburstHitTest.FindInRing(layout, segment.Ring - 1, segment.StartAngle + (segment.Sweep / 2));
    }

    /// <summary>
    /// The first selectable child of folder segment <paramref name="index"/> on the next ring (the
    /// first in angle order); <see cref="SunburstHitTest.None"/> — a file, the last ring, or only merged children.
    /// </summary>
    public static int FirstChild(SunburstLayout layout, int index)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (index < 0 || index >= layout.Count || layout[index].Kind != SegmentKind.Folder)
        {
            return SunburstHitTest.None;
        }

        ref readonly var folder = ref layout[index];
        var ring = layout.Ring(folder.Ring + 1);
        for (int i = 0; i < ring.Length; i++)
        {
            if (ring[i].Parent == folder.Node && IsSelectable(ring[i]))
            {
                return layout.RingStart(folder.Ring + 1) + i;
            }
        }

        return SunburstHitTest.None;
    }
}
