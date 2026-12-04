using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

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

    internal ResultsViewModel(ScanResult result, DisplayContext display, Action<int, TimeSpan>? contentApplied = null, FileActionServices? actions = null)
    {
        _display = display;
        _tree = result.Tree;
        Cancelled = result.Cancelled;
        HasErrors = result.ErrorCount > 0;
        ErrorListTruncated = result.ErrorCount > result.Errors.Count;
        SizeModeSelector size = static (in NodeInfo info) => info.Allocated; // I2: "On disk"; the toggle — I3 (FR-SCAN-08)
        Actions = new SelectionActionsViewModel(() => _tree, display, size, actions ?? InertActions.Instance);
        Content = new ContentListViewModel(Tree, display, size, NavigateTo, contentApplied, Actions.OpenNodeAsync);
        Content.SelectedRowsChanged += (_, _) => UpdateSelection();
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
    }

    /// <summary>Empty placeholder tree after <see cref="Detach"/>: the scan model is released.</summary>
    internal static FileTree DetachedTree { get; } = CreateDetachedTree();

    /// <summary>Scan tree; after <see cref="Detach"/> — <see cref="DetachedTree"/>.</summary>
    public FileTree Tree => _tree;

    /// <summary>Last "Contents" load (for tests and diagnostics).</summary>
    internal Task ContentLoad { get; private set; } = Task.CompletedTask;

    public string RootPath => Tree.RootPath;

    public FolderTreeViewModel FolderTree { get; }

    public ContentListViewModel Content { get; }

    /// <summary>"Selected" card and actions on the selection (FR-ACT-01..04).</summary>
    public SelectionActionsViewModel Actions { get; }

    /// <summary>The pane where the user last made a selection: the selection depends on it (UX-08).</summary>
    public ActivePane ActivePane { get; private set; } = ActivePane.Tree;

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
    /// Discarding the result before a new scan or returning to start: breaks references to the model from objects
    /// that XAML may hold (rows, collections) — otherwise the tree is not freed for garbage collection.
    /// </summary>
    internal void Detach()
    {
        FolderTree.Detach();
        Content.Detach();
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
        IReadOnlyList<NodeId> selection = ActivePane == ActivePane.Content && Content.SelectedRows.Count > 0
            ? [.. Content.SelectedRows.Select(r => r.Id)]
            : Focus.IsNone ? [] : [Focus];
        Actions.SetSelection(selection);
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

    public bool TrySetText(string text) => false;

    public Task<DialogChoice> ShowAsync(DialogRequest request) => Task.FromResult(DialogChoice.Close);

    public void ActionCompleted(FileAction action, int objects, int win32Error, IReadOnlyList<string> paths)
    {
    }
}
