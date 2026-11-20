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
}
