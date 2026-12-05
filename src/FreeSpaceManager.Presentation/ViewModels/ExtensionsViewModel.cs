using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>"Extensions" sort column (FR-LIST-04, UX-07).</summary>
public enum ExtensionSortColumn
{
    Size = 0,
    Extension = 1,
    Category = 2,
    Count = 3,
    Average = 4,
}

/// <summary>A category as a row shows it.</summary>
internal readonly record struct CategoryLabel(FileCategory Category, string Name, uint Color);

/// <summary>
/// "Extensions" row (FR-LIST-04, UX-07): .ext, category with its color, size, file count, average size.
/// No <c>required</c>/<c>init</c> members: the XAML compiler generates setters for TableView rows (ADR-009).
/// </summary>
public sealed class ExtensionRowViewModel
{
    internal ExtensionRowViewModel(int extensionId, string extension, CategoryLabel category, long size, int count, DisplayContext display)
    {
        ExtensionId = extensionId;
        Extension = ExtensionsViewModel.DisplayName(extension, display);
        Category = category.Category;
        CategoryName = category.Name;
        Color = category.Color;
        Size = size;
        Count = count;
        Average = size / count;
        SizeText = display.Size(size);
        CountText = display.Count(count);
        AverageText = display.Size(Average);
    }

    /// <summary>Extension id of the tree.</summary>
    public int ExtensionId { get; }

    /// <summary>".mp4" or the "no extension" text.</summary>
    public string Extension { get; }

    /// <summary>Category of the extension (the <c>System</c> attribute of single files is not applied here, ARC-10).</summary>
    public FileCategory Category { get; }

    public string CategoryName { get; }

    /// <summary>Category color, 0xAARRGGBB (ARC-10).</summary>
    public uint Color { get; }

    public long Size { get; }

    public int Count { get; }

    /// <summary>Average file size (integer division).</summary>
    public long Average { get; }

    public string SizeText { get; }

    public string CountText { get; }

    public string AverageText { get; }

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Extension + ", " + CategoryName + ", " + SizeText + ", " + CountText;
}

/// <summary>
/// "Extensions" tab (FR-LIST-04, UX-07): size, count and average size per extension among the files inside the focus (all levels).
/// Computed in the background like "Types": only while shown, cancelled on a focus change, applied only if the focus and the model
/// version did not change (FR-MODEL-01). Empty extensions are not shown; header click sorts. Click — files with the extension
/// (<see cref="ShowFilesCommand"/>).
/// </summary>
public sealed partial class ExtensionsViewModel : ObservableObject, ITableSort
{
    private readonly DisplayContext _display;
    private readonly FileCategoryClassifier _classifier;
    private readonly SizeMode _mode;
    private readonly Action<int>? _showFiles;
    private FileTree _tree;
    private int _request;
    private bool _stale;
    private Action? _cancelBuild;
    private Task _builds = Task.CompletedTask;
    private List<ExtensionRowViewModel> _all = [];

    internal ExtensionsViewModel(FileTree tree, DisplayContext display, FileCategoryClassifier classifier, SizeMode mode, Action<int>? showFiles = null)
    {
        _tree = tree;
        _display = display;
        _classifier = classifier;
        _mode = mode;
        _showFiles = showFiles;
    }

    /// <summary>Shown rows in the current order (replaced as a whole).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ExtensionRowViewModel> Items { get; private set; } = [];

    [ObservableProperty]
    public partial ExtensionSortColumn SortColumn { get; private set; } = ExtensionSortColumn.Size;

    [ObservableProperty]
    public partial bool SortDescending { get; private set; } = true;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public bool IsActive { get; private set; }

    public NodeId Focus { get; private set; } = NodeId.None;

    string ITableSort.SortKey => SortColumn.ToString();

    /// <summary>Last build (for tests and diagnostics).</summary>
    internal Task LastLoad { get; private set; } = Task.CompletedTask;

    /// <summary>".ext" for the UI; the empty extension — resource <c>Extensions_None</c>.</summary>
    public static string DisplayName(string extension, DisplayContext display)
    {
        ArgumentNullException.ThrowIfNull(extension);
        ArgumentNullException.ThrowIfNull(display);
        return extension.Length == 0 ? display.Strings.GetString("Extensions_None") : "." + extension;
    }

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

