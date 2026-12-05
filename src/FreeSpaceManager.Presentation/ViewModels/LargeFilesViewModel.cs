using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>"Large files" sort column (FR-LIST-02, UX-07).</summary>
public enum LargeFileSortColumn
{
    Size = 0,
    Name = 1,
    Path = 2,
    Type = 3,
    Modified = 4,
}

/// <summary>
/// "Large files" row (FR-LIST-02, UX-07): name, size, folder relative to the focus, type, modified date.
/// No <c>required</c>/<c>init</c> members: the XAML compiler generates setters for TableView rows (ADR-009).
/// </summary>
public sealed class LargeFileRowViewModel
{
    private readonly DisplayContext _display;
    private string? _sizeText;
    private string? _modifiedText;

    internal LargeFileRowViewModel(FileTree tree, NodeId id, NodeId focus, SizeMode mode, DisplayContext display, FileCategory[] categories)
    {
        _display = display;
        Id = id;
        var info = tree.GetInfo(id);
        Flags = info.Flags;
        Name = NodeVisuals.Name(tree, id, info.Flags, display.Strings);
        Glyph = NodeVisuals.Glyph(info.Flags);
        Size = info.Size(mode);
        LastWrite = info.LastWrite;
        Path = tree.GetRelativePath(info.Parent, focus);
        Category = FileCategoryClassifier.Classify(categories, tree.GetExtensionId(id), info.Attributes);
        Type = CategoriesViewModel.DisplayName(Category, display);
    }

    public NodeId Id { get; }

    /// <summary>Position in the shown list (selection order for actions is the list order).</summary>
    public int Index { get; internal set; }

    public NodeTraits Flags { get; }

    public string Name { get; }

    public string Glyph { get; }

    public long Size { get; }

    /// <summary>Folder of the file relative to the focus ("" — directly in the focus).</summary>
    public string Path { get; }

    public FileCategory Category { get; }

    /// <summary>Category name (FR-LIST-03).</summary>
    public string Type { get; }

    public long LastWrite { get; }

    public string SizeText => _sizeText ??= _display.Size(Size);

    public string ModifiedText => _modifiedText ??= DisplayFormat.ShortDate(LastWrite, _display.Culture);

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01): "name, size, folder".</summary>
    public override string ToString() => Path.Length == 0 ? Name + ", " + SizeText : Name + ", " + SizeText + ", " + Path;
}

/// <summary>
/// The largest files inside the focus, all levels (FR-LIST-02, UX-07). The list is built in the background and cancelled
/// when the focus changes; the result is applied only if the focus and the model version did not change (FR-MODEL-01).
/// While the tab is hidden nothing is computed: the list is rebuilt when it is shown. Sorting and the "at least N MB"
/// filter work on the built list (it already holds the largest files, so the filter loses nothing).
/// Double-click/Enter — "Open" (FR-ACT-01, ADR-018); multiple selection — <see cref="SelectedRows"/>.
/// </summary>
public sealed partial class LargeFilesViewModel : ObservableObject, IRowSelection, ITableSort
{
    /// <summary>List size (FR-LIST-02: default 1000; the setting comes with the settings window).</summary>
    public const int MaxFiles = 1000;

    private readonly DisplayContext _display;
    private readonly FileCategoryClassifier _classifier;
    private readonly SizeMode _mode;
    private readonly Func<NodeId, Task>? _open;
    private readonly Action<int, TimeSpan>? _applied;
    private FileTree _tree;
    private int _request;
    private int _focusFiles;
    private bool _stale;
    private Action? _cancelBuild;
    private Task _builds = Task.CompletedTask;
    private List<LargeFileRowViewModel> _all = [];

    internal LargeFilesViewModel(
        FileTree tree,
        DisplayContext display,
        FileCategoryClassifier classifier,
        SizeMode mode,
        Func<NodeId, Task>? open = null,
        Action<int, TimeSpan>? applied = null)
    {
        _tree = tree;
        _display = display;
        _classifier = classifier;
        _mode = mode;
        _open = open;
        _applied = applied;
    }

    /// <summary>Shown rows (replaced as a whole).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<LargeFileRowViewModel> Items { get; private set; } = [];

    [ObservableProperty]
    public partial LargeFileSortColumn SortColumn { get; private set; } = LargeFileSortColumn.Size;

