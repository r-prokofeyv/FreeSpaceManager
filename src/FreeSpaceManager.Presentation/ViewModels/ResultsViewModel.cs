using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Details tab (UX-07).</summary>
public enum DetailsTab
{
    Content = 0,
    LargeFiles = 1,
    Categories = 2,
    Extensions = 3,
}

/// <summary><c>BreadcrumbBar</c> item: an ancestor of the focus.</summary>
public sealed record BreadcrumbItem(NodeId Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Access error in the list from the status bar (FR-SCAN-05).</summary>
public sealed record ScanErrorItem(string Path, string Message);

/// <summary>
/// Results screen: folder tree, "Contents", breadcrumbs, "Up", status bar and error InfoBar (UX-02, UX-05).
/// Focus is a <see cref="NodeId"/> (FR-MODEL-01); the chart and its synchronization — I3.
/// </summary>
public sealed partial class ResultsViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private FileTree _tree;
    private bool _navigating;

    internal ResultsViewModel(
        ScanResult result,
        DisplayContext display,
        Action<int, TimeSpan>? contentApplied = null,
        FileActionServices? actions = null,
        VolumeWatch? volume = null,
        FileCategoryClassifier? categories = null)
    {
        _display = display;
        _tree = result.Tree;
        Cancelled = result.Cancelled;
        HasErrors = result.ErrorCount > 0;
        ErrorListTruncated = result.ErrorCount > result.Errors.Count;
        SizeModeSelector size = static (in NodeInfo info) => info.Allocated; // I2: "On disk"; the toggle — I3 (FR-SCAN-08)
        Volume = volume ?? VolumeWatch.None;
        Actions = new SelectionActionsViewModel(() => _tree, display, size, actions ?? InertActions.Instance, Volume, ApplyDeletionAsync);
        Content = new ContentListViewModel(Tree, display, size, NavigateTo, contentApplied, Actions.OpenNodeAsync);
        Content.SelectedRowsChanged += (_, _) => UpdateSelection();
        var classifier = categories ?? FileCategoryClassifier.Default;
        LargeFiles = new LargeFilesViewModel(Tree, display, classifier, SizeMode.Allocated, Actions.OpenNodeAsync); // "On disk" as `size` above
        LargeFiles.SelectedRowsChanged += (_, _) => UpdateSelection();
        Categories = new CategoriesViewModel(Tree, display, classifier, SizeMode.Allocated, ShowCategoryFiles);
        Extensions = new ExtensionsViewModel(Tree, display, classifier, SizeMode.Allocated, ShowExtensionFiles);
        FolderTree = new FolderTreeViewModel(Tree, display, size, NavigateTo);
        ErrorItems = [.. result.Errors.Select(e => new ScanErrorItem(e.Path, ErrorMessages.ForWin32(e.Win32Error, display.Strings)))];

        var root = Tree.GetInfo(Tree.Root);
        StatusText = display.Strings.Format(
            "Status_ScanFormat",
            display.Count(root.FileCount),
            display.Size(root.Allocated),
            DisplayFormat.Elapsed(result.Elapsed, display.Culture));
        ErrorCountText = display.Count(result.ErrorCount);
        AccessErrorsMessage = display.Strings.Format("Results_AccessErrorsFormat", display.Count(result.ErrorCount));
        IsCancelledBarOpen = result.Cancelled;
        IsAccessErrorsBarOpen = result.ErrorCount > 0;
        Focus = Tree.Root;
        UpdateBreadcrumbs();
        UpdateFocusSummary();
        UpdateSelection();
        ContentLoad = Content.LoadAsync(Focus);
        LargeFilesLoad = LargeFiles.LoadAsync(Focus);
        CategoriesLoad = Categories.LoadAsync(Focus);
        ExtensionsLoad = Extensions.LoadAsync(Focus);
    }

    /// <summary>Empty placeholder tree after <see cref="Detach"/>: the scan model is released.</summary>
    internal static FileTree DetachedTree { get; } = CreateDetachedTree();

    /// <summary>Scan tree; after <see cref="Detach"/> — <see cref="DetachedTree"/>.</summary>
    public FileTree Tree => _tree;

    /// <summary>Last "Contents" load (for tests and diagnostics).</summary>
    internal Task ContentLoad { get; private set; }

    public string RootPath => Tree.RootPath;

    public FolderTreeViewModel FolderTree { get; }

    public ContentListViewModel Content { get; }

    /// <summary>"Large files" tab (FR-LIST-02).</summary>
    public LargeFilesViewModel LargeFiles { get; }

    /// <summary>"Types" tab (FR-LIST-03).</summary>
    public CategoriesViewModel Categories { get; }

    /// <summary>"Extensions" tab (FR-LIST-04).</summary>
    public ExtensionsViewModel Extensions { get; }

    /// <summary>Details tab — UX-02 <c>SelectorBar</c>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContentTab), nameof(IsLargeFilesTab), nameof(IsCategoriesTab), nameof(IsExtensionsTab))]
    public partial DetailsTab SelectedTab { get; set; }

    public bool IsContentTab => SelectedTab == DetailsTab.Content;

    /// <summary>"Large files" is shown; setting false shows "Contents".</summary>
    public bool IsLargeFilesTab
    {
        get => SelectedTab == DetailsTab.LargeFiles;
        set => SelectedTab = value ? DetailsTab.LargeFiles : DetailsTab.Content;
    }

    public bool IsCategoriesTab => SelectedTab == DetailsTab.Categories;

    public bool IsExtensionsTab => SelectedTab == DetailsTab.Extensions;

    /// <summary>"Selected" card and actions on the selection (FR-ACT-01..04).</summary>
    public SelectionActionsViewModel Actions { get; }

    /// <summary>Availability of the scanned volume and the "Volume unavailable" InfoBar (NFR-REL-03, UX-05).</summary>
    public VolumeWatch Volume { get; }

    /// <summary>The pane where the user last made a selection: the selection depends on it (UX-08).</summary>
    public ActivePane ActivePane { get; private set; } = ActivePane.Tree;

    /// <summary>
    /// Tab switch: the hidden list must not drive actions (Del would delete what is not on screen), so a hidden active list
    /// passes the role to the shown one ("Types" and "Extensions" have no file selection — the focus); "Large files", "Types" and "Extensions" are computed
    /// only while shown.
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

        LargeFilesLoad = LargeFiles.SetActiveAsync(value == DetailsTab.LargeFiles);
        CategoriesLoad = Categories.SetActiveAsync(value == DetailsTab.Categories);
        ExtensionsLoad = Extensions.SetActiveAsync(value == DetailsTab.Extensions);
    }

    /// <summary>Last "Types" load (for tests and diagnostics).</summary>
    internal Task CategoriesLoad { get; private set; }

    /// <summary>Click in "Types": "Large files" with only the files of <paramref name="category"/> (FR-LIST-03).</summary>
    private void ShowCategoryFiles(FileCategory category)
    {
        LargeFilesLoad = LargeFiles.SetCategoryFilterAsync(category);
        SelectedTab = DetailsTab.LargeFiles;
    }

    /// <summary>Last "Extensions" load (for tests and diagnostics).</summary>
    internal Task ExtensionsLoad { get; private set; }

    /// <summary>Click in "Extensions": "Large files" with only the files of extension id <paramref name="extensionId"/> (FR-LIST-04).</summary>
    private void ShowExtensionFiles(int extensionId)
    {
        LargeFilesLoad = LargeFiles.SetExtensionFilterAsync(extensionId);
        SelectedTab = DetailsTab.LargeFiles;
    }

    /// <summary>Last "Large files" load (for tests and diagnostics).</summary>
    internal Task LargeFilesLoad { get; private set; }

    /// <summary>A pane received input focus (behavior in App).</summary>
    public void ActivatePane(ActivePane pane)
    {
        if (pane != ActivePane)
        {
            ActivePane = pane;
            UpdateSelection();
        }
    }

    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoUp))]
    public partial NodeId Focus { get; private set; }

    public bool CanGoUp => !Focus.IsNone && Focus != Tree.Root;

    /// <summary>Focus summary in the central area (until the I3 chart): name, size, file count (UX-06, center).</summary>
    [ObservableProperty]
    public partial string FocusName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FocusSizeText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FocusFilesText { get; private set; } = string.Empty;

    /// <summary>"Scan: N files · X · 0:24" (UX-02).</summary>
    public string StatusText { get; }

    public bool Cancelled { get; }

    public bool HasErrors { get; }

    public string ErrorCountText { get; }

    public IReadOnlyList<ScanErrorItem> ErrorItems { get; }

    /// <summary>More errors than are stored in the list (<see cref="ScanOptions.MaxStoredErrors"/>).</summary>
    public bool ErrorListTruncated { get; }

    /// <summary>"Scan interrupted — data incomplete" (FR-SCAN-03 AC2, UX-05).</summary>
    [ObservableProperty]
    public partial bool IsCancelledBarOpen { get; set; }

    /// <summary>"N access errors — sizes may be understated" (FR-SCAN-05, UX-05).</summary>
    [ObservableProperty]
    public partial bool IsAccessErrorsBarOpen { get; set; }

    public string AccessErrorsMessage { get; }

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
            UpdateBreadcrumbs();
            UpdateFocusSummary();
            UpdateSelection();
            ContentLoad = Content.LoadAsync(id);
            LargeFilesLoad = LargeFiles.LoadAsync(id);
            CategoriesLoad = Categories.LoadAsync(id);
            ExtensionsLoad = Extensions.LoadAsync(id);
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

    [RelayCommand]
    public void NavigateToBreadcrumb(int index)
    {
        if (index >= 0 && index < Breadcrumbs.Count)
        {
            NavigateTo(Breadcrumbs[index].Id);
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
        await Task.WhenAll(Content.IdleAsync(), LargeFiles.IdleAsync(), Categories.IdleAsync(), Extensions.IdleAsync()); // single writer: no background reader on the tree (ARC-04)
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
        Volume.Dispose();
        FolderTree.Detach();
        Content.Detach();
        LargeFiles.Detach();
        Categories.Detach();
        Extensions.Detach();
        Breadcrumbs.Clear();
        _tree = DetachedTree; // the tree itself is released even if someone still holds this view model
        Actions.SetSelection([]);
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
            _ => Focus.IsNone ? [] : [Focus],
        };
        Actions.SetSelection(selection);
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
            UpdateBreadcrumbs();
            UpdateFocusSummary();
            UpdateSelection();
            ContentLoad = Content.LoadAsync(focus);
            LargeFilesLoad = LargeFiles.LoadAsync(focus);
            CategoriesLoad = Categories.LoadAsync(focus);
            ExtensionsLoad = Extensions.LoadAsync(focus);
        }
        finally
        {
            _navigating = false;
        }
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
        FocusName = Focus == Tree.Root ? Tree.RootPath : Tree.GetName(Focus).ToString();
        FocusSizeText = _display.Size(info.Allocated);
        FocusFilesText = _display.Strings.Format("Focus_FilesFormat", _display.Count(info.FileCount));
    }

    private void UpdateBreadcrumbs()
    {
        var chain = new List<BreadcrumbItem>();
        for (var n = Focus; !n.IsNone; n = Tree.GetParent(n))
        {
            string name = n == Tree.Root ? Tree.RootPath : Tree.GetName(n).ToString();
            chain.Add(new BreadcrumbItem(n, name));
        }

        chain.Reverse();
        Breadcrumbs.Clear();
        foreach (var item in chain)
        {
            Breadcrumbs.Add(item);
        }
    }
}

