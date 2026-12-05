namespace FreeSpaceManager.Core.Scanning;

/// <summary>Scan counters for diagnostics and ScanBench.</summary>
/// <param name="AllocationRefined">
/// Files whose on-disk size from the directory entry (0) was refined by a separate query (WOF, see <see cref="ReparsePolicy.NeedsAllocationProbe"/>).
/// </param>
/// <param name="AllocationProbes">Separate queries to refine the size (beyond link count queries).</param>
public sealed record ScanStatistics(
    long Files,
    long Directories,
    long HardLinkProbes,
    long HardLinkedFiles,
    long ReparseLinksNotFollowed,
    long CloudFiles,
    int Parallelism,
    HardLinkMethod? HardLinkMethodUsed,
    long AllocationRefined,
    long AllocationProbes,
    TimeSpan CompleteElapsed);
