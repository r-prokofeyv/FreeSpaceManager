using Windows.Win32;

namespace FreeSpaceManager.Windows;

/// <summary>Windows layer stub: checks that CsWin32 generates code.</summary>
public static class ProcessInfo
{
    public static uint CurrentProcessId => PInvoke.GetCurrentProcessId();
}
