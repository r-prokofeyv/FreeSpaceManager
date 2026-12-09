namespace FreeSpaceManager.Core.Shell;

/// <summary>Puts a path into a command line the way <c>CommandLineToArgvW</c> reads it back (FR-INT-01, ARC-13).</summary>
public static class CommandLineQuoting
{
    /// <summary>
    /// The path in double quotes. Backslashes before the closing quote are doubled: <c>C:\</c> would otherwise read as <c>C:"</c>,
    /// the drive without its root. Quotes inside a path cannot occur in Windows, so they are not handled.
    /// </summary>
    public static string Quote(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        int trailing = path.Length - path.TrimEnd('\\').Length;
        return string.Concat("\"", path, new string('\\', trailing), "\"");
    }
}
