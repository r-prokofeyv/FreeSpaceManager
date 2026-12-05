namespace FreeSpaceManager.Core.Shell;

/// <summary>
/// Shell operations on objects on disk (ARC-11). Implementation is in FreeSpaceManager.Windows
/// (a dedicated STA thread, the UI thread is not blocked).
/// </summary>
public interface IShellService
{
    /// <summary>Open, like a double click in File Explorer (FR-ACT-01, ADR-018): Windows decides the default action.</summary>
    Task<ShellOutcome> OpenAsync(string path, CancellationToken cancellationToken);

    /// <summary>One File Explorer window with selected objects of one folder (FR-ACT-02).</summary>
    Task<ShellOutcome> ShowInExplorerAsync(ExplorerSelection selection, CancellationToken cancellationToken);

    /// <summary>Properties window of a single object (FR-ACT-04).</summary>
    Task<ShellOutcome> ShowPropertiesAsync(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the user has the Windows confirmation of moving to the Recycle Bin turned on (read now, not cached).
    /// When it is off, the app asks itself (ADR-019).
    /// </summary>
    Task<bool> ConfirmsRecycleAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Delete to the Recycle Bin as in File Explorer (FR-ACT-06, ADR-017): confirmation, progress, "file in use" and
    /// "Delete permanently?" are Windows windows. Cancellation is checked only before the operation starts.
    /// </summary>
    Task<DeleteResult> DeleteAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /// <summary>Opens the Recycle Bin in File Explorer (ADR-010).</summary>
    Task<ShellOutcome> OpenRecycleBinAsync(CancellationToken cancellationToken);
}
