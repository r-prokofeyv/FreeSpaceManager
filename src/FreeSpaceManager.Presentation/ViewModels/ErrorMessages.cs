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

    private static readonly Dictionary<int, string> Win32Keys = new()
    {
        [2] = "Win32_NotFound",          // ERROR_FILE_NOT_FOUND
        [3] = "Win32_NotFound",          // ERROR_PATH_NOT_FOUND
        [5] = "Win32_AccessDenied",      // ERROR_ACCESS_DENIED
        [21] = "Win32_NotReady",         // ERROR_NOT_READY
        [32] = "Win32_SharingViolation", // ERROR_SHARING_VIOLATION
        [53] = "Win32_NetworkPath",      // ERROR_BAD_NETPATH
        [55] = "Win32_NotReady",         // ERROR_DEV_NOT_EXIST
        [67] = "Win32_NetworkPath",      // ERROR_BAD_NET_NAME
        [267] = "Win32_NotDirectory",    // ERROR_DIRECTORY
        [1231] = "Win32_NetworkPath",    // ERROR_NETWORK_UNREACHABLE
    };

    /// <summary>Common Win32 codes — in plain words; others — with the code.</summary>
    public static string ForWin32(int code, IStringProvider strings) =>
        Win32Keys.TryGetValue(code, out var key) ? strings.GetString(key) : strings.Format("Win32_OtherFormat", code);
}
