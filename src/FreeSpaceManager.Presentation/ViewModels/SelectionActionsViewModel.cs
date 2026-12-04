using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>The pane in which the user selects objects.</summary>
public enum ActivePane
{
    /// <summary>Folder tree: the focus is selected.</summary>
    Tree = 0,

    /// <summary>"Contents": the selected rows, or the focus if there are none.</summary>
    Content = 1,
}

/// <summary>
/// "Selected" card and actions on the selection (FR-ACT-01..04, FR-VIZ-08; UX-02, UX-09): Open, Show in File Explorer,
/// Copy path, Properties. Selection is <see cref="NodeId"/>; nodes are validated before an action (FR-MODEL-01).
/// User paths are not written to the Info log (NFR-LOG-01).
/// </summary>
public sealed partial class SelectionActionsViewModel : ObservableObject
{
    private readonly Func<FileTree> _tree;
    private readonly DisplayContext _display;
    private readonly SizeModeSelector _size;
    private readonly FileActionServices _services;

    internal SelectionActionsViewModel(Func<FileTree> tree, DisplayContext display, SizeModeSelector size, FileActionServices services)
    {
        _tree = tree;
        _display = display;
        _size = size;
        _services = services;
    }

    /// <summary>Selected nodes in list order.</summary>
    public IReadOnlyList<NodeId> Selection { get; private set; } = [];

