using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Строка дерева папок (FR-LIST-05): отступ, раскрытие, имя, размер, полоса доли от родителя.</summary>
public sealed partial class TreeRowViewModel : ObservableObject
{
    /// <summary>Отступ на уровень, DIP.</summary>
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

    /// <summary>Пояснение (недоступна, ссылка, облако) или пустая строка.</summary>
    public string Hint { get; }

    /// <summary>Подсказка строки: имя и пояснение.</summary>
    public string ToolTip => Hint.Length == 0 ? Name : Name + Environment.NewLine + Hint;

    public long Size => _size;

    public string SizeText => _sizeText ??= _display.Size(_size);

    /// <summary>Доля от размера родителя, 0…1.</summary>
    public double Fraction { get; }

    /// <summary>Доля для <c>ProgressBar</c>, 0…100.</summary>
    public double Percent => Fraction * 100;

    /// <summary>Есть подпапки (можно раскрыть).</summary>
    public bool HasChildren { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChevronGlyph))]
    public partial bool IsExpanded { get; internal set; }

    /// <summary>▸ / ▾ (ChevronRight E76C / ChevronDown E70D); пусто, если раскрывать нечего.</summary>
    public string ChevronGlyph => !HasChildren ? string.Empty : IsExpanded ? "" : "";

    /// <summary>Для <c>Click</c> через x:Bind.</summary>
    public void Toggle() => _owner?.Toggle(this);

    /// <summary>
    /// Отпускает модель дерева: XAML может удерживать строки (контейнеры, CCW) и после смены источника,
    /// а строка через владельца держала бы весь результат скана (утечка ~1 дерева между сканами, I2).
    /// </summary>
    internal void Detach() => _owner = null;

    /// <summary>Имя элемента для UI Automation и Экранного диктора (NFR-A11Y-01): «имя, размер».</summary>
    public override string ToString() => Name + ", " + SizeText;
}

/// <summary>Выбор размера узла по режиму (FR-SCAN-08; в I2 — всегда «На диске»).</summary>
internal delegate long SizeModeSelector(in NodeInfo info);

/// <summary>
/// Дерево папок (FR-LIST-05): виртуализированный плоский список с ленивым раскрытием, дети по убыванию размера
/// (порядок модели). Только папки; выбор строки задаёт фокус.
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
        SelectedRow = root; // начальный фокус задаёт владелец
        _syncing = false;
    }

    public RangeObservableCollection<TreeRowViewModel> Rows { get; } = [];

    /// <summary>Выбранная строка (двусторонняя привязка); выбор пользователем задаёт фокус.</summary>
    [ObservableProperty]
    public partial TreeRowViewModel? SelectedRow { get; set; }

    partial void OnSelectedRowChanged(TreeRowViewModel? value)
    {
        if (!_syncing && value is not null)
        {
            _focusRequested(value.Id);
        }
    }

    /// <summary>→ — раскрыть выбранную папку (стандартная навигация дерева).</summary>
    [RelayCommand]
    public void ExpandSelected()
    {
        if (SelectedRow is { } row)
        {
            Expand(row);
        }
    }

    /// <summary>← — свернуть выбранную папку или перейти к родителю.</summary>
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
            SelectedRow = row; // фокус переходит на свёрнутую папку
        }
    }

    /// <summary>Раскрывает предков узла и выделяет его строку без повторного запроса фокуса (синхронизация фокус → дерево).</summary>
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
                return null; // не папка (файл) — дерево показывает только папки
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

    /// <summary>Отбрасывание результата: строки отпускают модель, список и выбор очищаются.</summary>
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
    /// После Reset (крупный пакет) ListView сбрасывает выделение и пишет <see langword="null"/> в привязку —
    /// игнорируем это и восстанавливаем выбранную строку.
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
