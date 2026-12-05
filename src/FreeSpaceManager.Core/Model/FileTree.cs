using System.Buffers;

namespace FreeSpaceManager.Core.Model;

/// <summary>
/// Compact file tree model (ARC-05): chunks of <see cref="Node"/> structs + a name arena.
/// Invariants: the root is slot 0; a child index is always greater than its parent index;
/// slots of removed nodes are not reused (ADR-016).
/// </summary>
/// <remarks>
/// Not thread-safe: one writer (the scanner under its own lock, then <c>ModelGate</c>).
/// Every mutation after <see cref="Complete"/> increments <see cref="ModelVersion"/> (FR-MODEL-01).
/// A directory size is only the aggregate of its children (the directory's own AllocationSize is not counted).
/// </remarks>
public sealed partial class FileTree
{
    private const int RootIndex = 0;
    private const int MaxExtensionLength = 16;

    private readonly ChunkedList<Node> _nodes = new();
    private readonly NameArena _names = new();
    private readonly List<string> _extensions = [string.Empty];
    private readonly Dictionary<string, int> _extensionIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _extensionLookup;
    private readonly bool _rootEndsWithSeparator;
    private long _modelVersion;
    private int _virtualIndex = -1;

    /// <param name="rootPath">Scan root path in display form (for example, <c>C:\</c>, <c>D:\Work</c>, <c>\\server\share</c>).</param>
    /// <param name="rootData">Root data; the <see cref="NodeTraits.Directory"/> flag is always set.</param>
    public FileTree(string rootPath, NodeData rootData = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootPath);
        _extensionLookup = _extensionIndex.GetAlternateLookup<ReadOnlySpan<char>>();
        RootPath = rootPath;
        _rootEndsWithSeparator = rootPath[^1] is '\\' or '/';
        var node = CreateNode(-1, rootPath, rootData with { Flags = rootData.Flags | NodeTraits.Directory });
        _nodes.Add(node);
    }

    public string RootPath { get; }

    public NodeId Root => new(RootIndex, _nodes[RootIndex].Generation);

    /// <summary>Number of slots (including freed ones).</summary>
    public int SlotCount => _nodes.Count;

    /// <summary>Model version: grows on every mutation (FR-MODEL-01).</summary>
    public long ModelVersion => Volatile.Read(ref _modelVersion);

    /// <summary>Whether hard links are accounted for (attribution done in <see cref="Complete"/>).</summary>
    public bool HardLinksAttributed { get; private set; }

    /// <summary>Current child order.</summary>
    public SizeMode SortMode { get; private set; }

    /// <summary>Virtual node "System / unaccounted" or <see cref="NodeId.None"/>.</summary>
    public NodeId UnaccountedNode => _virtualIndex < 0 ? NodeId.None : new(_virtualIndex, _nodes[_virtualIndex].Generation);

    /// <summary>Characters in the name arena (memory estimate).</summary>
    public long NameChars => _names.TotalChars;

    /// <summary>Adds a child (tree building by the scanner). The new child becomes the first in the child list.</summary>
    public NodeId AddChild(NodeId parent, ReadOnlySpan<char> name, in NodeData data)
    {
        int p = Resolve(parent);
        if ((_nodes[p].Flags & NodeTraits.Directory) == NodeTraits.None)
        {
            throw new InvalidOperationException("Parent is not a directory.");
        }

        if (name.IsEmpty)
        {
            throw new ArgumentException("Name is empty.", nameof(name));
        }

        return new NodeId(Append(p, name, data), 0);
    }

    /// <summary>Adds flags to a node (for example, <see cref="NodeTraits.Incomplete"/>).</summary>
    public void AddFlags(NodeId id, NodeTraits flags)
    {
        int index = Resolve(id);
        _nodes[index].Flags |= flags & ~NodeTraits.Removed;
    }

    /// <summary>Clears node flags (for example, <see cref="NodeTraits.Incomplete"/> after the directory is fully read).</summary>
    public void RemoveFlags(NodeId id, NodeTraits flags)
    {
        int index = Resolve(id);
        _nodes[index].Flags &= ~(flags & ~NodeTraits.Removed);
    }

    /// <summary>
    /// Finishes building: hard link attribution (if <paramref name="attributeHardLinks"/>),
    /// bottom-up aggregation, child sorting (ARC-05).
    /// </summary>
    public void Complete(bool attributeHardLinks, SizeMode sortMode = SizeMode.Allocated)
    {
        HardLinksAttributed = attributeHardLinks;
        if (attributeHardLinks)
        {
            AttributeAllHardLinkGroups();
        }

        Aggregate();
        SortAll(sortMode);
        BumpVersion();
    }

    /// <summary>Re-sort the children of all directories by the size of the selected mode (FR-SCAN-08).</summary>
    public void SortChildren(SizeMode mode)
    {
        SortAll(mode);
        BumpVersion();
    }

    public bool IsValid(NodeId id) =>
        id.Index >= 0 && id.Index < _nodes.Count
        && _nodes[id.Index].Generation == id.Generation
        && (_nodes[id.Index].Flags & NodeTraits.Removed) == NodeTraits.None;

    /// <summary>Node by slot index, or <see cref="NodeId.None"/> if the slot is freed.</summary>
    public NodeId GetIdAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _nodes.Count);
        ref Node n = ref _nodes[index];
        return (n.Flags & NodeTraits.Removed) != NodeTraits.None ? NodeId.None : new NodeId(index, n.Generation);
    }

    public NodeInfo GetInfo(NodeId id)
    {
        int index = Resolve(id);
        ref Node n = ref _nodes[index];
        return new NodeInfo(
            id,
            n.Parent < 0 ? NodeId.None : new NodeId(n.Parent, _nodes[n.Parent].Generation),
            n.Logical,
            n.Allocated,
            n.FileCount,
            n.DirCount,
            n.Attributes,
            n.ReparseTag,
            n.LastWrite,
            n.FileId,
            n.Flags);
    }

    public NodeId GetParent(NodeId id)
    {
        int parent = _nodes[Resolve(id)].Parent;
        return parent < 0 ? NodeId.None : new NodeId(parent, _nodes[parent].Generation);
    }

    public ReadOnlySpan<char> GetName(NodeId id)
    {
        ref Node n = ref _nodes[Resolve(id)];
        return _names.Get(n.NameOffset, n.NameLength);
    }

    /// <summary>File extension in lower case without the dot ("" — none or a directory).</summary>
    public string GetExtension(NodeId id) => _extensions[_nodes[Resolve(id)].ExtId];

    /// <summary>Full path along the parent chain.</summary>
    public string GetFullPath(NodeId id) => BuildPath(Resolve(id));

    public int GetChildCount(NodeId id)
    {
        int count = 0;
        for (int c = _nodes[Resolve(id)].FirstChild; c >= 0; c = _nodes[c].NextSibling)
        {
            count++;
        }

        return count;
    }

    /// <summary>Children in the current sort order.</summary>
    public ChildEnumerable GetChildren(NodeId id) => new(this, _nodes[Resolve(id)].FirstChild);

    internal ref Node NodeAt(int index) => ref _nodes[index];

    private int Resolve(NodeId id)
    {
        if (!IsValid(id))
        {
            throw new ArgumentException($"Node {id} is not valid.", nameof(id));
        }

        return id.Index;
    }

    private void BumpVersion() => Interlocked.Increment(ref _modelVersion);

    private Node CreateNode(int parent, ReadOnlySpan<char> name, in NodeData data)
    {
        if (name.Length > ushort.MaxValue)
        {
            throw new ArgumentException("Name is too long.", nameof(name));
        }

        bool isDir = (data.Flags & NodeTraits.Directory) != NodeTraits.None;
        return new Node
        {
            Parent = parent,
            FirstChild = -1,
            NextSibling = -1,
            LinkGroup = -1,
            NameOffset = _names.Append(name),
            NameLength = (ushort)name.Length,
            Logical = isDir ? 0 : data.Logical,
            Allocated = isDir ? 0 : data.Allocated,
            Attributes = data.Attributes,
            ReparseTag = data.ReparseTag,
            LastWrite = data.LastWrite,
            FileId = data.FileId,
            Flags = data.Flags & ~(NodeTraits.Removed | NodeTraits.HardLinkDup),
            ExtId = isDir ? 0 : GetExtensionId(name),
        };
    }

    /// <summary>Adds the node as the first child of <paramref name="parent"/>; does not touch aggregates.</summary>
    private int Append(int parent, ReadOnlySpan<char> name, in NodeData data)
    {
        var node = CreateNode(parent, name, data);
        node.NextSibling = _nodes[parent].FirstChild;
        int index = _nodes.Add(node);
        _nodes[parent].FirstChild = index;
        return index;
    }

    private int GetExtensionId(ReadOnlySpan<char> name)
    {
        int dot = name.LastIndexOf('.');
        if (dot < 0 || dot == name.Length - 1)
        {
            return 0;
        }

        var ext = name[(dot + 1)..];
        if (ext.Length > MaxExtensionLength)
        {
            return 0;
        }

        if (_extensionLookup.TryGetValue(ext, out int id))
        {
            return id;
        }

#pragma warning disable CA1308 // Extensions are shown and matched in lower case (ARC-10).
        string value = ext.ToString().ToLowerInvariant();
#pragma warning restore CA1308
        // For a few characters (e.g. the Kelvin sign) the lower case is not OrdinalIgnoreCase-equal to the original,
        // so the value may already be there although the lookup above missed.
        if (!_extensionIndex.TryGetValue(value, out id))
        {
            id = _extensions.Count;
            _extensions.Add(value);
            _extensionIndex.Add(value, id);
        }

        // Such an original spelling becomes an alias, so its next files hit the lookup above; the index is lookup-only.
        _extensionLookup.TryAdd(ext, id);
        return id;
    }

    private string BuildPath(int index)
    {
        int length = 0;
        int separators = 0;
        for (int i = index; i >= 0; i = _nodes[i].Parent)
        {
            length += _nodes[i].NameLength;
            int parent = _nodes[i].Parent;
            if (parent >= 0 && !(parent == RootIndex && _rootEndsWithSeparator))
            {
                separators++;
            }
        }

        return string.Create(length + separators, (Tree: this, Index: index), static (span, state) =>
        {
            var tree = state.Tree;
            int pos = span.Length;
            int i = state.Index;
            while (true)
            {
                ref Node n = ref tree._nodes[i];
                var name = tree._names.Get(n.NameOffset, n.NameLength);
                pos -= name.Length;
                name.CopyTo(span[pos..]);
                int parent = n.Parent;
                if (parent < 0)
                {
                    break;
                }

                if (!(parent == RootIndex && tree._rootEndsWithSeparator))
                {
                    span[--pos] = '\\';
                }

                i = parent;
            }
        });
    }

    private static bool IsCounted(in Node n) => (n.Flags & (NodeTraits.HardLinkDup | NodeTraits.Removed)) == NodeTraits.None;

    /// <summary>Full bottom-up aggregation: O(n), relies on the "child after parent" invariant.</summary>
    private void Aggregate()
    {
        int count = _nodes.Count;
        for (int i = 0; i < count; i++)
        {
            ref Node n = ref _nodes[i];
            if ((n.Flags & NodeTraits.Directory) != NodeTraits.None)
            {
                n.Logical = 0;
                n.Allocated = 0;
                n.FileCount = 0;
                n.DirCount = 0;
            }
        }

        for (int i = count - 1; i > RootIndex; i--)
        {
            ref Node n = ref _nodes[i];
            if ((n.Flags & NodeTraits.Removed) != NodeTraits.None)
            {
                continue;
            }

            ref Node p = ref _nodes[n.Parent];
            if ((n.Flags & NodeTraits.Directory) != NodeTraits.None)
            {
                p.Logical += n.Logical;
                p.Allocated += n.Allocated;
                p.FileCount += n.FileCount;
                p.DirCount += n.DirCount + 1;
            }
            else
            {
                if (IsCounted(n))
                {
                    p.Logical += n.Logical;
                    p.Allocated += n.Allocated;
                }

                if ((n.Flags & NodeTraits.Virtual) == NodeTraits.None)
                {
                    p.FileCount++;
                }
            }
        }
    }

    private void AddToAncestors(int start, long logical, long allocated, int files, int dirs)
    {
        for (int i = start; i >= 0; i = _nodes[i].Parent)
        {
            ref Node n = ref _nodes[i];
            n.Logical += logical;
            n.Allocated += allocated;
            n.FileCount += files;
            n.DirCount += dirs;
        }
    }

    private void SortAll(SizeMode mode)
    {
        SortMode = mode;
        int[] buffer = ArrayPool<int>.Shared.Rent(256);
        try
        {
            for (int i = 0; i < _nodes.Count; i++)
            {
                SortNode(i, mode, ref buffer);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
        }
    }

    private void SortSubtree(int root, SizeMode mode)
    {
        int[] buffer = ArrayPool<int>.Shared.Rent(256);
        var stack = new Stack<int>();
        stack.Push(root);
        try
        {
            while (stack.TryPop(out int i))
            {
                SortNode(i, mode, ref buffer);
                PushChildFolders(i, stack);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
        }
    }

    private void PushChildFolders(int index, Stack<int> stack)
    {
        for (int c = _nodes[index].FirstChild; c >= 0; c = _nodes[c].NextSibling)
        {
            if ((_nodes[c].Flags & NodeTraits.Directory) != NodeTraits.None)
            {
                stack.Push(c);
            }
        }
    }

    private void SortNode(int index, SizeMode mode, ref int[] buffer)
    {
        ref Node n = ref _nodes[index];
        if ((n.Flags & (NodeTraits.Directory | NodeTraits.Removed)) != NodeTraits.Directory || n.FirstChild < 0 || _nodes[n.FirstChild].NextSibling < 0)
        {
            return;
        }

        int count = 0;
        for (int c = n.FirstChild; c >= 0; c = _nodes[c].NextSibling)
        {
            if (count == buffer.Length)
            {
                int[] bigger = ArrayPool<int>.Shared.Rent(buffer.Length * 2);
                buffer.AsSpan().CopyTo(bigger);
                ArrayPool<int>.Shared.Return(buffer);
                buffer = bigger;
            }

            buffer[count++] = c;
        }

        var span = buffer.AsSpan(0, count);
        span.Sort(new ChildComparer(this, mode));
        n.FirstChild = span[0];
        for (int k = 0; k < count - 1; k++)
        {
            _nodes[span[k]].NextSibling = span[k + 1];
        }

        _nodes[span[count - 1]].NextSibling = -1;
    }

    /// <summary>By size descending, then by name (case-insensitive, then ordinal), then by index.</summary>
    private readonly struct ChildComparer(FileTree tree, SizeMode mode) : IComparer<int>
    {
        public int Compare(int x, int y)
        {
            ref Node a = ref tree._nodes[x];
            ref Node b = ref tree._nodes[y];
            long sa = mode == SizeMode.Logical ? a.Logical : a.Allocated;
            long sb = mode == SizeMode.Logical ? b.Logical : b.Allocated;
            if (sa != sb)
            {
                return sa > sb ? -1 : 1;
            }

            var na = tree._names.Get(a.NameOffset, a.NameLength);
            var nb = tree._names.Get(b.NameOffset, b.NameLength);
            int c = na.CompareTo(nb, StringComparison.OrdinalIgnoreCase);
            if (c == 0)
            {
                c = na.CompareTo(nb, StringComparison.Ordinal);
            }

            return c != 0 ? c : x.CompareTo(y);
        }
    }

    /// <summary>Allocation-free enumeration of children.</summary>
    public readonly struct ChildEnumerable(FileTree tree, int first)
    {
        public ChildEnumerator GetEnumerator() => new(tree, first);
    }

    public struct ChildEnumerator(FileTree tree, int first)
    {
        private int _next = first;

        public NodeId Current { get; private set; }

        public bool MoveNext()
        {
            if (_next < 0)
            {
                return false;
            }

            ref Node n = ref tree._nodes[_next];
            Current = new NodeId(_next, n.Generation);
            _next = n.NextSibling;
            return true;
        }
    }
}
