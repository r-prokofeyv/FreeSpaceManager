using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// Sunburst layout of a focus (ARC-08, FR-VIZ-01, FR-VIZ-02, FR-MODEL-02): a pure function of the tree, the focus, the size
/// mode and <see cref="SunburstOptions"/>. Segments go ring by ring, by ascending start angle inside a ring; children of a
/// folder divide its arc largest first, clockwise from 12 o'clock; children below the minimum angle are merged into one
/// "N small items" segment at the end of the arc (a single small child keeps its own segment).
/// Not drawn: zero-sized nodes, additional hard links (their size is counted at the owner, FR-SCAN-09), the unaccounted node
/// in "Logical" mode (FR-SCAN-10). Only folders with their own segment are expanded into the next ring.
/// </summary>
/// <remarks>Read-only; the caller guarantees no concurrent mutation (single writer, FR-MODEL-01).</remarks>
public sealed class SunburstLayout
{
    /// <summary>Angle tolerance in degrees.</summary>
    public const double AngleEpsilon = 1e-9;

    private readonly SunburstSegment[] _segments;
    private readonly int[] _ringStarts;

    private SunburstLayout(NodeId focus, long focusSize, SizeMode mode, long modelVersion, SunburstOptions options, SunburstSegment[] segments, int[] ringStarts)
    {
        Focus = focus;
        FocusSize = focusSize;
        Mode = mode;
        ModelVersion = modelVersion;
        Options = options;
        _segments = segments;
        _ringStarts = ringStarts;
    }

    /// <summary>Nothing to show (no focus yet, or the tree was released).</summary>
    public static SunburstLayout Empty { get; } = new(NodeId.None, 0, SizeMode.Allocated, -1, SunburstOptions.Default, [], [0]);

    /// <summary>
    /// The segments carry the "by type" and "by age" keys (<see cref="SunburstSegment.Category"/>,
    /// <see cref="SunburstSegment.AgeStep"/>): the layout was built with a <see cref="SunburstColoring"/>.
    /// </summary>
    public bool HasColorKeys { get; private init; }

    public NodeId Focus { get; }

    /// <summary>Focus size in <see cref="Mode"/>; 0 — the center shows "Empty" and there are no rings (FR-MODEL-02).</summary>
    public long FocusSize { get; }

    public SizeMode Mode { get; }

    /// <summary>The model version the layout was built from (FR-MODEL-01).</summary>
    public long ModelVersion { get; }

    public SunburstOptions Options { get; }

    /// <summary>All segments: ring by ring, ascending start angle inside a ring.</summary>
    public ReadOnlySpan<SunburstSegment> Segments => _segments;

    public int Count => _segments.Length;

    /// <summary>Rings that have segments (≤ <see cref="SunburstOptions.Rings"/>).</summary>
    public int RingCount => _ringStarts.Length - 1;

    public bool IsEmpty => _segments.Length == 0;

    public ref readonly SunburstSegment this[int index] => ref _segments[index];

    /// <summary>Index of the first segment of <paramref name="ring"/> (1-based) in <see cref="Segments"/>.</summary>
    public int RingStart(int ring) => _ringStarts[Math.Clamp(ring - 1, 0, RingCount)];

    /// <summary>Segments of ring <paramref name="number"/> (1-based); empty outside the layout.</summary>
    public ReadOnlySpan<SunburstSegment> Ring(int number) =>
        number < 1 || number > RingCount ? [] : _segments.AsSpan(_ringStarts[number - 1], _ringStarts[number] - _ringStarts[number - 1]);

