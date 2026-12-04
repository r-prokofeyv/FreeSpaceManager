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
/// Shell-операции (03 §5.7): Открыть, Показать в Проводнике, Свойства. Все вызовы — на выделенном STA-потоке.
/// Файлы с доступом к данным приложение не открывает (NFR-SAFE-01): объект передаётся Windows.
/// </summary>
public sealed unsafe class ShellService : IShellService, IDisposable
{
    private const uint SeeMaskNoAsync = 0x00000100;
    private const int ShowNormal = 1;

    private readonly StaThread _thread = new("FSM shell");

    /// <summary>Окно-владелец для окон shell (HWND главного окна); задаётся после его создания.</summary>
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

    public void Dispose() => _thread.Dispose();

    /// <summary>HRESULT → код Win32 (FACILITY_WIN32) или сам HRESULT.</summary>
    internal static int ToWin32(int hresult) =>
        (hresult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000) ? hresult & 0xFFFF : hresult;

    private Task<ShellOutcome> RunAsync(Func<ShellOutcome> work, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<ShellOutcome>(cancellationToken)
            : _thread.InvokeAsync(work).WaitAsync(cancellationToken);

    private ShellOutcome Open(string path)
    {
        fixed (char* file = path)
        {
            var info = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = SeeMaskNoAsync, // без SEE_MASK_FLAG_NO_UI: окна «Чем открыть», UAC показывает Windows (ADR-018)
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
        var pidls = new List<nint>(selection.Items.Count);
        ITEMIDLIST* folder = null;
        try
        {
            int hr;
            if (selection.Folder is null)
            {
                // Корень тома/ресурса: Проводник откроет родительское представление с выделенным корнем.
                hr = Parse(selection.Items[0], out folder);
                if (hr >= 0)
                {
                    hr = PInvoke.SHOpenFolderAndSelectItems(folder, 0, null, 0).Value;
                }
            }
            else
            {
                hr = Parse(selection.Folder, out folder);
                foreach (string item in selection.Items)
                {
                    if (hr < 0)
                    {
                        break;
                    }

                    hr = Parse(item, out var pidl);
                    if (hr >= 0)
                    {
                        pidls.Add((nint)pidl);
                    }
                }

                if (hr >= 0)
                {
                    var children = stackalloc ITEMIDLIST*[pidls.Count];
                    for (int i = 0; i < pidls.Count; i++)
                    {
                        children[i] = PInvoke.ILFindLastID((ITEMIDLIST*)pidls[i]);
                    }

                    hr = PInvoke.SHOpenFolderAndSelectItems(folder, (uint)pidls.Count, children, 0).Value;
                }
            }

            return hr >= 0 ? ShellOutcome.Success : ExplorerFallback(selection.Items[0], ToWin32(hr));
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

    private ShellOutcome ShowProperties(string path) =>
        PInvoke.SHObjectProperties((HWND)OwnerWindow, SHOP_TYPE.SHOP_FILEPATH, path, null)
            ? ShellOutcome.Success
            : ShellOutcome.Failure(Marshal.GetLastPInvokeError() is var e and not 0 ? e : Win32Error.FileNotFound);

    private static int Parse(string path, out ITEMIDLIST* pidl)
    {
        int hr = PInvoke.SHParseDisplayName(path, null, out var result, 0, out _).Value;
        pidl = hr >= 0 ? result : null;
        return hr;
    }

    /// <summary>Запасной путь (03 §5.7): <c>explorer.exe /select,"path"</c>.</summary>
    private static ShellOutcome ExplorerFallback(string path, int error)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false });
            return process is not null ? ShellOutcome.Success : ShellOutcome.Failure(error);
        }
        catch (Win32Exception)
        {
            return ShellOutcome.Failure(error);
        }
    }
}
