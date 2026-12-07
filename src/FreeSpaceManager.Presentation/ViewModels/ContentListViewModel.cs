using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// List of the focus's children (FR-LIST-01). Rows are built and sorted in the background; the result is applied only if
/// the focus, sort order and model version did not change during the computation (FR-MODEL-01).
/// Double-click/Enter on a folder navigates into it; on a file — "Open" (FR-ACT-01, ADR-018).
/// Multiple row selection (Ctrl/Shift) — <see cref="SelectedRows"/>; reset when the list changes.
/// </summary>
public sealed partial class ContentListViewModel : ObservableObject, IRowSelection
{
    private readonly DisplayContext _display;
    private readonly SizeModeSelector _size;
    private readonly Action<NodeId> _navigate;
    private readonly Func<NodeId, Task>? _open;
    private readonly Action<int, TimeSpan>? _applied;
    private readonly Func<NodeId, IReadOnlyList<NodeId>>? _smallItems;
    private bool _filterRequested; // asked for; the chip (IsSmallItemsFilter) shows only once the filtered list is built
    private FileTree _tree;
    private int _request;
    private Task _builds = Task.CompletedTask;

    /// <param name="smallItems">The members of a folder's "N small items" on the chart (FR-VIZ-02); called in the background.</param>
    internal ContentListViewModel(
        FileTree tree,
        DisplayContext display,
        SizeModeSelector size,
        Action<NodeId> navigate,
        Action<int, TimeSpan>? applied = null,
        Func<NodeId, Task>? open = null,
        Func<NodeId, IReadOnlyList<NodeId>>? smallItems = null)
    {
        _applied = applied;
        _open = open;
        _smallItems = smallItems;
        _tree = tree;
        _display = display;
        _size = size;
        _navigate = navigate;
    }

