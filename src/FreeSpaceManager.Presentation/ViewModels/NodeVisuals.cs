using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Значки (Segoe Fluent Icons, UX-07) и отображаемые имена узлов.</summary>
public static class NodeVisuals
{
    public const string FolderGlyph = "";
    public const string FileGlyph = "";
    public const string CloudGlyph = "";
    public const string LinkGlyph = "";
    public const string LockGlyph = "";
    public const string InfoGlyph = "";

    /// <summary>Порядок: неучтённое → ссылка → облако → недоступная папка → папка → дубликат ссылки → файл.</summary>
    public static string Glyph(NodeTraits flags)
    {
        if ((flags & NodeTraits.Virtual) != 0)
        {
            return InfoGlyph;
        }

        if ((flags & NodeTraits.LinkNotFollowed) != 0)
        {
            return LinkGlyph;
        }

        // Облачная папка OneDrive (загруженная) — обычная папка; облачный файл и незагруженная папка — облако.
        if ((flags & NodeTraits.CloudNotLoaded) != 0 || (flags & (NodeTraits.Cloud | NodeTraits.Directory)) == NodeTraits.Cloud)
        {
            return CloudGlyph;
        }

        if ((flags & NodeTraits.Directory) != 0)
        {
            return (flags & NodeTraits.Incomplete) != 0 ? LockGlyph : FolderGlyph;
        }

        return (flags & NodeTraits.HardLinkDup) != 0 ? LinkGlyph : FileGlyph;
    }

    /// <summary>Имя узла; у виртуального узла — локализованное «Системное / неучтённое» (FR-SCAN-10).</summary>
    public static string Name(FileTree tree, NodeId id, NodeTraits flags, IStringProvider strings) =>
        (flags & NodeTraits.Virtual) != 0 ? strings.GetString("Node_Unaccounted") : tree.GetName(id).ToString();

    /// <summary>Подсказка-пояснение для особых узлов или пустая строка.</summary>
    public static string Hint(NodeTraits flags, IStringProvider strings)
    {
        if ((flags & NodeTraits.Virtual) != 0)
        {
            return strings.GetString("Node_UnaccountedHint");
        }

        if ((flags & NodeTraits.LinkNotFollowed) != 0)
        {
            return strings.GetString("Node_LinkHint");
        }

        if ((flags & NodeTraits.CloudNotLoaded) != 0)
        {
            return strings.GetString("Node_CloudNotLoadedHint");
        }

        if ((flags & NodeTraits.Incomplete) != 0)
        {
            return strings.GetString("Node_IncompleteHint");
        }

        if ((flags & NodeTraits.HardLinkDup) != 0)
        {
            return strings.GetString("Node_HardLinkHint");
        }

        return string.Empty;
    }
}
