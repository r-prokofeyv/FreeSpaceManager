namespace FreeSpaceManager.Core.Model;

/// <summary>File filter for queries: extension id (<see cref="FileTree.GetExtensionId"/>) and FILE_ATTRIBUTE_*.</summary>
public delegate bool FileFilter(int extensionId, uint attributes);

public sealed partial class FileTree
{
    /// <summary>Number of extension ids (id 0 — no extension).</summary>
    public int ExtensionCount => _extensions.Count;

    /// <summary>Extension by id: lower case, no dot ("" for id 0).</summary>
    public string GetExtensionAt(int extensionId) => _extensions[extensionId];

    /// <summary>Extension id of the node (0 — none or a directory).</summary>
    public int GetExtensionId(NodeId id) => _nodes[Resolve(id)].ExtId;

    /// <summary>
    /// Size and count of files inside <paramref name="ancestor"/> (all levels) per extension id, separately for files with the
    /// <c>System</c> attribute (FR-LIST-03, FR-LIST-04). Skips the same nodes as <see cref="GetLargestFiles"/>. Read-only (FR-MODEL-01).
    /// </summary>
    public FileTotals GetFileTotals(NodeId ancestor, SizeMode mode, CancellationToken cancellationToken = default)
    {
        int start = Resolve(ancestor);
        var totals = new FileTotals(_extensions.Count);
        int end = _nodes.Count;

        // A child slot is always after its parent (ADR-016): one sequential pass marks the subtree — faster than a DFS
        // over scattered siblings (NFR-PERF-06).
        bool[] inside = System.Buffers.ArrayPool<bool>.Shared.Rent(end - start);
        try
        {
            inside[0] = true;
            for (int i = start + 1; i < end; i++)
            {
                if ((i & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                ref Node n = ref _nodes[i];
                int parent = n.Parent - start;
                bool within = parent >= 0 && inside[parent] && (n.Flags & NodeTraits.Removed) == 0;
                inside[i - start] = within;
                if (within && (n.Flags & (NodeTraits.Directory | NodeTraits.HardLinkDup | NodeTraits.Virtual)) == 0)
                {
                    totals.Add(n.ExtId, (n.Attributes & FileAttributeBits.System) != 0, mode == SizeMode.Logical ? n.Logical : n.Allocated);
                }
            }
        }
        finally
        {
            System.Buffers.ArrayPool<bool>.Shared.Return(inside);
        }

        return totals;
    }

    /// <summary>
    /// The <paramref name="count"/> largest files inside <paramref name="ancestor"/> (all levels), largest first (FR-LIST-02).
    /// Ties: lower slot index first. Skips directories, additional hard links (the size is counted at the owner)
    /// and the virtual "unaccounted" node; with <paramref name="filter"/> — also files it rejects (FR-LIST-03).
    /// </summary>
    /// <remarks>
    /// Read-only; the caller guarantees no concurrent mutation (single writer, FR-MODEL-01).
    /// When <paramref name="mode"/> matches <see cref="SortMode"/>, siblings are visited largest first,
    /// so subtrees smaller than the current N-th file are skipped (NFR-PERF-06).
    /// </remarks>
    public IReadOnlyList<NodeId> GetLargestFiles(NodeId ancestor, int count, SizeMode mode, CancellationToken cancellationToken = default) =>
        GetLargestFiles(ancestor, count, mode, null, cancellationToken);

    /// <inheritdoc cref="GetLargestFiles(NodeId, int, SizeMode, CancellationToken)"/>
    public IReadOnlyList<NodeId> GetLargestFiles(NodeId ancestor, int count, SizeMode mode, FileFilter? filter, CancellationToken cancellationToken = default)
    {
        int start = Resolve(ancestor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        return new LargestFilesSearch(this, count, mode, filter, cancellationToken).Run(start);
    }

    /// <summary>
    /// Path of <paramref name="id"/> below <paramref name="ancestor"/> without a leading separator
    /// ("" when they are the same node). Throws if <paramref name="ancestor"/> is not an ancestor.
    /// </summary>
    public string GetRelativePath(NodeId id, NodeId ancestor)
    {
        int index = Resolve(id);
        int stop = Resolve(ancestor);
        int length = 0;
        int i = index;
        for (; i >= 0 && i != stop; i = _nodes[i].Parent)
        {
            length += _nodes[i].NameLength + 1;
        }

        if (i != stop)
        {
            throw new ArgumentException($"Node {ancestor} is not an ancestor of {id}.", nameof(ancestor));
        }

        if (length == 0)
        {
            return string.Empty;
        }

        return string.Create(length - 1, (Tree: this, Index: index, Stop: stop), static (span, state) =>
        {
            var tree = state.Tree;
            int pos = span.Length;
            for (int k = state.Index; k != state.Stop; k = tree._nodes[k].Parent)
            {
                ref Node n = ref tree._nodes[k];
                var name = tree._names.Get(n.NameOffset, n.NameLength);
                pos -= name.Length;
                name.CopyTo(span[pos..]);
                if (pos > 0)
                {
                    span[--pos] = '\\';
                }
            }
        });
    }

    /// <summary>One run of <see cref="GetLargestFiles(NodeId, int, SizeMode, FileFilter?, CancellationToken)"/>.</summary>
    private sealed class LargestFilesSearch(FileTree tree, int count, SizeMode mode, FileFilter? filter, CancellationToken cancellationToken)
    {
        // Min-heap: the root is the smallest of the kept files (equal sizes — the higher index goes first).
        private readonly PriorityQueue<int, (long Size, int Index)> _heap = new(count + 1, SmallestFirst.Instance);
        private readonly Stack<int> _folders = new();
        private readonly bool _sorted = mode == tree.SortMode;
        private int _visited;

        public NodeId[] Run(int start)
        {
            _folders.Push(start);
            while (_folders.TryPop(out int folder))
            {
                VisitChildren(folder);
            }

            var result = new NodeId[_heap.Count];
            for (int i = result.Length - 1; i >= 0; i--)
            {
                int index = _heap.Dequeue();
                result[i] = new NodeId(index, tree._nodes[index].Generation);
            }

            return result;
        }

        private void VisitChildren(int folder)
        {
            for (int c = tree._nodes[folder].FirstChild; c >= 0; c = tree._nodes[c].NextSibling)
            {
                if ((++_visited & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                ref Node n = ref tree._nodes[c];
                long size = mode == SizeMode.Logical ? n.Logical : n.Allocated;
                if (!IsTooSmall(size))
                {
                    Visit(c, ref n, size);
                }
                else if (_sorted)
                {
                    break; // the remaining siblings are not larger
                }
            }
        }

        private bool IsTooSmall(long size) => _heap.Count == count && _heap.TryPeek(out _, out var min) && size < min.Size;

        private void Visit(int index, ref Node n, long size)
        {
            if ((n.Flags & NodeTraits.Directory) != 0)
            {
                _folders.Push(index);
            }
            else if ((n.Flags & (NodeTraits.HardLinkDup | NodeTraits.Virtual | NodeTraits.Removed)) == 0
                && (filter is null || filter(n.ExtId, n.Attributes)))
            {
                Keep(index, size);
            }
        }

        private void Keep(int index, long size)
        {
            if (_heap.Count < count)
            {
                _heap.Enqueue(index, (size, index));
            }
            else
            {
                _heap.EnqueueDequeue(index, (size, index));
            }
        }
    }

    private sealed class SmallestFirst : IComparer<(long Size, int Index)>
    {
        public static readonly SmallestFirst Instance = new();

        public int Compare((long Size, int Index) x, (long Size, int Index) y) =>
            x.Size != y.Size ? x.Size.CompareTo(y.Size) : y.Index.CompareTo(x.Index);
    }
}
