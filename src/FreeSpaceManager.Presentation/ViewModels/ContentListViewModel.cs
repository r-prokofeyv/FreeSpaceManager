using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Столбец сортировки «Содержимого» (FR-LIST-01). «%» сортируется как размер.</summary>
public enum ContentSortColumn
{
    Size = 0,
    Name = 1,
    Files = 2,
    Modified = 3,
}

/// <summary>Строка «Содержимого» (FR-LIST-01): значок, имя, полоса доли, размер, %, файлов, дата изменения.</summary>
public sealed class ContentRowViewModel
{
    private readonly DisplayContext _display;
    private readonly long _focusSize;
    private string? _sizeText;
    private string? _percentText;
    private string? _filesText;
    private string? _modifiedText;

    internal ContentRowViewModel(FileTree tree, NodeId id, long focusSize, DisplayContext display, SizeModeSelector size)
    {
        _display = display;
        _focusSize = focusSize;
        Id = id;
        var info = tree.GetInfo(id);
        Flags = info.Flags;
        Name = NodeVisuals.Name(tree, id, info.Flags, display.Strings);
        Size = size(info);
        FileCount = info.IsDirectory ? info.FileCount : -1;
        LastWrite = info.LastWrite;
        Glyph = NodeVisuals.Glyph(info.Flags);
        Hint = NodeVisuals.Hint(info.Flags, display.Strings);
    }

    public NodeId Id { get; }

    /// <summary>Позиция в текущем списке (порядок выделения для действий — порядок списка).</summary>
    public int Index { get; internal set; }

    public NodeTraits Flags { get; }

    public bool IsDirectory => (Flags & NodeTraits.Directory) != 0;

    public string Name { get; }

    public string Glyph { get; }

    public string Hint { get; }

    public string ToolTip => Hint.Length == 0 ? Name : Name + Environment.NewLine + Hint;

    public long Size { get; }

    /// <summary>Файлов в папке; −1 у файла.</summary>
    public int FileCount { get; }

    public long LastWrite { get; }

    /// <summary>Доля от фокуса для полосы, 0…1.</summary>
    public double Fraction => DisplayFormat.Fraction(Size, _focusSize);

    /// <summary>Доля от фокуса, 0…100.</summary>
    public double Percent => Fraction * 100;

    public string SizeText => _sizeText ??= _display.Size(Size);

    public string PercentText => _percentText ??= DisplayFormat.Percent(Size, _focusSize, _display.Culture);

    public string FilesText => _filesText ??= FileCount < 0 ? string.Empty : _display.Strings.Format("Focus_FilesFormat", _display.Count(FileCount));

    public string ModifiedText => _modifiedText ??= DisplayFormat.ShortDate(LastWrite, _display.Culture);

    /// <summary>Имя элемента для UI Automation и Экранного диктора (NFR-A11Y-01): «имя, размер, %».</summary>
    public override string ToString() => Name + ", " + SizeText + ", " + PercentText;
}

