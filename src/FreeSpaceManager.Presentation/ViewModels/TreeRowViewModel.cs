using CommunityToolkit.Mvvm.ComponentModel;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Folder tree row (FR-LIST-05): indent, expansion, name, size, share-of-parent bar.</summary>
public sealed partial class TreeRowViewModel : ObservableObject
{
    /// <summary>Indent per level, DIP.</summary>
    public const double IndentStep = 16;

    private readonly DisplayContext _display;
    private FolderTreeViewModel? _owner;
    private string? _sizeText;

    internal TreeRowViewModel(FolderTreeViewModel owner, FileTree tree, NodeId id, int depth, long parentSize, DisplayContext display, SizeModeSelector size)
    {
        _owner = owner;
        _display = display;
        Id = id;
        Depth = depth;
        var info = tree.GetInfo(id);
        Name = depth == 0 ? tree.RootPath : NodeVisuals.Name(tree, id, info.Flags, display.Strings);
        Size = size(info);
        Fraction = depth == 0 ? 1 : DisplayFormat.Fraction(Size, parentSize);
        HasChildren = info.DirCount > 0;
        Glyph = NodeVisuals.Glyph(info.Flags);
        Hint = NodeVisuals.Hint(info.Flags, display.Strings);
    }

    public NodeId Id { get; }

    public int Depth { get; }

    public double Indent => Depth * IndentStep;

    public string Name { get; }

    public string Glyph { get; }

    /// <summary>Explanation (inaccessible, link, cloud) or an empty string.</summary>
    public string Hint { get; }

    /// <summary>Row tooltip: name and explanation.</summary>
    public string ToolTip => Hint.Length == 0 ? Name : Name + Environment.NewLine + Hint;

    public long Size { get; }

    public string SizeText => _sizeText ??= _display.Size(Size);

    /// <summary>Share of the parent's size, 0…1.</summary>
    public double Fraction { get; }

    /// <summary>Has subfolders (can be expanded).</summary>
    public bool HasChildren { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChevronGlyph))]
    public partial bool IsExpanded { get; internal set; }

    /// <summary>▸ / ▾ (ChevronRight E76C / ChevronDown E70D); empty if there is nothing to expand.</summary>
    public string ChevronGlyph
    {
        get
        {
            if (!HasChildren)
            {
                return string.Empty;
            }

            return IsExpanded ? "" : "";
        }
    }

    /// <summary>For <c>Click</c> via x:Bind.</summary>
    public void Toggle() => _owner?.Toggle(this);

    /// <summary>
    /// Releases the tree model: XAML may hold on to rows (containers, CCW) even after the source changes,
    /// and a row would hold the whole scan result through its owner (leak of ~1 tree between scans, I2).
    /// </summary>
    internal void Detach() => _owner = null;

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01): "name, size".</summary>
    public override string ToString() => Name + ", " + SizeText;
}