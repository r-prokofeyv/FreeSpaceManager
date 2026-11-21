using System.Diagnostics;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;

namespace FreeSpaceManager.App.Services;

/// <summary>
/// Детектор задержек UI-потока для замера NFR-PERF-04 (UI-поток не блокируется &gt; 50 мс). Включается переменной
/// окружения <c>FSM_UI_LAG_PROBE=1</c> в любой сборке (замеры NFR — в Release). Таймер <see cref="DispatcherQueueTimer"/>
/// каждые 16 мс; промежуток между срабатываниями минус интервал ≈ время, когда UI-поток не обрабатывал очередь.
/// Паузы &gt; 50 мс пишутся в журнал сразу, по каждой фазе (старт, скан, результат) — сводка.
/// </summary>
internal sealed class UiLagProbe
{
    public const string EnvironmentVariable = "FSM_UI_LAG_PROBE";
    private const int IntervalMs = 16;
    private const int ThresholdMs = 50;

    private readonly ILogger _logger;
    private readonly DispatcherQueueTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<double> _gaps = new(4096);
    private TimeSpan _last;
    private TimeSpan _phaseStart;
    private string _phase = "start";
    private int _stalls;

    private UiLagProbe(DispatcherQueue queue, ILogger logger)
    {
        _logger = logger;
        _timer = queue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(IntervalMs);
        _timer.IsRepeating = true;
        _timer.Tick += OnTick;
    }

    public static bool IsRequested => Environment.GetEnvironmentVariable(EnvironmentVariable) == "1";

    public static UiLagProbe? StartIfRequested(DispatcherQueue queue, ILogger logger)
    {
        if (!IsRequested)
        {
            return null;
        }

        var probe = new UiLagProbe(queue, logger);
        LogMessages.LagProbeEnabled(logger, IntervalMs, ThresholdMs);
        probe._last = probe._clock.Elapsed;
        probe._phaseStart = probe._last;
        probe._timer.Start();
        return probe;
    }

    /// <summary>Завершает текущую фазу (сводка в журнал) и начинает новую.</summary>
    public void BeginPhase(string phase)
    {
        Summarize();
        _phase = phase;
        _phaseStart = _clock.Elapsed;
        _gaps.Clear();
        _stalls = 0;
    }

    public void Stop()
    {
        _timer.Stop();
        Summarize();
    }

    private void OnTick(DispatcherQueueTimer sender, object args)
    {
        var now = _clock.Elapsed;
        double gap = (now - _last).TotalMilliseconds;
        _last = now;
        _gaps.Add(gap);
        double blocked = gap - IntervalMs;
        if (blocked > ThresholdMs)
        {
            _stalls++;
            LogMessages.UiStall(_logger, (long)gap, (long)blocked, _phase);
        }
    }

    private void Summarize()
    {
        if (_gaps.Count == 0)
        {
            return;
        }

        var sorted = _gaps.ToArray();
        Array.Sort(sorted);
        double p99 = sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(sorted.Length * 0.99) - 1)];
        LogMessages.UiLagSummary(
            _logger,
            _phase,
            (long)(_clock.Elapsed - _phaseStart).TotalMilliseconds,
            sorted.Length,
            (long)sorted[^1],
            (long)p99,
            ThresholdMs,
            _stalls);
    }
}
