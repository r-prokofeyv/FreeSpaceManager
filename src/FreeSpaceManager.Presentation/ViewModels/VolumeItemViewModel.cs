using CommunityToolkit.Mvvm.ComponentModel;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Состояние карточки тома (FR-SCAN-01 КП1).</summary>
public enum VolumeCardState
{
    Loading = 0,
    Ready = 1,

    /// <summary>Не ответил за 3 с — «не отвечает».</summary>
    NotResponding = 2,

    /// <summary>Не готов (нет носителя, ошибка) — «недоступен».</summary>
    Unavailable = 3,
}

/// <summary>Карточка тома на стартовом экране (04 §2.1, FR-SCAN-01).</summary>
public sealed partial class VolumeItemViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private readonly Func<string, Task> _scan;

    internal VolumeItemViewModel(string root, DriveKind driveKind, DisplayContext display, Func<string, Task> scan)
    {
        Root = root;
        DriveKind = driveKind;
        _display = display;
        _scan = scan;
        Letter = root.TrimEnd('\\');
        Title = Letter;
        KindText = KindFor(driveKind, StorageKind.Unknown, display.Strings);
    }

    public string Root { get; }

    /// <summary>«C:».</summary>
    public string Letter { get; }

    public DriveKind DriveKind { get; }

    /// <summary>Значок (Segoe Fluent Icons): сетевой диск E8CE, USB E88E, локальный диск EDA2.</summary>
    public string Glyph => DriveKind switch
    {
        DriveKind.Network => "\uE8CE",
        DriveKind.Removable => "\uE88E",
        _ => "\uEDA2",
    };

    /// <summary>Сетевые тома помечены «медленно» (FR-SCAN-01, ADR-015).</summary>
    public bool IsSlow => DriveKind == DriveKind.Network;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(HasData), nameof(StatusText))]
    public partial VolumeCardState State { get; private set; }

    public bool IsLoading => State == VolumeCardState.Loading;

    public bool HasData => State == VolumeCardState.Ready;

    /// <summary>«Метка (C:)» или «C:», если метки нет.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; }

    /// <summary>SSD / HDD / USB / Сеть.</summary>
    [ObservableProperty]
    public partial string KindText { get; private set; }

    [ObservableProperty]
    public partial string FileSystem { get; private set; } = string.Empty;

    /// <summary>Занято, 0…100 (для <c>ProgressBar</c>).</summary>
    [ObservableProperty]
    public partial double UsedPercent { get; private set; }

    /// <summary>«свободно X из Y».</summary>
    [ObservableProperty]
    public partial string FreeText { get; private set; } = string.Empty;

    public string StatusText => State switch
    {
        VolumeCardState.Loading => _display.Strings.GetString("Volume_Loading"),
        VolumeCardState.NotResponding => _display.Strings.GetString("Volume_NotResponding"),
        VolumeCardState.Unavailable => _display.Strings.GetString("Volume_Unavailable"),
        _ => FreeText,
    };

    /// <summary>Клик по тому запускает скан его корня (FR-SCAN-01 КП2).</summary>
    public Task ScanAsync() => _scan(Root);

    /// <summary>Для привязки события <c>Click</c> через x:Bind.</summary>
    public async void Scan()
    {
        await ScanAsync();
    }

    internal void Apply(VolumeInfo info)
    {
        switch (info.Status)
        {
            case VolumeStatus.Ready:
                Title = string.IsNullOrEmpty(info.Label) ? Letter : _display.Strings.Format("Volume_TitleFormat", info.Label, Letter);
                KindText = KindFor(DriveKind, info.Storage, _display.Strings);
                FileSystem = info.FileSystem ?? string.Empty;
                UsedPercent = DisplayFormat.Fraction(info.UsedBytes, info.TotalBytes) * 100;
                FreeText = _display.Strings.Format("Volume_FreeFormat", _display.Size(info.FreeBytes), _display.Size(info.TotalBytes));
                State = VolumeCardState.Ready;
                break;
            case VolumeStatus.Timeout:
                State = VolumeCardState.NotResponding;
                break;
            default:
                State = VolumeCardState.Unavailable;
                break;
        }
    }

    internal static string KindFor(DriveKind drive, StorageKind storage, IStringProvider strings) => drive switch
    {
        DriveKind.Network => strings.GetString("Volume_KindNetwork"),
        DriveKind.Removable => strings.GetString("Volume_KindUsb"),
        _ => storage switch
        {
            StorageKind.Ssd => strings.GetString("Volume_KindSsd"),
            StorageKind.Hdd => strings.GetString("Volume_KindHdd"),
            StorageKind.Removable => strings.GetString("Volume_KindUsb"),
            _ => string.Empty,
        },
    };
}
