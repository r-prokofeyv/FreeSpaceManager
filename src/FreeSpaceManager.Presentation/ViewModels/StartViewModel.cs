using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Start screen (UX-03): volumes, "Folder…", drop, path box (FR-SCAN-01/02).</summary>
public sealed partial class StartViewModel : ObservableObject
{
    private readonly IVolumeService _volumes;
    private readonly DisplayContext _display;
    private readonly Func<string, Task> _scan;
    private CancellationTokenSource? _loadCts;

    internal StartViewModel(IVolumeService volumes, DisplayContext display, Func<string, Task> scan)
    {
        _volumes = volumes;
        _display = display;
        _scan = scan;
    }

    public ObservableCollection<VolumeItemViewModel> Volumes { get; } = [];

    /// <summary>Path box text (typed or pasted).</summary>
    [ObservableProperty]
    public partial string PathText { get; set; } = string.Empty;

    /// <summary>InfoBar message about a path/scan error (FR-SCAN-02 AC2).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; private set; } = string.Empty;

    public bool HasError
    {
        get => ErrorMessage.Length > 0;
        set
        {
            if (!value)
            {
                ErrorMessage = string.Empty;
            }
        }
    }

    /// <summary>
    /// Volume letters immediately (FR-SCAN-01 AC1: first frame ≤ 300 ms), details in parallel in the background with a 3 s timeout per volume.
    /// Fixed, Removable and network volumes are shown; CD-ROM, RAM disks and unknown ones are not.
    /// </summary>
    public Task LoadVolumesAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        Volumes.Clear();
        var loads = new List<Task>();
        foreach (string root in _volumes.GetVolumeRoots())
        {
            var kind = _volumes.GetDriveKind(root);
            if (kind is not (DriveKind.Fixed or DriveKind.Removable or DriveKind.Network))
            {
                continue;
            }

            var item = new VolumeItemViewModel(root, kind, _display, _scan);
            Volumes.Add(item);
            loads.Add(LoadInfoAsync(item, cts.Token));
        }

        return Task.WhenAll(loads);
    }

    /// <summary>Scans the path from the input box ("Analyze" button, Enter in the box).</summary>
    [RelayCommand]
    public Task SubmitPathAsync() => _scan(PathText);

    /// <summary>For binding events via x:Bind ("Analyze" button, Enter in the box).</summary>
    public async void SubmitPath()
    {
        await SubmitPathAsync();
    }

    internal void ShowError(string message) => ErrorMessage = message;

    internal void ClearError() => ErrorMessage = string.Empty;

    internal void CancelLoading() => _loadCts?.Cancel();

    private async Task LoadInfoAsync(VolumeItemViewModel item, CancellationToken cancellationToken)
    {
        VolumeInfo info;
        try
        {
            info = await _volumes.GetVolumeInfoAsync(item.Root, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            item.Apply(info);
        }
    }
}
