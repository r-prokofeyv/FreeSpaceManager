namespace FreeSpaceManager.Core.Scanning;

/// <summary>Scan progress (FR-SCAN-03).</summary>
public sealed record ScanProgress(long Files, long Directories, long Logical, long Allocated, string? CurrentDirectory, TimeSpan Elapsed);
