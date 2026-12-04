namespace FreeSpaceManager.Core.Model;

/// <summary>Model node flags (ARC-05, Flags field).</summary>
[Flags]
public enum NodeTraits : ushort
{
    None = 0,

    /// <summary>Directory.</summary>
    Directory = 1 << 0,

    /// <summary>Contents not fully read (access error, cancellation) — FR-SCAN-05.</summary>
    Incomplete = 1 << 1,

    /// <summary>Reparse point (any tag).</summary>
    Reparse = 1 << 2,

    /// <summary>Cloud object (cloud tag or RECALL_*/OFFLINE attributes) — FR-SCAN-07.</summary>
    Cloud = 1 << 3,

    /// <summary>Cloud directory that was not expanded (contents not downloaded, size unknown).</summary>
    CloudNotLoaded = 1 << 4,

    /// <summary>Additional hard link: the size is counted at the group "owner" (FR-SCAN-09).</summary>
    HardLinkDup = 1 << 5,

    /// <summary>Virtual node ("System / unaccounted", FR-SCAN-10).</summary>
    Virtual = 1 << 6,

    /// <summary>Link directory (name surrogate) that is not traversed (FR-SCAN-06).</summary>
    LinkNotFollowed = 1 << 7,

    /// <summary>Slot freed (node removed from the model).</summary>
    Removed = 1 << 15,
}
