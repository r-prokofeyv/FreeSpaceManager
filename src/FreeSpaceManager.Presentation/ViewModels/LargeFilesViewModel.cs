using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// "Files": the largest files inside the focus, all levels (FR-LIST-02, UX-07). The list is built in the background and cancelled
/// when the focus changes; the result is applied only if the focus and the model version did not change (FR-MODEL-01).
/// While the tab is hidden nothing is computed: the list is rebuilt when it is shown. Sorting and the "from N MB"
/// filter work on the built list (it already holds the largest files, so the filter loses nothing).
/// Double-click/Enter — "Open" (FR-ACT-01, ADR-018); multiple selection — <see cref="SelectedRows"/>.
/// </summary>
public sealed partial class LargeFilesViewModel : ObservableObject, IRowSelection
{
    /// <summary>List size (FR-LIST-02: default 1000; the setting comes with the settings window).</summary>
    public const int MaxFiles = 1000;

    private readonly DisplayContext _display;
    private readonly FileCategoryClassifier _classifier;
    private readonly SizeMode _mode;
    private readonly Func<NodeId, Task>? _open;
    private readonly Action<int, TimeSpan>? _applied;
    private readonly TabBuild<(List<LargeFileRowViewModel> Rows, int Total)> _build;
    private readonly string _gigabyteSuffix;
    private readonly int _megabytesPerGigabyte;
    private FileTree _tree;
    private int _focusFiles;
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
        _build = new(() => _tree, StartBuild, Apply, () => SetAll([], 0), loading => IsLoading = loading);

