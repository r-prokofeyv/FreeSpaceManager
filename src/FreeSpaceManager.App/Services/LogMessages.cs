using Microsoft.Extensions.Logging;

namespace FreeSpaceManager.App.Services;

internal static partial class LogMessages
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "FreeSpaceManager {Version} starting, pid {ProcessId}")]
    public static partial void AppStarting(ILogger logger, string version, int processId);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Startup: first Loaded after {ElapsedMs} ms from process start")]
    public static partial void FirstLoaded(ILogger logger, long elapsedMs);

    [LoggerMessage(EventId = 3, Level = LogLevel.Critical, Message = "Unhandled exception ({Source})")]
    public static partial void UnhandledException(ILogger logger, string source, Exception? exception);

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Error dialog not shown (another dialog is open)")]
    public static partial void ErrorDialogNotShown(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "Scan started: volume root {IsVolumeRoot}, UNC {IsUnc}")]
    public static partial void ScanStarted(ILogger logger, bool isVolumeRoot, bool isUnc);

    [LoggerMessage(EventId = 11, Level = LogLevel.Debug, Message = "Scan path: {Path}")]
    public static partial void ScanPath(ILogger logger, string path);

    [LoggerMessage(EventId = 12, Level = LogLevel.Information,
        Message = "Scan finished: {Files} files, {Directories} directories, {Nodes} nodes, {Errors} errors, " +
        "cancelled {Cancelled}, {ElapsedMs} ms (aggregation {CompleteMs} ms), {Parallelism} threads")]
#pragma warning disable S107 // One parameter per placeholder of the message template (source-generated logging).
    public static partial void ScanCompleted(ILogger logger, long files, long directories, int nodes, long errors, bool cancelled, long elapsedMs, long completeMs, int parallelism);
#pragma warning restore S107

    [LoggerMessage(EventId = 13, Level = LogLevel.Error, Message = "Scan failed")]
    public static partial void ScanFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 14, Level = LogLevel.Warning, Message = "Unaccounted space not shown: used minus scanned = {Difference} bytes (FR-SCAN-10)")]
    public static partial void UnaccountedNotShown(ILogger logger, long difference);

    [LoggerMessage(EventId = 15, Level = LogLevel.Warning, Message = "Unaccounted space skipped: volume information unavailable (status {Status})")]
    public static partial void UnaccountedSkipped(ILogger logger, int status);

    [LoggerMessage(EventId = 16, Level = LogLevel.Information, Message = "Command line option ignored (not implemented yet): {Option}")]
    public static partial void CommandLineOptionIgnored(ILogger logger, string option);

    [LoggerMessage(EventId = 17, Level = LogLevel.Information, Message = "Memory compacted (GC Aggressive) in {ElapsedMs} ms, private bytes {PrivateMb} MB")]
    public static partial void MemoryCompacted(ILogger logger, long elapsedMs, long privateMb);

    [LoggerMessage(EventId = 18, Level = LogLevel.Information, Message = "Previous scan tree released before compaction: {Released}")]
    public static partial void PreviousTreeReleased(ILogger logger, bool released);

    [LoggerMessage(EventId = 19, Level = LogLevel.Information, Message = "Contents applied: {Rows} rows in {ElapsedMs} ms on UI thread")]
    public static partial void ContentApplied(ILogger logger, int rows, long elapsedMs);

    [LoggerMessage(EventId = 20, Level = LogLevel.Information, Message = "Settings: {Status}")]
    public static partial void SettingsLoaded(ILogger logger, FreeSpaceManager.Core.Settings.SettingsLoadStatus status);

    [LoggerMessage(EventId = 21, Level = LogLevel.Warning, Message = "Settings could not be saved after 3 attempts")]
    public static partial void SettingsSaveFailed(ILogger logger);

    [LoggerMessage(EventId = 30, Level = LogLevel.Information, Message = "UI lag probe enabled: interval {IntervalMs} ms, stall threshold {ThresholdMs} ms")]
    public static partial void LagProbeEnabled(ILogger logger, int intervalMs, int thresholdMs);

    [LoggerMessage(EventId = 31, Level = LogLevel.Warning, Message = "UI stall: dispatcher gap {GapMs} ms (blocked ≈ {BlockedMs} ms) during '{Phase}'")]
    public static partial void UiStall(ILogger logger, long gapMs, long blockedMs, string phase);

    [LoggerMessage(EventId = 32, Level = LogLevel.Information,
        Message = "UI lag summary '{Phase}': {DurationMs} ms, {Ticks} ticks, max gap {MaxGapMs} ms, " +
        "p99 gap {P99GapMs} ms, stalls > {ThresholdMs} ms: {Stalls}")]
#pragma warning disable S107 // One parameter per placeholder of the message template (source-generated logging).
    public static partial void UiLagSummary(ILogger logger, string phase, long durationMs, int ticks, long maxGapMs, long p99GapMs, int thresholdMs, int stalls);
#pragma warning restore S107

    [LoggerMessage(EventId = 33, Level = LogLevel.Information, Message = "Start screen: {Count} volume cards in first frame, {ElapsedMs} ms from process start")]
    public static partial void VolumesShown(ILogger logger, int count, long elapsedMs);

    [LoggerMessage(EventId = 40, Level = LogLevel.Information, Message = "Action {Action}: {Objects} objects, result {Win32Error}")]
    public static partial void ActionCompleted(ILogger logger, string action, int objects, int win32Error);

    [LoggerMessage(EventId = 41, Level = LogLevel.Debug, Message = "Action {Action} path: {Path}")]
    public static partial void ActionPath(ILogger logger, string action, string path);

    [LoggerMessage(EventId = 42, Level = LogLevel.Information,
        Message = "Delete: {Requested} objects, recycled {Recycled}, deleted permanently {Destroyed}, " +
        "not deleted {NotDeleted}, gone without report {Missing}, unattributed reports {Unattributed}")]
    public static partial void DeleteCompleted(ILogger logger, int requested, int recycled, int destroyed, int notDeleted, int missing, bool unattributed);

    [LoggerMessage(EventId = 43, Level = LogLevel.Debug, Message = "Delete {Outcome}: {Path} (nested deleted: {Nested})")]
    public static partial void DeletePath(ILogger logger, string outcome, string path, int nested);

    [LoggerMessage(EventId = 44, Level = LogLevel.Warning, Message = "Volume unavailable after scan: {Status}, error {Win32Error}; file actions disabled")]
    public static partial void VolumeUnavailable(ILogger logger, string status, int win32Error);

    [LoggerMessage(EventId = 45, Level = LogLevel.Warning, Message = "Action {Action}: {Operation} threw {ExceptionType}, HResult 0x{HResult:X8}")]
    public static partial void ActionFailed(ILogger logger, string action, string operation, string exceptionType, int hResult);

    [LoggerMessage(EventId = 46, Level = LogLevel.Debug, Message = "Action {Action}: {Operation} exception")]
    public static partial void ActionException(ILogger logger, string action, string operation, Exception exception);
}