    [ObservableProperty]
    public partial bool SortDescending { get; private set; } = true;

    /// <summary>"At least N MB" filter (units as in the UI, UX-10); <see cref="double.NaN"/> or ≤ 0 — no filter.</summary>
    [ObservableProperty]
    public partial double MinSizeMegabytes { get; set; } = double.NaN;

    /// <summary>Only files of this category (click in "Types", FR-LIST-03); <see langword="null"/> — no category filter.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilter), nameof(FilterText))]
    public partial FileCategory? CategoryFilter { get; private set; }

    /// <summary>
    /// Only files with this extension id of the tree (click in "Extensions", FR-LIST-04); <see langword="null"/> — no extension
    /// filter. At most one of <see cref="CategoryFilter"/> and <see cref="ExtensionFilter"/> is set.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilter), nameof(FilterText))]
    public partial int? ExtensionFilter { get; private set; }

    /// <summary>A category or extension filter is set (the chip next to "at least N MB").</summary>
    public bool HasFilter => CategoryFilter is not null || ExtensionFilter is not null;

    /// <summary>Chip text: the category name or ".ext" ("" — no filter).</summary>
    public string FilterText
    {
        get
        {
            if (CategoryFilter is { } category)
            {
                return CategoriesViewModel.DisplayName(category, _display);
            }

            return ExtensionFilter is { } extension
                ? ExtensionsViewModel.DisplayName(_tree.GetExtensionAt(extension), _display)
                : string.Empty;
        }
    }

    string ITableSort.SortKey => SortColumn.ToString();

    /// <summary>The list is being built.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>"1,000 of 2,000,000 files" — how many are shown out of the files in the focus.</summary>
    [ObservableProperty]
    public partial string SummaryText { get; private set; } = string.Empty;

    /// <summary>The tab is shown: only then the list is computed.</summary>
    public bool IsActive { get; private set; }

    public NodeId Focus { get; private set; } = NodeId.None;

    /// <summary>Selected rows in list order (UX-08: actions on the selection).</summary>
    public IReadOnlyList<LargeFileRowViewModel> SelectedRows { get; private set; } = [];

    /// <summary><see cref="SelectedRows"/> changed.</summary>
    public event EventHandler? SelectedRowsChanged;

    /// <summary>Last file open (for tests).</summary>
    internal Task LastActivation { get; private set; } = Task.CompletedTask;

    /// <summary>Last list build (for tests and diagnostics).</summary>
    internal Task LastLoad { get; private set; } = Task.CompletedTask;

    /// <summary>Shows the largest files of <paramref name="focus"/> (now if the tab is shown, otherwise when it is shown).</summary>
    public Task LoadAsync(NodeId focus)
    {
        Focus = focus;
        if (!IsActive)
        {
            _stale = true;
            CancelBuild();
            return Task.CompletedTask;
        }

        return LastLoad = RefreshAsync();
    }

    /// <summary>
    /// Shows only the files of <paramref name="category"/> (<see langword="null"/> — all). The list is rebuilt: the largest files of
    /// a category are not necessarily among the overall largest.
    /// </summary>
    public Task SetCategoryFilterAsync(FileCategory? category) => SetFilterAsync(category, null);

    /// <summary>Shows only the files with extension id <paramref name="extensionId"/> (<see langword="null"/> — all), FR-LIST-04.</summary>
    public Task SetExtensionFilterAsync(int? extensionId) => SetFilterAsync(null, extensionId);

    /// <summary>"×" on the filter chip: back to all files.</summary>
    [RelayCommand]
    public Task ClearFilterAsync() => SetFilterAsync(null, null);

    void ITableSort.SortBy(string tag)
    {
        if (Enum.TryParse<LargeFileSortColumn>(tag, out var column))
        {
            SortBy(column);
        }
    }

    /// <summary>The tab was shown or hidden (App).</summary>
    public Task SetActiveAsync(bool active)
    {
        IsActive = active;
        if (active && _stale)
        {
            return LastLoad = RefreshAsync();
        }

        return Task.CompletedTask;
    }

    /// <summary>Header click: same column — toggle direction; another one — default (size, date — descending; text — ascending).</summary>
    public void SortBy(LargeFileSortColumn column)
    {
        if (column == SortColumn)
        {
            SortDescending = !SortDescending;
        }
        else
        {
            SortColumn = column;
            SortDescending = column is LargeFileSortColumn.Size or LargeFileSortColumn.Modified;
        }

        ApplyView();
    }

