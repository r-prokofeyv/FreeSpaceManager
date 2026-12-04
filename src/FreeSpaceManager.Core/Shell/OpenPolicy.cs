using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Shell;

/// <summary>Rules of the "Open" command (FR-ACT-01, ADR-018): as in File Explorer, except not-downloaded cloud files.</summary>
public static class OpenPolicy
{
    /// <summary>
    /// The file is not yet downloaded from the cloud (<c>RECALL_ON_DATA_ACCESS</c>, <c>RECALL_ON_OPEN</c>, <c>OFFLINE</c>):
    /// opening will download it — warn before that. Directories open in File Explorer without downloading contents.
    /// </summary>
    public static bool RequiresCloudDownload(in NodeInfo info) =>
        !info.IsDirectory && (info.Attributes & FileAttributeBits.NeverOpenMask) != 0;
}
