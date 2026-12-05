namespace FreeSpaceManager.Presentation.Services;

/// <summary>Action log: kind, object count, result code; paths — Debug only (NFR-LOG-01).</summary>
public interface IActionLog
{
    void ActionCompleted(FileAction action, int objects, int win32Error, IReadOnlyList<string> paths);

    /// <summary>Deletion (FR-ACT-06): counts at Info; each path with its outcome — Debug only.</summary>
    void DeleteCompleted(Core.Shell.DeleteResult result);

    /// <summary>
    /// An exception the action absorbed; <paramref name="operation"/> is the call that threw. Its type and code are a warning;
    /// the exception itself, whose message may contain paths, — Debug only.
    /// </summary>
    void ActionFailed(FileAction action, string operation, Exception exception);

    /// <summary>The scanned volume became unavailable (NFR-REL-03): status and code, no path.</summary>
    void VolumeUnavailable(Core.Volumes.VolumeStatus status, int win32Error);
}
