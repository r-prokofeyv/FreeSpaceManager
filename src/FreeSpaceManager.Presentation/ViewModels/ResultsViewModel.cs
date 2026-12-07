using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// Results screen: folder tree, "Contents", breadcrumbs, "Up", volume space, status bar and error InfoBar (UX-02, UX-05).
/// Focus is a <see cref="NodeId"/> (FR-MODEL-01); the chart shows the focus (FR-VIZ-01), its clicks navigate and select (FR-VIZ-04).
/// </summary>
public sealed partial class ResultsViewModel : ObservableObject, IChartHost
{
    private readonly DisplayContext _display;
    private readonly SizeModeSelector _size;
    private ChartHover? _hover;
    private bool _navigating;

    internal ResultsViewModel(
        ScanResult result,
        DisplayContext display,
        Action<int, TimeSpan>? contentApplied = null,
        FileActionServices? actions = null,
        VolumeWatch? volume = null,
        FileCategoryClassifier? categories = null,
        VolumeInfo? volumeInfo = null)
    {
        _display = display;
        Tree = result.Tree;
        Cancelled = result.Cancelled;
        HasErrors = result.ErrorCount > 0;
        ErrorListTruncated = result.ErrorCount > result.Errors.Count;
        SizeModeSelector size = static (in NodeInfo info) => info.Allocated; // I2: "On disk"; the toggle — I3 (FR-SCAN-08)
        _size = size;
        if (volumeInfo is { Status: VolumeStatus.Ready })
        {
            HasVolumeSpace = true;
            VolumeUsedText = display.Size(volumeInfo.UsedBytes);
            VolumeFreeText = display.Size(volumeInfo.FreeBytes);
            VolumeTotalText = display.Size(volumeInfo.TotalBytes);
            VolumeUsedPercent = DisplayFormat.Fraction(volumeInfo.UsedBytes, volumeInfo.TotalBytes) * 100;
            IsVolumeLowSpace = VolumeItemViewModel.IsLow(volumeInfo);
        }

        Volume = volume ?? VolumeWatch.CreateNone();
        Actions = new SelectionActionsViewModel(() => Tree, display, size, actions ?? InertActions.Instance, Volume, ApplyDeletionAsync);
        var classifier = categories ?? FileCategoryClassifier.Default;
        Chart = new ChartViewModel(Tree, display, SizeMode.Allocated, ShowHover, host: this, categories: classifier); // "Under cursor" in the status bar (UX-02)
        Content = new ContentListViewModel(Tree, display, size, NavigateTo, contentApplied, Actions.OpenNodeAsync, folder => Chart.SmallItemsOf(folder));
        Content.SelectedRowsChanged += (_, _) => UpdateSelection();
        LargeFiles = new LargeFilesViewModel(Tree, display, classifier, SizeMode.Allocated, Actions.OpenNodeAsync); // "On disk" as `size` above
        LargeFiles.SelectedRowsChanged += (_, _) => UpdateSelection();
        Categories = new CategoriesViewModel(Tree, display, classifier, SizeMode.Allocated, ShowCategoryFiles, ShowExtensionFiles);
        Extensions = new ExtensionsViewModel(Tree, display, classifier, SizeMode.Allocated, ShowExtensionFiles);
        FolderTree = new FolderTreeViewModel(Tree, display, size, NavigateTo);
        ErrorItems = [.. result.Errors.Select(e => new ScanErrorItem(e.Path, ErrorMessages.ForWin32(e.Win32Error, display.Strings)))];

        var root = Tree.GetInfo(Tree.Root);
        StatusText = display.Strings.Format(
            "Status_ScanFormat",
            display.Count(root.FileCount),
            display.Size(root.Allocated),
            DisplayFormat.Elapsed(result.Elapsed, display.Culture));
        ErrorsStatusText = display.Strings.Format("Results_InaccessibleFormat", display.Count(result.ErrorCount));
        IsCancelledBarOpen = result.Cancelled;
        Focus = Tree.Root;
        ShowFocus();
    }

