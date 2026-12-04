using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Scanning;

/// <summary>Scanner kind (ARC-06).</summary>
public enum ScannerKind
{
    Api = 0,
    Mft = 1,
}

/// <summary>How the hard link count is obtained (ARC-06, ADR-007).</summary>
public enum HardLinkMethod
{
    /// <summary><c>GetFileInformationByName</c> if available, otherwise by handle.</summary>
    Auto = 0,

    /// <summary><c>GetFileInformationByName(FileStatByNameInfo)</c> — without a handle.</summary>
    ByName = 1,

    /// <summary><c>CreateFileW(FILE_READ_ATTRIBUTES)</c> + <c>FileStandardInfo</c>.</summary>
    ByHandle = 2,
}

/// <summary>Media type — determines the degree of parallelism (ARC-06).</summary>
public enum StorageKind
{
    Unknown = 0,
    Ssd = 1,
    Hdd = 2,
    Network = 3,
    Removable = 4,
}

/// <summary>What to scan.</summary>
/// <param name="Path">Normalized path in display form (<see cref="Paths.PathInputNormalizer"/>).</param>
public sealed record ScanTarget(string Path);

/// <summary>Scan options.</summary>
public sealed record ScanOptions
{
    /// <summary>Account for hard links (FR-SCAN-09). Off by default (ADR-007: overhead &gt; 30%).</summary>
    public bool CountHardLinks { get; init; }

    public HardLinkMethod HardLinkMethod { get; init; }

    /// <summary>"Do not expand not-downloaded cloud folders" (FR-SCAN-07, FR-SET-01).</summary>
    public bool DoNotExpandNotLoadedCloudFolders { get; init; }

    /// <summary>Number of worker threads; <see langword="null"/> — by media type (ARC-06).</summary>
    public int? Parallelism { get; init; }

    /// <summary>How many errors to keep in the list (the counter is always maintained).</summary>
    public int MaxStoredErrors { get; init; } = 10_000;

    /// <summary>Progress publishing interval (no more than 10 times/s, ARC-16).</summary>
    public TimeSpan ProgressInterval { get; init; } = TimeSpan.FromMilliseconds(100);

    public SizeMode SortMode { get; init; } = SizeMode.Allocated;
}

/// <summary>Scan progress (FR-SCAN-03).</summary>
public sealed record ScanProgress(long Files, long Directories, long Logical, long Allocated, string? CurrentDirectory, TimeSpan Elapsed);

/// <summary>Object access error (FR-SCAN-05).</summary>
/// <param name="Path">Path in display form.</param>
/// <param name="Win32Error">Win32 error code.</param>
public sealed record ScanError(string Path, int Win32Error);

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

/// <summary>Scan result: the (completed) tree and error information.</summary>
public sealed record ScanResult(
    FileTree Tree,
    bool Cancelled,
    bool RootAccessible,
    long ErrorCount,
    IReadOnlyList<ScanError> Errors,
    TimeSpan Elapsed,
    ScanStatistics Statistics);

/// <summary>File system scanner (ARC-06).</summary>
public interface IScanner
{
    ScannerKind Kind { get; }

    bool CanScan(ScanTarget target);

    /// <summary>
    /// Scans the target. Cancellation does not throw: a partial result is returned with <see cref="ScanResult.Cancelled"/>
    /// (FR-SCAN-03), worker threads finish in the background.
    /// </summary>
    Task<ScanResult> ScanAsync(ScanTarget target, ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken);
}