/// <summary>Stub services for when the results screen is created without actions (navigation tests): they do nothing.</summary>
internal sealed class InertActions : Core.Shell.IShellService, IClipboard, IDialogService, IActionLog
{
    private static readonly InertActions Shared = new();

    public static FileActionServices Instance { get; } = new(Shared, Shared, Shared, Shared);

    private static Task<Core.Shell.ShellOutcome> NotSupported => Task.FromResult(Core.Shell.ShellOutcome.Failure(50));

    public Task<Core.Shell.ShellOutcome> OpenAsync(string path, CancellationToken cancellationToken) => NotSupported;

    public Task<Core.Shell.ShellOutcome> ShowInExplorerAsync(Core.Shell.ExplorerSelection selection, CancellationToken cancellationToken) => NotSupported;

    public Task<Core.Shell.ShellOutcome> ShowPropertiesAsync(string path, CancellationToken cancellationToken) => NotSupported;

    public Task<bool> ConfirmsRecycleAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<DeleteResult> DeleteAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken) =>
        Task.FromResult(new DeleteResult([.. paths.Select(p => new DeleteItemResult(p, DeleteOutcome.NotDeleted, []))]));

    public Task<Core.Shell.ShellOutcome> OpenRecycleBinAsync(CancellationToken cancellationToken) => NotSupported;

    public bool TrySetText(string text) => false;

    public Task<DialogChoice> ShowAsync(DialogRequest request) => Task.FromResult(DialogChoice.Close);

    public void ActionCompleted(FileAction action, int objects, int win32Error, IReadOnlyList<string> paths)
    {
    }

    public void DeleteCompleted(DeleteResult result)
    {
    }

    public void VolumeUnavailable(Core.Volumes.VolumeStatus status, int win32Error)
    {
    }
}
