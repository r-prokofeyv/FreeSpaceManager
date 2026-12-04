using System.Diagnostics;
using System.Globalization;

using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Presentation.Services;

using Microsoft.Extensions.Logging;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.Storage.Pickers;

namespace FreeSpaceManager.App.Services;

/// <summary>UI-поток через <see cref="DispatcherQueue"/> (AGENTS.md: UI — только через DispatcherQueue).</summary>
internal sealed class DispatcherQueueUiDispatcher(DispatcherQueue queue) : IUiDispatcher
{
    public bool TryEnqueue(Action action) => queue.TryEnqueue(() => action());
}

/// <summary>Строки из .resw; числа и даты — по культуре UI (NFR-L10N-01).</summary>
internal sealed class ResourceStringProvider : IStringProvider
{
    public CultureInfo Culture => CultureInfo.CurrentUICulture;

    public string GetString(string key) => Strings.Get(key);

    public string Format(string key, params object?[] args) => Strings.Format(key, args);
}

/// <summary>
/// «Папка…» — <c>Microsoft.Windows.Storage.Pickers.FolderPicker</c> (работает и unpackaged, и под админом — ARC-17).
/// Окно-владелец задаётся после создания главного окна.
/// </summary>
internal sealed class FolderPickerService : IFolderPicker
{
    public WindowId Owner { get; set; }

    public async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker(Owner);
        var result = await picker.PickSingleFolderAsync();
        return result?.Path;
    }
}

/// <summary>
/// Полный блокирующий сбор с уплотнением и возвратом памяти ОС (<see cref="GCCollectionMode.Aggressive"/>), I1 п. 9.
/// Время сбора пишется в журнал: это пауза всех потоков, включая UI (учитывается в замере NFR-PERF-04).
/// </summary>
internal sealed class GcMemoryCompactor(ILogger<GcMemoryCompactor> logger) : IMemoryCompactor
{
    public void Compact()
    {
        var stopwatch = Stopwatch.StartNew();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        stopwatch.Stop();
        using var process = Process.GetCurrentProcess();
        LogMessages.MemoryCompacted(logger, (long)stopwatch.Elapsed.TotalMilliseconds, process.PrivateMemorySize64 / (1024 * 1024));
    }
}

/// <summary>Журнал сценария скана (NFR-LOG-01: полные пути — только Debug).</summary>
internal sealed class ScanLog(ILogger<ScanLog> logger) : IScanLog
{
    public void ScanStarted(string path, bool isVolumeRoot)
    {
        bool isUnc = path.StartsWith(@"\\", StringComparison.Ordinal);
        LogMessages.ScanStarted(logger, isVolumeRoot, isUnc);
        LogMessages.ScanPath(logger, path);
    }

    public void ScanCompleted(ScanResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var s = result.Statistics;
        LogMessages.ScanCompleted(
            logger,
            s.Files,
            s.Directories,
            result.Tree.SlotCount,
            result.ErrorCount,
            result.Cancelled,
            (long)result.Elapsed.TotalMilliseconds,
            (long)s.CompleteElapsed.TotalMilliseconds,
            s.Parallelism);
    }

    public void ScanFailed(Exception exception) => LogMessages.ScanFailed(logger, exception);

    public void UnaccountedNotShown(long difference) => LogMessages.UnaccountedNotShown(logger, difference);

    public void UnaccountedSkipped(string volumeRoot, int status) => LogMessages.UnaccountedSkipped(logger, status);

    public void CommandLineOptionIgnored(string argument) => LogMessages.CommandLineOptionIgnored(logger, argument);

    public void PreviousTreeReleased(bool released) => LogMessages.PreviousTreeReleased(logger, released);

    public void ContentApplied(int rows, TimeSpan elapsed) => LogMessages.ContentApplied(logger, rows, (long)elapsed.TotalMilliseconds);
}
