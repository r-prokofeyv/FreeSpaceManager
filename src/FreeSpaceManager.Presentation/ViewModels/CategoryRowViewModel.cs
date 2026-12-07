using CommunityToolkit.Mvvm.ComponentModel;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>"Types → Categories" row (FR-LIST-03, UX-07): tile, name, size; files, share; expands into its extensions.</summary>
public sealed partial class CategoryRowViewModel : ObservableObject, IDetailsRow
{
    internal CategoryRowViewModel(
        FileCategory category, uint color, long size, int count, long total, IEnumerable<ExtensionRowViewModel> extensions, DisplayContext display)
    {
        Category = category;
        Name = CategoriesViewModel.DisplayName(category, display);
        Color = color;
        Size = size;
        Count = count;
        Fraction = DisplayFormat.Fraction(size, total);
        SizeText = display.Size(size);
        PercentText = DisplayFormat.Percent(size, total, display.Culture);
        FilesText = display.Strings.Format("Categories_FilesFormat", display.Count(count));
        Children =
        [
            .. extensions.Select(e => (object)new CategoryExtensionRowViewModel(e, size)),
            new CategoryFilesRowViewModel(category, display.Strings.GetString("Categories_AllFiles")),
        ];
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

    /// <summary>The rows shown while expanded: the extensions, largest first, then "All files of the category".</summary>
    public IReadOnlyList<object> Children { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChevronGlyph))]
    public partial bool IsExpanded { get; internal set; }

    public string Glyph => NodeVisuals.CategoryGlyph(Category);

    public string TileText => string.Empty;

    public string DetailText => FilesText;

    public string DetailTail => string.Empty;

    public string RightText => PercentText;

    public string ToolTip => Name;

    public string ChevronGlyph => IsExpanded ? NodeVisuals.ExpandedGlyph : NodeVisuals.ForwardGlyph;

    public uint? TileColor => Color;

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Name + ", " + SizeText + ", " + PercentText + ", " + FilesText;
}
