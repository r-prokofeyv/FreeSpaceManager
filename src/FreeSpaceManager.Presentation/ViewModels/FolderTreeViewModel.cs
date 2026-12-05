using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Folder tree row (FR-LIST-05): indent, expansion, name, size, share-of-parent bar.</summary>
public sealed partial class TreeRowViewModel : ObservableObject
{
    /// <summary>Indent per level, DIP.</summary>
    public const double IndentStep = 16;

    private readonly DisplayContext _display;
    private FolderTreeViewModel? _owner;
    private readonly long _size;
    private string? _sizeText;

    internal TreeRowViewModel(FolderTreeViewModel owner, FileTree tree, NodeId id, int depth, long parentSize, DisplayContext display, SizeModeSelector size)
    {
        _owner = owner;
        _display = display;
        Id = id;
        Depth = depth;
        var info = tree.GetInfo(id);
        Name = depth == 0 ? tree.RootPath : NodeVisuals.Name(tree, id, info.Flags, display.Strings);
        _size = size(info);
        Fraction = depth == 0 ? 1 : DisplayFormat.Fraction(_size, parentSize);
        HasChildren = info.DirCount > 0;
        Glyph = NodeVisuals.Glyph(info.Flags);
        Hint = NodeVisuals.Hint(info.Flags, display.Strings);
    }

    public NodeId Id { get; }

    public int Depth { get; }

    public double Indent => Depth * IndentStep;

    public string Name { get; }

    public string Glyph { get; }

    /// <summary>Explanation (inaccessible, link, cloud) or an empty string.</summary>
    public string Hint { get; }

    /// <summary>Row tooltip: name and explanation.</summary>
    public string ToolTip => Hint.Length == 0 ? Name : Name + Environment.NewLine + Hint;

    public long Size => _size;

    public string SizeText => _sizeText ??= _display.Size(_size);

    /// <summary>Share of the parent's size, 0…1.</summary>
    public double Fraction { get; }

    /// <summary>Share for <c>ProgressBar</c>, 0…100.</summary>
    public double Percent => Fraction * 100;

    /// <summary>Has subfolders (can be expanded).</summary>
    public bool HasChildren { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChevronGlyph))]
    public partial bool IsExpanded { get; internal set; }

    /// <summary>▸ / ▾ (ChevronRight E76C / ChevronDown E70D); empty if there is nothing to expand.</summary>
    public string ChevronGlyph
    {
        get
        {
            if (!HasChildren)
            {
                return string.Empty;
            }

            return IsExpanded ? "" : "";
        }
    }

    /// <summary>For <c>Click</c> via x:Bind.</summary>
    public void Toggle() => _owner?.Toggle(this);

    /// <summary>
    /// Releases the tree model: XAML may hold on to rows (containers, CCW) even after the source changes,
    /// and a row would hold the whole scan result through its owner (leak of ~1 tree between scans, I2).
    /// </summary>
    internal void Detach() => _owner = null;

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01): "name, size".</summary>
    public override string ToString() => Name + ", " + SizeText;
}

/// <summary>Picks the node size by mode (FR-SCAN-08; in I2 — always "On disk").</summary>
internal delegate long SizeModeSelector(in NodeInfo info);

/// <summary>
/// Folder tree (FR-LIST-05): virtualized flat list with lazy expansion, children by descending size
/// (model order). Folders only; selecting a row sets the focus.
/// </summary>
public sealed partial class FolderTreeViewModel : ObservableObject
{
    private FileTree _tree;
    private readonly DisplayContext _display;
    private readonly SizeModeSelector _size;
    private readonly Action<NodeId> _focusRequested;
    private bool _syncing;

    internal FolderTreeViewModel(FileTree tree, DisplayContext display, SizeModeSelector size, Action<NodeId> focusRequested)
    {
        _tree = tree;
        _display = display;
        _size = size;
        _focusRequested = focusRequested;
        var root = new TreeRowViewModel(this, tree, tree.Root, 0, 0, display, size);
        Rows.Add(root);
        Expand(root);
        _syncing = true;
        SelectedRow = root; // the initial focus is set by the owner
        _syncing = false;
    }

    public RangeObservableCollection<TreeRowViewModel> Rows { get; } = [];

    /// <summary>Selected row (two-way binding); selection by the user sets the focus.</summary>
    [ObservableProperty]
    public partial TreeRowViewModel? SelectedRow { get; set; }

    partial void OnSelectedRowChanged(TreeRowViewModel? value)
    {
        if (!_syncing && value is not null)
        {
            _focusRequested(value.Id);
        }
    }

    /// <summary>→ — expand the selected folder (standard tree navigation).</summary>
    [RelayCommand]
    public void ExpandSelected()
    {
        if (SelectedRow is { } row)
        {
            Expand(row);
        }
    }

    /// <summary>← — collapse the selected folder or go to the parent.</summary>
    [RelayCommand]
    public void CollapseSelected()
    {
        if (SelectedRow is not { } row)
        {
            return;
        }

        if (row.IsExpanded)
        {
            Collapse(row);
            return;
        }

        int index = Rows.IndexOf(row);
        for (int i = index - 1; i >= 0; i--)
        {
            if (Rows[i].Depth < row.Depth)
            {
                SelectedRow = Rows[i];
                return;
            }
        }
    }