    /// <summary>Rows (replaced as a whole: a <see cref="List{T}"/> is virtualized by ListView without per-item events).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText))]
    public partial IReadOnlyList<ContentRowViewModel> Items { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeSortGlyph), nameof(NameSortGlyph), nameof(FilesSortGlyph), nameof(ModifiedSortGlyph))]
    [NotifyPropertyChangedFor(nameof(SortGlyph), nameof(SortText))]
    public partial ContentSortColumn SortColumn { get; private set; } = ContentSortColumn.Size;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeSortGlyph), nameof(NameSortGlyph), nameof(FilesSortGlyph), nameof(ModifiedSortGlyph))]
    [NotifyPropertyChangedFor(nameof(SortGlyph))]
    public partial bool SortDescending { get; private set; } = true;

    [ObservableProperty]
    public partial ContentRowViewModel? SelectedItem { get; set; }

    public NodeId Focus { get; private set; } = NodeId.None;

    /// <summary>Selected rows in list order (multiple selection, UX-08: actions on the selection).</summary>
    public IReadOnlyList<ContentRowViewModel> SelectedRows { get; private set; } = [];

    /// <summary><see cref="SelectedRows"/> changed.</summary>
    public event EventHandler? SelectedRowsChanged;

    /// <summary>
    /// User selection as index ranges of the current list (<c>ListViewBase.SelectedRanges</c>): without enumerating
    /// selected items through WinRT — "select all" on tens of thousands of rows does not stall the UI (NFR-PERF-04).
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

    /// <summary>User selection from the list (behavior in App); rows not from the current list are ignored.</summary>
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

    /// <summary>"N items" above the list (UX-07).</summary>
    public string CountText => _display.Strings.Format("Content_CountFormat", _display.Count(Items.Count));

    /// <summary>Label of the sort menu: "By size" (UX-07); <see cref="SortGlyph"/> shows the direction.</summary>
    public string SortText => SortColumn switch
    {
        ContentSortColumn.Name => _display.Strings.GetString("Content_SortByName"),
        ContentSortColumn.Files => _display.Strings.GetString("Content_SortByFiles"),
        ContentSortColumn.Modified => _display.Strings.GetString("Content_SortByModified"),
        _ => _display.Strings.GetString("Content_SortBySize"),
    };

    public string SortGlyph => SortDescending ? "" : ""; // an arrow: the menu button has its own chevron

    public string SizeSortGlyph => GlyphFor(ContentSortColumn.Size);

    public string NameSortGlyph => GlyphFor(ContentSortColumn.Name);

    public string FilesSortGlyph => GlyphFor(ContentSortColumn.Files);

    public string ModifiedSortGlyph => GlyphFor(ContentSortColumn.Modified);

    /// <summary>
    /// Only the focus's "N small items" of the chart are listed (FR-VIZ-02, UX-06); the chip shows <see cref="FilterText"/>
    /// and removes the filter. Dropped when the focus changes, or when the focus has no such items.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSmallItemsFilter { get; private set; }

    /// <summary>Chip text: "N small items" ("" — no filter).</summary>
    [ObservableProperty]
    public partial string FilterText { get; private set; } = string.Empty;

    /// <summary>Shows the children of <paramref name="focus"/>; a new focus drops the small-items filter.</summary>
    public Task LoadAsync(NodeId focus)
    {
        if (focus != Focus)
        {
            DropFilter();
        }

        Focus = focus;
        return RefreshAsync();
    }

    /// <summary>A click on the chart's "N small items" of the focus (FR-VIZ-02); the chip appears with the filtered list.</summary>
    public Task ShowSmallItemsAsync()
    {
        _filterRequested = _smallItems is not null;
        return RefreshAsync();
    }

    /// <summary>The chip: all children again.</summary>
    [RelayCommand]
    public Task ClearFilterAsync()
    {
        if (!_filterRequested) // the chip is shown only while the filter is requested
        {
            return Task.CompletedTask;
        }

        DropFilter();
        return RefreshAsync();
    }

    private void DropFilter()
    {
        _filterRequested = false;
        IsSmallItemsFilter = false;
        FilterText = string.Empty;
    }

    /// <summary>Header click: same column — toggle direction; another one — default (size, files, date — descending; name — ascending).</summary>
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

    [RelayCommand]
    public Task SortBySizeAsync() => SortByAsync(ContentSortColumn.Size);

    [RelayCommand]
    public Task SortByNameAsync() => SortByAsync(ContentSortColumn.Name);

    [RelayCommand]
    public Task SortByFilesAsync() => SortByAsync(ContentSortColumn.Files);

    [RelayCommand]
    public Task SortByModifiedAsync() => SortByAsync(ContentSortColumn.Modified);

    /// <summary>Double-click / Enter (UX-09): folder → focus; file → "Open" (FR-ACT-01).</summary>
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

    /// <summary>
    /// Completes when no background row build reads the tree (ARC-04, single writer: the model is changed only after that).
    /// Superseded builds are awaited too: their result is ignored, but they still read the model.
    /// </summary>
    internal Task IdleAsync() => _builds;

    /// <summary>Last file open (for tests).</summary>
    internal Task LastActivation { get; private set; } = Task.CompletedTask;

    /// <summary>Double-click, Enter — activates the selected row (command for the list behavior in App).</summary>
    [RelayCommand]
    public void ActivateSelected() => Activate(row: null);

    /// <summary>Discarding the result: pending computations are ignored, rows are released.</summary>
    internal void Detach()
    {
        _request++;
        Focus = NodeId.None;
        DropFilter();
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
        var smallItems = _filterRequested ? _smallItems : null;
        long version = _tree.ModelVersion;
        if (!_tree.IsValid(focus))
        {
            Items = [];
            ClearSelectedRows();
            return;
        }

        var build = Task.Run(() =>
        {
            var only = smallItems?.Invoke(focus);
            if (only is { Count: 0 })
            {
                only = null; // the focus has no small items: the whole list
            }

            return (Rows: Build(focus, column, descending, only), Filtered: only is not null);
        });
        _builds = _builds.IsCompleted ? build : Task.WhenAll(_builds, build);
        var (rows, filtered) = await build;
        if (request == _request && version == _tree.ModelVersion)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            _filterRequested = filtered; // the focus has no small items: the request and the chip go, the list is whole
            IsSmallItemsFilter = filtered;
            FilterText = filtered ? ChartViewModel.SmallItemsText(_display, rows.Count) : string.Empty;
            Items = rows; // the bound ListView gets the new source synchronously — measurement of its cost on the UI thread
            SelectedItem = null;
            ClearSelectedRows();
            _applied?.Invoke(rows.Count, System.Diagnostics.Stopwatch.GetElapsedTime(started));
        }
    }

    /// <param name="only">Only these children (the chart's "N small items", FR-VIZ-02); <see langword="null"/> — all.</param>
    internal List<ContentRowViewModel> Build(NodeId focus, ContentSortColumn column, bool descending, IReadOnlyList<NodeId>? only = null)
    {
        var rows = CreateRows(focus, only);
        if (column == ContentSortColumn.Size && descending)
        {
            return Indexed(rows); // model order: size ↓, name, index
        }

        var comparer = StringComparer.Create(_display.Culture, ignoreCase: true);
        Comparison<ContentRowViewModel> primary = column switch
        {
            ContentSortColumn.Name => (a, b) => comparer.Compare(a.Name, b.Name),
            ContentSortColumn.Files => (a, b) => a.FileCount.CompareTo(b.FileCount),
            ContentSortColumn.Modified => (a, b) => a.LastWrite.CompareTo(b.LastWrite),
            _ => (a, b) => a.Size.CompareTo(b.Size),
        };

        // Stability: on ties — model order (index in the source list).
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

    /// <summary>Rows of the focus's children in model order, or only of <paramref name="only"/>.</summary>
    private List<ContentRowViewModel> CreateRows(NodeId focus, IReadOnlyList<NodeId>? only)
    {
        long focusSize = _size(_tree.GetInfo(focus));
        if (only is not null) // children of the focus, in the tree's order
        {
            return [.. only.Select(child => new ContentRowViewModel(_tree, child, focusSize, _display, _size))];
        }

        var rows = new List<ContentRowViewModel>(_tree.GetChildCount(focus));
        foreach (var child in _tree.GetChildren(focus))
        {
            rows.Add(new ContentRowViewModel(_tree, child, focusSize, _display, _size));
        }

        return rows;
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

    private string GlyphFor(ContentSortColumn column)
    {
        if (column != SortColumn)
        {
            return string.Empty;
        }

        return SortDescending ? "" : "";
    }
}
