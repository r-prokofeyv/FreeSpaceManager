using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

using Microsoft.Extensions.Logging;

namespace FreeSpaceManager.App.Services;

/// <summary>Action log (NFR-LOG-01: paths only at Debug).</summary>
internal sealed class ActionLog(ILogger<ActionLog> logger) : IActionLog
{
    public void ActionCompleted(FileAction action, int objects, int win32Error, IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        string name = action.ToString();
        LogMessages.ActionCompleted(logger, name, objects, win32Error);
        if (logger.IsEnabled(LogLevel.Debug))
        {
            foreach (string path in paths)
            {
                LogMessages.ActionPath(logger, name, path);
            }
        }
    }

    public void DeleteCompleted(DeleteResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Span<int> counts = stackalloc int[4]; // by DeleteOutcome
        foreach (var item in result.Items)
        {
            counts[(int)item.Outcome]++;
        }

        int recycled = counts[(int)DeleteOutcome.Recycled];
        int destroyed = counts[(int)DeleteOutcome.Destroyed];
        int notDeleted = counts[(int)DeleteOutcome.NotDeleted];
        int missing = counts[(int)DeleteOutcome.Missing];
        LogMessages.DeleteCompleted(logger, result.Items.Count, recycled, destroyed, notDeleted, missing, result.Unattributed);
        if (logger.IsEnabled(LogLevel.Debug))
        {
            foreach (var item in result.Items)
            {
                string outcome = item.Outcome.ToString();
                LogMessages.DeletePath(logger, outcome, item.Path, item.Nested.Count);
            }
        }
    }

    public void ActionFailed(FileAction action, string operation, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        string name = action.ToString();
        if (logger.IsEnabled(LogLevel.Warning))
        {
            string type = exception.GetType().Name;
            LogMessages.ActionFailed(logger, name, operation, type, exception.HResult);
        }

        LogMessages.ActionException(logger, name, operation, exception);
    }

    public void VolumeUnavailable(VolumeStatus status, int win32Error) =>
        LogMessages.VolumeUnavailable(logger, status.ToString(), win32Error);
}
