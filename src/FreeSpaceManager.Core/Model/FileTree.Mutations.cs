using System.Buffers;

namespace FreeSpaceManager.Core.Model;

/// <summary>Hard links (FR-SCAN-09) and model mutations (ARC-05).</summary>
public sealed partial class FileTree
{
    private readonly List<List<int>> _linkGroups = [];
    private readonly Dictionary<UInt128, int> _linkGroupByFileId = [];

    /// <summary>Number of hard link groups.</summary>
    public int HardLinkGroupCount => _linkGroups.Count;

    /// <summary>
    /// Registers a file with NumberOfLinks &gt; 1. The group key is FileId (the tree is a single volume:
    /// surrogate directories, including mount points, are not traversed).
    /// </summary>
    public void RegisterHardLink(NodeId file)
    {
        int index = Resolve(file);
        ref Node n = ref _nodes[index];
        if ((n.Flags & NodeTraits.Directory) != 0)
        {
            throw new InvalidOperationException("Directories cannot be hard links.");
        }

        if (n.LinkGroup < 0)
        {
            n.LinkGroup = GetOrCreateGroup(n.FileId);
            _linkGroups[n.LinkGroup].Add(index);
        }
    }

    /// <summary>
    /// The "owner" of the link group the node belongs to (the node with the minimal full path),
    /// or <see cref="NodeId.None"/> if the node is not in a group.
    /// </summary>
    public NodeId GetHardLinkOwner(NodeId file)
    {
        int group = _nodes[Resolve(file)].LinkGroup;
        if (group < 0)
        {
            return NodeId.None;
        }

        foreach (int member in _linkGroups[group])
        {
            if ((_nodes[member].Flags & NodeTraits.HardLinkDup) == 0)
            {
                return new NodeId(member, _nodes[member].Generation);
            }
        }

        return NodeId.None;
    }

    /// <summary>
    /// Removes a subtree: subtracts it from ancestor aggregates, frees the slots (generation++),
    /// and if needed passes "ownership" of a hard link group to another node.
    /// </summary>
    public RemovalResult RemoveSubtree(NodeId id)
    {
        Resolve(id);
        return RemoveSubtrees([id]);
    }

    /// <summary>
    /// Removes several subtrees at once (deletion, FR-ACT-09): nodes nested in other removed nodes and already invalid
    /// ids are skipped; ancestor aggregates are reduced, hard link groups are re-attributed, children of every changed
    /// folder are re-sorted, the model version grows once.
    /// </summary>
    /// <returns>How many subtrees were removed and how much the root total decreased (hard links counted once).</returns>
    public RemovalResult RemoveSubtrees(IReadOnlyList<NodeId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var top = TopmostSubtrees(ids);
        if (top.Count == 0)
        {
            return default;
        }

        ref Node root = ref _nodes[RootIndex];
        long logicalBefore = root.Logical;
        long allocatedBefore = root.Allocated;
        var affected = new HashSet<int>();
        var changed = new HashSet<int>();
        foreach (int index in top)
        {
            int parent = _nodes[index].Parent;
            RemoveInternal(index, affected);
            AddChain(parent, changed);
        }

        ReattributeGroups(affected, changed);
        int[] buffer = ArrayPool<int>.Shared.Rent(256);
        try
        {
            foreach (int folder in changed)
            {
                SortNode(folder, SortMode, ref buffer);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
        }

        BumpVersion();
        root = ref _nodes[RootIndex];
        return new RemovalResult(top.Count, logicalBefore - root.Logical, allocatedBefore - root.Allocated);
    }

    /// <summary>Slots of the valid <paramref name="ids"/> that are not nested in another of them.</summary>
    private List<int> TopmostSubtrees(IReadOnlyList<NodeId> ids)
    {
        var selected = new HashSet<int>();
        foreach (var id in ids)
        {
            if (!IsValid(id))
            {
                continue;
            }

            if (id.Index == RootIndex)
            {
                throw new InvalidOperationException("The root cannot be removed.");
            }

            selected.Add(id.Index);
        }

        var top = new List<int>(selected.Count);
        foreach (int index in selected)
        {
            bool nested = false;
            for (int p = _nodes[index].Parent; p >= 0 && !nested; p = _nodes[p].Parent)
            {
                nested = selected.Contains(p);
            }

            if (!nested)
            {
                top.Add(index);
            }
        }

        return top;
    }

    /// <summary>
    /// A descendant of <paramref name="ancestor"/> by a relative path ("a\b\c.txt", names case-insensitive),
    /// or <see cref="NodeId.None"/> if there is no such node.
    /// </summary>
    public NodeId FindDescendant(NodeId ancestor, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var node = ancestor;
        Resolve(node);
        foreach (var part in relativePath.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            var found = NodeId.None;
            foreach (var child in GetChildren(node))
            {
                if (GetName(child).Equals(part, StringComparison.OrdinalIgnoreCase))
                {
                    found = child;
                    break;
                }
            }

            if (found.IsNone)
            {
                return NodeId.None;
            }

            node = found;
        }

        return node;
    }

    /// <summary>
    /// Replaces the contents of directory <paramref name="target"/> with a rescan result
    /// (<paramref name="source"/> — a completed tree rooted at the same directory). The directory NodeId is kept,
    /// its children get new NodeIds; ancestor aggregates are recomputed (FR-SCAN-11).
    /// </summary>
    public void ReplaceSubtree(NodeId target, FileTree source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this))
        {
            throw new ArgumentException("Source must be a different tree.", nameof(source));
        }

