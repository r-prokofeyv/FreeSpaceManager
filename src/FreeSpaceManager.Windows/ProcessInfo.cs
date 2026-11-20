using Windows.Win32;

namespace FreeSpaceManager.Windows;

/// <summary>Заготовка Windows-слоя: проверка, что CsWin32 генерирует код.</summary>
public static class ProcessInfo
{
    public static uint CurrentProcessId => PInvoke.GetCurrentProcessId();
}
