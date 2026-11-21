using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Core.Volumes;

/// <summary>Состояние запроса сведений о томе.</summary>
public enum VolumeStatus
{
    Ready = 0,

    /// <summary>Том не готов или недоступен (код — в <see cref="VolumeInfo.Win32Error"/>).</summary>
    NotReady = 1,

    /// <summary>Не ответил за отведённое время (03 §5.3: 3 с).</summary>
    Timeout = 2,
}

/// <summary>Тип диска по <c>GetDriveTypeW</c>.</summary>
public enum DriveKind
{
    Unknown = 0,
    Removable = 2,
    Fixed = 3,
    Network = 4,
    CdRom = 5,
    RamDisk = 6,
}

/// <summary>Сведения о томе (03 §5.3).</summary>
/// <param name="RootPath">Корень тома: <c>C:\</c> или точка монтирования с завершающим «\».</param>
/// <param name="FreeBytes">Свободно на томе всего (<c>TotalNumberOfFreeBytes</c>).</param>
/// <param name="AvailableBytes">Доступно текущему пользователю с учётом квот (<c>FreeBytesAvailableToCaller</c>).</param>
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
    /// <summary>Занято на томе = всего − свободно (FR-SCAN-10).</summary>
    public long UsedBytes => TotalBytes - FreeBytes;

    public static VolumeInfo Unavailable(string rootPath, VolumeStatus status, int win32Error, DriveKind driveKind = DriveKind.Unknown) =>
        new(rootPath, status, win32Error, driveKind, StorageKind.Unknown, null, null, 0, 0, 0, 0, 0);
}

/// <summary>Тома системы (03 §5.3). Реализация — в FreeSpaceManager.Windows.</summary>
public interface IVolumeService
{
    /// <summary>Корни томов с буквами (<c>GetLogicalDrives</c>) — мгновенно, без обращения к устройствам.</summary>
    IReadOnlyList<string> GetVolumeRoots();

    /// <summary>Тип диска (<c>GetDriveTypeW</c>) — без обращения к данным устройства; для фильтра стартового экрана (FR-SCAN-01).</summary>
    DriveKind GetDriveKind(string volumeRoot);

    /// <summary>Корень тома, на котором лежит путь, или <see langword="null"/>.</summary>
    string? GetVolumeRoot(string path);

    /// <summary>
    /// Сведения о томе с таймаутом (по умолчанию 3 с). Не бросает исключений при недоступном томе:
    /// возвращает <see cref="VolumeStatus.NotReady"/> или <see cref="VolumeStatus.Timeout"/>.
    /// </summary>
    Task<VolumeInfo> GetVolumeInfoAsync(string volumeRoot, CancellationToken cancellationToken);
}
