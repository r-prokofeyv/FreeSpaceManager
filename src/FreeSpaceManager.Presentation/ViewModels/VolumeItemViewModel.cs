using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Volume card on the start screen (UX-03, FR-SCAN-01).</summary>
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

    /// <summary>Icon (Segoe Fluent Icons): network drive E8CE, USB E88E, local disk EDA2.</summary>
    public string Glyph => DriveKind switch
    {
        DriveKind.Network => "\uE8CE",
        DriveKind.Removable => "\uE88E",
        _ => "\uEDA2",
    };

    /// <summary>Network volumes are marked "slow" (FR-SCAN-01, ADR-015).</summary>
    public bool IsSlow => DriveKind == DriveKind.Network;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(HasData), nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(HasNormalSpace), nameof(HasLowSpace))]
    public partial VolumeCardState State { get; private set; }

    public bool IsLoading => State == VolumeCardState.Loading;

    public bool HasData => State == VolumeCardState.Ready;

    /// <summary>"Label (C:)" or "C:" if there is no label.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; }

    /// <summary>SSD / HDD / USB / Network.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TypeText))]
    public partial string KindText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TypeText))]
    public partial string FileSystem { get; private set; } = string.Empty;

    /// <summary>"SSD · NTFS" (UX-03); either part may be unknown.</summary>
    public string TypeText => string.Join(" · ", new[] { KindText, FileSystem }.Where(part => part.Length > 0));

    /// <summary>Less than 10% free: the bar and the text take the critical color (UX-03).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNormalSpace), nameof(HasLowSpace))]
    public partial bool IsLowSpace { get; private set; }

    public bool HasNormalSpace => HasData && !IsLowSpace;

    public bool HasLowSpace => HasData && IsLowSpace;

    /// <summary>Used, 0…100 (for <c>ProgressBar</c>).</summary>
    [ObservableProperty]
    public partial double UsedPercent { get; private set; }

    /// <summary>"X free of Y".</summary>
    [ObservableProperty]
    public partial string FreeText { get; private set; } = string.Empty;

    public string StatusText => State switch
    {
        VolumeCardState.Loading => _display.Strings.GetString("Volume_Loading"),
        VolumeCardState.NotResponding => _display.Strings.GetString("Volume_NotResponding"),
        VolumeCardState.Unavailable => _display.Strings.GetString("Volume_Unavailable"),
        _ => FreeText,
    };

    /// <summary>Clicking a volume starts a scan of its root (FR-SCAN-01 AC2).</summary>
    [RelayCommand]
    public Task ScanAsync() => _scan(Root);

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
                IsLowSpace = IsLow(info);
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

    /// <summary>Less than 10% free (UX-03).</summary>
    internal static bool IsLow(VolumeInfo info) => info.TotalBytes > 0 && info.FreeBytes < info.TotalBytes / 10.0;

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
