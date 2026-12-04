using CommunityToolkit.Mvvm.ComponentModel;

using FreeSpaceManager.Core.Paths;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Экран главного окна.</summary>
public enum AppScreen
{
    Start = 0,
    Scanning = 1,
    Results = 2,
}

/// <summary>
/// Главная модель представления: сценарий «выбор цели → скан → результат» (FR-SCAN-01/02/03/05/10, FR-INT-01).
/// Тяжёлая работа — в фоне; методы вызываются из UI-потока, продолжения возвращаются в него через контекст синхронизации.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IScanner _scanner;
    private readonly IVolumeService _volumes;
    private readonly IUiDispatcher _dispatcher;
    private readonly IFolderPicker _picker;
    private readonly IMemoryCompactor _compactor;
    private readonly IScanLog _log;
    private readonly FileActionServices _actions;
    private readonly DisplayContext _display;
    private CancellationTokenSource? _scanCts;
    private string? _lastScanPath;

    public MainViewModel(
        IScanner scanner,
        IVolumeService volumes,
        IUiDispatcher dispatcher,
        IStringProvider strings,
        IFolderPicker picker,
        IMemoryCompactor compactor,
        IScanLog log,
        FileActionServices actions)
    {
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentNullException.ThrowIfNull(volumes);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(compactor);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(actions);
        _actions = actions;
        _scanner = scanner;
        _volumes = volumes;
        _dispatcher = dispatcher;
        _picker = picker;
        _compactor = compactor;
        _log = log;
        _display = new DisplayContext(strings);
        Start = new StartViewModel(volumes, _display, ScanPathAsync);
        Progress = new ScanProgressViewModel(_display);
    }

    public string Version { get; } = Core.AppInfo.Version;

    /// <summary>Параметры скана (учёт жёстких ссылок выключен по умолчанию — ADR-007; настройки — I6).</summary>
    public ScanOptions ScanOptions { get; set; } = new();

    public StartViewModel Start { get; }

    public ScanProgressViewModel Progress { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStart), nameof(IsScanning), nameof(IsResults), nameof(CanRescan))]
    public partial AppScreen Screen { get; private set; }

    public bool IsStart => Screen == AppScreen.Start;

    public bool IsScanning => Screen == AppScreen.Scanning;

    public bool IsResults => Screen == AppScreen.Results;

    /// <summary>Результат (только на экране результата); старое дерево отбрасывается до нового скана.</summary>
    [ObservableProperty]
    public partial ResultsViewModel? Results { get; private set; }

    public bool CanRescan => Screen != AppScreen.Scanning && _lastScanPath is not null;

    /// <summary>Общее уведомление окна (например, сброс повреждённых настроек — FR-SET-03).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    public bool HasNotice
    {
        get => Notice.Length > 0;
        set
        {
            if (!value)
            {
                Notice = string.Empty;
            }
        }
    }

    public void ShowNotice(string message) => Notice = message ?? string.Empty;

    /// <summary>Скан завершён и результат показан (для замера NFR-PERF-04 и тестов).</summary>
    public event EventHandler? ScanFinished;

    /// <summary>Запуск: тома (FR-SCAN-01), затем путь из командной строки (FR-INT-01).</summary>
    public async Task InitializeAsync(CommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        foreach (string option in commandLine.IgnoredOptions)
        {
            _log.CommandLineOptionIgnored(option);
        }

        var volumes = Start.LoadVolumesAsync();
        if (commandLine.Path is not null)
        {
            await ScanPathAsync(commandLine.Path);
        }

        await volumes;
    }

    /// <summary>
    /// Скан пути из любого источника: том, «Папка…», drop, поле ввода, CLI, F5. Путь нормализуется (FR-SCAN-02);
    /// ошибка пути или недоступный корень — InfoBar на стартовом экране, без исключения (FR-SCAN-02 КП2).
    /// </summary>
    public async Task ScanPathAsync(string rawPath)
    {
        if (Screen == AppScreen.Scanning)
        {
            return;
        }

        var normalized = PathInputNormalizer.Normalize(rawPath);
        if (!normalized.IsValid)
        {
            ShowStartError(ErrorMessages.ForPathInput(normalized.Error, _display.Strings));
            return;
        }

        string path = normalized.Path!;
        Start.ClearError();
        _lastScanPath = path;

        // Старое дерево отбрасывается до скана: память освобождается, сбор — после скана (perf.md, I1 п. 9).
        var previousTree = WeakTreeOf(Results);
        Results?.Detach();
        Results = null;
        Progress.Reset(path);
        Screen = AppScreen.Scanning;

        string? volumeRoot = normalized.IsUnc ? null : _volumes.GetVolumeRoot(path);
        bool isVolumeRoot = volumeRoot is not null && UnaccountedSpace.IsVolumeRoot(path, volumeRoot);
        _log.ScanStarted(path, isVolumeRoot);

        using var cts = new CancellationTokenSource();
        _scanCts = cts;
        var progress = new LatestValueProgress<ScanProgress>(_dispatcher, Progress.Apply);
        ScanResult result;
        try
        {
            var options = ScanOptions;
            // Task.Run: определение типа носителя и запуск потоков не должны идти в UI-потоке (UNC может отвечать долго).
            result = await Task.Run(() => _scanner.ScanAsync(new ScanTarget(path), options, progress, cts.Token), CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            progress.Stop();
            _scanCts = null;
            _log.ScanFailed(ex);
            Screen = AppScreen.Start;
            ShowStartError(_display.Strings.Format("ScanError_Failed", ex.Message));
            return;
        }

        progress.Stop();
        _scanCts = null;
        _log.ScanCompleted(result);

        if (!result.RootAccessible)
        {
            int code = result.Errors.Count > 0 ? result.Errors[0].Win32Error : 0;
            Screen = AppScreen.Start;
            ShowStartError(_display.Strings.Format("ScanError_RootFormat", path, ErrorMessages.ForWin32(code, _display.Strings)));
            await Task.Run(_compactor.Compact, CancellationToken.None);
            return;
        }

        Progress.MarkFinishing();
        if (isVolumeRoot && !result.Cancelled)
        {
            await ApplyUnaccountedAsync(result, volumeRoot!);
        }

        // Полный сбор с возвратом памяти ОС (I1: иначе Private Bytes зависят от истории сканов).
        await Task.Run(_compactor.Compact, CancellationToken.None);
        if (previousTree is not null)
        {
            _log.PreviousTreeReleased(!previousTree.TryGetTarget(out _));
        }

        Results = new ResultsViewModel(result, _display, _log.ContentApplied, _actions);
        Screen = AppScreen.Results;
        ScanFinished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>«Отмена»: UI сразу показывает «Отмена…», затем частичный результат (FR-SCAN-03 КП2).</summary>
    public void CancelScan()
    {
        if (_scanCts is { } cts && !Progress.IsCancelling)
        {
            Progress.MarkCancelling();
            cts.Cancel();
        }
    }

    /// <summary>F5 — пересканировать текущий корень (FR-SCAN-11, полный).</summary>
    public async Task RescanAsync()
    {
        if (CanRescan)
        {
            await ScanPathAsync(_lastScanPath!);
        }
    }

    /// <summary>Ctrl+O — «Анализировать папку…» (FR-SCAN-02).</summary>
    public async Task BrowseFolderAsync()
    {
        if (Screen == AppScreen.Scanning)
        {
            return;
        }

        string? folder = await _picker.PickFolderAsync();
        if (!string.IsNullOrEmpty(folder))
        {
            await ScanPathAsync(folder);
        }
    }

    /// <summary>Вернуться на стартовый экран (новый скан). Дерево отбрасывается, память возвращается ОС.</summary>
    public async Task GoHomeAsync()
    {
        if (Screen != AppScreen.Results)
        {
            return;
        }

        Results?.Detach();
        Results = null;
        Screen = AppScreen.Start;
        _ = Start.LoadVolumesAsync();
        await Task.Run(_compactor.Compact, CancellationToken.None);
    }

    // Обёртки для событий x:Bind (async void допустим только здесь, на границе с UI).
    public async void Rescan() => await RescanAsync();

    public async void BrowseFolder() => await BrowseFolderAsync();

    public async void GoHome() => await GoHomeAsync();

    /// <summary>Сброшенный объект (drop, FR-SCAN-02): папка — скан; не папка (<see langword="null"/>) — уведомление.</summary>
    public async Task ScanDroppedAsync(string? folderPath)
    {
        if (folderPath is null)
        {
            ShowNotice(_display.Strings.GetString("Drop_NotFolder"));
            return;
        }

        await ScanPathAsync(folderPath);
    }

    public void Dispose()
    {
        _scanCts?.Cancel();
        Start.CancelLoading();
    }

    private async Task ApplyUnaccountedAsync(ScanResult result, string volumeRoot)
    {
        VolumeInfo info;
        try
        {
            info = await _volumes.GetVolumeInfoAsync(volumeRoot, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.UnaccountedSkipped(volumeRoot, -1);
            return;
        }

        if (info.Status != VolumeStatus.Ready)
        {
            _log.UnaccountedSkipped(volumeRoot, (int)info.Status);
            return;
        }

        var unaccounted = await Task.Run(() => UnaccountedSpace.Apply(result.Tree, info), CancellationToken.None);
        if (unaccounted.NeedsWarning)
        {
            _log.UnaccountedNotShown(unaccounted.Difference);
        }
    }

    /// <summary>
    /// Слабая ссылка на дерево — в отдельном синхронном методе: локальная переменная в async-методе поднимается
    /// в поле автомата и держала бы старый результат весь скан.
    /// </summary>
    private static WeakReference<Core.Model.FileTree>? WeakTreeOf(ResultsViewModel? results) =>
        results is null ? null : new WeakReference<Core.Model.FileTree>(results.Tree);

    private void ShowStartError(string message)
    {
        Start.ShowError(message);
        if (Start.Volumes.Count == 0)
        {
            _ = Start.LoadVolumesAsync();
        }
    }
}
