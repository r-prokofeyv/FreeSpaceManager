using System.Runtime.InteropServices;

using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Windows.Interop;

using Windows.Win32;
using Windows.Win32.System.Diagnostics.Debug;

namespace FreeSpaceManager.Windows.Volumes;

/// <summary>
/// Volumes (ARC-07): letters instantly via <c>GetLogicalDrives</c>; details in the background with a per-volume timeout
/// (<c>GetDiskFreeSpaceExW</c>, <c>GetVolumeInformationW</c>, <c>GetDiskFreeSpaceW</c>, media type).
/// System "Insert a disk" windows are suppressed (<c>SEM_FAILCRITICALERRORS</c>). Volume data is not read.
/// </summary>
public sealed class VolumeService : IVolumeService
{
    public VolumeService(TimeSpan? timeout = null)
    {
        Timeout = timeout ?? TimeSpan.FromSeconds(3);
    }

    public TimeSpan Timeout { get; }

    public IReadOnlyList<string> GetVolumeRoots()
    {
        uint mask = PInvoke.GetLogicalDrives();
        var roots = new List<string>();
        for (int i = 0; i < 26; i++)
        {
            if ((mask & (1u << i)) != 0)
            {
                roots.Add($"{(char)('A' + i)}:\\");
            }
        }

        return roots;
    }

    public DriveKind GetDriveKind(string volumeRoot)
    {
        ArgumentNullException.ThrowIfNull(volumeRoot);
        string root = volumeRoot.EndsWith('\\') ? volumeRoot : volumeRoot + "\\";
        return (DriveKind)PInvoke.GetDriveType(root);
    }

    public string? GetVolumeRoot(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return StorageProbe.GetVolumeRoot(path);
    }

    public async Task<VolumeInfo> GetVolumeInfoAsync(string volumeRoot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(volumeRoot);
        string root = volumeRoot.EndsWith('\\') ? volumeRoot : volumeRoot + "\\";

        // A call to a hung volume (network, removed media) cannot be interrupted: on timeout we leave it in the background.
        var query = Task.Run(() => Query(root), CancellationToken.None);
        try
        {
            return await query.WaitAsync(Timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return VolumeInfo.Unavailable(root, VolumeStatus.Timeout, 0);
        }
    }

    public async Task<VolumeProbe> ProbeAsync(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        string probeRoot = root.EndsWith('\\') ? root : root + "\\";

        // As in GetVolumeInfoAsync: a hung call cannot be interrupted, it is left in the background on timeout.
        var query = Task.Run(() => Probe(probeRoot), CancellationToken.None);
        try
        {
            return await query.WaitAsync(Timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return new VolumeProbe(VolumeStatus.Timeout, 0);
        }
    }

    /// <summary>Free space query only (NFR-REL-03): nothing is opened on the volume.</summary>
    internal static VolumeProbe Probe(string root)
    {
        PInvoke.SetThreadErrorMode(THREAD_ERROR_MODE.SEM_FAILCRITICALERRORS, out THREAD_ERROR_MODE previousMode);
        try
        {
            return PInvoke.GetDiskFreeSpaceEx(root, out _, out _, out _)
                ? VolumeProbe.Ready
                : new VolumeProbe(VolumeStatus.NotReady, Marshal.GetLastPInvokeError());
        }
        finally
        {
            PInvoke.SetThreadErrorMode(previousMode, out _);
        }
    }

    internal static unsafe VolumeInfo Query(string root)
    {
        PInvoke.SetThreadErrorMode(THREAD_ERROR_MODE.SEM_FAILCRITICALERRORS, out THREAD_ERROR_MODE previousMode);
        try
        {
            var driveKind = (DriveKind)PInvoke.GetDriveType(root);

            if (!PInvoke.GetDiskFreeSpaceEx(root, out ulong available, out ulong total, out ulong free))
            {
                return VolumeInfo.Unavailable(root, VolumeStatus.NotReady, Marshal.GetLastPInvokeError(), driveKind);
            }

            Span<char> label = stackalloc char[261];
            Span<char> fileSystem = stackalloc char[261];
            uint serial = 0;
            uint maxComponent = 0;
            uint flags = 0;
            string? labelText = null;
            string? fileSystemText = null;
            fixed (char* rootPtr = root)
            fixed (char* labelPtr = label)
            fixed (char* fileSystemPtr = fileSystem)
            {
                if (PInvoke.GetVolumeInformation(rootPtr, labelPtr, (uint)label.Length, &serial, &maxComponent, &flags, fileSystemPtr, (uint)fileSystem.Length))
                {
                    labelText = new string(labelPtr);
                    fileSystemText = new string(fileSystemPtr);
                }
            }

            long cluster = 0;
            if (PInvoke.GetDiskFreeSpace(root, out uint sectorsPerCluster, out uint bytesPerSector, out _, out _))
            {
                cluster = (long)sectorsPerCluster * bytesPerSector;
            }

            return new VolumeInfo(
                root,
                VolumeStatus.Ready,
                Win32Error.Success,
                driveKind,
                StorageProbe.Detect(root),
                labelText,
                fileSystemText,
                serial,
                cluster,
                (long)total,
                (long)free,
                (long)available);
        }
        finally
        {
            PInvoke.SetThreadErrorMode(previousMode, out _);
        }
    }
}
