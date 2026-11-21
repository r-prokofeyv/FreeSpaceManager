using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Стартовый экран (04 §2.1): тома, «Папка…», drop, поле пути (FR-SCAN-01/02).</summary>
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

    /// <summary>Текст поля пути (ввод или вставка).</summary>
    [ObservableProperty]
    public partial string PathText { get; set; } = string.Empty;

    /// <summary>Сообщение InfoBar об ошибке пути/скана (FR-SCAN-02 КП2).</summary>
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
    /// Буквы томов — сразу (FR-SCAN-01 КП1: первый кадр ≤ 300 мс), сведения — параллельно в фоне с таймаутом 3 с на том.
    /// Показываются Fixed, Removable и сетевые; CD-ROM, RAM-диски и неизвестные — нет.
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

    /// <summary>Скан пути из поля ввода (кнопка «Анализировать», Enter в поле).</summary>
    [RelayCommand]
    public Task SubmitPathAsync() => _scan(PathText);

    /// <summary>Для привязки событий через x:Bind (кнопка «Анализировать», Enter в поле).</summary>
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
