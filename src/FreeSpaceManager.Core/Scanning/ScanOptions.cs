using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Scanning;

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
