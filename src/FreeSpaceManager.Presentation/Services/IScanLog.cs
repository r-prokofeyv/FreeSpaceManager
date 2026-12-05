using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Presentation.Services;

/// <summary>Scan scenario events for the log (full paths — Debug only, NFR-LOG-01).</summary>
public interface IScanLog
{
    void ScanStarted(string path, bool isVolumeRoot);

    void ScanCompleted(ScanResult result);

    void ScanFailed(Exception exception);

    /// <summary>FR-SCAN-10: difference ≤ 0 — node not shown, warning in the log.</summary>
    void UnaccountedNotShown(long difference);

    /// <summary>FR-SCAN-10: volume information not obtained — node not added.</summary>
    void UnaccountedSkipped(string volumeRoot, int status);

    void CommandLineOptionIgnored(string argument);

    /// <summary>Memory diagnostics: whether the previous tree was released by the time of the collection after a new scan (I1 item 9).</summary>
    void PreviousTreeReleased(bool released);

    /// <summary>NFR-PERF-04 diagnostics: how many "Contents" rows were applied to the list and how long it took on the UI thread.</summary>
    void ContentApplied(int rows, TimeSpan elapsed);
}
