using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using FreeSpaceManager.Core.Windowing;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace FreeSpaceManager.Windows.Display;

/// <summary>
/// Мониторы: рабочая область (без панели задач), эффективный DPI и признак основного — для восстановления окна
/// по DIP (FR-SET-01). <c>Microsoft.UI.Windowing.DisplayArea</c> не сообщает DPI монитора, поэтому — Win32.
/// </summary>
public static unsafe class MonitorService
{
    private const uint MonitorInfoPrimary = 1;

    public static IReadOnlyList<MonitorArea> GetMonitors()
    {
        var monitors = new List<MonitorArea>();
        var handle = GCHandle.Alloc(monitors);
        try
        {
            PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, &OnMonitor, (LPARAM)GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return monitors;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL OnMonitor(HMONITOR monitor, HDC dc, RECT* bounds, LPARAM data)
    {
        if (GCHandle.FromIntPtr(data).Target is not List<MonitorArea> list)
        {
            return false;
        }

        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo(monitor, &info))
        {
            return true;
        }

        double scale = 1;
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpiX, out _).Succeeded && dpiX > 0)
        {
            scale = dpiX / 96d;
        }

        var work = info.rcWork;
        list.Add(new MonitorArea(
            new PixelRect(work.left, work.top, work.right - work.left, work.bottom - work.top),
            scale,
            (info.dwFlags & MonitorInfoPrimary) != 0));
        return true;
    }
}