    /// <summary>User selection as index ranges of the shown list (as in "Contents": no enumeration of items through WinRT).</summary>
    public void SetSelectedRanges(IEnumerable<(int First, int Last)> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        var items = Items;
        var rows = new List<LargeFileRowViewModel>();
        foreach (var (first, last) in ranges.OrderBy(r => r.First))
        {
            for (int i = Math.Max(0, first); i <= last && i < items.Count; i++)
            {
                rows.Add(items[i]);
            }
        }

        SetSelectedRows(rows);
    }

    /// <summary>User selection; rows not from the shown list are ignored.</summary>
    public void SetSelectedRows(IEnumerable<LargeFileRowViewModel> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var items = Items;
        List<LargeFileRowViewModel> selected = [.. rows.Where(r => r.Index < items.Count && ReferenceEquals(items[r.Index], r)).Distinct().OrderBy(r => r.Index)];
        if (selected.Count == 0 && SelectedRows.Count == 0)
        {
            return;
        }

        SelectedRows = selected;
        SelectedRowsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Double-click / Enter (UX-09): "Open" (FR-ACT-01).</summary>
    public void Activate(LargeFileRowViewModel? row)
    {
        row ??= SelectedRows.Count > 0 ? SelectedRows[0] : null;
        if (row is not null && _tree.IsValid(row.Id))
        {
            LastActivation = _open?.Invoke(row.Id) ?? Task.CompletedTask;
        }
    }

    /// <summary>Double-click, Enter — opens the first selected row (command for the list behavior in App).</summary>
    [RelayCommand]
    public void ActivateSelected() => Activate(null);

    /// <summary>Completes when no background build reads the tree (ARC-04, single writer). Cancelled builds are awaited too.</summary>
    internal Task IdleAsync() => _builds;

    /// <summary>Discarding the result: pending computations are cancelled, rows are released.</summary>
    internal void Detach()
    {
        _request++;
        CancelBuild();
        Focus = NodeId.None;
        _all = [];
        Items = [];
        SummaryText = string.Empty;
        IsLoading = false;
        ClearSelectedRows();
        _tree = ResultsViewModel.DetachedTree;
    }

    partial void OnMinSizeMegabytesChanged(double value) => ApplyView();

    /// <summary>One filter at a time (UX-07): setting one removes the other; the list is rebuilt.</summary>
    private Task SetFilterAsync(FileCategory? category, int? extension)
    {
        if (category == CategoryFilter && extension == ExtensionFilter)
        {
            return Task.CompletedTask;
        }

        CategoryFilter = category;
        ExtensionFilter = extension;
        return LoadAsync(Focus);
    }

    private async Task RefreshAsync()
    {
        _stale = false;
        int request = ++_request;
        CancelBuild();
        var focus = Focus;
        long version = _tree.ModelVersion;
        if (!_tree.IsValid(focus))
        {
            SetAll([], 0);
            return;
        }

        var cancel = new CancellationTokenSource();
        Action cancelBuild = cancel.Cancel;
        _cancelBuild = cancelBuild;
        var tree = _tree;
        var category = CategoryFilter;
        var extension = ExtensionFilter;
        var build = Task.Run(() => Build(tree, focus, category, extension, cancel.Token), cancel.Token);
        // Readers are awaited, not their outcome: a cancelled build must not fail IdleAsync.
        var settled = build.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        _builds = _builds.IsCompleted ? settled : Task.WhenAll(_builds, settled);
        IsLoading = true;
        List<LargeFileRowViewModel> rows;
        int total;
        try
        {
            (rows, total) = await build;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (request == _request)
            {
                IsLoading = false;
            }

            if (_cancelBuild == cancelBuild)
            {
                _cancelBuild = null;
            }

            cancel.Dispose();
        }

        if (request == _request && version == _tree.ModelVersion)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            SetAll(rows, total);
            _applied?.Invoke(rows.Count, System.Diagnostics.Stopwatch.GetElapsedTime(started));
        }
    }