        int t = Resolve(target);
        if ((_nodes[t].Flags & NodeTraits.Directory) == 0)
        {
            throw new InvalidOperationException("Target is not a directory.");
        }

        if (source.HardLinksAttributed != HardLinksAttributed)
        {
            throw new ArgumentException("Hard link accounting of the source differs from the tree.", nameof(source));
        }

        var affected = new HashSet<int>();
        for (int c = _nodes[t].FirstChild; c >= 0;)
        {
            int next = _nodes[c].NextSibling;
            RemoveInternal(c, affected);
            c = next;
        }

        ref Node sourceRoot = ref source._nodes[RootIndex];
        ref Node tn = ref _nodes[t];
        tn.Flags = (sourceRoot.Flags & ~(NodeTraits.Removed | NodeTraits.HardLinkDup)) | NodeTraits.Directory;
        tn.Attributes = sourceRoot.Attributes;
        tn.ReparseTag = sourceRoot.ReparseTag;
        tn.LastWrite = sourceRoot.LastWrite;
        tn.FileId = sourceRoot.FileId;

        CopyChildren(source, RootIndex, t, affected);
        AddToAncestors(t, sourceRoot.Logical, sourceRoot.Allocated, sourceRoot.FileCount, sourceRoot.DirCount);
        ReattributeGroups(affected);
        SortSubtree(t, SortMode);
        BumpVersion();
    }

    /// <summary>
    /// Sets the virtual node "System / unaccounted" under the root (FR-SCAN-10):
    /// "on disk" = <paramref name="bytes"/>, logical = 0, not included in file counters.
    /// When <paramref name="bytes"/> ≤ 0 the node is removed.
    /// </summary>
    public NodeId SetUnaccounted(long bytes)
    {
        if (_virtualIndex >= 0)
        {
            RemoveInternal(_virtualIndex, affectedGroups: null);
        }

        NodeId result = NodeId.None;
        if (bytes > 0)
        {
            var data = new NodeData(0, bytes, 0, 0, 0, UInt128.Zero, NodeTraits.Virtual);
            _virtualIndex = Append(RootIndex, "?", data);
            AddToAncestors(RootIndex, 0, bytes, 0, 0);
            result = new NodeId(_virtualIndex, 0);
            int[] buffer = new int[16];
            SortNode(RootIndex, SortMode, ref buffer);
        }

        BumpVersion();
        return result;
    }

    private int GetOrCreateGroup(UInt128 fileId)
    {
        if (!_linkGroupByFileId.TryGetValue(fileId, out int group))
        {
            group = _linkGroups.Count;
            _linkGroups.Add([]);
            _linkGroupByFileId.Add(fileId, group);
        }

        return group;
    }

    private void RemoveInternal(int index, HashSet<int>? affectedGroups)
    {
        ref Node n = ref _nodes[index];
        int parent = n.Parent;
        Unlink(parent, index);

        if ((n.Flags & NodeTraits.Directory) != 0)
        {
            AddToAncestors(parent, -n.Logical, -n.Allocated, -n.FileCount, -(n.DirCount + 1));
        }
        else
        {
            bool counted = IsCounted(n);
            AddToAncestors(
                parent,
                counted ? -n.Logical : 0,
                counted ? -n.Allocated : 0,
                (n.Flags & NodeTraits.Virtual) != 0 ? 0 : -1,
                0);
        }

        if (index == _virtualIndex)
        {
            _virtualIndex = -1;
        }

        var stack = new Stack<int>();
        stack.Push(index);
        while (stack.TryPop(out int i))
        {
            ref Node m = ref _nodes[i];
            for (int c = m.FirstChild; c >= 0; c = _nodes[c].NextSibling)
            {
                stack.Push(c);
            }

            if (m.LinkGroup >= 0)
            {
                _linkGroups[m.LinkGroup].Remove(i);
                affectedGroups?.Add(m.LinkGroup);
            }

            m.Flags |= NodeTraits.Removed;
            m.Generation++;
        }
    }

    private void Unlink(int parent, int index)
    {
        ref Node p = ref _nodes[parent];
        if (p.FirstChild == index)
        {
            p.FirstChild = _nodes[index].NextSibling;
        }
        else
        {
            int c = p.FirstChild;
            while (_nodes[c].NextSibling != index)
            {
                c = _nodes[c].NextSibling;
            }

            _nodes[c].NextSibling = _nodes[index].NextSibling;
        }

        _nodes[index].NextSibling = -1;
    }

    /// <summary>Copies the children of <paramref name="sourceIndex"/> from another tree under <paramref name="targetIndex"/>, preserving order and aggregates.</summary>
    private void CopyChildren(FileTree source, int sourceIndex, int targetIndex, HashSet<int> affected)
    {
        var stack = new Stack<(int Source, int Target)>();
        stack.Push((sourceIndex, targetIndex));
        var children = new List<int>();
        while (stack.TryPop(out var pair))
        {
            children.Clear();
            for (int c = source._nodes[pair.Source].FirstChild; c >= 0; c = source._nodes[c].NextSibling)
            {
                if ((source._nodes[c].Flags & NodeTraits.Virtual) == 0)
                {
                    children.Add(c);
                }
            }

            // Append puts the child first → add from the end to preserve the source order.
            for (int k = children.Count - 1; k >= 0; k--)
            {
                ref Node s = ref source._nodes[children[k]];
                var name = source._names.Get(s.NameOffset, s.NameLength);
                var data = new NodeData(s.Logical, s.Allocated, s.Attributes, s.ReparseTag, s.LastWrite, s.FileId, s.Flags & ~NodeTraits.HardLinkDup);
                int copy = Append(pair.Target, name, data);
                ref Node d = ref _nodes[copy];
                d.Flags |= s.Flags & NodeTraits.HardLinkDup;
                if ((s.Flags & NodeTraits.Directory) != 0)
                {
                    d.Logical = s.Logical;
                    d.Allocated = s.Allocated;
                    d.FileCount = s.FileCount;
                    d.DirCount = s.DirCount;
                    stack.Push((children[k], copy));
                }

                if (s.LinkGroup >= 0)
                {
                    d.LinkGroup = GetOrCreateGroup(d.FileId);
                    _linkGroups[d.LinkGroup].Add(copy);
                    affected.Add(d.LinkGroup);
                }
            }
        }
    }

    /// <summary>Attribution after the scan (before aggregation): the owner is the minimal path, the others are <see cref="NodeTraits.HardLinkDup"/>.</summary>
    private void AttributeAllHardLinkGroups()
    {
        foreach (var members in _linkGroups)
        {
            int owner = FindOwner(members);
            foreach (int m in members)
            {
                if (m == owner)
                {
                    _nodes[m].Flags &= ~NodeTraits.HardLinkDup;
                }
                else
                {
                    _nodes[m].Flags |= NodeTraits.HardLinkDup;
                }
            }
        }
    }

    /// <summary>
    /// Re-attribution of groups after a mutation, adjusting ancestor aggregates; folders whose aggregates changed
    /// are added to <paramref name="changed"/>.
    /// </summary>
    private void ReattributeGroups(HashSet<int> groups, HashSet<int>? changed = null)
    {
        if (!HardLinksAttributed)
        {
            return;
        }

        foreach (int g in groups)
        {
            var members = _linkGroups[g];
            if (members.Count == 0)
            {
                continue;
            }

            int owner = FindOwner(members);
            foreach (int m in members)
            {
                ref Node n = ref _nodes[m];
                bool shouldBeDup = m != owner;
                bool isDup = (n.Flags & NodeTraits.HardLinkDup) != 0;
                if (shouldBeDup == isDup)
                {
                    continue;
                }

                long sign = shouldBeDup ? -1 : 1;
                n.Flags ^= NodeTraits.HardLinkDup;
                AddToAncestors(n.Parent, sign * n.Logical, sign * n.Allocated, 0, 0);
                if (changed is not null)
                {
                    AddChain(n.Parent, changed);
                }
            }
        }
    }

    /// <summary>Adds the folder and all its ancestors (their aggregates changed — children must be re-sorted).</summary>
    private void AddChain(int folder, HashSet<int> changed)
    {
        while (folder >= 0 && changed.Add(folder))
        {
            folder = _nodes[folder].Parent;
        }
    }

    /// <summary>Deterministic choice: the minimal full path (case-insensitive ordinal, then ordinal).</summary>
    private int FindOwner(List<int> members)
    {
        if (members.Count == 1)
        {
            return members[0];
        }

        int best = -1;
        string? bestPath = null;
        foreach (int m in members)
        {
            string path = BuildPath(m);
            if (bestPath is null || ComparePaths(path, bestPath) < 0)
            {
                best = m;
                bestPath = path;
            }
        }

        return best;
    }

    internal static int ComparePaths(string a, string b)
    {
        int c = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        return c != 0 ? c : string.CompareOrdinal(a, b);
    }
}

/// <summary>Result of <see cref="FileTree.RemoveSubtrees"/>: removed subtrees and the decrease of the root totals.</summary>
/// <param name="Removed">Number of removed subtrees (nested and invalid ids are not counted).</param>
/// <param name="Logical">Logical size by which the root decreased.</param>
/// <param name="Allocated">"On disk" size by which the root decreased (0 for a file whose hard links remain, FR-ACT-09).</param>
public readonly record struct RemovalResult(int Removed, long Logical, long Allocated);
