using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Icons (Segoe Fluent Icons, UX-07) and display names of nodes.</summary>
public static class NodeVisuals
{
    public const string FolderGlyph = "";
    public const string FileGlyph = "";
    public const string CloudGlyph = "";
    public const string LinkGlyph = "";
    public const string LockGlyph = "";
    public const string InfoGlyph = "";

    /// <summary>Click affordance of a row that opens something (UX-07).</summary>
    public const string ForwardGlyph = "";
    public const string ExpandedGlyph = "";

    /// <summary>The direction of a sort menu: an arrow, as the menu button has its own chevron.</summary>
    public static string SortGlyph(bool descending) => descending ? "" : "";

    /// <summary>The mark of the current order inside a sort menu.</summary>
    public static string SortMarkGlyph(bool descending) => descending ? "" : "";

    /// <summary>Glyph of a category:the kind of a row, which a color alone cannot carry (UX-07).</summary>
    public static string CategoryGlyph(FileCategory category) => category switch
    {
        FileCategory.Video => "",
        FileCategory.Audio => "",
        FileCategory.Images => "",
        FileCategory.Documents => "",
        FileCategory.Archives => "",
        FileCategory.Programs => "",
        FileCategory.System => "",
        _ => FileGlyph,
    };

    /// <summary>Order: unaccounted → link → cloud → inaccessible folder → folder → link duplicate → file.</summary>
    public static string Glyph(NodeTraits flags)
    {
        if (flags.HasFlag(NodeTraits.Virtual))
        {
            return InfoGlyph;
        }

        if (flags.HasFlag(NodeTraits.LinkNotFollowed))
        {
            return LinkGlyph;
        }

        // OneDrive cloud folder (downloaded) is a regular folder; a cloud file and a non-downloaded folder are cloud.
        if (flags.HasFlag(NodeTraits.CloudNotLoaded) || (flags & (NodeTraits.Cloud | NodeTraits.Directory)) == NodeTraits.Cloud)
        {
            return CloudGlyph;
        }

        if (flags.HasFlag(NodeTraits.Directory))
        {
            return flags.HasFlag(NodeTraits.Incomplete) ? LockGlyph : FolderGlyph;
        }

        return flags.HasFlag(NodeTraits.HardLinkDup) ? LinkGlyph : FileGlyph;
    }

    /// <summary>Node name; for the virtual node — the localized "System / unaccounted" (FR-SCAN-10).</summary>
    public static string Name(FileTree tree, NodeId id, NodeTraits flags, IStringProvider strings)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(strings);
        return flags.HasFlag(NodeTraits.Virtual) ? strings.GetString("Node_Unaccounted") : tree.GetName(id).ToString();
    }

    /// <summary>Status bar path (UX-02): the full path; the virtual node has none, so its localized name.</summary>
    public static string FullPath(FileTree tree, NodeId id, NodeTraits flags, IStringProvider strings)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return flags.HasFlag(NodeTraits.Virtual) ? Name(tree, id, flags, strings) : tree.GetFullPath(id);
    }

    /// <summary>Tooltip title (UX-02): the scan root by its path, otherwise <see cref="Name"/>.</summary>
    public static string Title(FileTree tree, NodeId id, NodeTraits flags, IStringProvider strings)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return id == tree.Root ? tree.RootPath : Name(tree, id, flags, strings);
    }

    /// <summary>Explanatory tooltip for special nodes or an empty string.</summary>
    public static string Hint(NodeTraits flags, IStringProvider strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        if (flags.HasFlag(NodeTraits.Virtual))
        {
            return strings.GetString("Node_UnaccountedHint");
        }

        if (flags.HasFlag(NodeTraits.LinkNotFollowed))
        {
            return strings.GetString("Node_LinkHint");
        }

        if (flags.HasFlag(NodeTraits.CloudNotLoaded))
        {
            return strings.GetString("Node_CloudNotLoadedHint");
        }

        if (flags.HasFlag(NodeTraits.Incomplete))
        {
            return strings.GetString("Node_IncompleteHint");
        }

        if (flags.HasFlag(NodeTraits.HardLinkDup))
        {
            return strings.GetString("Node_HardLinkHint");
        }

        return string.Empty;
    }
}
