using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// "Types → Categories" (FR-LIST-03, FR-LIST-04, UX-07): size, count and share of each category among the files inside the
/// focus (all levels), with the extensions of each. Computed in the background like "Files": only while shown, cancelled on a
/// focus change, applied only if the focus and the model version did not change (FR-MODEL-01). Empty categories are not shown;
/// rows go by size, largest first. A click expands one category at a time; an extension or "All files of the category" opens
/// "Files" (<see cref="ClickCommand"/>).
/// </summary>
public sealed partial class CategoriesViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private readonly FileCategoryClassifier _classifier;
    private readonly SizeMode _mode;
    private readonly Action<FileCategory>? _showCategory;
    private readonly Action<int>? _showExtension;
    private readonly TabBuild<List<CategoryRowViewModel>> _build;
    private FileTree _tree;
    private FileCategory? _expanded; // kept across focus changes

    internal CategoriesViewModel(
        FileTree tree,
        DisplayContext display,
        FileCategoryClassifier classifier,
        SizeMode mode,
        Action<FileCategory>? showCategory = null,
        Action<int>? showExtension = null)
    {
        _tree = tree;
        _display = display;
        _classifier = classifier;
        _mode = mode;
        _showCategory = showCategory;
        _showExtension = showExtension;
        _build = new(
            () => _tree,
            (buildTree, focus) => cancellationToken => Build(buildTree, focus, cancellationToken),
            Apply,
            () => Apply([]),
            loading => IsLoading = loading);
    }

    /// <summary>The categories (the stacked bar above the list is made of them).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CategoryRowViewModel> Items { get; private set; } = [];

    /// <summary>The list: the categories and, under the expanded one, its <see cref="CategoryRowViewModel.Children"/>.</summary>
    public RangeObservableCollection<object> Rows { get; } = [];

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

    /// <summary>A click or Enter on a row of <see cref="Rows"/> (UX-07).</summary>
    [RelayCommand]
    public void Click(object? row)
    {
        switch (row)
        {
            case CategoryRowViewModel category:
                Toggle(category);
                break;
            case CategoryExtensionRowViewModel extension:
                _showExtension?.Invoke(extension.ExtensionId);
                break;
            case CategoryFilesRowViewModel files:
                _showCategory?.Invoke(files.Category);
                break;
            default:
                break; // no row under the click
        }
    }

    /// <summary>Completes when no background build reads the tree (ARC-04, single writer).</summary>
    internal Task IdleAsync() => _build.IdleAsync();

    internal void Detach()
    {
        _build.Detach();
        Items = [];
        Rows.Clear();
        _tree = ResultsViewModel.DetachedTree;
    }

    /// <summary>Expands the category (collapsing the expanded one) or collapses it; the list keeps its place.</summary>
    private void Toggle(CategoryRowViewModel row)
    {
        var open = Items.FirstOrDefault(c => c.IsExpanded);
        if (open is not null)
        {
            Rows.RemoveRange(Rows.IndexOf(open) + 1, open.Children.Count);
            open.IsExpanded = false;
        }

        _expanded = null;
        int index = Rows.IndexOf(row);
        if (row != open && index >= 0)
        {
            Rows.InsertRange(index + 1, row.Children);
            row.IsExpanded = true;
            _expanded = row.Category;
        }
    }

    private void Apply(List<CategoryRowViewModel> categories)
    {
        var rows = new List<object>(categories.Count);
        foreach (var category in categories)
        {
            rows.Add(category);
            if (category.Category == _expanded)
            {
                category.IsExpanded = true;
                rows.AddRange(category.Children);
            }
        }

        Rows.ReplaceAll(rows);
        Items = categories;
    }

    private List<CategoryRowViewModel> Build(FileTree tree, NodeId focus, CancellationToken cancellationToken)
    {
        var map = _classifier.MapExtensions(tree);
        var fileTotals = tree.GetFileTotals(focus, _mode, cancellationToken);
        var totals = new CategoryTotals(fileTotals, map);
        long total = totals.TotalSize;
        var extensions = ExtensionsViewModel.CreateRows(tree, fileTotals, map, _classifier, _display)
            .OrderByDescending(e => e.Size)
            .ThenBy(e => e.Extension, StringComparer.Ordinal)
            .ToLookup(e => e.Category);
        var rows = Enum.GetValues<FileCategory>()
            .Where(category => totals.Count(category) > 0)
            .Select(category => new CategoryRowViewModel(
                category, _classifier.GetColor(category), totals.Size(category), totals.Count(category), total, extensions[category], _display))
            .ToList();

        rows.Sort(static (a, b) => b.Size != a.Size ? b.Size.CompareTo(a.Size) : a.Category.CompareTo(b.Category));
        return rows;
    }
}
