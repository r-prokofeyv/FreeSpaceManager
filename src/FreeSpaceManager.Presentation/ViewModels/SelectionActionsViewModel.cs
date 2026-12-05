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

    /// <summary>"Large files": the selected rows, or the focus if there are none (FR-LIST-02).</summary>
    LargeFiles = 2,
}

/// <summary>Object to delete: the node and its path taken when the command started.</summary>
internal readonly record struct DeleteTarget(NodeId Id, string Path);

/// <summary>What deletion changed in the model (for the message, ADR-010).</summary>
internal sealed record DeletionSummary(int Recycled, int Destroyed, int NotDeleted, long RecycledBytes, long DestroyedBytes);

/// <summary>
/// "Selected" card and actions on the selection (FR-ACT-01..04, FR-ACT-06, FR-VIZ-08; UX-02, UX-08, UX-09): Open,
/// Show in File Explorer, Copy path, Properties, Delete. Selection is <see cref="NodeId"/>; nodes are validated before
/// an action (FR-MODEL-01). User paths are not written to the Info log (NFR-LOG-01).
/// </summary>
public sealed partial class SelectionActionsViewModel : ObservableObject
{
    private readonly Func<FileTree> _tree;
    private readonly DisplayContext _display;
    private readonly SizeModeSelector _size;
    private readonly FileActionServices _services;
    private readonly Func<IReadOnlyList<DeleteTarget>, DeleteResult, bool, Task<DeletionSummary>> _applyDeletion;

    internal SelectionActionsViewModel(
        Func<FileTree> tree,
        DisplayContext display,
        SizeModeSelector size,
        FileActionServices services,
        VolumeWatch volume,
        Func<IReadOnlyList<DeleteTarget>, DeleteResult, bool, Task<DeletionSummary>> applyDeletion)
    {
        _tree = tree;
        _display = display;
        _size = size;
        _services = services;
        _applyDeletion = applyDeletion;
        Volume = volume;
        Volume.PropertyChanged += OnVolumeChanged;
    }

    /// <summary>The scanned volume (NFR-REL-03): when it is gone, every file action is disabled.</summary>
    public VolumeWatch Volume { get; }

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

    /// <summary>A deletion is being confirmed or is running (Windows windows may be open): actions and F5 are unavailable.</summary>
    [ObservableProperty]
    public partial bool IsDeleting { get; private set; }

    /// <summary>Why "Delete" is unavailable for the selection (the scan root), or an empty string.</summary>
    [ObservableProperty]
    public partial string DeleteHint { get; private set; } = string.Empty;

    /// <summary>Deletion result: "Moved X to the Recycle Bin…" (ADR-010, UX-08).</summary>
    [ObservableProperty]
    public partial string DeleteMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDeleteMessageOpen { get; set; }

    /// <summary>Something went to the Recycle Bin: the message offers to open it.</summary>
    [ObservableProperty]
    public partial bool CanOpenRecycleBin { get; private set; }

    private FileTree Tree => _tree();

    /// <summary>New selection (from <see cref="ResultsViewModel"/>): the card and command availability.</summary>
    internal void SetSelection(IReadOnlyList<NodeId> selection)
    {
        Selection = selection;
        UpdateCard();
        var tree = Tree;
        DeleteHint = tree.IsValid(tree.Root) && selection.Contains(tree.Root) ? _display.Strings.GetString("Delete_RootHint") : string.Empty;
        NotifyCommands();
    }

    partial void OnIsDeletingChanged(bool value) => NotifyCommands();

