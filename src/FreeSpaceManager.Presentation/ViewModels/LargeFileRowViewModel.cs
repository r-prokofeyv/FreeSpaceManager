using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// "Large files" row (FR-LIST-02, UX-07): name, size, folder relative to the focus, type, modified date.
/// No <c>required</c>/<c>init</c> members: the XAML compiler generates setters for TableView rows (ADR-009).
/// </summary>
public sealed class LargeFileRowViewModel
{
    private readonly DisplayContext _display;
    private string? _sizeText;
    private string? _modifiedText;

    internal LargeFileRowViewModel(FileTree tree, NodeId id, NodeId focus, SizeMode mode, DisplayContext display, FileCategory[] categories)
    {
        _display = display;
        Id = id;
        var info = tree.GetInfo(id);
        Flags = info.Flags;
        Name = NodeVisuals.Name(tree, id, info.Flags, display.Strings);
        Glyph = NodeVisuals.Glyph(info.Flags);
        Size = info.Size(mode);
        LastWrite = info.LastWrite;
        Path = tree.GetRelativePath(info.Parent, focus);
        Category = FileCategoryClassifier.Classify(categories, tree.GetExtensionId(id), info.Attributes);
        Type = CategoriesViewModel.DisplayName(Category, display);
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

    public string SizeText => _sizeText ??= _display.Size(Size);

    public string ModifiedText => _modifiedText ??= DisplayFormat.ShortDate(LastWrite, _display.Culture);

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01): "name, size, folder".</summary>
    public override string ToString() => Path.Length == 0 ? Name + ", " + SizeText : Name + ", " + SizeText + ", " + Path;
}