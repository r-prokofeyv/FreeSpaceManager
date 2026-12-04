using System.Runtime.InteropServices;

using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Windows.Interop;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.SystemServices;

namespace FreeSpaceManager.Windows.Scanning;

/// <summary>File info from a separate query: hard link count and size on disk.</summary>
internal readonly record struct FileStat(uint Links, long Allocation);

/// <summary>
/// Separate file info query (FR-SCAN-09; refining the size of WOF files). The caller must pass
/// only regular files (<see cref="ReparsePolicy.MayQueryLinkCount"/>): not reparse and not cloud. Data is not read.
/// </summary>
internal static unsafe class FileStatProbe
{
    /// <summary><c>GetFileInformationByName</c> is exported by kernel32 (checked via GetProcAddress).</summary>
    public static bool ByNameAvailable { get; } =
        NativeLibrary.TryLoad("kernel32.dll", out nint module)
        && NativeLibrary.TryGetExport(module, "GetFileInformationByName", out _);

    /// <summary>Effective method for the requested one (Auto/ByName without the OS function → ByHandle).</summary>
    public static HardLinkMethod Resolve(HardLinkMethod requested) =>
        requested == HardLinkMethod.ByHandle || !ByNameAvailable ? HardLinkMethod.ByHandle : HardLinkMethod.ByName;

    /// <summary><c>GetFileInformationByName(FileStatByNameInfo)</c> without opening a handle.</summary>
    /// <param name="path">Null-terminated <c>\\?\…</c> path.</param>
    public static int TryByName(char* path, out FileStat stat)
    {
        FILE_STAT_INFORMATION info;
        if (!PInvoke.GetFileInformationByName(path, FILE_INFO_BY_NAME_CLASS.FileStatByNameInfo, &info, (uint)sizeof(FILE_STAT_INFORMATION)))
        {
            stat = new FileStat(1, 0);
            return Marshal.GetLastPInvokeError();
        }

        stat = new FileStat(info.NumberOfLinks, info.AllocationSize);
        return Win32Error.Success;
    }

    /// <summary><c>CreateFileW(FILE_READ_ATTRIBUTES, FILE_FLAG_OPEN_REPARSE_POINT)</c> + <c>FileStandardInfo</c> without data access.</summary>
    /// <param name="path">Null-terminated <c>\\?\…</c> path.</param>
    public static int TryByHandle(char* path, out FileStat stat)
    {
        stat = new FileStat(1, 0);
        var handle = PInvoke.CreateFile(
            path,
            (uint)FILE_ACCESS_RIGHTS.FILE_READ_ATTRIBUTES,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
            null,
            FILE_CREATION_DISPOSITION.OPEN_EXISTING,
            FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT,
            default);
        if ((nint)handle.Value == -1)
        {
            return Marshal.GetLastPInvokeError();
        }

        try
        {
            FILE_STANDARD_INFO info;
            if (!PInvoke.GetFileInformationByHandleEx(handle, FILE_INFO_BY_HANDLE_CLASS.FileStandardInfo, &info, (uint)sizeof(FILE_STANDARD_INFO)))
            {
                return Marshal.GetLastPInvokeError();
            }

            stat = new FileStat(info.NumberOfLinks, info.AllocationSize);
            return Win32Error.Success;
        }
        finally
        {
            PInvoke.CloseHandle(handle);
        }
    }

    /// <summary>Query with the selected method; on an unsupported class, <c>ByName</c> switches to <c>ByHandle</c>.</summary>
    public static int Query(char* path, ref HardLinkMethod method, out FileStat stat)
    {
        if (method == HardLinkMethod.ByName)
        {
            int error = TryByName(path, out stat);
            if (!Win32Error.IsUnsupportedClass(error))
            {
                return error;
            }

            // The FS does not support FileStatByNameInfo: use the handle until the end of the scan.
            method = HardLinkMethod.ByHandle;
        }

        return TryByHandle(path, out stat);
    }
}
