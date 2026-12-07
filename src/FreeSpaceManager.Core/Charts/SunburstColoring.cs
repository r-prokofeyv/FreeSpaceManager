using System.Buffers;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// What the "by type" and "by age" color keys need (FR-VIZ-05): the tree's extension → category map
/// (<see cref="FileCategoryClassifier.MapExtensions"/>) and "now" as FILETIME (UTC).
/// </summary>
public sealed class SunburstColoring
{
    public SunburstColoring(FileCategory[] categories, long now)
    {
        ArgumentNullException.ThrowIfNull(categories);
        Categories = categories;
        Now = now;
    }

    public long Now { get; }

    internal FileCategory[] Categories { get; }

    /// <summary>
    /// Sets <see cref="SunburstSegment.Category"/> and <see cref="SunburstSegment.AgeStep"/> of the file and folder
    /// <paramref name="segments"/> of a layout of the folder at slot <paramref name="focus"/>. Read-only (FR-MODEL-01).
    /// </summary>
    internal void Apply(FileTree tree, List<SunburstSegment> segments, int focus, SizeMode mode, CancellationToken cancellationToken)
    {
        var totals = new Totals(this, tree, segments, mode);
        totals.Collect(focus, cancellationToken);
        totals.AddUp();
        totals.Assign();
    }

    /// <summary>
    /// Bytes per category and the newest file of every folder segment. One sequential pass over the slots after the focus
    /// (a child slot is always after its parent, ADR-016) adds every file to its nearest ancestor that has a segment; then
    /// folder totals are added up the segment chain. Skips what the layout skips: additional hard links, the unaccounted
    /// node, removed nodes.
    /// </summary>
    private sealed class Totals
    {
        private const int Outside = -2; // not in the focus subtree
        private const int NoSegment = -1; // inside, with no folder segment between it and the focus

        private static readonly int CategoryCount = Enum.GetValues<FileCategory>().Length;

        private readonly SunburstColoring _coloring;
        private readonly FileTree _tree;
        private readonly List<SunburstSegment> _segments;
        private readonly SizeMode _mode;
        private readonly Dictionary<int, int> _folderSegment = []; // slot → segment index
        private readonly (int Slot, int Segment)[] _tracked; // folder segments by ascending slot: the pass meets them in order
        private readonly long[] _sizes; // per segment: bytes per category
        private readonly long[] _newest; // per segment: newest file write time
        private int _next; // the next entry of _tracked the pass can meet

        public Totals(SunburstColoring coloring, FileTree tree, List<SunburstSegment> segments, SizeMode mode)
        {
            _coloring = coloring;
            _tree = tree;
            _segments = segments;
            _mode = mode;
            _sizes = new long[segments.Count * CategoryCount];
            _newest = new long[segments.Count];
            for (int s = 0; s < segments.Count; s++)
            {
                if (segments[s].Kind == SegmentKind.Folder)
                {
                    _folderSegment[segments[s].Node.Index] = s;
                }
            }

            _tracked = [.. _folderSegment.Select(static x => (x.Key, x.Value)).Order()];
        }

        public void Collect(int focus, CancellationToken cancellationToken)
        {
            if (_tracked.Length == 0)
            {
                return; // no folder segment to total: file segments take their own node's keys
            }

            int end = _tree.SlotCount;
            int[] owner = ArrayPool<int>.Shared.Rent(end - focus);
            try
            {
                owner[0] = NoSegment;
                for (int i = focus + 1; i < end; i++)
                {
                    if ((i & 0xFFFF) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    owner[i - focus] = Visit(i, owner, focus);
                }
            }
            finally
            {
                ArrayPool<int>.Shared.Return(owner);
            }
        }

        /// <summary>Adds slot <paramref name="i"/> if it is a file; returns the segment its children add to.</summary>
        private int Visit(int i, int[] owner, int focus)
        {
            ref Node n = ref _tree.NodeAt(i);
            int parent = n.Parent - focus;
            if (parent < 0 || n.Flags.HasFlag(NodeTraits.Removed) || owner[parent] == Outside)
            {
                return Outside;
            }

            int above = owner[parent];
            if (n.Flags.HasFlag(NodeTraits.Directory))
            {
                return SegmentOf(i, above);
            }

            if (above >= 0 && (n.Flags & (NodeTraits.HardLinkDup | NodeTraits.Virtual)) == NodeTraits.None)
            {
                var category = FileCategoryClassifier.Classify(_coloring.Categories, n.ExtId, n.Attributes);
                _sizes[(above * CategoryCount) + (int)category] += _mode == SizeMode.Logical ? n.Logical : n.Allocated;
                _newest[above] = Math.Max(_newest[above], n.LastWrite);
            }

            return above;
        }

        /// <summary>The folder at slot <paramref name="slot"/>: its own segment, or <paramref name="above"/> if it has none. Slots come in ascending order.</summary>
        private int SegmentOf(int slot, int above)
        {
            while (_next < _tracked.Length && _tracked[_next].Slot < slot)
            {
                _next++;
            }

            return _next < _tracked.Length && _tracked[_next].Slot == slot ? _tracked[_next].Segment : above;
        }

        /// <summary>Segments go ring by ring: a folder's totals are complete before they are added to its parent's.</summary>
        public void AddUp()
        {
            for (int s = _segments.Count - 1; s >= 0; s--)
            {
                if (_segments[s].Kind != SegmentKind.Folder || !_folderSegment.TryGetValue(_segments[s].Parent.Index, out int p))
                {
                    continue; // ring 1: the parent is the focus
                }

                for (int c = 0; c < CategoryCount; c++)
                {
                    _sizes[(p * CategoryCount) + c] += _sizes[(s * CategoryCount) + c];
                }

                _newest[p] = Math.Max(_newest[p], _newest[s]);
            }
        }

        public void Assign()
        {
            for (int s = 0; s < _segments.Count; s++)
            {
                var segment = _segments[s];
                if (segment.Kind == SegmentKind.Folder)
                {
                    long lastWrite = _newest[s] > 0 ? _newest[s] : _tree.NodeAt(segment.Node.Index).LastWrite; // no files: its own date
                    _segments[s] = segment with { Category = Largest(_sizes.AsSpan(s * CategoryCount, CategoryCount)), AgeStep = AgeScale.Step(lastWrite, _coloring.Now) };
                }
                else if (segment.Kind == SegmentKind.File)
                {
                    ref Node n = ref _tree.NodeAt(segment.Node.Index);
                    _segments[s] = segment with
                    {
                        Category = FileCategoryClassifier.Classify(_coloring.Categories, n.ExtId, n.Attributes),
                        AgeStep = AgeScale.Step(n.LastWrite, _coloring.Now),
                    };
                }
            }
        }

        /// <summary>The category with the most bytes (ties — the lower one); <see langword="null"/> — no bytes.</summary>
        private static FileCategory? Largest(ReadOnlySpan<long> sizes)
        {
            int best = -1;
            for (int c = 0; c < sizes.Length; c++)
            {
                if (sizes[c] > 0 && (best < 0 || sizes[c] > sizes[best]))
                {
                    best = c;
                }
            }

            return best < 0 ? null : (FileCategory)best;
        }
    }
}
