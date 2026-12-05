using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>"Types" row (FR-LIST-03, UX-07): colored tag, name, bar, size, count, share.</summary>
public sealed class CategoryRowViewModel
{
    internal CategoryRowViewModel(FileCategory category, string name, uint color, long size, int count, long total, DisplayContext display)
    {
        Category = category;
        Name = name;
        Color = color;
        Size = size;
        Count = count;
        Fraction = DisplayFormat.Fraction(size, total);
        SizeText = display.Size(size);
        PercentText = DisplayFormat.Percent(size, total, display.Culture);
        FilesText = display.Strings.Format("Categories_FilesFormat", display.Count(count));
    }

    public FileCategory Category { get; }

    public string Name { get; }

    /// <summary>Tag color, 0xAARRGGBB (ARC-10).</summary>
    public uint Color { get; }

    public long Size { get; }

    public int Count { get; }

    /// <summary>Share of the files in the focus (0..1).</summary>
    public double Fraction { get; }

    public string SizeText { get; }

    public string PercentText { get; }

    public string FilesText { get; }

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Name + ", " + SizeText + ", " + PercentText + ", " + FilesText;
}

/// <summary>
/// "Types" tab (FR-LIST-03, UX-07): size, count and share of each category among the files inside the focus (all levels).
/// Computed in the background like "Large files": only while shown, cancelled on a focus change, applied only if the focus and
/// the model version did not change (FR-MODEL-01). Empty categories are not shown; rows go by size, largest first.
/// Click — the category's files (<see cref="ShowFilesCommand"/>).
/// </summary>
public sealed partial class CategoriesViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private readonly FileCategoryClassifier _classifier;
    private readonly SizeMode _mode;
    private readonly Action<FileCategory>? _showFiles;
    private readonly TabBuild<List<CategoryRowViewModel>> _build;
    private FileTree _tree;

    internal CategoriesViewModel(FileTree tree, DisplayContext display, FileCategoryClassifier classifier, SizeMode mode, Action<FileCategory>? showFiles = null)
    {
        _tree = tree;
        _display = display;
        _classifier = classifier;
        _mode = mode;
        _showFiles = showFiles;
        _build = new(
            () => _tree,
            (buildTree, focus) => cancellationToken => Build(buildTree, focus, cancellationToken),
            rows => Items = rows,
            () => Items = [],
            loading => IsLoading = loading);
    }

    [ObservableProperty]
    public partial IReadOnlyList<CategoryRowViewModel> Items { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public bool IsActive => _build.IsActive;

    public NodeId Focus => _build.Focus;

    /// <summary>Last build (for tests and diagnostics).</summary>
    internal Task LastLoad => _build.LastLoad;

    /// <summary>Category name for the UI (resources <c>Category_*</c>).</summary>
    public static string DisplayName(FileCategory category, DisplayContext display)
    {
        ArgumentNullException.ThrowIfNull(display);
        return display.Strings.GetString("Category_" + category);
    }

    public Task LoadAsync(NodeId focus) => _build.LoadAsync(focus);

    public Task SetActiveAsync(bool active) => _build.SetActiveAsync(active);

    /// <summary>Row click: the category's files in the focus, largest first (FR-LIST-03).</summary>
    [RelayCommand]
    public void ShowFiles(CategoryRowViewModel? row)
    {
        if (row is not null)
        {
            _showFiles?.Invoke(row.Category);
        }
    }

    /// <summary>Completes when no background build reads the tree (ARC-04, single writer).</summary>
    internal Task IdleAsync() => _build.IdleAsync();

    internal void Detach()
    {
        _build.Detach();
        Items = [];
        _tree = ResultsViewModel.DetachedTree;
    }

    private List<CategoryRowViewModel> Build(FileTree tree, NodeId focus, CancellationToken cancellationToken)
    {
        var map = _classifier.MapExtensions(tree);
        var totals = new CategoryTotals(tree.GetFileTotals(focus, _mode, cancellationToken), map);
        long total = totals.TotalSize;
        var categories = Enum.GetValues<FileCategory>();
        var rows = categories
            .Where(category => totals.Count(category) > 0)
            .Select(category => new CategoryRowViewModel(
                category, DisplayName(category, _display), _classifier.GetColor(category), totals.Size(category), totals.Count(category), total, _display))
            .ToList();

        rows.Sort(static (a, b) => b.Size != a.Size ? b.Size.CompareTo(a.Size) : a.Category.CompareTo(b.Category));
        return rows;
    }
}
