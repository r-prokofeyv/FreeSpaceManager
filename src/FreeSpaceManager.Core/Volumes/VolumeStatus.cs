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
