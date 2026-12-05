using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Scanning;

/// <summary>Scan result: the (completed) tree and error information.</summary>
public sealed record ScanResult(
    FileTree Tree,
    bool Cancelled,
    bool RootAccessible,
    long ErrorCount,
    IReadOnlyList<ScanError> Errors,
    TimeSpan Elapsed,
    ScanStatistics Statistics);
