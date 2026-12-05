using CommunityToolkit.Mvvm.ComponentModel;

using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// "Volume unavailable" for one results screen (NFR-REL-03, ARC-07): probes the scanned volume every 5 s while the window
/// is active, at once on activation and before every file action. Once the volume is found unavailable, the state stays
/// until a new scan (owner, 2026-12-04) and polling stops. Methods are called on the UI thread; the probe itself runs in
/// the background (<see cref="IVolumeService.ProbeAsync"/>).
/// </summary>
public sealed partial class VolumeWatch : ObservableObject, IDisposable
{
    /// <summary>Polling period while the window is active (ARC-07).</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly IVolumeService? _volumes;
    private readonly string? _root;
    private readonly TimeProvider _time;
    private readonly IUiDispatcher? _dispatcher;
    private readonly IActionLog? _log;
    private readonly CancellationTokenSource _cts = new();
    private ITimer? _timer;
    private Task<bool>? _inFlight;
    private bool _disposed;

    /// <param name="root">Volume root or UNC share root of the scan; <see langword="null"/> — nothing to watch, always available.</param>
    internal VolumeWatch(IVolumeService? volumes, string? root, TimeProvider time, IUiDispatcher? dispatcher, IActionLog? log)
    {
        _volumes = volumes;
        _root = volumes is null ? null : root;
        _time = time;
        _dispatcher = dispatcher;
        _log = log;
    }

    /// <summary>A watch that never probes (results screen without a volume, navigation tests).</summary>
    internal static VolumeWatch CreateNone() => new(volumes: null, root: null, TimeProvider.System, dispatcher: null, log: null);

    /// <summary>The volume is gone: file actions are disabled, the InfoBar is shown (UX-05).</summary>
    [ObservableProperty]
    public partial bool IsUnavailable { get; private set; }

    /// <summary>Window activated/deactivated: polling only while active; activation probes at once.</summary>
    public void SetWindowActive(bool active)
    {
        if (_disposed || _root is null || IsUnavailable)
        {
            return;
        }

        if (active)
        {
            _timer ??= _time.CreateTimer(state => _dispatcher?.TryEnqueue(() => _ = EnsureAvailableAsync()), state: null, Interval, Interval);
            _ = EnsureAvailableAsync();
        }
        else
        {
            StopTimer();
        }
    }

    /// <summary>
    /// Probe now (before a file action, after an action error): <see langword="true"/> if the volume answered. One probe at a
    /// time: a concurrent call joins the running one.
    /// </summary>
    public Task<bool> EnsureAvailableAsync()
    {
        if (_root is null)
        {
            return Task.FromResult(true);
        }

        if (_disposed || IsUnavailable)
        {
            return Task.FromResult(false);
        }

        if (_inFlight is { IsCompleted: false } running)
        {
            return running;
        }

        _inFlight = ProbeAsync();
        return _inFlight;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopTimer();
        _cts.Cancel();
        _cts.Dispose();
    }

    /// <summary>A failure → unavailable at once; a timeout → one more probe, two in a row → unavailable (ARC-07).</summary>
    private async Task<bool> ProbeAsync()
    {
        try
        {
            var token = _cts.Token;
            var probe = await _volumes!.ProbeAsync(_root!, token);
            if (probe.Status == VolumeStatus.Timeout)
            {
                token.ThrowIfCancellationRequested();
                probe = await _volumes.ProbeAsync(_root!, token);
            }

            if (_disposed)
            {
                return false;
            }

            if (probe.Status == VolumeStatus.Ready)
            {
                return true;
            }

            MarkUnavailable(probe);
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private void MarkUnavailable(VolumeProbe probe)
    {
        StopTimer();
        IsUnavailable = true;
        _log?.VolumeUnavailable(probe.Status, probe.Win32Error);
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
