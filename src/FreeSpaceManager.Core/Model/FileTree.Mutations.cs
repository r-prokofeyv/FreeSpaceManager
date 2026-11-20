namespace FreeSpaceManager.Core.Model;

/// <summary>Жёсткие ссылки (FR-SCAN-09) и мутации модели (03 §5.1).</summary>
public sealed partial class FileTree
{
    private readonly List<List<int>> _linkGroups = [];
    private readonly Dictionary<UInt128, int> _linkGroupByFileId = [];

    /// <summary>Число групп жёстких ссылок.</summary>
    public int HardLinkGroupCount => _linkGroups.Count;

    /// <summary>
    /// Регистрирует файл с NumberOfLinks &gt; 1. Ключ группы — FileId (дерево — один том:
    /// каталоги-суррогаты, в том числе точки монтирования, не обходятся).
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
    /// «Владелец» группы ссылок, в которую входит узел (узел с минимальным полным путём),
    /// или <see cref="NodeId.None"/>, если узел не в группе.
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
    /// Удаляет поддерево: вычитает его из агрегатов предков, освобождает слоты (generation++),
    /// при необходимости передаёт «владение» группой жёстких ссылок другому узлу.
    /// </summary>
    public void RemoveSubtree(NodeId id)
    {
        int index = Resolve(id);
        if (index == RootIndex)
        {
            throw new InvalidOperationException("The root cannot be removed.");
        }

        var affected = new HashSet<int>();
        RemoveInternal(index, affected);
        ReattributeGroups(affected);
        BumpVersion();
    }

    /// <summary>
    /// Заменяет содержимое каталога <paramref name="target"/> результатом пересканирования
    /// (<paramref name="source"/> — завершённое дерево с корнем в том же каталоге). NodeId каталога сохраняется,
    /// его дети получают новые NodeId; агрегаты предков пересчитываются (FR-SCAN-11).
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
    /// Задаёт виртуальный узел «Системное / неучтённое» под корнем (FR-SCAN-10):
    /// «на диске» = <paramref name="bytes"/>, логический = 0, в счётчики файлов не входит.
    /// При <paramref name="bytes"/> ≤ 0 узел убирается.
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

    /// <summary>Копирует детей <paramref name="sourceIndex"/> из другого дерева под <paramref name="targetIndex"/> с сохранением порядка и агрегатов.</summary>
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

            // Append ставит ребёнка первым → добавляем с конца, чтобы сохранить порядок источника.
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

    /// <summary>Атрибуция после скана (до агрегации): владелец — минимальный путь, остальные — <see cref="NodeTraits.HardLinkDup"/>.</summary>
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

    /// <summary>Повторная атрибуция групп после мутации с корректировкой агрегатов предков.</summary>
    private void ReattributeGroups(HashSet<int> groups)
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
            }
        }
    }

    /// <summary>Детерминированный выбор: минимальный полный путь (ordinal без учёта регистра, затем ordinal).</summary>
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
