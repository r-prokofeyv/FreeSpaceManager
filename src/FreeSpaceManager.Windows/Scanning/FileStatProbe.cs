using System.Runtime.InteropServices;

using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Windows.Interop;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.SystemServices;

namespace FreeSpaceManager.Windows.Scanning;

/// <summary>Сведения о файле из отдельного запроса: число жёстких ссылок и размер на диске.</summary>
internal readonly record struct FileStat(uint Links, long Allocation);

/// <summary>
/// Отдельный запрос сведений о файле (FR-SCAN-09; уточнение размера WOF-файлов). Вызывающий обязан передавать
/// только обычные файлы (<see cref="ReparsePolicy.MayQueryLinkCount"/>): не reparse и не облачные. Данные не читаются.
/// </summary>
internal static unsafe class FileStatProbe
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

    /// <summary><c>CreateFileW(FILE_READ_ATTRIBUTES, FILE_FLAG_OPEN_REPARSE_POINT)</c> + <c>FileStandardInfo</c> — без доступа к данным.</summary>
    /// <param name="path">Путь <c>\\?\…</c>, завершённый нулём.</param>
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

    /// <summary>Запрос выбранным методом; при неподдерживаемом классе <c>ByName</c> метод переключается на <c>ByHandle</c>.</summary>
    public static int Query(char* path, ref HardLinkMethod method, out FileStat stat)
    {
        if (method == HardLinkMethod.ByName)
        {
            int error = TryByName(path, out stat);
            if (!Win32Error.IsUnsupportedClass(error))
            {
                return error;
            }

            // ФС не поддерживает FileStatByNameInfo — до конца скана по хэндлу.
            method = HardLinkMethod.ByHandle;
        }

        return TryByHandle(path, out stat);
    }
}
