namespace FreeSpaceManager.Core.Volumes;

/// <summary>System volumes (ARC-07). Implementation is in FreeSpaceManager.Windows.</summary>
public interface IVolumeService
{
    /// <summary>Roots of volumes with drive letters (<c>GetLogicalDrives</c>) — instant, without touching devices.</summary>
    IReadOnlyList<string> GetVolumeRoots();

    /// <summary>Drive type (<c>GetDriveTypeW</c>) — without touching device data; for the start screen filter (FR-SCAN-01).</summary>
    DriveKind GetDriveKind(string volumeRoot);

    /// <summary>Root of the volume the path is on, or <see langword="null"/>.</summary>
    string? GetVolumeRoot(string path);

    /// <summary>
    /// Volume info with a timeout (3 s by default). Does not throw for an unavailable volume:
    /// returns <see cref="VolumeStatus.NotReady"/> or <see cref="VolumeStatus.Timeout"/>.
    /// </summary>
    Task<VolumeInfo> GetVolumeInfoAsync(string volumeRoot, CancellationToken cancellationToken);

    /// <summary>
    /// Quick availability check of a volume root or UNC share root (NFR-REL-03): free space query only, with the same
    /// timeout; no file is opened. Does not throw for an unavailable volume.
    /// </summary>
    Task<VolumeProbe> ProbeAsync(string root, CancellationToken cancellationToken);
}
