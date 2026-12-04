using System.Collections.Concurrent;

using FreeSpaceManager.Core.Categories;

using Windows.Win32;
using Windows.Win32.UI.Shell.Common;

namespace FreeSpaceManager.Windows.Categories;

/// <summary>
/// Step 3 of the classification (FR-LIST-03, ARC-10): the perceived type Windows registers for an extension
/// (<c>AssocGetPerceivedType</c>, registry read only), cached per extension. Thread-safe.
/// </summary>
public sealed class PerceivedTypeHint : IFileTypeHint
{
    private readonly ConcurrentDictionary<string, FileCategory?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public FileCategory? GetCategory(string extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return extension.Length == 0 ? null : _cache.GetOrAdd(extension, Query);
    }

    internal static FileCategory? Map(PERCEIVED type) => type switch
    {
        PERCEIVED.PERCEIVED_TYPE_VIDEO => FileCategory.Video,
        PERCEIVED.PERCEIVED_TYPE_AUDIO => FileCategory.Audio,
        PERCEIVED.PERCEIVED_TYPE_IMAGE => FileCategory.Images,
        PERCEIVED.PERCEIVED_TYPE_TEXT or PERCEIVED.PERCEIVED_TYPE_DOCUMENT => FileCategory.Documents,
        PERCEIVED.PERCEIVED_TYPE_COMPRESSED => FileCategory.Archives,
        PERCEIVED.PERCEIVED_TYPE_APPLICATION => FileCategory.Programs,
        PERCEIVED.PERCEIVED_TYPE_SYSTEM => FileCategory.System,
        _ => null,
    };

    private static FileCategory? Query(string extension)
    {
        var hr = PInvoke.AssocGetPerceivedType("." + extension, out var type, out _);
        return hr.Failed ? null : Map(type);
    }
}
