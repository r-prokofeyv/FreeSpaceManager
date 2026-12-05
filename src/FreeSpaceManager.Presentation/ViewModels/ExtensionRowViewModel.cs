using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// "Extensions" row (FR-LIST-04, UX-07): .ext, category with its color, size, file count, average size.
/// No <c>required</c>/<c>init</c> members: the XAML compiler generates setters for TableView rows (ADR-009).
/// </summary>
public sealed class ExtensionRowViewModel
{
    internal ExtensionRowViewModel(int extensionId, string extension, FileCategory category, uint color, long size, int count, DisplayContext display)
    {
        ExtensionId = extensionId;
        Extension = ExtensionsViewModel.DisplayName(extension, display);
        Category = category;
        CategoryName = CategoriesViewModel.DisplayName(category, display);
        Color = color;
        Size = size;
        Count = count;
        Average = size / count;
        SizeText = display.Size(size);
        CountText = display.Count(count);
        AverageText = display.Size(Average);
    }

    /// <summary>Extension id of the tree.</summary>
    public int ExtensionId { get; }

    /// <summary>".mp4" or the "no extension" text.</summary>
    public string Extension { get; }

    /// <summary>Category of the extension (the <c>System</c> attribute of single files is not applied here, ARC-10).</summary>
    public FileCategory Category { get; }

    public string CategoryName { get; }

    /// <summary>Category color, 0xAARRGGBB (ARC-10).</summary>
    public uint Color { get; }

    public long Size { get; }

    public int Count { get; }

    /// <summary>Average file size (integer division).</summary>
    public long Average { get; }

    public string SizeText { get; }

    public string CountText { get; }

    public string AverageText { get; }

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Extension + ", " + CategoryName + ", " + SizeText + ", " + CountText;
}
