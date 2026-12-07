using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core;
using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Paths;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// Main view model: the "choose target → scan → result" scenario (FR-SCAN-01/02/03/05/10, FR-INT-01).
/// Heavy work runs in the background; methods are called from the UI thread, continuations return to it via the synchronization context.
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
    private readonly FileCategoryClassifier _categories;
    private readonly DisplayContext _display;
    private CancellationTokenSource? _scanCts; // the running scan's cancellation; released when the scan ends
    private VolumeWatch? _volumeWatch; // the results screen's watch; released together with the results
    private string? _lastScanPath;
    private bool _windowActive;

    public MainViewModel(
        ScanServices scan,
        IUiDispatcher dispatcher,
        IStringProvider strings,
        IFolderPicker picker,
        FileActionServices actions,
        FileCategoryClassifier? categories = null)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(actions);
        _actions = actions;
        _categories = categories ?? FileCategoryClassifier.Default;
        _scanner = scan.Scanner;
        _volumes = scan.Volumes;
        _dispatcher = dispatcher;
        _picker = picker;
        _compactor = scan.Compactor;
        _log = scan.Log;
        _display = new DisplayContext(strings);
        Start = new StartViewModel(_volumes, _display, ScanPathAsync);
        Progress = new ScanProgressViewModel(_display);
    }

    public string Version { get; } = Core.AppInfo.Version;

    /// <summary>Clock for the volume polling (NFR-REL-03); tests substitute it.</summary>
    internal TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    /// <summary>The main window became active or inactive: the volume is polled only while it is active (ARC-07).</summary>
    public void SetWindowActive(bool active)
    {
        _windowActive = active;
        _volumeWatch?.SetWindowActive(active);
    }

    /// <summary>Scan options (hard link accounting is off by default — ADR-007; settings — I6).</summary>
    public ScanOptions ScanOptions { get; set; } = new();

    public StartViewModel Start { get; }

    public ScanProgressViewModel Progress { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStart), nameof(IsScanning), nameof(IsResults), nameof(CanRescan), nameof(IsNotScanning))]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial AppScreen Screen { get; private set; }

    public bool IsStart => Screen == AppScreen.Start;

    public bool IsScanning => Screen == AppScreen.Scanning;

    public bool IsResults => Screen == AppScreen.Results;

    /// <summary>Title of the window and its bar (UX-02): the scan root while a result is shown.</summary>
    public string WindowTitle => IsResults && Results is not null
        ? _display.Strings.Format("Window_TitleFormat", Results.RootPath)
        : _display.Strings.GetString("AppDisplayName");

    /// <summary>
    /// The last result, kept while the start screen is shown (UX-02 switch); discarded before the next scan, so only one tree
    /// is in memory (NFR-PERF-02).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResults))]
    public partial ResultsViewModel? Results { get; private set; }

    /// <summary>The switch's "Analysis" is available (UX-02).</summary>
    public bool HasResults => Results is not null;

    /// <summary>The switch is unavailable while a scan runs (it has its own "Cancel").</summary>
    public bool IsNotScanning => Screen != AppScreen.Scanning;

    public bool CanRescan => Screen != AppScreen.Scanning && !IsDeleting && _lastScanPath is not null;

    /// <summary>A deletion is running on the results screen: the tree must not be replaced or discarded (FR-ACT-06).</summary>
    private bool IsDeleting => Results?.Actions.IsDeleting == true;

    partial void OnResultsChanged(ResultsViewModel? oldValue, ResultsViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.Actions.PropertyChanged -= OnActionsPropertyChanged;
        }

        if (newValue is not null)
        {
            newValue.Actions.PropertyChanged += OnActionsPropertyChanged;
        }

        OnPropertyChanged(nameof(CanRescan));
    }

    private void OnActionsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(SelectionActionsViewModel.IsDeleting), StringComparison.OrdinalIgnoreCase))
        {
            OnPropertyChanged(nameof(CanRescan));
        }
    }

    /// <summary>General window notification (e.g. reset of corrupted settings — FR-SET-03).</summary>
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

    /// <summary>Scan finished and result shown (for the NFR-PERF-04 measurement and tests).</summary>
    public event EventHandler? ScanFinished;

    /// <summary>Startup: volumes (FR-SCAN-01), then the path from the command line (FR-INT-01).</summary>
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
    /// Scans a path from any source: volume, "Folder…", drop, input box, CLI, F5. The path is normalized (FR-SCAN-02);
    /// a path error or an inaccessible root — InfoBar on the start screen, no exception (FR-SCAN-02 AC2).
    /// </summary>
    public async Task ScanPathAsync(string rawPath)
    {
        if (Screen == AppScreen.Scanning || IsDeleting)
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

        // The old tree is discarded before the scan: memory is released, collection happens after the scan (perf.md, I1 item 9).
        var previousTree = WeakTreeOf(Results);
        DiscardResults();
        Progress.Reset(path);
        Screen = AppScreen.Scanning;

        string? volumeRoot = normalized.IsUnc ? null : _volumes.GetVolumeRoot(path);
        bool isVolumeRoot = volumeRoot is not null && UnaccountedSpace.IsVolumeRoot(path, volumeRoot);
        _log.ScanStarted(path, isVolumeRoot);

        var result = await TryScanAsync(path);
        if (result is null)
        {
            return;
        }

        if (!result.RootAccessible)
        {
            await ShowRootErrorAsync(path, result);
            return;
        }

        var volume = await FinishScanAsync(result, volumeRoot, isVolumeRoot, previousTree);
        ShowResults(result, WatchRoot(path, normalized.IsUnc, volumeRoot), volume);
    }

    /// <param name="result">Successful or cancelled scan.</param>
    /// <param name="volumeRoot">The volume of the scanned path; <see langword="null"/> — UNC or unknown.</param>
    /// <param name="isVolumeRoot">The whole volume was the target.</param>
    /// <param name="previousTree">The discarded tree, to log whether it was released.</param>
    /// <returns>The volume info for the chart footer (UX-02), if there is any.</returns>
    private async Task<VolumeInfo?> FinishScanAsync(
        ScanResult result, string? volumeRoot, bool isVolumeRoot, WeakReference<Core.Model.FileTree>? previousTree)
    {
        Progress.MarkFinishing();
        var volume = volumeRoot is null ? null : await TryGetVolumeInfoAsync(volumeRoot);
        if (volumeRoot is not null && isVolumeRoot && !result.Cancelled)
        {
            await ApplyUnaccountedAsync(result, volumeRoot, volume);
        }

        // Full collection returning memory to the OS (I1: otherwise Private Bytes depend on scan history).
        await Task.Run(_compactor.Compact, CancellationToken.None);
        if (previousTree is not null)
        {
            _log.PreviousTreeReleased(!previousTree.TryGetTarget(out _));
        }

        return volume;
    }

    private async Task<VolumeInfo?> TryGetVolumeInfoAsync(string volumeRoot)
    {
        try
        {
            return await _volumes.GetVolumeInfoAsync(volumeRoot, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Runs the scanner with progress and cancellation; <see langword="null"/> — it failed, the error is shown.</summary>
    private async Task<ScanResult?> TryScanAsync(string path)
    {
        _scanCts?.Dispose();
        _scanCts = new CancellationTokenSource();
        var token = _scanCts.Token;
        var progress = new LatestValueProgress<ScanProgress>(_dispatcher, Progress.Apply);
        var options = ScanOptions;
        // Task.Run: detecting the media type and starting threads must not run on the UI thread (UNC may respond slowly).
        var scan = await ErrorBoundary.RunAsync(() =>
            Task.Run(() => _scanner.ScanAsync(new ScanTarget(path), options, progress, token), CancellationToken.None));
        progress.Stop();
        ReleaseScanCancellation();
        if (scan.Failed)
        {
            _log.ScanFailed(scan.Error);
            Screen = AppScreen.Start;
            ShowStartError(_display.Strings.Format("ScanError_Failed", scan.Error.Message));
            return null;
        }

        _log.ScanCompleted(scan.Value);
        return scan.Value;
    }

    /// <summary>The scan is over: "Cancel" has nothing to cancel any more.</summary>
    private void ReleaseScanCancellation()
    {
        _scanCts?.Dispose();
        _scanCts = null;
    }

    private async Task ShowRootErrorAsync(string path, ScanResult result)
    {
        int code = result.Errors.Count > 0 ? result.Errors[0].Win32Error : 0;
        Screen = AppScreen.Start;
        ShowStartError(_display.Strings.Format("ScanError_RootFormat", path, ErrorMessages.ForWin32(code, _display.Strings)));
        await Task.Run(_compactor.Compact, CancellationToken.None);
    }

    private void ShowResults(ScanResult result, string? watchRoot, VolumeInfo? volume)
    {
        _volumeWatch?.Dispose();
        _volumeWatch = new VolumeWatch(_volumes, watchRoot, TimeProvider, _dispatcher, _actions.Log);
        Results = new ResultsViewModel(result, _display, _log.ContentApplied, _actions, _volumeWatch, _categories, volume);
        _volumeWatch.SetWindowActive(_windowActive);
        Screen = AppScreen.Results;
        ScanFinished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>"Cancel": the UI immediately shows "Cancelling…", then the partial result (FR-SCAN-03 AC2).</summary>
    public void CancelScan()
    {
        if (_scanCts is { } cts && !Progress.IsCancelling)
        {
            Progress.MarkCancelling();
            cts.Cancel();
        }
    }

    /// <summary>F5 — rescan the current root (FR-SCAN-11, full).</summary>
    [RelayCommand]
    public async Task RescanAsync()
    {
        if (CanRescan)
        {
            await ScanPathAsync(_lastScanPath!);
        }
    }

    /// <summary>Ctrl+O — "Analyze folder…" (FR-SCAN-02).</summary>
    [RelayCommand]
    public async Task BrowseFolderAsync()
    {
        if (Screen == AppScreen.Scanning || IsDeleting)
        {
            return;
        }

        string? folder = await _picker.PickFolderAsync();
        if (!string.IsNullOrEmpty(folder))
        {
            await ScanPathAsync(folder);
        }
    }

    /// <summary>
    /// The switch's "Disks" (UX-02): the start screen with fresh volumes. The result is kept; <see cref="ScanPathAsync"/> is
    /// the one place that discards it.
    /// </summary>
    [RelayCommand]
    public void GoHome()
    {
        if (Screen != AppScreen.Results || IsDeleting)
        {
            return;
        }

        Screen = AppScreen.Start;
        _ = Start.LoadVolumesAsync();
    }

    /// <summary>The switch's "Analysis" (UX-02): back to the kept result.</summary>
    [RelayCommand]
    public void ShowAnalysis()
    {
        if (Screen == AppScreen.Start && Results is not null)
        {
            Start.ClearError();
            Screen = AppScreen.Results;
        }
    }

    /// <summary>Dropped object (drop, FR-SCAN-02): folder — scan; not a folder (<see langword="null"/>) — notification.</summary>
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
        _volumeWatch?.Dispose();
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        Start.Dispose();
    }

    /// <summary>The result is discarded (before a new scan): the tree and the volume watch are released.</summary>
    private void DiscardResults()
    {
        Results?.Detach();
        Results = null;
        _volumeWatch?.Dispose();
        _volumeWatch = null;
    }

    private async Task ApplyUnaccountedAsync(ScanResult result, string volumeRoot, VolumeInfo? info)
    {
        if (info is null)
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
    /// What <see cref="VolumeWatch"/> probes for a scan (NFR-REL-03, ARC-07): UNC — the share root; a path on a mounted folder —
    /// that volume's root; otherwise the drive root of the path itself. A <c>subst</c> drive reports the volume of its target
    /// (another letter): then the path's own letter is probed, it is what disappears.
    /// </summary>
    internal static string? WatchRoot(string path, bool isUnc, string? volumeRoot)
    {
        if (isUnc)
        {
            return PathInputNormalizer.GetUncShareRoot(path);
        }

        string? pathRoot = Path.GetPathRoot(path);
        return volumeRoot is not null && pathRoot is not null && volumeRoot.StartsWith(pathRoot, StringComparison.OrdinalIgnoreCase)
            ? volumeRoot
            : pathRoot;
    }

    /// <summary>
    /// Weak reference to the tree is in a separate synchronous method: a local variable in an async method is hoisted
    /// into a state machine field and would hold the old result for the whole scan.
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
