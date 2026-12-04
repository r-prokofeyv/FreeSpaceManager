using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

using FreeSpaceManager.Core.Shell;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace FreeSpaceManager.Windows.Shell;

/// <summary>
/// Deletion to the Recycle Bin "as in File Explorer" (FR-ACT-06, ARC-11, ADR-017): <c>IFileOperation</c> on the shell STA
/// thread. Windows shows its own windows: confirmation (if the user turned it on), progress, "file in use",
/// "Delete permanently?" for objects that do not fit into the Recycle Bin. The result is taken from
/// <c>PostDeleteItem</c> reports and checked against the disk afterwards (attributes only, NFR-SAFE-01).
/// </summary>
internal static class FileOperationRunner
{
    /// <summary>
    /// Spike S2 --explorer (ADR-017): without <c>FOF_NOCONFIRMATION</c> Windows itself follows the user's confirmation
    /// setting for the Recycle Bin and always asks before a permanent deletion; with it, an object that cannot go to the
    /// Recycle Bin is destroyed silently. So that flag, <c>FOF_SILENT</c> and <c>FOF_NOERRORUI</c> are never set.
    /// </summary>
    internal const FILEOPERATION_FLAGS Flags = FILEOPERATION_FLAGS.FOFX_RECYCLEONDELETE | FILEOPERATION_FLAGS.FOF_WANTNUKEWARNING;

    /// <summary>Runs the operation; must be called on an STA thread with a message loop (<see cref="StaThread"/>).</summary>
    public static DeleteResult Run(IReadOnlyList<string> paths, nint ownerWindow)
    {
        var collector = new DeleteReportCollector(paths);
        var items = new IShellItem?[paths.Count];
        var operation = FileOperation.CreateInstance<IFileOperation>();
        operation.SetOperationFlags(Flags).ThrowOnFailure();
        if (ownerWindow != 0)
        {
            operation.SetOwnerWindow((HWND)ownerWindow).ThrowOnFailure();
        }

        int queued = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            // An object that cannot be parsed (already gone, access denied) is not queued: the disk check decides.
            if (PInvoke.SHCreateItemFromParsingName<IShellItem>(paths[i], null, out var item).Succeeded
                && operation.DeleteItem(item, null!).Succeeded)
            {
                items[i] = item;
                queued++;
            }
        }

        if (queued > 0)
        {
            var sink = new DeleteProgressSink(items, collector);
            operation.Advise(sink, out uint cookie).ThrowOnFailure();
            try
            {
                // The HRESULT is not the result (S2: ERROR_CANCELLED after "Cancel", USER_CANCELLED after "No"): reports and the disk are.
                _ = operation.PerformOperations();
            }
            finally
            {
                operation.Unadvise(cookie);
            }
        }

        return collector.Build(Exists);
    }

    /// <summary>The object is on disk: attributes only (no data access, cloud files are not recalled — NFR-SAFE-01).</summary>
    internal static bool Exists(string path)
    {
        string extended = path.StartsWith(@"\\", StringComparison.Ordinal)
            ? path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path : @"\\?\UNC\" + path[2..]
            : @"\\?\" + path;
        return File.Exists(extended) || Directory.Exists(extended);
    }

    internal static unsafe string? PathOf(IShellItem item)
    {
        if (item.GetDisplayName(SIGDN.SIGDN_FILESYSPATH, out var name).Failed)
        {
            return null;
        }

        try
        {
            return name.ToString();
        }
        finally
        {
            Marshal.FreeCoTaskMem((nint)name.Value);
        }
    }
}

/// <summary>Records <c>PostDeleteItem</c> reports; everything else is left to Windows.</summary>
[GeneratedComClass]
internal sealed partial class DeleteProgressSink(IShellItem?[] requested, DeleteReportCollector collector) : IFileOperationProgressSink
{
    private const uint CanonicalCompare = (uint)(_SICHINTF.SICHINT_CANONICAL | _SICHINTF.SICHINT_TEST_FILESYSPATH_IF_NOT_EQUAL);

    public HRESULT PostDeleteItem(uint dwFlags, IShellItem psiItem, HRESULT hrDelete, IShellItem psiNewlyCreated)
    {
        try
        {
            collector.Report(IndexOf(psiItem), FileOperationRunner.PathOf(psiItem), hrDelete.Value, psiNewlyCreated is not null);
        }
        catch (COMException)
        {
            // A report that cannot be read: the disk check after the operation decides.
        }

        return HRESULT.S_OK;
    }

    public HRESULT StartOperations() => HRESULT.S_OK;

    public HRESULT FinishOperations(HRESULT hrResult) => HRESULT.S_OK;

    public HRESULT PreDeleteItem(uint dwFlags, IShellItem psiItem) => HRESULT.S_OK;

    public HRESULT UpdateProgress(uint iWorkTotal, uint iWorkSoFar) => HRESULT.S_OK;

    public HRESULT ResetTimer() => HRESULT.S_OK;

    public HRESULT PauseTimer() => HRESULT.S_OK;

    public HRESULT ResumeTimer() => HRESULT.S_OK;

    public HRESULT PreRenameItem(uint dwFlags, IShellItem psiItem, PCWSTR pszNewName) => HRESULT.S_OK;

    public HRESULT PostRenameItem(uint dwFlags, IShellItem psiItem, PCWSTR pszNewName, HRESULT hrRename, IShellItem psiNewlyCreated) => HRESULT.S_OK;

    public HRESULT PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName) => HRESULT.S_OK;

    public HRESULT PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName, HRESULT hrMove, IShellItem psiNewlyCreated) => HRESULT.S_OK;

    public HRESULT PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName) => HRESULT.S_OK;

    public HRESULT PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName, HRESULT hrCopy, IShellItem psiNewlyCreated) => HRESULT.S_OK;

    public HRESULT PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, PCWSTR pszNewName) => HRESULT.S_OK;

    public HRESULT PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, PCWSTR pszNewName, PCWSTR pszTemplateName, uint dwFileAttributes, HRESULT hrNew, IShellItem psiNewItem) => HRESULT.S_OK;

    /// <summary>The reported item is one of the requested objects (long paths come back as 8.3 names — S2, so no string compare).</summary>
    private int? IndexOf(IShellItem item)
    {
        for (int i = 0; i < requested.Length; i++)
        {
            if (requested[i] is { } candidate && candidate.Compare(item, CanonicalCompare, out int order).Succeeded && order == 0)
            {
                return i;
            }
        }

        return null;
    }
}
