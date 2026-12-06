using System.Runtime.InteropServices;

namespace FreeSpaceManager.App.UiTests;

/// <summary>Screen pixels (physical, like UI Automation with <see cref="Mouse.UsePhysicalPixels"/>): is the chart drawn.</summary>
internal static partial class Screen
{
    /// <summary>0x00BBGGRR of the screen pixel at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static uint Pixel(int x, int y)
    {
        nint dc = GetDC(0);
        try
        {
            return GetPixel(dc, x, y);
        }
        finally
        {
            _ = ReleaseDC(0, dc);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial uint GetPixel(nint dc, int x, int y);
}
