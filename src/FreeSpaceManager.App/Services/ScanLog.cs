using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Presentation.Services;

using Microsoft.Extensions.Logging;

namespace FreeSpaceManager.App.Services;

/// <summary>Scan scenario log (NFR-LOG-01: full paths only at Debug).</summary>
internal sealed class ScanLog(ILogger<ScanLog> logger) : IScanLog
{
    public void ScanStarted(string path, bool isVolumeRoot)
    {
        bool isUnc = path.StartsWith(@"\\", StringComparison.Ordinal);
        LogMessages.ScanStarted(logger, isVolumeRoot, isUnc);
        LogMessages.ScanPath(logger, path);
    }

    public void ScanCompleted(ScanResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var s = result.Statistics;
        LogMessages.ScanCompleted(
            logger,
            s.Files,
            s.Directories,
            result.Tree.SlotCount,
            result.ErrorCount,
            result.Cancelled,
            (long)result.Elapsed.TotalMilliseconds,
            (long)s.CompleteElapsed.TotalMilliseconds,
            s.Parallelism);
    }

    public void ScanFailed(Exception exception) => LogMessages.ScanFailed(logger, exception);

    public void UnaccountedNotShown(long difference) => LogMessages.UnaccountedNotShown(logger, difference);

    public void UnaccountedSkipped(string volumeRoot, int status) => LogMessages.UnaccountedSkipped(logger, status);

    public void CommandLineOptionIgnored(string argument) => LogMessages.CommandLineOptionIgnored(logger, argument);

    public void PreviousTreeReleased(bool released) => LogMessages.PreviousTreeReleased(logger, released);

    public void ContentApplied(int rows, TimeSpan elapsed) => LogMessages.ContentApplied(logger, rows, (long)elapsed.TotalMilliseconds);
}
