namespace FreeSpaceManager.Core.Volumes;

/// <summary>Result of the unaccounted space calculation.</summary>
/// <param name="Difference">Used on the volume − scan "on disk" sum; may be ≤ 0.</param>
/// <param name="Shown">Node added (difference &gt; 0).</param>
public readonly record struct UnaccountedResult(long Difference, bool Shown)
{
    /// <summary>Difference ≤ 0 — per FR-SCAN-10 the node is not shown, a warning is logged.</summary>
    public bool NeedsWarning => !Shown;
}