    private void OnVolumeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VolumeWatch.IsUnavailable) && Volume.IsUnavailable)
        {
            IsActionErrorOpen = false; // the volume InfoBar explains it (UX-05)
            NotifyCommands();
        }
    }

    /// <summary>
    /// Del, button, menu (FR-ACT-06, ADR-017): to the Recycle Bin as in File Explorer — Windows asks for confirmation if the
    /// user turned it on, shows progress and errors, and asks before a permanent deletion; with the Windows confirmation off
    /// the app asks instead (ADR-019). The model then drops exactly what is gone from disk (FR-ACT-09).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    public async Task DeleteAsync()
    {
        // The volume is probed first (NFR-REL-03): on a vanished volume everything would look "gone without a report".
        if (!CanDelete() || !await Volume.EnsureAvailableAsync() || !CanDelete())
        {
            return;
        }

        var tree = Tree;
        List<DeleteTarget> targets = [.. Selection.Select(id => new DeleteTarget(id, tree.GetFullPath(id)))];
        List<string> paths = [.. targets.Select(t => t.Path)];
        IsDeleting = true;
        IsActionErrorOpen = false;
        IsDeleteMessageOpen = false;
        try
        {
            if (!await IsConfirmedAsync(tree, targets))
            {
                return;
            }

            DeleteResult result;
            try
            {
                result = await _services.Shell.DeleteAsync(paths, CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                await ReportVolumeActionAsync(FileAction.Delete, ShellOutcome.Failure(ex.HResult), paths);
                return;
            }

            _services.Log.DeleteCompleted(result);
            // The volume vanished during the operation: only what Windows reported leaves the model.
            bool volumeAvailable = await Volume.EnsureAvailableAsync();
            if (ReferenceEquals(tree, Tree))
            {
                ShowDeleteResult(await _applyDeletion(targets, result, volumeAvailable));
            }
        }
        finally
        {
            IsDeleting = false;
        }
    }

    /// <summary>
    /// Exactly one question per deletion (ADR-019): Windows asks if its confirmation is on; otherwise the app does, and
    /// "Cancel" is the default. If the setting cannot be read, the app asks. While the dialog is open the volume can vanish
    /// or the result can be replaced, so both are checked again.
    /// </summary>
    private async Task<bool> IsConfirmedAsync(FileTree tree, List<DeleteTarget> targets)
    {
        bool windowsAsks;
        try
        {
            windowsAsks = await _services.Shell.ConfirmsRecycleAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            windowsAsks = false;
        }

        if (windowsAsks)
        {
            return true;
        }

        var strings = _display.Strings;
        var choice = await _services.Dialogs.ShowAsync(new DialogRequest(
            strings.GetString("DeleteConfirm_Title"),
            DescribeForDeletion(tree, targets),
            strings.GetString("DeleteConfirm_Delete"),
            strings.GetString("Dialog_Cancel"),
            DialogChoice.Close));
        return choice == DialogChoice.Primary && await Volume.EnsureAvailableAsync() && ReferenceEquals(tree, Tree);
    }

    /// <summary>What is about to be deleted: a file or a folder with its size and path; several — count, size, first paths.</summary>
    private string DescribeForDeletion(FileTree tree, List<DeleteTarget> targets)
    {
        var strings = _display.Strings;
        if (targets.Count == 1)
        {
            var id = targets[0].Id;
            var info = tree.GetInfo(id);
            string name = tree.GetName(id).ToString();
            string what = info.IsDirectory
                ? strings.Format("DeleteConfirm_FolderFormat", name, _display.Count(info.FileCount), _display.Size(_size(info)))
                : strings.Format("DeleteConfirm_FileFormat", name, _display.Size(_size(info)));
            return what + Environment.NewLine + Environment.NewLine + targets[0].Path;
        }

        const int Shown = 5;
        long total = targets.Sum(t => _size(tree.GetInfo(t.Id)));
        var lines = new List<string>
        {
            strings.Format("DeleteConfirm_ManyFormat", _display.Count(targets.Count), _display.Size(total)),
            string.Empty,
        };
        lines.AddRange(targets.Take(Shown).Select(t => t.Path));
        if (targets.Count > Shown)
        {
            lines.Add(strings.Format("DeleteConfirm_MoreFormat", _display.Count(targets.Count - Shown)));
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>"Open Recycle Bin" in the deletion message (ADR-010).</summary>
    [RelayCommand]
    public async Task OpenRecycleBinAsync()
    {
        var outcome = await RunShellAsync(() => _services.Shell.OpenRecycleBinAsync(CancellationToken.None));
        // No volume probe: the Recycle Bin does not depend on the scanned volume.
        ShowOutcome(FileAction.OpenRecycleBin, outcome, []);
    }

    /// <summary>Open (Enter, double-click, menu; FR-ACT-01, ADR-018): as in File Explorer; a cloud one — with a warning.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnOne))]
    public Task OpenAsync() => OpenNodeAsync(Selection.Count == 1 ? Selection[0] : NodeId.None);

    /// <summary>Ctrl+E (FR-ACT-02): one File Explorer window per folder; more than 5 windows — a question.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnAll))]
    public async Task ShowInExplorerAsync()
    {
        if (!await Volume.EnsureAvailableAsync())
        {
            return;
        }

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

        await ReportVolumeActionAsync(FileAction.ShowInExplorer, outcome, paths);
    }

    /// <summary>
    /// Ctrl+Shift+C (FR-ACT-03): full paths, one line per path. Disabled with the volume like every file action
    /// (NFR-REL-03, owner 2026-12-04).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanActOnAll))]
    public async Task CopyPathAsync()
    {
        if (!await Volume.EnsureAvailableAsync())
        {
            return;
        }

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
        if (!await Volume.EnsureAvailableAsync())
        {
            return;
        }

        var paths = ActionablePaths();
        if (paths.Count != 1)
        {
            return;
        }

        var outcome = await RunShellAsync(() => _services.Shell.ShowPropertiesAsync(paths[0], CancellationToken.None));
        await ReportVolumeActionAsync(FileAction.Properties, outcome, paths);
    }

    /// <summary>Open a node (Enter/double-click on a file in "Contents"); bypasses the command, so the volume is checked here too.</summary>
    internal async Task OpenNodeAsync(NodeId id)
    {
        if (IsDeleting || !IsActionable(id) || !await Volume.EnsureAvailableAsync() || !IsActionable(id))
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
        await ReportVolumeActionAsync(FileAction.Open, outcome, [path]);
    }

    /// <summary>Common gate of file actions: no deletion running, the volume is not known to be gone (NFR-REL-03).</summary>
    private bool CanAct() => !IsDeleting && !Volume.IsUnavailable;

    private bool CanActOnOne() => CanAct() && Selection.Count == 1 && IsActionable(Selection[0]);

    private bool CanActOnAll() => CanAct() && Selection.Count > 0 && Selection.All(IsActionable);

    /// <summary>The scan root is not deleted: the model cannot remove its root (<see cref="DeleteHint"/>).</summary>
    private bool CanDelete() => CanActOnAll() && !Selection.Contains(Tree.Root);

    private void NotifyCommands()
    {
        OpenCommand.NotifyCanExecuteChanged();
        ShowInExplorerCommand.NotifyCanExecuteChanged();
        CopyPathCommand.NotifyCanExecuteChanged();
        PropertiesCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Message after deletion (ADR-010): no promise of free space while files are in the Recycle Bin; nothing gone — no message.</summary>
    private void ShowDeleteResult(DeletionSummary summary)
    {
        if (summary.Recycled + summary.Destroyed == 0)
        {
            return;
        }

        var strings = _display.Strings;
        var parts = new List<string>(3);
        if (summary.Recycled > 0)
        {
            parts.Add(strings.Format("Delete_RecycledFormat", _display.Size(summary.RecycledBytes)));
        }

        if (summary.Destroyed > 0)
        {
            parts.Add(strings.Format("Delete_DestroyedFormat", _display.Size(summary.DestroyedBytes)));
        }

        if (summary.NotDeleted > 0)
        {
            parts.Add(strings.Format("Delete_NotDeletedFormat", _display.Count(summary.NotDeleted)));
        }

        DeleteMessage = string.Join(" ", parts);
        CanOpenRecycleBin = summary.Recycled > 0;
        IsDeleteMessageOpen = true;
    }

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

    private void ShowOutcome(FileAction action, ShellOutcome outcome, List<string> paths)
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

    /// <summary>
    /// As <see cref="ShowOutcome"/>, but an error that may mean "the volume is gone" probes the volume first (ARC-07): if it is gone,
    /// the volume InfoBar replaces the action error.
    /// </summary>
    private async Task ReportVolumeActionAsync(FileAction action, ShellOutcome outcome, List<string> paths)
    {
        if (outcome.IsError && IsVolumeGoneError(outcome.Win32Error) && !await Volume.EnsureAvailableAsync())
        {
            _services.Log.ActionCompleted(action, paths.Count, outcome.Win32Error, paths);
            return;
        }

        ShowOutcome(action, outcome, paths);
    }

    private static readonly int[] VolumeGoneCodes = [3, 21, 53, 55, 67, 1231];

    /// <summary>
    /// PATH_NOT_FOUND, NOT_READY, BAD_NETPATH, DEV_NOT_EXIST, BAD_NET_NAME, NETWORK_UNREACHABLE — also as an HRESULT
    /// <c>0x8007xxxx</c> (exceptions).
    /// </summary>
    internal static bool IsVolumeGoneError(int code)
    {
        if ((uint)code >> 16 == 0x8007)
        {
            code &= 0xFFFF;
        }

        return VolumeGoneCodes.Contains(code);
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
