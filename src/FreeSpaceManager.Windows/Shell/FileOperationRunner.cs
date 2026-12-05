using System.Runtime.InteropServices;

using FreeSpaceManager.Core.Paths;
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
            if (PInvoke.SHCreateItemFromParsingName<IShellItem>(paths[i], pbc: null, out var item).Succeeded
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
                _ = operation.Unadvise(cookie); // a failed unadvise changes nothing: the operation object is released next
            }
        }

        return collector.Build(Exists);
    }

    /// <summary>The object is on disk: attributes only (no data access, cloud files are not recalled — NFR-SAFE-01).</summary>
    internal static bool Exists(string path)
    {
        string extended = PathInputNormalizer.ToExtendedPath(path);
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
