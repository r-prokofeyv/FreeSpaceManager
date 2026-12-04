using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Volumes;

/// <summary>Result of the unaccounted space calculation.</summary>
/// <param name="Difference">Used on the volume − scan "on disk" sum; may be ≤ 0.</param>
/// <param name="Shown">Node added (difference &gt; 0).</param>
public readonly record struct UnaccountedResult(long Difference, bool Shown)
{
    /// <summary>Difference ≤ 0 — per FR-SCAN-10 the node is not shown, a warning is logged.</summary>
    public bool NeedsWarning => !Shown;
}

/// <summary>
/// "System / unaccounted" (FR-SCAN-10): (used per <c>GetDiskFreeSpaceExW</c>) − (scan "on disk" sum).
/// Only for a volume root scan. In "Logical" mode the UI does not show the node (its logical size is 0).
/// </summary>
public static class UnaccountedSpace
{
    public static UnaccountedResult Calculate(long usedBytes, long scannedAllocated)
    {
        long difference = usedBytes - scannedAllocated;
        return new UnaccountedResult(difference, difference > 0);
    }

    /// <summary>
    /// Recomputes the virtual node of a volume root scan tree. The scan sum is taken without the previous virtual node,
    /// so the call is idempotent (for example, after re-querying free space or after a deletion).
    /// </summary>
    public static UnaccountedResult Apply(FileTree tree, VolumeInfo volume)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(volume);
        if (volume.Status != VolumeStatus.Ready)
        {
            throw new ArgumentException("Volume information is not available.", nameof(volume));
        }

        long scanned = tree.GetInfo(tree.Root).Allocated;
        var current = tree.UnaccountedNode;
        if (!current.IsNone)
        {
            scanned -= tree.GetInfo(current).Allocated;
        }

        var result = Calculate(volume.UsedBytes, scanned);
        tree.SetUnaccounted(result.Shown ? result.Difference : 0);
        return result;
    }

    /// <summary>The scan root equals the volume root (case-insensitive, ignoring the trailing "\").</summary>
    public static bool IsVolumeRoot(string scanRoot, string volumeRoot)
    {
        ArgumentNullException.ThrowIfNull(scanRoot);
        ArgumentNullException.ThrowIfNull(volumeRoot);
        return string.Equals(scanRoot.TrimEnd('\\'), volumeRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }
}
