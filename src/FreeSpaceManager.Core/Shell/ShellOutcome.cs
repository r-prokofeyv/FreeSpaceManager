namespace FreeSpaceManager.Core.Shell;

/// <summary>Shell operation outcome: success or a Windows error code.</summary>
/// <param name="Win32Error">Windows error code; 0 on success.</param>
public readonly record struct ShellOutcome(bool Succeeded, int Win32Error)
{
    /// <summary><c>ERROR_CANCELLED</c>: the user cancelled a Windows dialog (UAC, "Open with") — not an error.</summary>
    public const int ErrorCancelled = 1223;

    public static ShellOutcome Success { get; } = new(Succeeded: true, 0);

    public static ShellOutcome Failure(int win32Error) => new(Succeeded: false, win32Error);

    /// <summary>HRESULT → Win32 code (FACILITY_WIN32, <c>0x8007xxxx</c>) or the HRESULT itself.</summary>
    public static int ToWin32(int hresult) =>
        (hresult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000) ? hresult & 0xFFFF : hresult;

    /// <summary>Whether to show the user an error message.</summary>
    public bool IsError => !Succeeded && Win32Error != ErrorCancelled;
}
