namespace FreeSpaceManager.Core.Volumes;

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
