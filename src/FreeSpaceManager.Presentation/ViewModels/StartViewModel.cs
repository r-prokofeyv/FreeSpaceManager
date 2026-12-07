using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Start screen (UX-03): volumes, the folder box with "Browse…" and "Analyze", drop (FR-SCAN-01/02).</summary>
public sealed partial class StartViewModel : ObservableObject, IDisposable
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
    [NotifyCanExecuteChangedFor(nameof(SubmitPathCommand))]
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
    public async Task LoadVolumesAsync()
    {
        // CancelAsync marks the previous token cancelled synchronously and runs its callbacks off this thread;
        // it is awaited only after the rows are added, so they appear without a yield (FR-SCAN-01 AC1).
        var previous = _loadCts;
        var cancelPrevious = previous?.CancelAsync() ?? Task.CompletedTask;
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

        await cancelPrevious;
        previous?.Dispose();
        await Task.WhenAll(loads);
    }

    /// <summary>Scans the path from the input box ("Analyze" button, Enter in the box).</summary>
    [RelayCommand(CanExecute = nameof(CanSubmitPath))]
    public Task SubmitPathAsync() => _scan(PathText);

    private bool CanSubmitPath() => !string.IsNullOrWhiteSpace(PathText);

    internal void ShowError(string message) => ErrorMessage = message;

    internal void ClearError() => ErrorMessage = string.Empty;

    /// <summary>Cancels the volume details still loading and releases their cancellation source.</summary>
    public void Dispose()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
    }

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