        var suffixes = display.Strings.GetString("Size_Suffixes").Split(';');
        MegabyteSuffix = suffixes.Length > 2 ? suffixes[2] : "MB";
        _gigabyteSuffix = suffixes.Length > 3 ? suffixes[3] : "GB";
        _megabytesPerGigabyte = display.Sizes.Units == SizeUnits.Binary ? 1024 : 1000;
        SizePresets =
        [
            .. new double[] { 0, 10, 100, 500, _megabytesPerGigabyte }
                .Select(megabytes => new SizePresetViewModel(megabytes, SizeLabel(megabytes), chosen => MinSizeMegabytes = chosen)),
        ];
        SizePresets[0].IsSelected = true;
    }

    /// <summary>Shown rows (replaced as a whole).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<LargeFileRowViewModel> Items { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortText), nameof(SortGlyph), nameof(SizeSortGlyph), nameof(NameSortGlyph), nameof(ModifiedSortGlyph))]
    public partial LargeFileSortColumn SortColumn { get; private set; } = LargeFileSortColumn.Size;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortGlyph), nameof(SizeSortGlyph), nameof(NameSortGlyph), nameof(ModifiedSortGlyph))]
    public partial bool SortDescending { get; private set; } = true;

    /// <summary>"From N MB" filter (units as in the UI, UX-10); <see cref="double.NaN"/> or ≤ 0 — any size.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeChipText), nameof(CustomMegabytes))]
    public partial double MinSizeMegabytes { get; set; } = double.NaN;

    /// <summary>The choices of the size menu: any size, 10 MB, 100 MB, 500 MB, 1 GB.</summary>
    public IReadOnlyList<SizePresetViewModel> SizePresets { get; }

    /// <summary>Unit of the own value in the size menu.</summary>
    public string MegabyteSuffix { get; }

    /// <summary>Text of the size chip: "Any size" or "From 100 MB".</summary>
    public string SizeChipText => Threshold > 0
        ? _display.Strings.Format("LargeFiles_FromFormat", SizeLabel(Threshold))
        : _display.Strings.GetString("LargeFiles_AnySize");

    /// <summary>
    /// The own value of the size menu, MB; <see cref="double.NaN"/> while one of <see cref="SizePresets"/> is chosen. An empty box
    /// removes an own value and leaves a preset alone.
    /// </summary>
    public double CustomMegabytes
    {
        get => SizePresets.Any(p => SameSize(p.Megabytes, Threshold)) ? double.NaN : Threshold;
        set
        {
            if (!double.IsNaN(value))
            {
                MinSizeMegabytes = value;
            }
            else if (!double.IsNaN(CustomMegabytes))
            {
                MinSizeMegabytes = double.NaN;
            }
        }
    }

    /// <summary>Label of the sort menu: "By size" (UX-07); <see cref="SortGlyph"/> shows the direction.</summary>
    public string SortText => SortColumn switch
    {
        LargeFileSortColumn.Name => _display.Strings.GetString("Content_SortByName"),
        LargeFileSortColumn.Modified => _display.Strings.GetString("Content_SortByModified"),
        _ => _display.Strings.GetString("Content_SortBySize"),
    };

    public string SortGlyph => NodeVisuals.SortGlyph(SortDescending);

    public string SizeSortGlyph => GlyphFor(LargeFileSortColumn.Size);

    public string NameSortGlyph => GlyphFor(LargeFileSortColumn.Name);

    public string ModifiedSortGlyph => GlyphFor(LargeFileSortColumn.Modified);

    /// <summary>Only files of this category (from "Types", FR-LIST-03); <see langword="null"/> — no category filter.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilter), nameof(FilterText))]
    public partial FileCategory? CategoryFilter { get; private set; }

    /// <summary>
    /// Only files with this extension id of the tree (from "Types", FR-LIST-04); <see langword="null"/> — no extension
    /// filter. At most one of <see cref="CategoryFilter"/> and <see cref="ExtensionFilter"/> is set.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilter), nameof(FilterText))]
    public partial int? ExtensionFilter { get; private set; }

    /// <summary>A category or extension filter is set (the chip next to the size chip).</summary>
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

    /// <summary>Color dot of the category or extension chip, 0xAARRGGBB.</summary>
    [ObservableProperty]
    public partial uint FilterColor { get; private set; }

    /// <summary>The list is being built.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>The footer: "Largest 1,000 of 2,000,000 files in ‹focus›".</summary>
    [ObservableProperty]
    public partial string SummaryText { get; private set; } = string.Empty;

    /// <summary>The tab is shown: only then the list is computed.</summary>
    public bool IsActive => _build.IsActive;

    public NodeId Focus => _build.Focus;

    /// <summary>Selected rows in list order (UX-08: actions on the selection).</summary>
    public IReadOnlyList<LargeFileRowViewModel> SelectedRows { get; private set; } = [];

    /// <summary><see cref="SelectedRows"/> changed.</summary>
    public event EventHandler? SelectedRowsChanged;

    /// <summary>Last file open (for tests).</summary>
    internal Task LastActivation { get; private set; } = Task.CompletedTask;

    /// <summary>Last list build (for tests and diagnostics).</summary>
    internal Task LastLoad => _build.LastLoad;

    /// <summary><see cref="MinSizeMegabytes"/> with "any size" as 0.</summary>
    private double Threshold => double.IsNaN(MinSizeMegabytes) || MinSizeMegabytes <= 0 ? 0 : MinSizeMegabytes;

    /// <summary>Shows the largest files of <paramref name="focus"/> (now if the tab is shown, otherwise when it is shown).</summary>
    public Task LoadAsync(NodeId focus) => _build.LoadAsync(focus);

    /// <summary>
    /// Shows only the files of <paramref name="category"/> (<see langword="null"/> — all). The list is rebuilt: the largest files of
    /// a category are not necessarily among the overall largest.
    /// </summary>
    public Task SetCategoryFilterAsync(FileCategory? category) => SetFilterAsync(category, extension: null);

    /// <summary>Shows only the files with extension id <paramref name="extensionId"/> (<see langword="null"/> — all), FR-LIST-04.</summary>
    public Task SetExtensionFilterAsync(int? extensionId) => SetFilterAsync(category: null, extensionId);

    /// <summary>"×" on the filter chip: back to all files.</summary>
    [RelayCommand]
    public Task ClearFilterAsync() => SetFilterAsync(category: null, extension: null);

    [RelayCommand]
    public void SortBySize() => SortBy(LargeFileSortColumn.Size);

    [RelayCommand]
    public void SortByName() => SortBy(LargeFileSortColumn.Name);

    [RelayCommand]
    public void SortByModified() => SortBy(LargeFileSortColumn.Modified);

    /// <summary>The tab was shown or hidden (App).</summary>
    public Task SetActiveAsync(bool active) => _build.SetActiveAsync(active);

    /// <summary>The same order again — the other direction; another one — default (size, date — descending; name — ascending).</summary>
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
    public void ActivateSelected() => Activate(row: null);

    /// <summary>Completes when no background build reads the tree (ARC-04, single writer). Cancelled builds are awaited too.</summary>
    internal Task IdleAsync() => _build.IdleAsync();

    /// <summary>Discarding the result: pending computations are cancelled, rows are released.</summary>
    internal void Detach()
    {
        _build.Detach();
        _all = [];
        Items = [];
        SummaryText = string.Empty;
        ClearSelectedRows();
        _tree = ResultsViewModel.DetachedTree;
    }

    partial void OnMinSizeMegabytesChanged(double value)
    {
        foreach (var preset in SizePresets)
        {
            preset.IsSelected = SameSize(preset.Megabytes, Threshold);
        }

        ApplyView();
    }

    private static bool SameSize(double a, double b) => Math.Abs(a - b) < 1e-9;

    /// <summary>"Any size", "100 MB", "1 GB".</summary>
    private string SizeLabel(double megabytes)
    {
        if (megabytes <= 0)
        {
            return _display.Strings.GetString("LargeFiles_AnySize");
        }

        bool gigabytes = megabytes >= _megabytesPerGigabyte;
        double value = gigabytes ? megabytes / _megabytesPerGigabyte : megabytes;
        return value.ToString("0.##", _display.Culture) + " " + (gigabytes ? _gigabyteSuffix : MegabyteSuffix);
    }

    private string GlyphFor(LargeFileSortColumn column) => column == SortColumn ? NodeVisuals.SortMarkGlyph(SortDescending) : string.Empty;

    /// <summary>One filter at a time (UX-07): setting one removes the other; the list is rebuilt.</summary>
    private Task SetFilterAsync(FileCategory? category, int? extension)
    {
        if (category == CategoryFilter && extension == ExtensionFilter)
        {
            return Task.CompletedTask;
        }

        FilterColor = FilterColorOf(category, extension);
        CategoryFilter = category;
        ExtensionFilter = extension;
        return _build.ReloadAsync();
    }

    /// <summary>The category's color, or the color of the extension's category; 0 — no filter.</summary>
    private uint FilterColorOf(FileCategory? category, int? extension)
    {
        var shown = extension is { } id ? _classifier.MapExtensions(_tree)[id] : category;
        return shown is { } known ? _classifier.GetColor(known) : 0;
    }

    /// <summary>On the UI thread: the filters are captured for the background build.</summary>
    private Func<CancellationToken, (List<LargeFileRowViewModel> Rows, int Total)> StartBuild(FileTree tree, NodeId focus)
    {
        var category = CategoryFilter;
        var extension = ExtensionFilter;
        return cancellationToken => Build(tree, focus, category, extension, cancellationToken);
    }

    private void Apply((List<LargeFileRowViewModel> Rows, int Total) result)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        SetAll(result.Rows, result.Total);
        _applied?.Invoke(result.Rows.Count, System.Diagnostics.Stopwatch.GetElapsedTime(started));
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
            rows.Add(new LargeFileRowViewModel(tree, id, focus, _mode, _display, map, _classifier));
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
            : _display.Strings.Format("LargeFiles_SummaryFormat", _display.Count(rows.Count), _display.Count(_focusFiles), FocusName());
        ClearSelectedRows();
    }

    /// <summary>The focus folder's name; the scan root — as its breadcrumb.</summary>
    private string FocusName() => Focus == _tree.Root ? PathCrumbs.NameOf(_tree.RootPath) : _tree.GetName(Focus).ToString();

    /// <summary><see cref="MinSizeMegabytes"/> in bytes of the current units; 0 — no filter.</summary>
    private long MinSizeBytes()
    {
        double bytesPerMegabyte = _display.Sizes.Units == SizeUnits.Binary ? 1024d * 1024 : 1_000_000d;
        return (long)Math.Min(long.MaxValue, Math.Ceiling(Threshold * bytesPerMegabyte));
    }

    /// <summary>A copy of <paramref name="rows"/> ordered by <see cref="SortColumn"/> and <see cref="SortDescending"/>.</summary>
    private List<LargeFileRowViewModel> Sorted(List<LargeFileRowViewModel> rows)
    {
        var comparer = StringComparer.Create(_display.Culture, ignoreCase: true);
        Comparison<LargeFileRowViewModel> primary = SortColumn switch
        {
            LargeFileSortColumn.Name => (a, b) => comparer.Compare(a.Name, b.Name),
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

    private void ClearSelectedRows()
    {
        if (SelectedRows.Count > 0)
        {
            SelectedRows = [];
            SelectedRowsChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
