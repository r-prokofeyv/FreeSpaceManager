using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// A normalized scan path (FR-SCAN-02) split into the folders that lead to it, for the breadcrumbs and the chart center
/// (UX-02, UX-06). The first crumb is the drive (<c>C:</c>) or the share (<c>\\server\share</c>); a path of any other form
/// stays one crumb.
/// </summary>
internal static class PathCrumbs
{
    private const char Separator = '\\';

    /// <returns>Name and full path of each folder, from the drive or share down to <paramref name="path"/> itself.</returns>
    public static IReadOnlyList<(string Name, string Path)> Split(string path)
    {
        string[] parts = path.Split(Separator, StringSplitOptions.RemoveEmptyEntries);
        bool isShare = IsShare(path, parts);
        if (!isShare && !IsDrive(path, parts))
        {
            return [(path, path)];
        }

        string current = isShare ? $@"\\{parts[0]}\{parts[1]}" : parts[0] + Separator;
        var crumbs = new List<(string Name, string Path)> { (isShare ? current : parts[0], current) };
        foreach (string part in parts.Skip(isShare ? 2 : 1))
        {
            current = current.TrimEnd(Separator) + Separator + part;
            crumbs.Add((part, current));
        }

        return crumbs;
    }

    private static bool IsShare(string path, string[] parts) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) && parts.Length >= 2 && parts[0] is not ("?" or ".");

    private static bool IsDrive(string path, string[] parts) =>
        !path.StartsWith(@"\\", StringComparison.Ordinal) && parts.Length > 0 && parts[0] is [_, ':'];

    /// <summary>The folder's own name: <c>Work</c>, <c>C:</c>, the share's name.</summary>
    public static string NameOf(string path)
    {
        string name = Split(path)[^1].Name;
        return name.StartsWith(@"\\", StringComparison.Ordinal) && !name.StartsWith(@"\\?", StringComparison.Ordinal)
            ? name[(name.LastIndexOf(Separator) + 1)..]
            : name;
    }

    /// <summary>The focus folder's name; the scan root — as <see cref="NameOf"/>.</summary>
    public static string FocusName(FileTree tree, NodeId focus) =>
        focus == tree.Root ? NameOf(tree.RootPath) : tree.GetName(focus).ToString();
}
