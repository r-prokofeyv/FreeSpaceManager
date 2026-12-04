using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Core.Volumes;

/// <summary>Status of a volume info query.</summary>
public enum VolumeStatus
{
    Ready = 0,

    /// <summary>Volume not ready or unavailable (code in <see cref="VolumeInfo.Win32Error"/>).</summary>
    NotReady = 1,

    /// <summary>Did not respond within the allotted time (ARC-07: 3 s).</summary>
    Timeout = 2,
}

/// <summary>Drive type per <c>GetDriveTypeW</c>.</summary>
public enum DriveKind
{
    Unknown = 0,
    Removable = 2,
    Fixed = 3,
    Network = 4,
    CdRom = 5,
    RamDisk = 6,
}

/// <summary>Volume info (ARC-07).</summary>
/// <param name="RootPath">Volume root: <c>C:\</c> or a mount point with a trailing "\".</param>
/// <param name="FreeBytes">Total free on the volume (<c>TotalNumberOfFreeBytes</c>).</param>
/// <param name="AvailableBytes">Available to the current user, accounting for quotas (<c>FreeBytesAvailableToCaller</c>).</param>
public sealed record VolumeInfo(
    string RootPath,
    VolumeStatus Status,
    int Win32Error,
    DriveKind DriveKind,
    StorageKind Storage,
    string? Label,
    string? FileSystem,
    uint SerialNumber,
    long ClusterSize,
    long TotalBytes,
    long FreeBytes,
    long AvailableBytes)
{
    /// <summary>Used on the volume = total − free (FR-SCAN-10).</summary>
    public long UsedBytes => TotalBytes - FreeBytes;

    public static VolumeInfo Unavailable(string rootPath, VolumeStatus status, int win32Error, DriveKind driveKind = DriveKind.Unknown) =>
        new(rootPath, status, win32Error, driveKind, StorageKind.Unknown, null, null, 0, 0, 0, 0, 0);
}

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
}