    /// <summary>Empty placeholder tree after <see cref="Detach"/>: the scan model is released.</summary>
    internal static FileTree DetachedTree { get; } = CreateDetachedTree();

    /// <summary>Scan tree; after <see cref="Detach"/> — <see cref="DetachedTree"/>.</summary>
    public FileTree Tree { get; private set; }

    /// <summary>Last "Contents" load (for tests and diagnostics).</summary>
    internal Task ContentLoad { get; private set; }

    public string RootPath => Tree.RootPath;

    public FolderTreeViewModel FolderTree { get; }

    public ContentListViewModel Content { get; }

    /// <summary>"Files" tab (FR-LIST-02).</summary>
    public LargeFilesViewModel LargeFiles { get; }

    /// <summary>"Types → Categories" (FR-LIST-03).</summary>
    public CategoriesViewModel Categories { get; }

    /// <summary>"Types → Extensions" (FR-LIST-04).</summary>
    public ExtensionsViewModel Extensions { get; }

    /// <summary>Sunburst of the focus (FR-VIZ-01).</summary>
    public ChartViewModel Chart { get; }

    /// <summary>Last chart layout (for tests and diagnostics).</summary>
    internal Task ChartLoad { get; private set; }

    /// <summary>Details tab — UX-02 <c>SelectorBar</c>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContentTab), nameof(IsLargeFilesTab), nameof(IsTypesTab))]
    [NotifyPropertyChangedFor(nameof(IsCategoriesView), nameof(IsExtensionsView))]
    public partial DetailsTab SelectedTab { get; set; }

    public bool IsContentTab => SelectedTab == DetailsTab.Content;

    /// <summary>"Files" is shown; setting false shows "Contents".</summary>
    public bool IsLargeFilesTab
    {
        get => SelectedTab == DetailsTab.LargeFiles;
        set => SelectedTab = value ? DetailsTab.LargeFiles : DetailsTab.Content;
    }

    public bool IsTypesTab => SelectedTab == DetailsTab.Types;

    /// <summary>The "Categories" segment of "Types"; unchecking does nothing: the other segment is checked instead.</summary>
    public bool IsCategoriesMode
    {
        get => !TypesView.ShowsExtensions;
        set => ChooseTypesMode(value, extensions: false);
    }

    /// <summary>The "Extensions" segment of "Types".</summary>
    public bool IsExtensionsMode
    {
        get => TypesView.ShowsExtensions;
        set => ChooseTypesMode(value, extensions: true);
    }

    /// <summary>The categories are shown.</summary>
    public bool IsCategoriesView => IsTypesTab && IsCategoriesMode;

    /// <summary>The flat list of extensions is shown.</summary>
    public bool IsExtensionsView => IsTypesTab && IsExtensionsMode;

    private void ChooseTypesMode(bool chosen, bool extensions)
    {
        if (!chosen || TypesView.ShowsExtensions == extensions)
        {
            return;
        }

        TypesView.ShowsExtensions = extensions;
        OnPropertyChanged(nameof(IsCategoriesMode));
        OnPropertyChanged(nameof(IsExtensionsMode));
        OnPropertyChanged(nameof(IsCategoriesView));
        OnPropertyChanged(nameof(IsExtensionsView));
        ActivateViews();
    }

    /// <summary>Only a shown list is computed.</summary>
    private void ActivateViews()
    {
        LargeFilesLoad = LargeFiles.SetActiveAsync(IsLargeFilesTab);
        CategoriesLoad = Categories.SetActiveAsync(IsCategoriesView);
        ExtensionsLoad = Extensions.SetActiveAsync(IsExtensionsView);
    }

    /// <summary>Actions on the selection (FR-ACT-01..04).</summary>
    public SelectionActionsViewModel Actions { get; }

    /// <summary>
    /// Availability of the scanned volume and the "Volume unavailable" InfoBar (NFR-REL-03, UX-05). Not owned: whoever
    /// created the watch disposes it (<see cref="MainViewModel"/>).
    /// </summary>
    public VolumeWatch Volume { get; }

