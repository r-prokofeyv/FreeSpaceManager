using System.Buffers;

namespace FreeSpaceManager.Core.Model;

/// <summary>
/// Компактная модель дерева файлов (03 §5.1): чанки структур <see cref="Node"/> + арена имён.
/// Инварианты: корень — слот 0; индекс ребёнка всегда больше индекса родителя;
/// слоты удалённых узлов не переиспользуются (ADR-016).
/// </summary>
/// <remarks>
/// Не потокобезопасна: один писатель (сканер под своей блокировкой, затем <c>ModelGate</c>).
/// Каждая мутация после <see cref="Complete"/> увеличивает <see cref="ModelVersion"/> (FR-MODEL-01).
/// Размер каталога — только агрегат детей (собственный AllocationSize каталога не учитывается).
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

    /// <param name="rootPath">Путь корня скана в отображаемой форме (например, <c>C:\</c>, <c>D:\Work</c>, <c>\\server\share</c>).</param>
    /// <param name="rootData">Данные корня; флаг <see cref="NodeTraits.Directory"/> ставится всегда.</param>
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

    /// <summary>Число слотов (включая освобождённые).</summary>
    public int SlotCount => _nodes.Count;

    /// <summary>Версия модели: растёт при каждой мутации (FR-MODEL-01).</summary>
    public long ModelVersion => Volatile.Read(ref _modelVersion);

    /// <summary>Учтены ли жёсткие ссылки (атрибуция выполнена в <see cref="Complete"/>).</summary>
    public bool HardLinksAttributed { get; private set; }

    /// <summary>Текущий порядок детей.</summary>
    public SizeMode SortMode { get; private set; }

    /// <summary>Виртуальный узел «Системное / неучтённое» или <see cref="NodeId.None"/>.</summary>
    public NodeId UnaccountedNode => _virtualIndex < 0 ? NodeId.None : new(_virtualIndex, _nodes[_virtualIndex].Generation);

    /// <summary>Символов в арене имён (оценка памяти).</summary>
    public long NameChars => _names.TotalChars;

    /// <summary>Добавляет ребёнка (построение дерева сканером). Новый ребёнок становится первым в списке детей.</summary>
    public NodeId AddChild(NodeId parent, ReadOnlySpan<char> name, in NodeData data)
    {
        int p = Resolve(parent);
        if ((_nodes[p].Flags & NodeTraits.Directory) == 0)
        {
            throw new InvalidOperationException("Parent is not a directory.");
        }

        if (name.IsEmpty)
        {
            throw new ArgumentException("Name is empty.", nameof(name));
        }

        return new NodeId(Append(p, name, data), 0);
    }

    /// <summary>Добавляет флаги узлу (например, <see cref="NodeTraits.Incomplete"/>).</summary>
    public void AddFlags(NodeId id, NodeTraits flags)
    {
        int index = Resolve(id);
        _nodes[index].Flags |= flags & ~NodeTraits.Removed;
    }

    /// <summary>Снимает флаги узла (например, <see cref="NodeTraits.Incomplete"/> после полного чтения каталога).</summary>
    public void RemoveFlags(NodeId id, NodeTraits flags)
    {
        int index = Resolve(id);
        _nodes[index].Flags &= ~(flags & ~NodeTraits.Removed);
    }

    /// <summary>
    /// Завершение построения: атрибуция жёстких ссылок (если <paramref name="attributeHardLinks"/>),
    /// агрегация снизу вверх, сортировка детей (03 §5.1).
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

    /// <summary>Пересортировать детей всех каталогов по размеру выбранного режима (FR-SCAN-08).</summary>
    public void SortChildren(SizeMode mode)
    {
        SortAll(mode);
        BumpVersion();
    }

    public bool IsValid(NodeId id) =>
        id.Index >= 0 && id.Index < _nodes.Count
        && _nodes[id.Index].Generation == id.Generation
        && (_nodes[id.Index].Flags & NodeTraits.Removed) == 0;

    /// <summary>Узел по индексу слота или <see cref="NodeId.None"/>, если слот освобождён.</summary>
    public NodeId GetIdAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _nodes.Count);
        ref Node n = ref _nodes[index];
        return (n.Flags & NodeTraits.Removed) != 0 ? NodeId.None : new NodeId(index, n.Generation);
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

    /// <summary>Расширение файла в нижнем регистре без точки ("" — нет или каталог).</summary>
    public string GetExtension(NodeId id) => _extensions[_nodes[Resolve(id)].ExtId];

    /// <summary>Полный путь по цепочке родителей.</summary>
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

    /// <summary>Дети в текущем порядке сортировки.</summary>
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

        bool isDir = (data.Flags & NodeTraits.Directory) != 0;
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

    /// <summary>Добавляет узел первым ребёнком <paramref name="parent"/>; агрегаты не трогает.</summary>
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

        string value = ext.ToString().ToLowerInvariant();
        id = _extensions.Count;
        _extensions.Add(value);
        _extensionIndex.Add(value, id);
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

    private static bool IsCounted(in Node n) => (n.Flags & (NodeTraits.HardLinkDup | NodeTraits.Removed)) == 0;

    /// <summary>Полная агрегация снизу вверх: O(n), опирается на инвариант «ребёнок после родителя».</summary>
    private void Aggregate()
    {
        int count = _nodes.Count;
        for (int i = 0; i < count; i++)
        {
            ref Node n = ref _nodes[i];
            if ((n.Flags & NodeTraits.Directory) != 0)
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
            if ((n.Flags & NodeTraits.Removed) != 0)
            {
                continue;
            }

            ref Node p = ref _nodes[n.Parent];
            if ((n.Flags & NodeTraits.Directory) != 0)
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

                if ((n.Flags & NodeTraits.Virtual) == 0)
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
                for (int c = _nodes[i].FirstChild; c >= 0; c = _nodes[c].NextSibling)
                {
                    if ((_nodes[c].Flags & NodeTraits.Directory) != 0)
                    {
                        stack.Push(c);
                    }
                }
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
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

    /// <summary>По убыванию размера, затем по имени (без учёта регистра, затем ordinal), затем по индексу.</summary>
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

    /// <summary>Перечисление детей без аллокаций.</summary>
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