    /// <summary>Object name or "N objects".</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    /// <summary>Size, file count, date (single object) or total size (several).</summary>
    [ObservableProperty]
    public partial string Details { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ActionErrorMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsActionErrorOpen { get; set; }

    private FileTree Tree => _tree();

    /// <summary>New selection (from <see cref="ResultsViewModel"/>): the card and command availability.</summary>
    internal void SetSelection(IReadOnlyList<NodeId> selection)
    {
        Selection = selection;
        UpdateCard();
        OpenCommand.NotifyCanExecuteChanged();
        ShowInExplorerCommand.NotifyCanExecuteChanged();
        CopyPathCommand.NotifyCanExecuteChanged();
        PropertiesCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Open (Enter, double-click, menu; FR-ACT-01, ADR-018): as in File Explorer; a cloud one — with a warning.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnOne))]
    public Task OpenAsync() => OpenNodeAsync(Selection.Count == 1 ? Selection[0] : NodeId.None);

    /// <summary>Ctrl+E (FR-ACT-02): one File Explorer window per folder; more than 5 windows — a question.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnAll))]
    public async Task ShowInExplorerAsync()
    {
        var paths = ActionablePaths();
        if (paths.Count == 0)
        {
            return;
        }

        var groups = ExplorerSelection.Group(paths);
        if (groups.Count > ExplorerSelection.MaxWindowsWithoutConfirmation)
        {
            var strings = _display.Strings;
            var choice = await _services.Dialogs.ShowAsync(new DialogRequest(
                strings.GetString("Explorer_ManyTitle"),
                strings.Format("Explorer_ManyContentFormat", _display.Count(groups.Count)),
                strings.GetString("Explorer_ManyOpen"),
                strings.GetString("Dialog_Cancel"),
                DialogChoice.Primary));
            if (choice != DialogChoice.Primary)
            {
                return;
            }
        }

        var outcome = ShellOutcome.Success;
        foreach (var group in groups)
        {
            var result = await RunShellAsync(() => _services.Shell.ShowInExplorerAsync(group, CancellationToken.None));
            if (result.IsError && !outcome.IsError)
            {
                outcome = result;
            }
        }

        Report(FileAction.ShowInExplorer, outcome, paths);
    }

    /// <summary>Ctrl+Shift+C (FR-ACT-03): full paths, one line per path.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnAll))]
    public void CopyPath()
    {
        var paths = ActionablePaths();
        if (paths.Count == 0)
        {
            return;
        }

        bool copied = _services.Clipboard.TrySetText(string.Join("\r\n", paths));
        _services.Log.ActionCompleted(FileAction.CopyPath, paths.Count, copied ? 0 : -1, paths);
        if (copied)
        {
            IsActionErrorOpen = false;
        }
        else
        {
            ShowError(_display.Strings.GetString("Action_CopyFailed"));
        }
    }

    /// <summary>Alt+Enter (FR-ACT-04): properties of a single object.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnOne))]
    public async Task PropertiesAsync()
    {
        var paths = ActionablePaths();
        if (paths.Count != 1)
        {
            return;
        }

        var outcome = await RunShellAsync(() => _services.Shell.ShowPropertiesAsync(paths[0], CancellationToken.None));
        Report(FileAction.Properties, outcome, paths);
    }

    /// <summary>Open a node (Enter/double-click on a file in "Contents").</summary>
    internal async Task OpenNodeAsync(NodeId id)
    {
        if (!IsActionable(id))
        {
            return;
        }

        var tree = Tree;
        var info = tree.GetInfo(id);
        if (OpenPolicy.RequiresCloudDownload(info))
        {
            var strings = _display.Strings;
            var choice = await _services.Dialogs.ShowAsync(new DialogRequest(
                strings.GetString("OpenCloud_Title"),
                strings.Format("OpenCloud_ContentFormat", tree.GetName(id).ToString(), _display.Size(info.Logical)),
                strings.GetString("OpenCloud_Open"),
                strings.GetString("Dialog_Cancel"),
                DialogChoice.Close)); // default — "Cancel" (owner's decision, ADR-018)
            if (choice != DialogChoice.Primary || !IsActionable(id))
            {
                return;
            }
        }

        string path = Tree.GetFullPath(id);
        var outcome = await RunShellAsync(() => _services.Shell.OpenAsync(path, CancellationToken.None));
        Report(FileAction.Open, outcome, [path]);
    }

    private bool CanActOnOne() => Selection.Count == 1 && IsActionable(Selection[0]);

    private bool CanActOnAll() => Selection.Count > 0 && Selection.All(IsActionable);

    /// <summary>The node exists in the model and corresponds to an object on disk (not "unaccounted").</summary>
    private bool IsActionable(NodeId id)
    {
        var tree = Tree;
        return tree.IsValid(id) && (tree.GetInfo(id).Flags & NodeTraits.Virtual) == 0;
    }

    private List<string> ActionablePaths()
    {
        var tree = Tree;
        return [.. Selection.Where(IsActionable).Select(tree.GetFullPath)];
    }

    private static async Task<ShellOutcome> RunShellAsync(Func<Task<ShellOutcome>> call)
    {
        try
        {
            return await call();
        }
        catch (OperationCanceledException)
        {
            return ShellOutcome.Failure(ShellOutcome.ErrorCancelled);
        }
    }

    private void Report(FileAction action, ShellOutcome outcome, List<string> paths)
    {
        _services.Log.ActionCompleted(action, paths.Count, outcome.Win32Error, paths);
        if (!outcome.IsError)
        {
            IsActionErrorOpen = false;
            return;
        }

        var strings = _display.Strings;
        string name = strings.GetString("Action_" + action);
        ShowError(strings.Format("Action_FailedFormat", name, ErrorMessages.ForWin32(outcome.Win32Error, strings)));
    }

    private void ShowError(string message)
    {
        ActionErrorMessage = message;
        IsActionErrorOpen = true;
    }

    private void UpdateCard()
    {
        var tree = Tree;
        var valid = Selection.Where(tree.IsValid).ToList();
        if (valid.Count == 0)
        {
            Title = string.Empty;
            Details = string.Empty;
            Glyph = string.Empty;
            return;
        }

        var strings = _display.Strings;
        if (valid.Count == 1)
        {
            var id = valid[0];
            var info = tree.GetInfo(id);
            Title = id == tree.Root ? tree.RootPath : NodeVisuals.Name(tree, id, info.Flags, strings);
            Glyph = NodeVisuals.Glyph(info.Flags);
            // "size · N files · date"; an unknown date is not shown.
            var parts = new List<string> { _display.Size(_size(info)) };
            if (info.IsDirectory)
            {
                parts.Add(strings.Format("Focus_FilesFormat", _display.Count(info.FileCount)));
            }

            string date = DisplayFormat.ShortDate(info.LastWrite, _display.Culture);
            if (date.Length > 0)
            {
                parts.Add(date);
            }

            Details = string.Join(" · ", parts);
            return;
        }

        long total = 0;
        foreach (var id in valid)
        {
            var info = tree.GetInfo(id);
            total += _size(info);
        }

        Title = strings.Format("Selection_CountFormat", _display.Count(valid.Count));
        Glyph = NodeVisuals.FileGlyph;
        Details = _display.Size(total);
    }
}
