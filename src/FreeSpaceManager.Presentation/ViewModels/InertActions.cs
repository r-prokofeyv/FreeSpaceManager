using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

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

    public void ActionFailed(FileAction action, string operation, Exception exception)
    {
    }

    public void VolumeUnavailable(Core.Volumes.VolumeStatus status, int win32Error)
    {
    }
}