    /// <summary>The pane where the user last made a selection: the selection depends on it (UX-08).</summary>
    public ActivePane ActivePane { get; private set; } = ActivePane.Tree;

    /// <summary>
    /// Tab switch: the hidden list must not drive actions (Del would delete what is not on screen), so a hidden active list
    /// passes the role to the shown one ("Types" has no file selection — the focus); "Files" and "Types" are computed only while
    /// shown.
    /// </summary>
    partial void OnSelectedTabChanged(DetailsTab value)
    {
        if (ActivePane is ActivePane.Content or ActivePane.LargeFiles)
        {
            ActivatePane(value switch
            {
                DetailsTab.Content => ActivePane.Content,
                DetailsTab.LargeFiles => ActivePane.LargeFiles,
                _ => ActivePane.Tree,
            });
        }

        ActivateViews();
    }

    /// <summary>Last "Types" load (for tests and diagnostics).</summary>
    internal Task CategoriesLoad { get; private set; }

    /// <summary>"All files of the category" in "Types": "Files" with only the files of <paramref name="category"/> (FR-LIST-03).</summary>
    private void ShowCategoryFiles(FileCategory category)
    {
        LargeFilesLoad = LargeFiles.SetCategoryFilterAsync(category);
        SelectedTab = DetailsTab.LargeFiles;
    }

    /// <summary>Last "Extensions" load (for tests and diagnostics).</summary>
    internal Task ExtensionsLoad { get; private set; }

    /// <summary>Click on an extension in "Types": "Files" with only the files of extension id <paramref name="extensionId"/> (FR-LIST-04).</summary>
    private void ShowExtensionFiles(int extensionId)
    {
        LargeFilesLoad = LargeFiles.SetExtensionFilterAsync(extensionId);
        SelectedTab = DetailsTab.LargeFiles;
    }

    /// <summary>Last "Large files" load (for tests and diagnostics).</summary>
    internal Task LargeFilesLoad { get; private set; }

    /// <summary>A pane received input focus (behavior in App); another pane drops the chart selection (UX-06).</summary>
    public void ActivatePane(ActivePane pane)
    {
        if (pane != ActivePane)
        {
            ActivePane = pane;
            if (pane != ActivePane.Chart)
            {
                Chart.ClearSelection();
            }

            UpdateSelection();
        }
    }

    /// <summary>The chart selection changed: the chart is the active pane, its selection the target (FR-VIZ-04, UX-06).</summary>
    void IChartHost.ChartSelectionChanged()
    {
        ActivePane = ActivePane.Chart;
        UpdateSelection();
    }

    Task IChartHost.OpenAsync(NodeId id) => Actions.OpenNodeAsync(id);

