using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Volumes;

/// <summary>Result of a quick availability probe (ARC-07, NFR-REL-03).</summary>
/// <param name="Win32Error">Error code for <see cref="VolumeStatus.NotReady"/>, otherwise 0.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct VolumeProbe(VolumeStatus Status, int Win32Error)
{
    public static VolumeProbe Ready { get; } = new(VolumeStatus.Ready, 0);
}
