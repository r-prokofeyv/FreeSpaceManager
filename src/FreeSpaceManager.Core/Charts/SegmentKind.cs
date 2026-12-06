namespace FreeSpaceManager.Core.Charts;

/// <summary>What a sunburst segment shows (FR-VIZ-01, FR-VIZ-02, UX-06).</summary>
public enum SegmentKind
{
    Folder = 0,
    File = 1,

    /// <summary>"N small items": children below the minimum angle merged into one segment (FR-VIZ-02).</summary>
    SmallItems = 2,

    /// <summary>"System / unaccounted" virtual node (FR-SCAN-10).</summary>
    Unaccounted = 3,
}