    public void Toggle(TreeRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.IsExpanded)
        {
            Collapse(row);
        }
        else
        {
            Expand(row);
        }
    }

    public void Expand(TreeRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.IsExpanded || !row.HasChildren)
        {
            return;
        }

        int index = Rows.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        var children = new List<TreeRowViewModel>();
        foreach (var child in _tree.GetChildren(row.Id))
        {
            var flags = _tree.GetInfo(child).Flags;
            if ((flags & (NodeTraits.Directory | NodeTraits.Virtual)) == NodeTraits.Directory)
            {
                children.Add(new TreeRowViewModel(this, _tree, child, row.Depth + 1, row.Size, _display, _size));
            }
        }

        row.IsExpanded = true;
        PreservingSelection(() => Rows.InsertRange(index + 1, children));
    }

    public void Collapse(TreeRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!row.IsExpanded)
        {
            return;
        }

        int index = Rows.IndexOf(row);
        int end = index + 1;
        while (end < Rows.Count && Rows[end].Depth > row.Depth)
        {
            end++;
        }

        row.IsExpanded = false;
        bool selectionInside = SelectedRow is { } s && s.Depth > row.Depth && IndexOf(s, index + 1, end) >= 0;
        PreservingSelection(() => Rows.RemoveRange(index + 1, end - index - 1));
        if (selectionInside)
        {
            SelectedRow = row; // focus moves to the collapsed folder
        }
    }

    /// <summary>Expands the node's ancestors and selects its row without requesting focus again (focus → tree sync).</summary>
    public TreeRowViewModel? Reveal(NodeId id)
    {
        if (!_tree.IsValid(id))
        {
            return null;
        }

        var chain = new Stack<NodeId>();
        for (var n = id; !n.IsNone; n = _tree.GetParent(n))
        {
            chain.Push(n);
        }

        TreeRowViewModel? row = null;
        int searchFrom = 0;
        while (chain.TryPop(out var next))
        {
            if (row is not null)
            {
                Expand(row);
            }

            row = null;
            for (int i = searchFrom; i < Rows.Count; i++)
            {
                if (Rows[i].Id == next)
                {
                    row = Rows[i];
                    searchFrom = i + 1;
                    break;
                }
            }

            if (row is null)
            {
                return null; // not a folder (file) — the tree shows folders only
            }
        }

        _syncing = true;
        try
        {
            SelectedRow = row;
        }
        finally
        {
            _syncing = false;
        }

        return row;
    }

    /// <summary>
    /// The model changed (deletion, FR-ACT-09): rows are rebuilt with current sizes and order, folders that were expanded
    /// and still exist stay expanded, <paramref name="select"/> is revealed without requesting focus.
    /// </summary>
    internal void Refresh(NodeId select)
    {
        var expanded = DetachRows();
        var rows = BuildRows(expanded);

        _syncing = true;
        try
        {
            SelectedRow = null;
            Rows.ReplaceAll(rows);
        }
        finally
        {
            _syncing = false;
        }

        Reveal(select);
    }

    /// <summary>Detaches the current rows and returns the folders that were expanded and still exist.</summary>
    private HashSet<NodeId> DetachRows()
    {
        var expanded = new HashSet<NodeId>();
        foreach (var row in Rows)
        {
            if (row.IsExpanded && _tree.IsValid(row.Id))
            {
                expanded.Add(row.Id);
            }

            row.Detach();
        }

        return expanded;
    }

    /// <summary>New rows in display order; the root and the folders in <paramref name="expanded"/> are open.</summary>
    private List<TreeRowViewModel> BuildRows(HashSet<NodeId> expanded)
    {
        var rows = new List<TreeRowViewModel>();
        var stack = new Stack<(NodeId Id, int Depth, long ParentSize)>();
        stack.Push((_tree.Root, 0, 0));
        var children = new List<NodeId>();
        while (stack.TryPop(out var next))
        {
            var row = new TreeRowViewModel(this, _tree, next.Id, next.Depth, next.ParentSize, _display, _size);
            rows.Add(row);
            if (!row.HasChildren || !(next.Depth == 0 || expanded.Contains(next.Id)))
            {
                continue;
            }

            row.IsExpanded = true;
            children.Clear();
            foreach (var child in _tree.GetChildren(next.Id))
            {
                if ((_tree.GetInfo(child).Flags & (NodeTraits.Directory | NodeTraits.Virtual)) == NodeTraits.Directory)
                {
                    children.Add(child);
                }
            }

            for (int i = children.Count - 1; i >= 0; i--)
            {
                stack.Push((children[i], next.Depth + 1, row.Size));
            }
        }

        return rows;
    }

    /// <summary>Discarding the result: rows release the model, the list and selection are cleared.</summary>
    internal void Detach()
    {
        foreach (var row in Rows)
        {
            row.Detach();
        }

        _syncing = true;
        SelectedRow = null;
        Rows.ReplaceAll([]);
        _tree = ResultsViewModel.DetachedTree;
    }

    private int IndexOf(TreeRowViewModel row, int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            if (ReferenceEquals(Rows[i], row))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// After Reset (large batch) ListView clears the selection and writes <see langword="null"/> to the binding —
    /// we ignore it and restore the selected row.
    /// </summary>
    private void PreservingSelection(Action change)
    {
        var selected = SelectedRow;
        _syncing = true;
        try
        {
            change();
            if (selected is not null && Rows.Contains(selected))
            {
                SelectedRow = null;
                SelectedRow = selected;
            }
        }
        finally
        {
            _syncing = false;
        }
    }
}
