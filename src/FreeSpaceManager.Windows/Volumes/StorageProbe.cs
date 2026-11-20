using FreeSpaceManager.Core.Scanning;

using Microsoft.Win32.SafeHandles;

using Windows.Win32;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Ioctl;

namespace FreeSpaceManager.Windows.Volumes;

/// <summary>
/// Тип носителя тома для выбора параллелизма (03 §5.2): <c>IOCTL_STORAGE_QUERY_PROPERTY(StorageDeviceSeekPenaltyProperty)</c>
/// на хэндле тома с доступом 0 (без доступа к данным). При ошибке — <see cref="StorageKind.Unknown"/> (= как SSD).
/// </summary>
internal static unsafe class StorageProbe
{
    private const uint DriveRemovable = 2;
    private const uint DriveRemote = 4;
    private const uint DriveCdRom = 5;

    public static StorageKind Detect(string displayPath)
    {
        if (displayPath.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return StorageKind.Network;
        }

        string? volumeRoot = GetVolumeRoot(displayPath);
        if (volumeRoot is null)
        {
            return StorageKind.Unknown;
        }

        uint driveType = PInvoke.GetDriveType(volumeRoot);
        if (driveType == DriveRemote)
        {
            return StorageKind.Network;
        }

        if (driveType == DriveCdRom)
        {
            return StorageKind.Hdd;
        }

        bool? seekPenalty = QuerySeekPenalty(volumeRoot);
        return seekPenalty switch
        {
            true => StorageKind.Hdd,
            false => driveType == DriveRemovable ? StorageKind.Removable : StorageKind.Ssd,
            null => driveType == DriveRemovable ? StorageKind.Removable : StorageKind.Unknown,
        };
    }

    /// <summary>Корень тома (<c>C:\</c> или точка монтирования) для пути.</summary>
    public static string? GetVolumeRoot(string displayPath)
    {
        Span<char> buffer = stackalloc char[1024];
        if (!PInvoke.GetVolumePathName(displayPath, buffer))
        {
            return null;
        }

        return buffer[..buffer.IndexOf('\0')].ToString();
    }

    private static bool? QuerySeekPenalty(string volumeRoot)
    {
        string? device = GetDevicePath(volumeRoot);
        if (device is null)
        {
            return null;
        }

        using SafeFileHandle handle = PInvoke.CreateFile(
            device,
            0,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE,
            null,
            FILE_CREATION_DISPOSITION.OPEN_EXISTING,
            0,
            null);
        if (handle.IsInvalid)
        {
            return null;
        }

        var query = new STORAGE_PROPERTY_QUERY
        {
            PropertyId = STORAGE_PROPERTY_ID.StorageDeviceSeekPenaltyProperty,
            QueryType = STORAGE_QUERY_TYPE.PropertyStandardQuery,
        };
        DEVICE_SEEK_PENALTY_DESCRIPTOR descriptor = default;
        bool ok = PInvoke.DeviceIoControl(
            handle,
            PInvoke.IOCTL_STORAGE_QUERY_PROPERTY,
            new ReadOnlySpan<byte>(&query, sizeof(STORAGE_PROPERTY_QUERY)),
            new Span<byte>(&descriptor, sizeof(DEVICE_SEEK_PENALTY_DESCRIPTOR)),
            out uint returned,
            null);
        return ok && returned >= sizeof(DEVICE_SEEK_PENALTY_DESCRIPTOR) ? descriptor.IncursSeekPenalty : null;
    }

    /// <summary><c>\\.\C:</c> для буквы, иначе <c>\\?\Volume{…}</c> без завершающего «\».</summary>
    private static string? GetDevicePath(string volumeRoot)
    {
        if (volumeRoot.Length == 3 && volumeRoot[1] == ':')
        {
            return @"\\.\" + volumeRoot[..2];
        }

        Span<char> buffer = stackalloc char[64];
        if (!PInvoke.GetVolumeNameForVolumeMountPoint(volumeRoot, buffer))
        {
            return null;
        }

        return buffer[..buffer.IndexOf('\0')].ToString().TrimEnd('\\');
    }
}
