using System.Runtime.InteropServices;

namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// What the tests read from Windows: the delete confirmation setting and the names in the Recycle Bin (read only: the
/// Recycle Bin is never emptied or restored from, AGENTS.md); and "Safely remove" of the drive the owner gave for tests.
/// </summary>
internal static partial class WindowsShell
{
    private const uint NoConfirmRecycleMask = 0x8000;
    private const uint NoConfirmRecycleBit = 0x4;
    private const int RecycleBinFolder = 10;
    private const int DrivesFolder = 17;

    /// <summary>Windows asks before moving to the Recycle Bin ("Display delete confirmation dialog").</summary>
    public static bool ConfirmsRecycle
    {
        get
        {
            SHGetSettings(out uint flags, NoConfirmRecycleMask);
            return (flags & NoConfirmRecycleBit) == 0;
        }
    }

    /// <summary>The Recycle Bin has an item whose name starts with <paramref name="name"/> without extension (extensions may be hidden).</summary>
    public static bool RecycleBinContains(string name)
    {
        string stem = Path.GetFileNameWithoutExtension(name);
        return OnSta(() =>
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!)!;
            dynamic items = shell.NameSpace(RecycleBinFolder).Items();
            int count = items.Count;
            for (int i = 0; i < count; i++)
            {
                string itemName = items.Item(i).Name;
                if (itemName.StartsWith(stem, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        });
    }

    /// <summary>
    /// Waits for a File Explorer window showing <paramref name="folder"/> and closes it (only that window: it was opened by
    /// the test). Returns false if none appeared.
    /// </summary>
    public static bool CloseExplorerWindow(string folder, TimeSpan timeout)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            bool closed = OnSta(() =>
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!)!;
                dynamic windows = shell.Windows();
                int count = windows.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic? window = windows.Item(i);
                    string? path = null;
                    try
                    {
                        path = window?.Document?.Folder?.Self?.Path;
                    }
                    catch (COMException)
                    {
                        // Not a folder view (e.g. a window that is closing).
                    }

                    if (string.Equals(path?.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    {
                        window!.Quit();
                        return true;
                    }
                }

                return false;
            });
            if (closed)
            {
                return true;
            }

            Thread.Sleep(200);
        }

        return false;
    }

    /// <summary>A shortcut to <paramref name="target"/>: opening it opens a File Explorer window the test can find and close.</summary>
    public static void CreateShortcut(string path, string target) => OnSta(() =>
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = target;
        link.Save();
        return true;
    });

    /// <summary>
    /// "Eject" of File Explorer on the drive (e.g. <c>D:</c>), as "Safely remove" does: the device stays stopped until it is
    /// plugged in again. Returns when the volume is gone; false if Windows refused (something holds the volume).
    /// </summary>
    public static bool Eject(string drive, TimeSpan timeout)
    {
        string root = drive.TrimEnd('\\') + @"\";
        OnSta(() =>
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!)!;
            shell.NameSpace(DrivesFolder).ParseName(root).InvokeVerb("Eject");
            return true;
        });

        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            if (!Directory.Exists(root))
            {
                return true;
            }

            Thread.Sleep(50);
        }

        return false;
    }

    private static T OnSta<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("Shell call failed", error);
        }

        return result;
    }

    [LibraryImport("shell32.dll")]
    private static partial void SHGetSettings(out uint flags, uint mask);
}
