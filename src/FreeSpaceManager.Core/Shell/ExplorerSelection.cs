namespace FreeSpaceManager.Core.Shell;

/// <summary>
/// Objects shown in one File Explorer window (FR-ACT-02): a folder and the objects selected in it.
/// <see cref="Folder"/> = <see langword="null"/> — a volume or share root: File Explorer shows it
/// selected in the parent view ("This PC", server).
/// </summary>
public sealed record ExplorerSelection(string? Folder, IReadOnlyList<string> Items)
{
    /// <summary>How many File Explorer windows open without asking (FR-ACT-02: more — confirmation).</summary>
    public const int MaxWindowsWithoutConfirmation = 5;

    /// <summary>
    /// Groups full paths by parent folder: one window per group. Order of groups and objects is
    /// the order of first appearance; folders are compared case-insensitively, duplicate paths are dropped.
    /// </summary>
    public static IReadOnlyList<ExplorerSelection> Group(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var groups = new List<(string? Folder, List<string> Items)>();
        var byFolder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            if (string.IsNullOrEmpty(path) || !seen.Add(path))
            {
                continue;
            }

            string? folder = ParentOf(path);
            if (folder is null)
            {
                groups.Add((null, [path])); // root — a separate window
                continue;
            }

            if (byFolder.TryGetValue(folder, out int index))
            {
                groups[index].Items.Add(path);
            }
            else
            {
                byFolder.Add(folder, groups.Count);
                groups.Add((folder, [path]));
            }
        }

        return [.. groups.Select(g => new ExplorerSelection(g.Folder, g.Items))];
    }

    /// <summary>Parent folder, or <see langword="null"/> for a volume/share root.</summary>
    internal static string? ParentOf(string path)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(path);
        return Path.GetDirectoryName(trimmed) is { Length: > 0 } parent ? parent : null;
    }
}
