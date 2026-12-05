using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>"Types" row (FR-LIST-03, UX-07): colored tag, name, bar, size, count, share.</summary>
public sealed class CategoryRowViewModel
{
    internal CategoryRowViewModel(FileCategory category, string name, uint color, long size, int count, long total, DisplayContext display)
    {
        Category = category;
        Name = name;
        Color = color;
        Size = size;
        Count = count;
        Fraction = DisplayFormat.Fraction(size, total);
        SizeText = display.Size(size);
        PercentText = DisplayFormat.Percent(size, total, display.Culture);
        FilesText = display.Strings.Format("Categories_FilesFormat", display.Count(count));
    }

    public FileCategory Category { get; }

    public string Name { get; }

    /// <summary>Tag color, 0xAARRGGBB (ARC-10).</summary>
    public uint Color { get; }

    public long Size { get; }

    public int Count { get; }

    /// <summary>Share of the files in the focus (0..1).</summary>
    public double Fraction { get; }

    public string SizeText { get; }

    public string PercentText { get; }

    public string FilesText { get; }

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Name + ", " + SizeText + ", " + PercentText + ", " + FilesText;
}
