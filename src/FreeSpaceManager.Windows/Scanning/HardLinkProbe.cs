using System.Runtime.InteropServices;

using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Windows.Interop;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.SystemServices;

namespace FreeSpaceManager.Windows.Scanning;

/// <summary>
/// Число жёстких ссылок файла (FR-SCAN-09, 03 §5.2). Вызывающий обязан передавать только обычные файлы
/// (<see cref="ReparsePolicy.MayQueryLinkCount"/>): не reparse и не облачные. Данные файла не читаются.
/// </summary>
internal static unsafe class HardLinkProbe
{
    /// <summary><c>GetFileInformationByName</c> экспортируется kernel32 (проверка через GetProcAddress).</summary>
    public static bool ByNameAvailable { get; } =
        NativeLibrary.TryLoad("kernel32.dll", out nint module)
        && NativeLibrary.TryGetExport(module, "GetFileInformationByName", out _);

    /// <summary>Итоговый метод для запрошенного (Auto/ByName без функции в ОС → ByHandle).</summary>
    public static HardLinkMethod Resolve(HardLinkMethod requested) =>
        requested == HardLinkMethod.ByHandle || !ByNameAvailable ? HardLinkMethod.ByHandle : HardLinkMethod.ByName;

    /// <summary><c>GetFileInformationByName(FileStatByNameInfo)</c> — без открытия хэндла.</summary>
    /// <param name="path">Путь <c>\\?\…</c>, завершённый нулём.</param>
    public static int TryByName(char* path, out uint links)
    {
        FILE_STAT_INFORMATION info;
        if (!PInvoke.GetFileInformationByName(path, FILE_INFO_BY_NAME_CLASS.FileStatByNameInfo, &info, (uint)sizeof(FILE_STAT_INFORMATION)))
        {
            links = 1;
            return Marshal.GetLastPInvokeError();
        }

        links = info.NumberOfLinks;
        return Win32Error.Success;
    }

    /// <summary><c>CreateFileW(FILE_READ_ATTRIBUTES, FILE_FLAG_OPEN_REPARSE_POINT)</c> + <c>FileStandardInfo</c> — без доступа к данным.</summary>
    /// <param name="path">Путь <c>\\?\…</c>, завершённый нулём.</param>
    public static int TryByHandle(char* path, out uint links)
    {
        links = 1;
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

            links = info.NumberOfLinks;
            return Win32Error.Success;
        }
        finally
        {
            PInvoke.CloseHandle(handle);
        }
    }
}
