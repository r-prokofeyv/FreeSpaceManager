namespace FreeSpaceManager.Core.Shell;

/// <summary>
/// Объекты, показываемые в одном окне Проводника (FR-ACT-02): папка и выделяемые в ней объекты.
/// <see cref="Folder"/> = <see langword="null"/> — корень тома или общего ресурса: Проводник покажет его
/// выделенным в родительском представлении («Этот компьютер», сервер).
/// </summary>
public sealed record ExplorerSelection(string? Folder, IReadOnlyList<string> Items)
{
    /// <summary>Сколько окон Проводника открывается без вопроса (FR-ACT-02: больше — подтверждение).</summary>
    public const int MaxWindowsWithoutConfirmation = 5;

    /// <summary>
    /// Группирует полные пути по родительской папке: одно окно на группу. Порядок групп и объектов —
    /// порядок первого появления; папки сравниваются без учёта регистра, повторы путей отбрасываются.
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
                groups.Add((null, [path])); // корень — отдельное окно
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

    /// <summary>Родительская папка или <see langword="null"/> для корня тома/ресурса.</summary>
    internal static string? ParentOf(string path)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(path);
        return Path.GetDirectoryName(trimmed) is { Length: > 0 } parent ? parent : null;
    }
}
