using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// An extension (FR-LIST-04, UX-07): a row of "Extensions" (tile — the extension, name — the category) and, inside an
/// expanded category, the source of an indented row.
/// </summary>
public sealed class ExtensionRowViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject, IDetailsRow
{
    internal ExtensionRowViewModel(
        int extensionId, string extension, FileCategory category, uint color, FileTotals totals, long total, DisplayContext display)
    {
        long size = totals.Size(extensionId);
        int count = totals.Count(extensionId);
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
        DetailText = display.Strings.Format("Extensions_DetailFormat", CountText, AverageText);
        Fraction = DisplayFormat.Fraction(size, total);
        PercentText = DisplayFormat.Percent(size, total, display.Culture);
        TileText = extension.Length == 0 ? DisplayFormat.Dash : Extension;
        Name = extension.Length == 0 ? Extension : CategoryName;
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

    /// <summary>"N files · average X".</summary>
    public string DetailText { get; }

    /// <summary>Share of the files in the focus (0..1).</summary>
    public double Fraction { get; }

    public string PercentText { get; }

    public string TileText { get; }

    /// <summary>The category; "(no extension)" for the files without one.</summary>
    public string Name { get; }

    public string Glyph => string.Empty;

    public string DetailTail => string.Empty;

    public string RightText => PercentText;

    public string ToolTip => Extension + " · " + CategoryName;

    public string ChevronGlyph => NodeVisuals.ForwardGlyph;

    public uint? TileColor => Color;

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Extension + ", " + CategoryName + ", " + SizeText + ", " + CountText;
}
