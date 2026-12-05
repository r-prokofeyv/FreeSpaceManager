using System.Diagnostics;

using FreeSpaceManager.Presentation.Services;

using Microsoft.Extensions.Logging;

namespace FreeSpaceManager.App.Services;

/// <summary>
/// Full blocking collection with compaction and memory returned to the OS (<see cref="GCCollectionMode.Aggressive"/>), I1 item 9.
/// The collection time is logged: it pauses all threads, including UI (counted in the NFR-PERF-04 measurement).
/// </summary>
internal sealed class GcMemoryCompactor(ILogger<GcMemoryCompactor> logger) : IMemoryCompactor
{
    public void Compact()
    {
        var stopwatch = Stopwatch.StartNew();
#pragma warning disable S1215 // Intentional: without it Private Bytes grow from scan to scan (NFR-PERF-02, docs/perf.md).
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
#pragma warning restore S1215
        GC.WaitForPendingFinalizers();
        stopwatch.Stop();
        using var process = Process.GetCurrentProcess();
        LogMessages.MemoryCompacted(logger, (long)stopwatch.Elapsed.TotalMilliseconds, process.PrivateMemorySize64 / (1024 * 1024));
    }
}
