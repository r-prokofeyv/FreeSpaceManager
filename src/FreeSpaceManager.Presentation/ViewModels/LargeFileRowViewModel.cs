using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// "Files" row (FR-LIST-02, UX-07): name, size; folder relative to the focus, modified date; share of the focus.
/// </summary>
public sealed class LargeFileRowViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject, IDetailsRow
{
    /// <summary>The end of a long folder path that stays visible (middle ellipsis, UX-10).</summary>
    private const int TailChars = 18;

    private const int SplitFrom = 24;

    private readonly DisplayContext _display;

    internal LargeFileRowViewModel(
        FileTree tree, NodeId id, NodeId focus, SizeMode mode, DisplayContext display, FileCategory[] categories, FileCategoryClassifier classifier)
    {
        _display = display;
        Id = id;
        var info = tree.GetInfo(id);
        Flags = info.Flags;
        Name = NodeVisuals.Name(tree, id, info.Flags, display.Strings);
        Size = info.Size(mode);
        LastWrite = info.LastWrite;
        Path = tree.GetRelativePath(info.Parent, focus);
        Category = FileCategoryClassifier.Classify(categories, tree.GetExtensionId(id), info.Attributes);
        Type = CategoriesViewModel.DisplayName(Category, display);
        TileColor = classifier.GetColor(Category);
        Fraction = DisplayFormat.Fraction(Size, tree.GetInfo(focus).Size(mode));

        // The glyph carries the kind (cloud, link), otherwise the category.
        string kind = NodeVisuals.Glyph(info.Flags);
        Glyph = kind == NodeVisuals.FileGlyph ? NodeVisuals.CategoryGlyph(Category) : kind;
        string hint = NodeVisuals.Hint(info.Flags, display.Strings);
        string full = tree.GetFullPath(id);
        ToolTip = hint.Length == 0 ? full : full + Environment.NewLine + hint;
    }

    public NodeId Id { get; }

    /// <summary>Position in the shown list (selection order for actions is the list order).</summary>
    public int Index { get; internal set; }

    public NodeTraits Flags { get; }

    public string Name { get; }

    public string Glyph { get; }

    public long Size { get; }

    /// <summary>Folder of the file relative to the focus ("" — directly in the focus).</summary>
    public string Path { get; }

    public FileCategory Category { get; }

    /// <summary>Category name (FR-LIST-03).</summary>
    public string Type { get; }

    public long LastWrite { get; }

    public string SizeText => field ??= _display.Size(Size);

    public string ModifiedText => field ??= DisplayFormat.ShortDate(LastWrite, _display.Culture);

    public string TileText => string.Empty;

    public string DetailText => Path.Length > SplitFrom ? Path[..TailStart] : Path;

    public string DetailTail => Path.Length > SplitFrom ? Path[TailStart..] : string.Empty;

    /// <summary>Start of the visible tail, moved off the middle of a surrogate pair.</summary>
    private int TailStart
    {
        get
        {
            int start = Path.Length - TailChars;
            return char.IsLowSurrogate(Path[start]) ? start + 1 : start;
        }
    }

    public string RightText => ModifiedText;

    public double Fraction { get; }

    public string ToolTip { get; }

    public string ChevronGlyph => string.Empty;

    public uint? TileColor { get; }

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01): "name, size, folder".</summary>
    public override string ToString() => Path.Length == 0 ? Name + ", " + SizeText : Name + ", " + SizeText + ", " + Path;
}
