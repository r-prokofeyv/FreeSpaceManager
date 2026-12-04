using FreeSpaceManager.Core.Paths;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Path and access error texts (FR-SCAN-02 AC2, FR-SCAN-05) — from .resw.</summary>
internal static class ErrorMessages
{
    public static string ForPathInput(PathInputError error, IStringProvider strings) => error switch
    {
        PathInputError.Empty => strings.GetString("PathError_Empty"),
        PathInputError.Relative => strings.GetString("PathError_Relative"),
        PathInputError.ShellNamespace => strings.GetString("PathError_Shell"),
        PathInputError.FileUri => strings.GetString("PathError_FileUri"),
        PathInputError.UnsupportedScheme => strings.GetString("PathError_Scheme"),
        PathInputError.InvalidCharacters => strings.GetString("PathError_InvalidChars"),
        _ => strings.GetString("PathError_Unsupported"),
    };

    /// <summary>Common Win32 codes — in plain words; others — with the code.</summary>
    public static string ForWin32(int code, IStringProvider strings) => code switch
    {
        2 or 3 => strings.GetString("Win32_NotFound"),          // ERROR_FILE_NOT_FOUND, ERROR_PATH_NOT_FOUND
        5 => strings.GetString("Win32_AccessDenied"),           // ERROR_ACCESS_DENIED
        32 => strings.GetString("Win32_SharingViolation"),      // ERROR_SHARING_VIOLATION
        21 or 55 => strings.GetString("Win32_NotReady"),        // ERROR_NOT_READY, ERROR_DEV_NOT_EXIST
        53 or 67 or 1231 => strings.GetString("Win32_NetworkPath"), // BAD_NETPATH, BAD_NET_NAME, NETWORK_UNREACHABLE
        267 => strings.GetString("Win32_NotDirectory"),         // ERROR_DIRECTORY
        _ => strings.Format("Win32_OtherFormat", code),
    };
}
