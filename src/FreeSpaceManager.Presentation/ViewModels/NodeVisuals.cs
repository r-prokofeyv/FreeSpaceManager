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

    /// <summary>Order: unaccounted → link → cloud → inaccessible folder → folder → link duplicate → file.</summary>
    public static string Glyph(NodeTraits flags)
    {
        if ((flags & NodeTraits.Virtual) != NodeTraits.None)
        {
            return InfoGlyph;
        }

        if ((flags & NodeTraits.LinkNotFollowed) != NodeTraits.None)
        {
            return LinkGlyph;
        }

        // OneDrive cloud folder (downloaded) is a regular folder; a cloud file and a non-downloaded folder are cloud.
        if ((flags & NodeTraits.CloudNotLoaded) != NodeTraits.None || (flags & (NodeTraits.Cloud | NodeTraits.Directory)) == NodeTraits.Cloud)
        {
            return CloudGlyph;
        }

        if ((flags & NodeTraits.Directory) != NodeTraits.None)
        {
            return (flags & NodeTraits.Incomplete) != NodeTraits.None ? LockGlyph : FolderGlyph;
        }

        return (flags & NodeTraits.HardLinkDup) != NodeTraits.None ? LinkGlyph : FileGlyph;
    }

    /// <summary>Node name; for the virtual node — the localized "System / unaccounted" (FR-SCAN-10).</summary>
    public static string Name(FileTree tree, NodeId id, NodeTraits flags, IStringProvider strings)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(strings);
        return (flags & NodeTraits.Virtual) != NodeTraits.None ? strings.GetString("Node_Unaccounted") : tree.GetName(id).ToString();
    }

    /// <summary>Explanatory tooltip for special nodes or an empty string.</summary>
    public static string Hint(NodeTraits flags, IStringProvider strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        if ((flags & NodeTraits.Virtual) != NodeTraits.None)
        {
            return strings.GetString("Node_UnaccountedHint");
        }

        if ((flags & NodeTraits.LinkNotFollowed) != NodeTraits.None)
        {
            return strings.GetString("Node_LinkHint");
        }

        if ((flags & NodeTraits.CloudNotLoaded) != NodeTraits.None)
        {
            return strings.GetString("Node_CloudNotLoadedHint");
        }

        if ((flags & NodeTraits.Incomplete) != NodeTraits.None)
        {
            return strings.GetString("Node_IncompleteHint");
        }

        if ((flags & NodeTraits.HardLinkDup) != NodeTraits.None)
        {
            return strings.GetString("Node_HardLinkHint");
        }

        return string.Empty;
    }
}
