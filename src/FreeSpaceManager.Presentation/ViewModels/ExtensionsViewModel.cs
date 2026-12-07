using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// "Types → Extensions" (FR-LIST-04, UX-07): size, count and average size per extension among the files inside the focus (all
/// levels). Computed in the background like "Categories": only while shown, cancelled on a focus change, applied only if the
/// focus and the model version did not change (FR-MODEL-01). Empty extensions are not shown; sorting — the menu above the list.
/// Click — files with the extension (<see cref="ShowFilesCommand"/>).
/// </summary>
public sealed partial class ExtensionsViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private readonly FileCategoryClassifier _classifier;
    private readonly SizeMode _mode;
    private readonly Action<int>? _showFiles;
    private readonly TabBuild<List<ExtensionRowViewModel>> _build;
    private FileTree _tree;
    private List<ExtensionRowViewModel> _all = [];

    internal ExtensionsViewModel(FileTree tree, DisplayContext display, FileCategoryClassifier classifier, SizeMode mode, Action<int>? showFiles = null)
    {
        _tree = tree;
        _display = display;
        _classifier = classifier;
        _mode = mode;
        _showFiles = showFiles;
        _build = new(
            () => _tree,
            (buildTree, focus) => cancellationToken => Build(buildTree, focus, cancellationToken),
            SetAll,
            () => SetAll([]),
            loading => IsLoading = loading);
    }

    /// <summary>Shown rows in the current order (replaced as a whole).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ExtensionRowViewModel> Items { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortText), nameof(SortGlyph), nameof(SizeSortGlyph), nameof(FilesSortGlyph), nameof(AverageSortGlyph))]
    public partial ExtensionSortColumn SortColumn { get; private set; } = ExtensionSortColumn.Size;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortGlyph), nameof(SizeSortGlyph), nameof(FilesSortGlyph), nameof(AverageSortGlyph))]
    public partial bool SortDescending { get; private set; } = true;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public bool IsActive => _build.IsActive;

    public NodeId Focus => _build.Focus;

    /// <summary>Label of the sort menu: "By size" (UX-07); <see cref="SortGlyph"/> shows the direction.</summary>
    public string SortText => SortColumn switch
    {
        ExtensionSortColumn.Count => _display.Strings.GetString("Content_SortByFiles"),
        ExtensionSortColumn.Average => _display.Strings.GetString("Extensions_SortByAverage"),
        _ => _display.Strings.GetString("Content_SortBySize"),
    };

    public string SortGlyph => NodeVisuals.SortGlyph(SortDescending);

    public string SizeSortGlyph => GlyphFor(ExtensionSortColumn.Size);

    public string FilesSortGlyph => GlyphFor(ExtensionSortColumn.Count);

    public string AverageSortGlyph => GlyphFor(ExtensionSortColumn.Average);

    /// <summary>Last build (for tests and diagnostics).</summary>
    internal Task LastLoad => _build.LastLoad;

    /// <summary>".ext" for the UI; the empty extension — resource <c>Extensions_None</c>.</summary>
    public static string DisplayName(string extension, DisplayContext display)
    {
        ArgumentNullException.ThrowIfNull(extension);
        ArgumentNullException.ThrowIfNull(display);
        return extension.Length == 0 ? display.Strings.GetString("Extensions_None") : "." + extension;
    }

    public Task LoadAsync(NodeId focus) => _build.LoadAsync(focus);

    public Task SetActiveAsync(bool active) => _build.SetActiveAsync(active);

    /// <summary>The same order again — the other direction; another one — largest first.</summary>
    public void SortBy(ExtensionSortColumn column)
    {
        if (column == SortColumn)
        {
            SortDescending = !SortDescending;
        }
        else
        {
            SortColumn = column;
            SortDescending = true;
        }

        ApplyView();
    }

    [RelayCommand]
    public void SortBySize() => SortBy(ExtensionSortColumn.Size);

    [RelayCommand]
    public void SortByFiles() => SortBy(ExtensionSortColumn.Count);

    [RelayCommand]
    public void SortByAverage() => SortBy(ExtensionSortColumn.Average);

    /// <summary>Row click: files with the extension in the focus, largest first (FR-LIST-04).</summary>
    [RelayCommand]
    public void ShowFiles(ExtensionRowViewModel? row)
    {
        if (row is not null)
        {
            _showFiles?.Invoke(row.ExtensionId);
        }
    }

    /// <summary>One row per extension that has files, in the order of the extension ids.</summary>
    internal static List<ExtensionRowViewModel> CreateRows(
        FileTree tree, FileTotals totals, FileCategory[] map, FileCategoryClassifier classifier, DisplayContext display)
    {
        long total = 0;
        for (int ext = 0; ext < totals.ExtensionCount; ext++)
        {
            total += totals.Size(ext);
        }

        var rows = new List<ExtensionRowViewModel>();
        for (int ext = 0; ext < totals.ExtensionCount; ext++)
        {
            if (totals.Count(ext) > 0)
            {
                var category = map[ext];
                rows.Add(new ExtensionRowViewModel(ext, tree.GetExtensionAt(ext), category, classifier.GetColor(category), totals, total, display));
            }
        }

        return rows;
    }

    /// <summary>Completes when no background build reads the tree (ARC-04, single writer).</summary>
    internal Task IdleAsync() => _build.IdleAsync();

    internal void Detach()
    {
        _build.Detach();
        _all = [];
        Items = [];
        _tree = ResultsViewModel.DetachedTree;
    }

    private void SetAll(List<ExtensionRowViewModel> rows)
    {
        _all = rows;
        ApplyView();
    }

    private List<ExtensionRowViewModel> Build(FileTree tree, NodeId focus, CancellationToken cancellationToken) =>
        CreateRows(tree, tree.GetFileTotals(focus, _mode, cancellationToken), _classifier.MapExtensions(tree), _classifier, _display);

    private void ApplyView()
    {
        var rows = new List<ExtensionRowViewModel>(_all);
        int sign = SortDescending ? -1 : 1;
        Comparison<ExtensionRowViewModel> compare = SortColumn switch
        {
            ExtensionSortColumn.Count => static (a, b) => a.Count.CompareTo(b.Count),
            ExtensionSortColumn.Average => static (a, b) => a.Average.CompareTo(b.Average),
            _ => static (a, b) => a.Size.CompareTo(b.Size),
        };

        // Ties — by extension, so the order is stable between rebuilds.
        rows.Sort((a, b) => compare(a, b) is var c and not 0 ? sign * c : string.CompareOrdinal(a.Extension, b.Extension));
        Items = rows;
    }

    private string GlyphFor(ExtensionSortColumn column) => column == SortColumn ? NodeVisuals.SortMarkGlyph(SortDescending) : string.Empty;
}
