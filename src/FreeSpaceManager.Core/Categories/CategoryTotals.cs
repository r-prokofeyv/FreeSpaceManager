using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Categories;

/// <summary>Size and count per category (FR-LIST-03) from per-extension totals and an extension map.</summary>
public sealed class CategoryTotals
{
    private readonly long[] _size = new long[Enum.GetValues<FileCategory>().Length];
    private readonly int[] _count = new int[Enum.GetValues<FileCategory>().Length];

    /// <param name="totals">From <see cref="FileTree.GetFileTotals"/>.</param>
    /// <param name="map">From <see cref="FileCategoryClassifier.MapExtensions"/> on the same tree.</param>
    public CategoryTotals(FileTotals totals, FileCategory[] map)
    {
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(map);
        const int system = (int)FileCategory.System;
        for (int ext = 0; ext < totals.ExtensionCount; ext++)
        {
            // Step 1 (System attribute) is per file: the totals keep those files apart; the rest go by the extension.
            _size[system] += totals.SystemSize(ext);
            _count[system] += totals.SystemCount(ext);
            int c = (int)map[ext];
            _size[c] += totals.Size(ext) - totals.SystemSize(ext);
            _count[c] += totals.Count(ext) - totals.SystemCount(ext);
        }
    }

    public long Size(FileCategory category) => _size[(int)category];

    public int Count(FileCategory category) => _count[(int)category];

    /// <summary>Size of all files.</summary>
    public long TotalSize => _size.Sum();
}
