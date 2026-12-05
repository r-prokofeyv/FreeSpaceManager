namespace FreeSpaceManager.Core.Shell;

/// <summary>Shell operation outcome: success or a Windows error code.</summary>
/// <param name="Win32Error">Windows error code; 0 on success.</param>
public readonly record struct ShellOutcome(bool Succeeded, int Win32Error)
{
    /// <summary><c>ERROR_CANCELLED</c>: the user cancelled a Windows dialog (UAC, "Open with") — not an error.</summary>
    public const int ErrorCancelled = 1223;

    public static ShellOutcome Success { get; } = new(true, 0);

    public static ShellOutcome Failure(int win32Error) => new(false, win32Error);

    /// <summary>HRESULT → Win32 code (FACILITY_WIN32, <c>0x8007xxxx</c>) or the HRESULT itself.</summary>
    public static int ToWin32(int hresult) =>
        (hresult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000) ? hresult & 0xFFFF : hresult;

    /// <summary>Whether to show the user an error message.</summary>
    public bool IsError => !Succeeded && Win32Error != ErrorCancelled;
}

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
