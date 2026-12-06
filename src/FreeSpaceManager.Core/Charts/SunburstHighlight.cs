using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// What to highlight on hover (FR-VIZ-03, ARC-08): the path from a segment to the center, and the segment that stands for a
/// node of the tree (a list row) — its own, the "N small items" it was merged into, or its nearest drawn ancestor.
/// </summary>
public static class SunburstHighlight
{
    /// <summary>
    /// Writes <paramref name="index"/> and the indices of its ancestors down to ring 1 into <paramref name="path"/> (outermost
    /// first) and returns how many were written. A parent's arc always contains its child's arc, so each step is one binary
    /// search in the ring below. No allocations.
    /// </summary>
    public static int PathToCenter(SunburstLayout layout, int index, Span<int> path)
    {
        ArgumentNullException.ThrowIfNull(layout);
        int count = 0;
        while (index >= 0 && index < layout.Count && count < path.Length)
        {
            path[count++] = index;
            ref readonly var segment = ref layout[index];
            if (segment.Ring <= 1)
            {
                break;
            }

            index = SunburstHitTest.FindInRing(layout, segment.Ring - 1, segment.StartAngle + (segment.Sweep / 2));
        }

        return count;
    }

    /// <summary>
    /// The segment that shows <paramref name="node"/> on <paramref name="layout"/>: its own; the "N small items" of its parent
    /// if it was merged there; otherwise that of its nearest ancestor (deeper than the last ring).
    /// <see cref="SunburstHitTest.Center"/> — the node is the focus; <see cref="SunburstHitTest.None"/> — it is outside the
    /// focus, not drawn at all, or the layout is not of this tree's current version.
    /// </summary>
    public static int Locate(SunburstLayout layout, FileTree tree, NodeId node)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(tree);
        if (layout.Focus.IsNone || layout.ModelVersion != tree.ModelVersion || !tree.IsValid(node))
        {
            return SunburstHitTest.None;
        }

        if (node == layout.Focus)
        {
            return SunburstHitTest.Center;
        }

        if (!IsInside(tree, node, layout.Focus))
        {
            return SunburstHitTest.None;
        }

        for (NodeId n = node, parent; n != layout.Focus; n = parent)
        {
            int own = layout.IndexOf(n);
            if (own >= 0)
            {
                return own;
            }

            parent = tree.GetParent(n);
            if (tree.GetInfo(n).Size(layout.Mode) > 0)
            {
                int small = SmallItemsOf(layout, parent);
                if (small >= 0)
                {
                    return small;
                }
            }
        }

        return SunburstHitTest.None; // zero-sized or skipped all the way up to the focus: nothing is drawn for it
    }

    private static bool IsInside(FileTree tree, NodeId node, NodeId ancestor)
    {
        for (var n = tree.GetParent(node); !n.IsNone; n = tree.GetParent(n))
        {
            if (n == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private static int SmallItemsOf(SunburstLayout layout, NodeId parent)
    {
        var segments = layout.Segments;
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i].Kind == SegmentKind.SmallItems && segments[i].Parent == parent)
            {
                return i;
            }
        }

        return -1;
    }
}
