using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Core.Volumes;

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
        new(rootPath, status, win32Error, driveKind, StorageKind.Unknown, Label: null, FileSystem: null, 0, 0, 0, 0, 0);
}