    /// <summary>
    /// "N small items" of <paramref name="folder"/> were clicked (FR-VIZ-02): an aggregate deeper than ring 1 first makes its
    /// folder the focus (owner, 2026-12-06), then "Contents" lists only the focus's small items.
    /// </summary>
    void IChartHost.ShowSmallItems(NodeId folder)
    {
        NavigateTo(folder);
        if (Focus != folder)
        {
            return;
        }

        ContentLoad = Content.ShowSmallItemsAsync();
        SelectedTab = DetailsTab.Content;
    }

    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoUp))]
    public partial NodeId Focus { get; private set; }

    public bool CanGoUp => !Focus.IsNone && Focus != Tree.Root;

    /// <summary>Chart center: name, size, file count; "Empty" for a zero-sized focus (UX-06, FR-MODEL-02).</summary>
    [ObservableProperty]
    public partial string FocusName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FocusSizeText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FocusFilesText { get; private set; } = string.Empty;

    /// <summary>The scanned path has a volume to show in the chart footer (UX-02); not for UNC or a vanished one.</summary>
    public bool HasVolumeSpace { get; }

    public string VolumeUsedText { get; } = string.Empty;

    public string VolumeFreeText { get; } = string.Empty;

    public string VolumeTotalText { get; } = string.Empty;

    /// <summary>Used, 0…100 (for <c>ProgressBar</c>).</summary>
    public double VolumeUsedPercent { get; }

    /// <summary>Less than 10% free: the bar takes the critical color (UX-02, as on the start screen).</summary>
    public bool IsVolumeLowSpace { get; }

    /// <summary>Left part of the status bar (UX-02, FR-VIZ-03): what is under the pointer, otherwise the selection.</summary>
    [ObservableProperty]
    public partial StatusDetail StatusDetail { get; private set; } = StatusDetail.None;

    private void ShowHover(ChartHover? hover)
    {
        _hover = hover;
        UpdateStatusDetail();
    }

    private void UpdateStatusDetail() => StatusDetail = _hover is { } hover
        ? new StatusDetail(_display.Strings.GetString("Status_UnderCursor"), hover.Path, hover.Details)
        : DescribeSelection();

    /// <summary>One item — path, size, files, date; several — "N items" and the total size (UX-02).</summary>
    private StatusDetail DescribeSelection()
    {
        var tree = Tree;
        var valid = Actions.Selection.Where(tree.IsValid).ToList();
        if (valid.Count == 0)
        {
            return StatusDetail.None;
        }

        var strings = _display.Strings;
        string label = strings.GetString("Status_Selected");
        if (valid.Count == 1)
        {
            var id = valid[0];
            var info = tree.GetInfo(id);
            return new StatusDetail(
                label,
                NodeVisuals.FullPath(tree, id, info.Flags, strings),
                _display.Details(_size(info), info.IsDirectory ? info.FileCount : -1, info.LastWrite));
        }

        long total = 0;
        foreach (var id in valid)
        {
            var info = tree.GetInfo(id);
            total += _size(info);
        }

        return new StatusDetail(label, strings.Format("Selection_CountFormat", _display.Count(valid.Count)), _display.Size(total));
    }

    /// <summary>"Scan: N files · X · 0:24" (UX-02).</summary>
    public string StatusText { get; }

    public bool Cancelled { get; }

    public bool HasErrors { get; }

    /// <summary>"N inaccessible" of the status bar, the only place for access errors (FR-SCAN-05, UX-05).</summary>
    public string ErrorsStatusText { get; }

    public IReadOnlyList<ScanErrorItem> ErrorItems { get; }

    /// <summary>More errors than are stored in the list (<see cref="ScanOptions.MaxStoredErrors"/>).</summary>
    public bool ErrorListTruncated { get; }

    /// <summary>"Scan interrupted — data incomplete" (FR-SCAN-03 AC2, UX-05).</summary>
    [ObservableProperty]
    public partial bool IsCancelledBarOpen { get; set; }

    /// <summary>Navigate to a folder (tree, "Contents", breadcrumbs). A nonexistent node is ignored (FR-MODEL-01).</summary>
    public void NavigateTo(NodeId id)
    {
        if (_navigating || !Tree.IsValid(id) || !Tree.GetInfo(id).IsDirectory || id == Focus)
        {
            return;
        }

        _navigating = true;
        try
        {
            Focus = id;
            FolderTree.Reveal(id);
            ShowFocus();
        }
        finally
        {
            _navigating = false;
        }
    }

    /// <summary>One level up (Backspace, Alt+↑ — UX-09).</summary>
    public void GoUp()
    {
        if (CanGoUp)
        {
            NavigateTo(Tree.GetParent(Focus));
        }
    }

    /// <summary>Analyzes a folder above the scanned one: a breadcrumb leads there, the model does not (UX-02).</summary>
    internal Func<string, Task>? AnalyzeFolder { get; init; }

    /// <summary>The remembered "Categories | Extensions" choice (UX-07); the app passes one that outlives a scan.</summary>
    internal TypesViewMemory TypesView { get; init; } = new();

    /// <summary>The last scan a breadcrumb started (for tests).</summary>
    internal Task LastBreadcrumbScan { get; private set; } = Task.CompletedTask;

    [RelayCommand]
    public void NavigateToBreadcrumb(int index)
    {
        if (index < 0 || index >= Breadcrumbs.Count)
        {
            return;
        }

        var item = Breadcrumbs[index];
        if (item.ScanPath is not { } path)
        {
            NavigateTo(item.Id);
        }
        else if (AnalyzeFolder is not null)
        {
            LastBreadcrumbScan = AnalyzeFolder(path);
        }
    }

    /// <summary>
    /// Applies a deletion result (FR-ACT-09, FR-MODEL-01): only what is gone from disk leaves the model; a folder deleted
    /// partially loses the reported objects and is marked incomplete if its contents are unclear. Focus moves to the nearest
    /// existing ancestor; tree, breadcrumbs, summary and "Contents" are rebuilt; the selection is cleared.
    /// If the volume is gone after the operation (<paramref name="volumeAvailable"/> is false), "gone without a report" proves
    /// nothing: such objects stay in the model (NFR-REL-03).
    /// </summary>
    internal async Task<DeletionSummary> ApplyDeletionAsync(IReadOnlyList<DeleteTarget> targets, DeleteResult result, bool volumeAvailable = true)
    {
        await Task.WhenAll(Content.IdleAsync(), LargeFiles.IdleAsync(), Categories.IdleAsync(), Extensions.IdleAsync(), Chart.IdleAsync()); // single writer: no background reader on the tree (ARC-04)
        var tree = Tree;
        var focusChain = new List<NodeId>();
        for (var n = Focus; tree.IsValid(n); n = tree.GetParent(n))
        {
            focusChain.Add(n);
        }

        List<NodeId> recycled = [];
        List<NodeId> destroyed = [];
        List<NodeId> vanished = [];
        List<NodeId> incomplete = [];
        int notDeleted = 0;
        for (int i = 0; i < targets.Count && i < result.Items.Count; i++)
        {
            var id = targets[i].Id;
            if (!tree.IsValid(id))
            {
                continue;
            }

            var item = result.Items[i];
            switch (item.Outcome)
            {
                case DeleteOutcome.Recycled:
                    recycled.Add(id);
                    break;
                case DeleteOutcome.Destroyed:
                    destroyed.Add(id);
                    break;
                case DeleteOutcome.Missing when volumeAvailable:
                    vanished.Add(id);
                    break;
                case DeleteOutcome.Missing:
                    break;
                default:
                    notDeleted++;
                    CollectPartial(tree, id, item.Nested, result.Unattributed, vanished, incomplete);
                    break;
            }
        }

        var recycledRemoval = tree.RemoveSubtrees(recycled);
        var destroyedRemoval = tree.RemoveSubtrees(destroyed);
        tree.RemoveSubtrees(vanished);
        foreach (var id in incomplete)
        {
            tree.AddFlags(id, NodeTraits.Incomplete);
        }

        if (recycled.Count + destroyed.Count + vanished.Count + incomplete.Count > 0)
        {
            Refresh(focusChain.FirstOrDefault(tree.IsValid, tree.Root));
        }

        // I2: sizes "on disk"; the On disk / Logical toggle — I7.2 (FR-SCAN-08).
        return new DeletionSummary(recycled.Count, destroyed.Count, notDeleted, recycledRemoval.Allocated, destroyedRemoval.Allocated);
    }

    /// <summary>
    /// A folder still on disk after deletion: objects Windows reported as deleted inside it leave the model; if they cannot be
    /// found or some reports could not be attributed, the folder is marked incomplete (its contents are unclear).
    /// </summary>
    private static void CollectPartial(FileTree tree, NodeId folder, IReadOnlyList<string> nested, bool unattributed, List<NodeId> vanished, List<NodeId> incomplete)
    {
        if (!tree.GetInfo(folder).IsDirectory)
        {
            return;
        }

        bool unclear = unattributed;
        foreach (string relative in nested)
        {
            var node = tree.FindDescendant(folder, relative);
            if (node.IsNone || node == folder)
            {
                unclear = true;
            }
            else
            {
                vanished.Add(node);
            }
        }

        if (unclear)
        {
            incomplete.Add(folder);
        }
    }

    /// <summary>
    /// Discarding the result before a new scan or returning to start: breaks references to the model from objects
    /// that XAML may hold (rows, collections) — otherwise the tree is not freed for garbage collection.
    /// </summary>
    internal void Detach()
    {
        FolderTree.Detach();
        Content.Detach();
        LargeFiles.Detach();
        Categories.Detach();
        Extensions.Detach();
        Chart.Detach();
        Breadcrumbs.Clear();
        Tree = DetachedTree; // the tree itself is released even if someone still holds this view model
        Actions.SetSelection([]);
        UpdateStatusDetail();
    }

    /// <summary>
    /// Selection for actions: the selected "Contents" rows if it is active and something is selected in it; otherwise the focus
    /// (as in File Explorer: nothing selected — the action applies to the open folder).
    /// </summary>
    private void UpdateSelection()
    {
        IReadOnlyList<NodeId> selection = ActivePane switch
        {
            ActivePane.Content when Content.SelectedRows.Count > 0 => [.. Content.SelectedRows.Select(r => r.Id)],
            ActivePane.LargeFiles when LargeFiles.SelectedRows.Count > 0 => [.. LargeFiles.SelectedRows.Select(r => r.Id)],
            ActivePane.Chart when Tree.IsValid(Chart.SelectedNode) => [Chart.SelectedNode],
            _ => Focus.IsNone ? [] : [Focus],
        };
        Actions.SetSelection(selection);
        UpdateStatusDetail();
    }

    /// <summary>The model changed under the screen: everything shown is rebuilt around <paramref name="focus"/>.</summary>
    private void Refresh(NodeId focus)
    {
        _navigating = true;
        try
        {
            Content.SetSelectedRows([]);
            LargeFiles.SetSelectedRows([]);
            Focus = focus;
            FolderTree.Refresh(focus);
            ShowFocus();
        }
        finally
        {
            _navigating = false;
        }
    }

    /// <summary>Header, selection and all detail lists follow the current <see cref="Focus"/>.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(ContentLoad), nameof(LargeFilesLoad), nameof(CategoriesLoad), nameof(ExtensionsLoad), nameof(ChartLoad))]
    private void ShowFocus()
    {
        Chart.ClearSelection(); // a file selected on the chart belongs to the previous picture
        UpdateBreadcrumbs();
        UpdateFocusSummary();
        UpdateSelection();
        ContentLoad = Content.LoadAsync(Focus);
        LargeFilesLoad = LargeFiles.LoadAsync(Focus);
        CategoriesLoad = Categories.LoadAsync(Focus);
        ExtensionsLoad = Extensions.LoadAsync(Focus);
        ChartLoad = Chart.LoadAsync(Focus);
    }

    private static FileTree CreateDetachedTree()
    {
        var tree = new FileTree("-");
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    private void UpdateFocusSummary()
    {
        var info = Tree.GetInfo(Focus);
        FocusName = Focus == Tree.Root ? PathCrumbs.NameOf(Tree.RootPath) : Tree.GetName(Focus).ToString();
        FocusSizeText = _display.Size(info.Allocated);
        FocusFilesText = info.Allocated > 0
            ? _display.Strings.Format("Focus_FilesFormat", _display.Count(info.FileCount))
            : _display.Strings.GetString("Focus_Empty");
    }

    private void UpdateBreadcrumbs()
    {
        var chain = new List<BreadcrumbItem>();
        for (var n = Focus; !n.IsNone; n = Tree.GetParent(n))
        {
            // The scanned folder by its own name: the folders above it are crumbs of their own.
            string name = n == Tree.Root ? PathCrumbs.Split(Tree.RootPath)[^1].Name : Tree.GetName(n).ToString();
            chain.Add(new BreadcrumbItem(n, name));
        }

        chain.AddRange(PathCrumbs.Split(Tree.RootPath).SkipLast(1).Reverse().Select(c => new BreadcrumbItem(NodeId.None, c.Name, c.Path)));
        chain.Reverse();
        Breadcrumbs.Clear();
        foreach (var item in chain)
        {
            Breadcrumbs.Add(item);
        }
    }
}
