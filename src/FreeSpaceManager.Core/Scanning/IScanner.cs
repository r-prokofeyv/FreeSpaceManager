namespace FreeSpaceManager.Core.Scanning;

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
