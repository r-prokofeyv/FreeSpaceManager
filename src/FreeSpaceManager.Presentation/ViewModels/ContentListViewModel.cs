using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>"Contents" sort column (FR-LIST-01). "%" sorts as size.</summary>
public enum ContentSortColumn
{
    Size = 0,
    Name = 1,
    Files = 2,
    Modified = 3,
}

/// <summary>"Contents" row (FR-LIST-01): icon, name, share bar, size, %, files, modified date.</summary>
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

    /// <summary>Position in the current list (selection order for actions is the list order).</summary>
    public int Index { get; internal set; }

    public NodeTraits Flags { get; }

    public bool IsDirectory => (Flags & NodeTraits.Directory) != 0;

    public string Name { get; }

    public string Glyph { get; }

    public string Hint { get; }

    public string ToolTip => Hint.Length == 0 ? Name : Name + Environment.NewLine + Hint;

    public long Size { get; }

    /// <summary>Files in the folder; −1 for a file.</summary>
    public int FileCount { get; }

    public long LastWrite { get; }

    /// <summary>Share of the focus for the bar, 0…1.</summary>
    public double Fraction => DisplayFormat.Fraction(Size, _focusSize);

    /// <summary>Share of the focus, 0…100.</summary>
    public double Percent => Fraction * 100;

    public string SizeText => _sizeText ??= _display.Size(Size);

    public string PercentText => _percentText ??= DisplayFormat.Percent(Size, _focusSize, _display.Culture);

    public string FilesText => _filesText ??= FileCount < 0 ? string.Empty : _display.Strings.Format("Focus_FilesFormat", _display.Count(FileCount));

    public string ModifiedText => _modifiedText ??= DisplayFormat.ShortDate(LastWrite, _display.Culture);

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01): "name, size, %".</summary>
    public override string ToString() => Name + ", " + SizeText + ", " + PercentText;
}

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
    private FileTree _tree;
    private int _request;
    private Task _builds = Task.CompletedTask;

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

    /// <summary>Rows (replaced as a whole: a <see cref="List{T}"/> is virtualized by ListView without per-item events).</summary>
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

    public string SizeSortGlyph => GlyphFor(ContentSortColumn.Size);

    public string NameSortGlyph => GlyphFor(ContentSortColumn.Name);

    public string FilesSortGlyph => GlyphFor(ContentSortColumn.Files);

    public string ModifiedSortGlyph => GlyphFor(ContentSortColumn.Modified);

    /// <summary>Shows the children of <paramref name="focus"/>.</summary>
    public Task LoadAsync(NodeId focus)
    {
        Focus = focus;
        return RefreshAsync();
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
    public void ActivateSelected() => Activate(null);

    /// <summary>Discarding the result: pending computations are ignored, rows are released.</summary>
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

        var build = Task.Run(() => Build(focus, column, descending));
        _builds = _builds.IsCompleted ? build : Task.WhenAll(_builds, build);
        var rows = await build;
        if (request == _request && version == _tree.ModelVersion)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            Items = rows; // the bound ListView gets the new source synchronously — measurement of its cost on the UI thread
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
