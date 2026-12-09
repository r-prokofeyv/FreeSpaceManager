using System.Runtime.InteropServices;
using System.Windows;

namespace FreeSpaceManager.App.UiTests;

/// <summary>Real mouse and keyboard input: the right-click behavior of a list is not reachable through UI Automation patterns.</summary>
internal static partial class Mouse
{
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint RightDown = 0x0008;
    private const uint RightUp = 0x0010;
    private const uint ExtendedKey = 0x0001;
    private const uint KeyUp = 0x0002;
    private const nint PerMonitorAwareV2 = -4;
    private const nint TopMost = -1;
    private const uint NoMoveNoSize = 0x0001 | 0x0002;

    public const byte Control = 0x11;
    public const byte Escape = 0x1B;
    public const byte Shift = 0x10;
    public const byte Left = 0x25;
    public const byte Up = 0x26;
    public const byte Right = 0x27;
    public const byte Down = 0x28;
    public const byte F10 = 0x79;
    public const byte Delete = 0x2E;
    public const byte Enter = 0x0D;
    public const byte F5 = 0x74;
    public const byte A = 0x41;
    public const byte C = 0x43;
    public const byte E = 0x45;
    public const byte Alt = 0x12;
    public const byte Back = 0x08;

    private const int ShowMinimized = 6;
    private const int ShowRestore = 9;

    /// <summary>Screen coordinates of UI Automation and of the cursor must be the same physical pixels.</summary>
    public static void UsePhysicalPixels() => SetProcessDpiAwarenessContext(PerMonitorAwareV2);

    /// <summary>Keeps the window of the tested app above the others, so that clicks reach it.</summary>
    public static void BringToTop(nint window)
    {
        SetWindowPos(window, TopMost, 0, 0, 0, 0, NoMoveNoSize);
        SetForegroundWindow(window);
    }

    public static nint ForegroundWindow => GetForegroundWindow();

    public static void Minimize(nint window) => ShowWindow(window, ShowMinimized);

    public static void Restore(nint window) => ShowWindow(window, ShowRestore);

    public static void MoveTo(Point point) => SetCursorPos((int)point.X, (int)point.Y);

    public static void LeftClick() => Click(LeftDown, LeftUp);

    public static void RightClick() => Click(RightDown, RightUp);

    public static void KeyDown(byte key) => keybd_event(key, 0, Extended(key), 0);

    public static void KeyRelease(byte key) => keybd_event(key, 0, KeyUp | Extended(key), 0);

    public static void Press(byte key)
    {
        KeyDown(key);
        KeyRelease(key);
    }

    private static uint Extended(byte key) => key is Delete or Left or Up or Right or Down ? ExtendedKey : 0;

    private static void Click(uint down, uint up)
    {
        mouse_event(down, 0, 0, 0, 0);
        Thread.Sleep(50);
        mouse_event(up, 0, 0, 0, 0);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessDpiAwarenessContext(nint context);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCursorPos(int x, int y);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial void mouse_event(uint flags, int dx, int dy, uint data, nuint extra);

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte key, byte scan, uint flags, nuint extra);
}
