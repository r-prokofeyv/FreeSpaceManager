namespace FreeSpaceManager.Core.Model;

public sealed partial class FileTree
{
    /// <summary>
    /// The <paramref name="count"/> largest files inside <paramref name="ancestor"/> (all levels), largest first (FR-LIST-02).
    /// Ties: lower slot index first. Skips directories, additional hard links (the size is counted at the owner)
    /// and the virtual "unaccounted" node.
    /// </summary>
    /// <remarks>
    /// Read-only; the caller guarantees no concurrent mutation (single writer, FR-MODEL-01).
    /// When <paramref name="mode"/> matches <see cref="SortMode"/>, siblings are visited largest first,
    /// so subtrees smaller than the current N-th file are skipped (NFR-PERF-06).
    /// </remarks>
    public IReadOnlyList<NodeId> GetLargestFiles(NodeId ancestor, int count, SizeMode mode, CancellationToken cancellationToken = default)
    {
        int start = Resolve(ancestor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        // Min-heap: the root is the smallest of the kept files (equal sizes — the higher index goes first).
        var heap = new PriorityQueue<int, (long Size, int Index)>(count + 1, SmallestFirst.Instance);
        bool sorted = mode == SortMode;
        var stack = new Stack<int>();
        stack.Push(start);
        int visited = 0;

        while (stack.TryPop(out int dir))
        {
            for (int c = _nodes[dir].FirstChild; c >= 0; c = _nodes[c].NextSibling)
            {
                if ((++visited & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                ref Node n = ref _nodes[c];
                long size = mode == SizeMode.Logical ? n.Logical : n.Allocated;
                if (heap.Count == count && heap.TryPeek(out _, out var min) && size < min.Size)
                {
                    if (sorted)
                    {
                        break; // the remaining siblings are not larger
                    }

                    continue;
                }

                if ((n.Flags & NodeTraits.Directory) != 0)
                {
                    stack.Push(c);
                }
                else if ((n.Flags & (NodeTraits.HardLinkDup | NodeTraits.Virtual | NodeTraits.Removed)) == 0)
                {
                    if (heap.Count < count)
                    {
                        heap.Enqueue(c, (size, c));
                    }
                    else
                    {
                        heap.EnqueueDequeue(c, (size, c));
                    }
                }
            }
        }

        var result = new NodeId[heap.Count];
        for (int i = result.Length - 1; i >= 0; i--)
        {
            int index = heap.Dequeue();
            result[i] = new NodeId(index, _nodes[index].Generation);
        }

        return result;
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

    private sealed class SmallestFirst : IComparer<(long Size, int Index)>
    {
        public static readonly SmallestFirst Instance = new();

        public int Compare((long Size, int Index) x, (long Size, int Index) y) =>
            x.Size != y.Size ? x.Size.CompareTo(y.Size) : y.Index.CompareTo(x.Index);
    }
}