    public Task SetActiveAsync(bool active)
    {
        IsActive = active;
        if (active && _stale)
        {
            return LastLoad = RefreshAsync();
        }

        return Task.CompletedTask;
    }

    /// <summary>Header click: same column — toggle direction; another one — default (numbers — descending; text — ascending).</summary>
    public void SortBy(ExtensionSortColumn column)
    {
        if (column == SortColumn)
        {
            SortDescending = !SortDescending;
        }
        else
        {
            SortColumn = column;
            SortDescending = column is ExtensionSortColumn.Size or ExtensionSortColumn.Count or ExtensionSortColumn.Average;
        }

        ApplyView();
    }

    void ITableSort.SortBy(string tag)
    {
        if (Enum.TryParse<ExtensionSortColumn>(tag, out var column))
        {
            SortBy(column);
        }
    }

    /// <summary>Row click: files with the extension in the focus, largest first (FR-LIST-04).</summary>
    [RelayCommand]
    public void ShowFiles(ExtensionRowViewModel? row)
    {
        if (row is not null)
        {
            _showFiles?.Invoke(row.ExtensionId);
        }
    }

    /// <summary>Completes when no background build reads the tree (ARC-04, single writer).</summary>
    internal Task IdleAsync() => _builds;

    internal void Detach()
    {
        _request++;
        CancelBuild();
        Focus = NodeId.None;
        _all = [];
        Items = [];
        IsLoading = false;
        _tree = ResultsViewModel.DetachedTree;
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
            _all = [];
            Items = [];
            return;
        }

        var cancel = new CancellationTokenSource();
        Action cancelBuild = cancel.Cancel;
        _cancelBuild = cancelBuild;
        var tree = _tree;
        var build = Task.Run(() => Build(tree, focus, cancel.Token), cancel.Token);
        var settled = build.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        _builds = _builds.IsCompleted ? settled : Task.WhenAll(_builds, settled);
        IsLoading = true;
        List<ExtensionRowViewModel> rows;
        try
        {
            rows = await build;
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
            _all = rows;
            ApplyView();
        }
    }

    private List<ExtensionRowViewModel> Build(FileTree tree, NodeId focus, CancellationToken cancellationToken)
    {
        var map = _classifier.MapExtensions(tree);
        var totals = tree.GetFileTotals(focus, _mode, cancellationToken);
        var rows = new List<ExtensionRowViewModel>();
        for (int ext = 0; ext < totals.ExtensionCount; ext++)
        {
            int count = totals.Count(ext);
            if (count > 0)
            {
                var category = map[ext];
                var label = new CategoryLabel(category, CategoriesViewModel.DisplayName(category, _display), _classifier.GetColor(category));
                rows.Add(new ExtensionRowViewModel(ext, tree.GetExtensionAt(ext), label, totals.Size(ext), count, _display));
            }
        }

        return rows;
    }

    private void ApplyView()
    {
        var rows = new List<ExtensionRowViewModel>(_all);
        int sign = SortDescending ? -1 : 1;
        var comparer = StringComparer.Create(_display.Culture, ignoreCase: true);
        Comparison<ExtensionRowViewModel> compare = SortColumn switch
        {
            ExtensionSortColumn.Extension => static (a, b) => string.CompareOrdinal(a.Extension, b.Extension),
            ExtensionSortColumn.Category => (a, b) => comparer.Compare(a.CategoryName, b.CategoryName),
            ExtensionSortColumn.Count => static (a, b) => a.Count.CompareTo(b.Count),
            ExtensionSortColumn.Average => static (a, b) => a.Average.CompareTo(b.Average),
            _ => static (a, b) => a.Size.CompareTo(b.Size),
        };

        // Ties — by extension, so the order is stable between rebuilds.
        rows.Sort((a, b) => compare(a, b) is var c and not 0 ? sign * c : string.CompareOrdinal(a.Extension, b.Extension));
        Items = rows;
    }

    private void CancelBuild()
    {
        _cancelBuild?.Invoke();
        _cancelBuild = null;
    }
}
