using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Windows.Interop;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;

namespace FreeSpaceManager.Windows.Shell;

/// <summary>
/// Shell operations (ARC-11): Open, Show in File Explorer, Properties, Delete, Open Recycle Bin. All calls run on a dedicated STA thread.
/// The app does not open files with data access (NFR-SAFE-01): the object is passed to Windows.
/// </summary>
public sealed unsafe class ShellService : IShellService, IDisposable
{
    private const uint SeeMaskNoAsync = 0x00000100;
    private const int ShowNormal = 1;
    private const string RecycleBinFolder = "shell:RecycleBinFolder";

    private readonly StaThread _thread = new("FSM shell");

    /// <summary>Owner window for shell windows (HWND of the main window); set after it is created.</summary>
    public nint OwnerWindow { get; set; }

    /// <inheritdoc/>
    public Task<ShellOutcome> OpenAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return RunAsync(() => Open(path), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ShellOutcome> ShowInExplorerAsync(ExplorerSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.Items.Count == 0)
        {
            throw new ArgumentException("Selection is empty.", nameof(selection));
        }

        return RunAsync(() => ShowInExplorer(selection), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ShellOutcome> ShowPropertiesAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return RunAsync(() => ShowProperties(path), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<bool> ConfirmsRecycleAsync(CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<bool>(cancellationToken)
            : _thread.InvokeAsync(ConfirmsRecycle).WaitAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<DeleteResult> DeleteAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<DeleteResult>(cancellationToken);
        }

        if (paths.Count == 0)
        {
            return Task.FromResult(new DeleteResult([]));
        }

        // Not WaitAsync(token): once started, the operation is finished by Windows and its result must reach the model.
        string[] copy = [.. paths];
        return _thread.InvokeAsync(() => FileOperationRunner.Run(copy, OwnerWindow));
    }

    /// <inheritdoc/>
    public Task<ShellOutcome> OpenRecycleBinAsync(CancellationToken cancellationToken) =>
        RunAsync(() => Open(RecycleBinFolder), cancellationToken);

    public void Dispose() => _thread.Dispose();

    /// <summary>HRESULT → Win32 code (FACILITY_WIN32) or the HRESULT itself.</summary>
    internal static int ToWin32(int hresult) =>
        (hresult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000) ? hresult & 0xFFFF : hresult;

    private Task<ShellOutcome> RunAsync(Func<ShellOutcome> work, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<ShellOutcome>(cancellationToken)
            : _thread.InvokeAsync(work).WaitAsync(cancellationToken);

    /// <summary>The File Explorer setting "Display delete confirmation dialog" (read only, ADR-019).</summary>
    private static bool ConfirmsRecycle()
    {
        SHELLSTATEA state = default;
        PInvoke.SHGetSetSettings(&state, SSF_MASK.SSF_NOCONFIRMRECYCLE, false);
        return !state.fNoConfirmRecycle;
    }

    private ShellOutcome Open(string path)
    {
        fixed (char* file = path)
        {
            var info = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = SeeMaskNoAsync, // no SEE_MASK_FLAG_NO_UI: Windows shows the "Open with" and UAC windows (ADR-018)
                hwnd = (HWND)OwnerWindow,
                lpFile = file,
                nShow = ShowNormal,
            };
            return PInvoke.ShellExecuteEx(ref info)
                ? ShellOutcome.Success
                : ShellOutcome.Failure(Marshal.GetLastPInvokeError());
        }
    }

    private static ShellOutcome ShowInExplorer(ExplorerSelection selection)
    {
        // No folder — volume/share root: File Explorer opens the parent view with the root selected.
        int hr = selection.Folder is null
            ? SelectRoot(selection.Items[0])
            : SelectItems(selection.Folder, selection.Items);
        return hr >= 0 ? ShellOutcome.Success : ExplorerFallback(selection.Items[0], ToWin32(hr));
    }

    private static int SelectRoot(string root)
    {
        int hr = Parse(root, out var pidl);
        if (hr < 0)
        {
            return hr;
        }

        try
        {
            return PInvoke.SHOpenFolderAndSelectItems(pidl, 0, null, 0).Value;
        }
        finally
        {
            PInvoke.ILFree(pidl);
        }
    }

    private static int SelectItems(string folderPath, IReadOnlyList<string> items)
    {
        var pidls = new List<nint>(items.Count);
        ITEMIDLIST* folder = null;
        try
        {
            int hr = Parse(folderPath, out folder);
            if (hr >= 0)
            {
                hr = ParseAll(items, pidls);
            }

            if (hr < 0)
            {
                return hr;
            }

            var children = stackalloc ITEMIDLIST*[pidls.Count];
            for (int i = 0; i < pidls.Count; i++)
            {
                children[i] = PInvoke.ILFindLastID((ITEMIDLIST*)pidls[i]);
            }

            return PInvoke.SHOpenFolderAndSelectItems(folder, (uint)pidls.Count, children, 0).Value;
        }
        finally
        {
            foreach (nint pidl in pidls)
            {
                PInvoke.ILFree((ITEMIDLIST*)pidl);
            }

            if (folder is not null)
            {
                PInvoke.ILFree(folder);
            }
        }
    }

    /// <summary>Parses the paths into <paramref name="pidls"/> and stops at the first failure; the caller frees them.</summary>
    private static int ParseAll(IReadOnlyList<string> paths, List<nint> pidls)
    {
        int hr = 0;
        for (int i = 0; i < paths.Count && hr >= 0; i++)
        {
            hr = Parse(paths[i], out var pidl);
            if (hr >= 0)
            {
                pidls.Add((nint)pidl);
            }
        }

        return hr;
    }

    private ShellOutcome ShowProperties(string path)
    {
        if (PInvoke.SHObjectProperties((HWND)OwnerWindow, SHOP_TYPE.SHOP_FILEPATH, path, null))
        {
            return ShellOutcome.Success;
        }

        int error = Marshal.GetLastPInvokeError();
        return ShellOutcome.Failure(error != 0 ? error : Win32Error.FileNotFound);
    }

    private static int Parse(string path, out ITEMIDLIST* pidl)
    {
        int hr = PInvoke.SHParseDisplayName(path, null, out var result, 0, out _).Value;
        pidl = hr >= 0 ? result : null;
        return hr;
    }

    /// <summary>Fallback path (ARC-11): <c>explorer.exe /select,"path"</c>.</summary>
    private static ShellOutcome ExplorerFallback(string path, int error)
    {
        try
        {
            // Full path: a file of the same name in the app or current folder must not be started instead.
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var process = Process.Start(new ProcessStartInfo(explorer, $"/select,\"{path}\"") { UseShellExecute = false });
            return process is not null ? ShellOutcome.Success : ShellOutcome.Failure(error);
        }
        catch (Win32Exception)
        {
            return ShellOutcome.Failure(error);
        }
    }
}