/// <summary>
/// Список детей фокуса (FR-LIST-01). Строки строятся и сортируются в фоне; результат применяется, только если
/// за время расчёта не сменились фокус, сортировка и версия модели (FR-MODEL-01).
/// Двойной клик/Enter по папке — переход в неё; по файлу — «Открыть» (FR-ACT-01, ADR-018).
/// Выбор нескольких строк (Ctrl/Shift) — <see cref="SelectedRows"/>; сбрасывается при смене списка.
/// </summary>
public sealed partial class ContentListViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private readonly SizeModeSelector _size;
    private readonly Action<NodeId> _navigate;
    private readonly Func<NodeId, Task>? _open;
    private readonly Action<int, TimeSpan>? _applied;
    private FileTree _tree;
    private int _request;

    internal ContentListViewModel(
        FileTree tree,
        DisplayContext display,
        SizeModeSelector size,
        Action<NodeId> navigate,
        Action<int, TimeSpan>? applied = null,
        Func<NodeId, Task>? open = null)
    {
        _applied = applied;
        _open = open;
        _tree = tree;
        _display = display;
        _size = size;
        _navigate = navigate;
    }

    /// <summary>Строки (заменяются целиком: <see cref="List{T}"/> виртуализируется ListView без поэлементных событий).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ContentRowViewModel> Items { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeSortGlyph), nameof(NameSortGlyph), nameof(FilesSortGlyph), nameof(ModifiedSortGlyph))]
    public partial ContentSortColumn SortColumn { get; private set; } = ContentSortColumn.Size;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeSortGlyph), nameof(NameSortGlyph), nameof(FilesSortGlyph), nameof(ModifiedSortGlyph))]
    public partial bool SortDescending { get; private set; } = true;

    [ObservableProperty]
    public partial ContentRowViewModel? SelectedItem { get; set; }

    public NodeId Focus { get; private set; } = NodeId.None;

    /// <summary>Выбранные строки в порядке списка (множественный выбор, 04 §5: действия над выделением).</summary>
    public IReadOnlyList<ContentRowViewModel> SelectedRows { get; private set; } = [];

    /// <summary>Изменился <see cref="SelectedRows"/>.</summary>
    public event EventHandler? SelectedRowsChanged;

    /// <summary>
    /// Выбор пользователя диапазонами индексов текущего списка (<c>ListViewBase.SelectedRanges</c>): без перебора
    /// выбранных элементов через WinRT — «выделить всё» на десятках тысяч строк не задерживает UI (NFR-PERF-04).
    /// </summary>
    public void SetSelectedRanges(IEnumerable<(int First, int Last)> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        var items = Items;
        var rows = new List<ContentRowViewModel>();
        foreach (var (first, last) in ranges.OrderBy(r => r.First))
        {
            for (int i = Math.Max(0, first); i <= last && i < items.Count; i++)
            {
                rows.Add(items[i]);
            }
        }

        SetSelectedRows(rows);
    }

    /// <summary>Выбор пользователя из списка (поведение в App); строки не из текущего списка игнорируются.</summary>
    public void SetSelectedRows(IEnumerable<ContentRowViewModel> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var items = Items;
        List<ContentRowViewModel> selected = [.. rows.Where(r => r.Index < items.Count && ReferenceEquals(items[r.Index], r)).Distinct().OrderBy(r => r.Index)];
        if (selected.Count == 0 && SelectedRows.Count == 0)
        {
            return;
        }

        SelectedRows = selected;
        SelectedRowsChanged?.Invoke(this, EventArgs.Empty);
    }

    public string SizeSortGlyph => GlyphFor(ContentSortColumn.Size);

    public string NameSortGlyph => GlyphFor(ContentSortColumn.Name);

    public string FilesSortGlyph => GlyphFor(ContentSortColumn.Files);

    public string ModifiedSortGlyph => GlyphFor(ContentSortColumn.Modified);

    /// <summary>Показывает детей <paramref name="focus"/>.</summary>
    public Task LoadAsync(NodeId focus)
    {
        Focus = focus;
        return RefreshAsync();
    }

    /// <summary>Клик по заголовку: тот же столбец — сменить направление; другой — по умолчанию (размер, файлы, дата — по убыванию; имя — по возрастанию).</summary>
    public Task SortByAsync(ContentSortColumn column)
    {
        if (column == SortColumn)
        {
            SortDescending = !SortDescending;
        }
        else
        {
            SortColumn = column;
            SortDescending = column != ContentSortColumn.Name;
        }

        return RefreshAsync();
    }

    public async void SortBySize() => await SortByAsync(ContentSortColumn.Size);

    public async void SortByName() => await SortByAsync(ContentSortColumn.Name);

    public async void SortByFiles() => await SortByAsync(ContentSortColumn.Files);

    public async void SortByModified() => await SortByAsync(ContentSortColumn.Modified);

    /// <summary>Двойной клик / Enter (04 §6): папка → фокус; файл → «Открыть» (FR-ACT-01).</summary>
    public void Activate(ContentRowViewModel? row)
    {
        row ??= SelectedItem;
        if (row is null || !_tree.IsValid(row.Id))
        {
            return;
        }

        if (row.IsDirectory)
        {
            _navigate(row.Id);
        }
        else
        {
            LastActivation = _open?.Invoke(row.Id) ?? Task.CompletedTask;
        }
    }

    /// <summary>Последнее открытие файла (для тестов).</summary>
    internal Task LastActivation { get; private set; } = Task.CompletedTask;

    /// <summary>Двойной клик, Enter — активирует выбранную строку (команда для поведения списка в App).</summary>
    [RelayCommand]
    public void ActivateSelected() => Activate(null);

    /// <summary>Отбрасывание результата: незавершённые расчёты игнорируются, строки отпускаются.</summary>
    internal void Detach()
    {
        _request++;
        Focus = NodeId.None;
        Items = [];
        SelectedItem = null;
        ClearSelectedRows();
        _tree = ResultsViewModel.DetachedTree;
    }

    private async Task RefreshAsync()
    {
        int request = ++_request;
        var focus = Focus;
        var column = SortColumn;
        bool descending = SortDescending;
        long version = _tree.ModelVersion;
        if (!_tree.IsValid(focus))
        {
            Items = [];
            ClearSelectedRows();
            return;
        }

        var rows = await Task.Run(() => Build(focus, column, descending));
        if (request == _request && version == _tree.ModelVersion)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            Items = rows; // привязанный ListView получает новый источник синхронно — замер его стоимости в UI-потоке
            SelectedItem = null;
            ClearSelectedRows();
            _applied?.Invoke(rows.Count, System.Diagnostics.Stopwatch.GetElapsedTime(started));
        }
    }

    internal List<ContentRowViewModel> Build(NodeId focus, ContentSortColumn column, bool descending)
    {
        var focusInfo = _tree.GetInfo(focus);
        long focusSize = _size(focusInfo);
        var rows = new List<ContentRowViewModel>(Math.Min(focusInfo.FileCount + focusInfo.DirCount, 1 << 20));
        foreach (var child in _tree.GetChildren(focus))
        {
            rows.Add(new ContentRowViewModel(_tree, child, focusSize, _display, _size));
        }

        if (column == ContentSortColumn.Size && descending)
        {
            return Indexed(rows); // порядок модели: размер ↓, имя, индекс
        }

        var comparer = StringComparer.Create(_display.Culture, ignoreCase: true);
        Comparison<ContentRowViewModel> primary = column switch
        {
            ContentSortColumn.Name => (a, b) => comparer.Compare(a.Name, b.Name),
            ContentSortColumn.Files => (a, b) => a.FileCount.CompareTo(b.FileCount),
            ContentSortColumn.Modified => (a, b) => a.LastWrite.CompareTo(b.LastWrite),
            _ => (a, b) => a.Size.CompareTo(b.Size),
        };

        // Устойчивость: при равенстве — порядок модели (индекс в исходном списке).
        var indexed = rows.Select((row, index) => (row, index)).ToArray();
        Array.Sort(indexed, (x, y) =>
        {
            int c = primary(x.row, y.row);
            if (descending)
            {
                c = -c;
            }

            return c != 0 ? c : x.index.CompareTo(y.index);
        });
        return Indexed([.. indexed.Select(p => p.row)]);
    }

    private static List<ContentRowViewModel> Indexed(List<ContentRowViewModel> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            rows[i].Index = i;
        }

        return rows;
    }

    private void ClearSelectedRows()
    {
        if (SelectedRows.Count > 0)
        {
            SelectedRows = [];
            SelectedRowsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private string GlyphFor(ContentSortColumn column) =>
        column != SortColumn ? string.Empty : SortDescending ? "" : "";
}
