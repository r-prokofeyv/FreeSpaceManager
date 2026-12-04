namespace FreeSpaceManager.Presentation;

/// <summary>Argument parsing (FR-INT-01): <c>FreeSpaceManager.exe [&lt;path&gt;]</c>.</summary>
/// <param name="Path">Raw path (normalized per FR-SCAN-02 when the scan starts) or <see langword="null"/>.</param>
/// <param name="IgnoredOptions">Switches <c>--…</c>: <c>--register-shell</c>/<c>--unregister-shell</c> — I6, ignored for now.</param>
public sealed record CommandLine(string? Path, IReadOnlyList<string> IgnoredOptions)
{
    /// <param name="args">Arguments without the exe name.</param>
    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? path = null;
        var ignored = new List<string>();
        foreach (string arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                ignored.Add(arg);
            }
            else
            {
                path ??= arg; // first path; File Explorer passes one (MultiSelectModel=Single, ARC-13)
            }
        }

        return new CommandLine(path, ignored);
    }
}