    /// <summary>Rows and the number of files they are taken from (all files of the focus or those of the filter).</summary>
    private (List<LargeFileRowViewModel> Rows, int Total) Build(FileTree tree, NodeId focus, FileCategory? category, int? extension, CancellationToken cancellationToken)
    {
        var map = _classifier.MapExtensions(tree);
        FileFilter? filter = (category, extension) switch
        {
            ({ } c, _) => (ext, attributes) => FileCategoryClassifier.Classify(map, ext, attributes) == c,
            (_, { } e) => (ext, _) => ext == e,
            _ => null,
        };
        var ids = tree.GetLargestFiles(focus, MaxFiles, _mode, filter, cancellationToken);
        var rows = new List<LargeFileRowViewModel>(ids.Count);
        foreach (var id in ids)
        {
            rows.Add(new LargeFileRowViewModel(tree, id, focus, _mode, _display, map));
        }

        int total = tree.GetInfo(focus).FileCount;
        if (filter is not null)
        {
            total = rows.Count;
            if (rows.Count == MaxFiles)
            {
                var totals = tree.GetFileTotals(focus, _mode, cancellationToken);
                total = category is { } only ? new CategoryTotals(totals, map).Count(only) : totals.Count(extension!.Value);
            }
        }

        return (rows, total);
    }

    private void SetAll(List<LargeFileRowViewModel> rows, int focusFiles)
    {
        _all = rows;
        _focusFiles = focusFiles;
        ApplyView();
    }

    /// <summary>Filter and sort of the built list (≤ <see cref="MaxFiles"/> rows — on the UI thread). The selection is reset.</summary>
    private void ApplyView()
    {
        long min = MinSizeBytes();
        var rows = new List<LargeFileRowViewModel>(_all.Count);
        foreach (var row in _all)
        {
            if (row.Size >= min)
            {
                rows.Add(row);
            }
        }

        if (SortColumn != LargeFileSortColumn.Size || !SortDescending)
        {
            rows = Sorted(rows);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            rows[i].Index = i;
        }

        Items = rows;
        SummaryText = Focus.IsNone || !_tree.IsValid(Focus)
            ? string.Empty
            : _display.Strings.Format("LargeFiles_SummaryFormat", _display.Count(rows.Count), _display.Count(_focusFiles));
        ClearSelectedRows();
    }

    /// <summary><see cref="MinSizeMegabytes"/> in bytes of the current units; 0 — no filter.</summary>
    private long MinSizeBytes()
    {
        double megabytes = MinSizeMegabytes;
        if (double.IsNaN(megabytes) || megabytes <= 0)
        {
            return 0;
        }

        double bytesPerMegabyte = _display.Sizes.Units == SizeUnits.Binary ? 1024d * 1024 : 1_000_000d;
        return (long)Math.Min(long.MaxValue, Math.Ceiling(megabytes * bytesPerMegabyte));
    }

    /// <summary>A copy of <paramref name="rows"/> ordered by <see cref="SortColumn"/> and <see cref="SortDescending"/>.</summary>
    private List<LargeFileRowViewModel> Sorted(List<LargeFileRowViewModel> rows)
    {
        var comparer = StringComparer.Create(_display.Culture, ignoreCase: true);
        Comparison<LargeFileRowViewModel> primary = SortColumn switch
        {
            LargeFileSortColumn.Name => (a, b) => comparer.Compare(a.Name, b.Name),
            LargeFileSortColumn.Path => (a, b) => comparer.Compare(a.Path, b.Path),
            LargeFileSortColumn.Type => (a, b) => comparer.Compare(a.Type, b.Type),
            LargeFileSortColumn.Modified => (a, b) => a.LastWrite.CompareTo(b.LastWrite),
            _ => (a, b) => a.Size.CompareTo(b.Size),
        };

        // Stability: on ties — the built order (size ↓).
        var indexed = rows.Select((row, index) => (row, index)).ToArray();
        bool descending = SortDescending;
        Array.Sort(indexed, (x, y) =>
        {
            int c = primary(x.row, y.row);
            if (descending)
            {
                c = -c;
            }

            return c != 0 ? c : x.index.CompareTo(y.index);
        });
        return [.. indexed.Select(p => p.row)];
    }

    private void CancelBuild()
    {
        _cancelBuild?.Invoke();
        _cancelBuild = null;
    }

    private void ClearSelectedRows()
    {
        if (SelectedRows.Count > 0)
        {
            SelectedRows = [];
            SelectedRowsChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