    /// <summary>Index of the segment of <paramref name="node"/>, or -1 if it has none.</summary>
    public int IndexOf(NodeId node)
    {
        if (node.IsNone)
        {
            return -1;
        }

        for (int i = 0; i < _segments.Length; i++)
        {
            if (_segments[i].Node == node)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Builds the layout of <paramref name="focus"/> (a folder of <paramref name="tree"/>); with <paramref name="coloring"/> —
    /// also the "by type" and "by age" color keys (FR-VIZ-05: one more pass over the focus subtree).
    /// </summary>
    public static SunburstLayout Build(
        FileTree tree,
        NodeId focus,
        SizeMode mode,
        SunburstOptions? options = null,
        SunburstColoring? coloring = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var o = (options ?? SunburstOptions.Default).Clamped();
        long version = tree.ModelVersion;
        var info = tree.GetInfo(focus);
        long focusSize = info.Size(mode);
        if (!info.IsDirectory || focusSize <= 0)
        {
            return new SunburstLayout(focus, Math.Max(0, focusSize), mode, version, o, [], [0]) { HasColorKeys = coloring is not null };
        }

        return new Builder(tree, mode, o, cancellationToken).Run(focus, focusSize, version, coloring);
    }

    /// <summary>
    /// Children of <paramref name="folder"/> that its own layout merges into the ring-1 "N small items" segment (FR-VIZ-02):
    /// the same rule as <see cref="Build"/> — below the minimum angle of the whole circle, a single small child keeps its own
    /// segment (then the result is empty). Order — the tree's child order.
    /// </summary>
    public static IReadOnlyList<NodeId> SmallChildren(
        FileTree tree, NodeId folder, SizeMode mode, SunburstOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var o = (options ?? SunburstOptions.Default).Clamped();
        if (!tree.IsValid(folder))
        {
            return [];
        }

        var info = tree.GetInfo(folder);
        long folderSize = info.Size(mode);
        if (!info.IsDirectory || folderSize <= 0)
        {
            return [];
        }

        double scale = 360.0 / folderSize;
        var small = new List<NodeId>();
        int visited = 0;
        for (int c = tree.NodeAt(folder.Index).FirstChild; c >= 0; c = tree.NodeAt(c).NextSibling)
        {
            if ((++visited & 0xFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            ref Node n = ref tree.NodeAt(c);
            long size = SizeOf(in n, mode);
            if (size > 0 && IsSmall(size, scale, o))
            {
                small.Add(new NodeId(c, n.Generation));
            }
        }

        return small.Count > 1 ? small : []; // a lone small child keeps its own segment, as in LayOutChildren
    }

    /// <summary>A child of <paramref name="size"/> bytes is merged into "N small items" (FR-VIZ-02): its arc is below the minimum angle.</summary>
    private static bool IsSmall(long size, double scale, SunburstOptions options) => size * scale < options.MinAngle;

    /// <summary>A node's size on the chart; 0 — not drawn (see the class remarks).</summary>
    private static long SizeOf(in Node n, SizeMode mode)
    {
        if ((n.Flags & (NodeTraits.HardLinkDup | NodeTraits.Removed)) != NodeTraits.None
            || (mode == SizeMode.Logical && n.Flags.HasFlag(NodeTraits.Virtual)))
        {
            return 0;
        }

        return mode == SizeMode.Logical ? n.Logical : n.Allocated;
    }

    /// <summary>One run of <see cref="Build"/>.</summary>
    private sealed class Builder(FileTree tree, SizeMode mode, SunburstOptions options, CancellationToken cancellationToken)
    {
        private readonly List<SunburstSegment> _segments = [];
        private readonly List<(int Index, long Size)> _large = [];
        private int _branches;

        public SunburstLayout Run(NodeId focus, long focusSize, long version, SunburstColoring? coloring)
        {
            var root = new SunburstSegment(focus, NodeId.None, 0, 0, 360, focusSize, SegmentKind.Folder, -1, 1, NodeTraits.Directory, Name: null);
            List<int> ringStarts = [0];
            LayOutChildren(root, ring: 1);
            for (int ring = 2; ring <= options.Rings && _segments.Count > ringStarts[^1]; ring++)
            {
                ringStarts.Add(_segments.Count);
                LayOutRing(ringStarts[^2], ringStarts[^1], ring);
            }

            if (_segments.Count > ringStarts[^1])
            {
                ringStarts.Add(_segments.Count);
            }

            coloring?.Apply(tree, _segments, focus.Index, mode, cancellationToken);
            return new SunburstLayout(focus, focusSize, mode, version, options, [.. _segments], [.. ringStarts]) { HasColorKeys = coloring is not null };
        }

        /// <summary>Ring <paramref name="ring"/>: the children of the folders laid out in [<paramref name="parentsStart"/>, <paramref name="parentsEnd"/>).</summary>
        private void LayOutRing(int parentsStart, int parentsEnd, int ring)
        {
            for (int p = parentsStart; p < parentsEnd; p++)
            {
                var parent = _segments[p];
                if (parent.Kind == SegmentKind.Folder)
                {
                    LayOutChildren(parent, ring);
                }
            }
        }

        /// <summary>Divides the arc of <paramref name="parent"/> among its children (ring <paramref name="ring"/>).</summary>
        private void LayOutChildren(in SunburstSegment parent, int ring)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (parent.Size <= 0)
            {
                return;
            }

            double scale = parent.Sweep / parent.Size;
            _large.Clear();
            int smallCount = 0;
            long smallSize = 0;
            int lastSmall = -1;
            int visited = 0;
            for (int c = tree.NodeAt(parent.Node.Index).FirstChild; c >= 0; c = tree.NodeAt(c).NextSibling)
            {
                if ((++visited & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                ref Node n = ref tree.NodeAt(c);
                long size = SizeOf(in n, mode);
                if (size <= 0)
                {
                    continue;
                }

                if (!IsSmall(size, scale, options))
                {
                    _large.Add((c, size));
                }
                else
                {
                    smallCount++;
                    smallSize += size;
                    lastSmall = c;
                }
            }

            if (smallCount == 1)
            {
                // "1 small item" says less than the item itself.
                _large.Add((lastSmall, smallSize));
                smallCount = 0;
                smallSize = 0;
            }

            if (mode != tree.SortMode)
            {
                // Children are linked in the tree's sort-mode order; a stable sort keeps that order between equal sizes.
                var ordered = _large.OrderByDescending(static x => x.Size).ToArray();
                _large.Clear();
                _large.AddRange(ordered);
            }

            long done = 0;
            foreach (var (index, size) in _large)
            {
                Add(parent, ring, index, done, size, scale);
                done += size;
            }

            if (smallCount > 0)
            {
                var (start, sweep) = Arc(parent, done, smallSize, scale);
                _segments.Add(new SunburstSegment(NodeId.None, parent.Node, ring, start, sweep, smallSize, SegmentKind.SmallItems, parent.Branch, smallCount, NodeTraits.None, Name: null));
            }
        }

        private void Add(in SunburstSegment parent, int ring, int index, long done, long size, double scale)
        {
            ref Node n = ref tree.NodeAt(index);
            var kind = (n.Flags & (NodeTraits.Directory | NodeTraits.Virtual)) switch
            {
                NodeTraits.Directory => SegmentKind.Folder,
                NodeTraits.Virtual => SegmentKind.Unaccounted,
                _ => SegmentKind.File,
            };
            int branch = parent.Branch;
            if (ring == 1)
            {
                branch = kind == SegmentKind.Folder ? _branches++ : -1;
            }

            var (start, sweep) = Arc(parent, done, size, scale);
            var id = new NodeId(index, n.Generation);
            _segments.Add(new SunburstSegment(id, parent.Node, ring, start, sweep, size, kind, branch, 1, n.Flags, tree.GetName(id).ToString()));
        }

        /// <summary>The arc of a child of <paramref name="parent"/> after <paramref name="done"/> bytes of its siblings, kept inside the parent.</summary>
        private static (double Start, double Sweep) Arc(in SunburstSegment parent, long done, long size, double scale)
        {
            double start = parent.StartAngle + (done * scale);
            return (start, Math.Min(size * scale, parent.EndAngle - start));
        }
    }
}
