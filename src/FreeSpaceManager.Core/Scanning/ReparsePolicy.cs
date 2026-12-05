using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Scanning;

/// <summary>
/// Traversal table for reparse points and cloud objects — ARC-06 (FR-SCAN-06, FR-SCAN-07, ADR-014). Pure functions.
/// </summary>
public static class ReparsePolicy
{
    /// <summary>Decision for a directory entry.</summary>
    /// <param name="attributes">FILE_ATTRIBUTE_* of the entry.</param>
    /// <param name="reparseTag">Tag from the directory entry (0 — none or unknown).</param>
    /// <param name="tagKnown">Tag obtained (FileIdExtdDirectoryInfo); in the fallback without a tag, reparse directories are not traversed.</param>
    /// <param name="doNotExpandNotLoadedCloud">Setting "Do not expand not-downloaded cloud folders".</param>
    public static EntryDisposition Classify(uint attributes, uint reparseTag, bool tagKnown, bool doNotExpandNotLoadedCloud)
    {
        bool isDirectory = (attributes & FileAttributeBits.Directory) != 0;
        if (!isDirectory)
        {
            return EntryDisposition.FileLeaf;
        }

        bool isReparse = (attributes & FileAttributeBits.ReparsePoint) != 0;
        if (isReparse && (!tagKnown || ReparseTags.IsNameSurrogate(reparseTag)))
        {
            return EntryDisposition.LinkNotFollowed;
        }

        if (doNotExpandNotLoadedCloud && (attributes & FileAttributeBits.RecallOnDataAccess) != 0)
        {
            return EntryDisposition.CloudNotLoaded;
        }

        return EntryDisposition.Traverse;
    }

    /// <summary>Cloud object: cloud tag or RECALL_*/OFFLINE attributes.</summary>
    public static bool IsCloud(uint attributes, uint reparseTag) =>
        ((attributes & FileAttributeBits.ReparsePoint) != 0 && ReparseTags.IsCloud(reparseTag))
        || (attributes & FileAttributeBits.NeverOpenMask) != 0;

    /// <summary>
    /// Whether the file may be opened (FILE_READ_ATTRIBUTES only / by name) to count hard links:
    /// only regular files — not directories, not reparse points, not cloud files (FR-SCAN-07, ARC-06).
    /// </summary>
    public static bool MayQueryLinkCount(uint attributes) =>
        (attributes & (FileAttributeBits.Directory | FileAttributeBits.ReparsePoint | FileAttributeBits.NeverOpenMask)) == 0;

    /// <summary>
    /// Resident data limit: a file not larger than this can be stored entirely in its MFT record
    /// (an on-disk size of 0 is correct). For 1 KB MFT records (NTFS default).
    /// </summary>
    public const long ResidentDataLimit = 1024;

    /// <summary>
    /// The on-disk size from the directory entry is suspicious and needs a separate query to refine it (owner's decision
    /// for I1, "option B"): for WOF-compressed files <c>wof.sys</c> hides the reparse point, and enumeration returns
    /// AllocationSize = 0 although the data occupies clusters. Only regular local files may be queried
    /// (<see cref="MayQueryLinkCount"/>); sparse files with a zero on-disk size are legitimate.
    /// </summary>
    public static bool NeedsAllocationProbe(uint attributes, long logical, long allocated) =>
        allocated == 0
        && logical > ResidentDataLimit
        && (attributes & FileAttributeBits.SparseFile) == 0
        && MayQueryLinkCount(attributes);

    /// <summary>Model flags for the entry.</summary>
    public static NodeTraits TraitsFor(uint attributes, uint reparseTag, EntryDisposition disposition)
    {
        var traits = NodeTraits.None;
        if ((attributes & FileAttributeBits.Directory) != 0)
        {
            traits |= NodeTraits.Directory;
        }

        if ((attributes & FileAttributeBits.ReparsePoint) != 0)
        {
            traits |= NodeTraits.Reparse;
        }

        if (IsCloud(attributes, reparseTag))
        {
            traits |= NodeTraits.Cloud;
        }

        traits |= disposition switch
        {
            EntryDisposition.LinkNotFollowed => NodeTraits.LinkNotFollowed,
            EntryDisposition.CloudNotLoaded => NodeTraits.CloudNotLoaded,
            _ => NodeTraits.None,
        };
        return traits;
    }
}
