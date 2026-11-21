using System.Diagnostics;

using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Paths;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Windows.Interop;
using FreeSpaceManager.Windows.Volumes;

namespace FreeSpaceManager.Windows.Scanning;

/// <summary>
/// Сканер на Win32 API (P1, ADR-006, 03 §5.2): пакетное чтение каталогов, work-stealing очередь,
/// таблица reparse-тегов, облачные правила, учёт жёстких ссылок. Файлы с доступом к данным не открываются.
/// </summary>
public sealed class ApiScanner : IScanner
{
    /// <summary>Доступен ли <c>GetFileInformationByName</c> (иначе число ссылок — через хэндл).</summary>
    public static bool HardLinkByNameAvailable => FileStatProbe.ByNameAvailable;

    public ScannerKind Kind => ScannerKind.Api;

    public bool CanScan(ScanTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return PathInputNormalizer.Normalize(target.Path).IsValid;
    }

    public Task<ScanResult> ScanAsync(ScanTarget target, ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        var normalized = PathInputNormalizer.Normalize(target.Path);
        if (!normalized.IsValid)
        {
            throw new ArgumentException($"Invalid scan path ({normalized.Error}).", nameof(target));
        }

        var run = new ScanRun(normalized.Path!, options, progress, cancellationToken);
        return run.RunAsync();
    }

    private readonly record struct WorkItem(NodeId Node, string Path, bool IsRoot);

    /// <summary>Один прогон скана. Модель изменяется только под <see cref="_lock"/>; после закрытия изменения отбрасываются.</summary>
    private sealed class ScanRun
    {
        private readonly string _displayRoot;
        private readonly ScanOptions _options;
        private readonly IProgress<ScanProgress>? _progress;
        private readonly CancellationToken _cancellationToken;
        private readonly Lock _lock = new();
        private readonly FileTree _tree;
        private readonly List<ScanError> _errors = [];
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Stopwatch _stopwatch = new();
        private WorkDeque<WorkItem>[] _queues = [];
        private bool _countLinks;
        private HardLinkMethod _probeMethod;
        private long _allocationRefined;
        private long _allocationProbes;
        private bool _closed;
        private bool _rootAccessible = true;
        private long _pending;
        private int _activeWorkers;
        private long _files;
        private long _directories;
        private long _logical;
        private long _allocated;
        private long _errorCount;
        private long _linkProbes;
        private long _hardLinked;
        private long _linksNotFollowed;
        private long _cloudFiles;
        private string? _currentPath;

        public ScanRun(string displayRoot, ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
        {
            _displayRoot = displayRoot;
            _options = options;
            _progress = progress;
            _cancellationToken = cancellationToken;
            _tree = new FileTree(displayRoot, NodeData.Directory(NodeTraits.Incomplete));
        }

        public async Task<ScanResult> RunAsync()
        {
            _stopwatch.Start();
            int parallelism = Math.Max(1, _options.Parallelism ?? ScanParallelism.For(StorageProbe.Detect(_displayRoot), Environment.ProcessorCount));
            _countLinks = _options.CountHardLinks;
            _probeMethod = FileStatProbe.Resolve(_countLinks ? _options.HardLinkMethod : HardLinkMethod.Auto);
            _queues = new WorkDeque<WorkItem>[parallelism];
            for (int i = 0; i < parallelism; i++)
            {
                _queues[i] = new WorkDeque<WorkItem>();
            }

            _queues[0].PushBottom(new WorkItem(_tree.Root, PathInputNormalizer.ToExtendedPath(_displayRoot), IsRoot: true));
            _pending = 1;
            _activeWorkers = parallelism;
            for (int i = 0; i < parallelism; i++)
            {
                int id = i;
                var thread = new Thread(() => Worker(id))
                {
                    IsBackground = true,
                    Name = $"FSM scan worker {id}",
                };
                thread.Start();
            }

            bool cancelled;
            using (var timer = _progress is null ? null : new Timer(_ => ReportProgress(), null, _options.ProgressInterval, _options.ProgressInterval))
            {
                var cancelSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using (_cancellationToken.Register(() => cancelSignal.TrySetResult()))
                {
                    await Task.WhenAny(_done.Task, cancelSignal.Task).ConfigureAwait(false);
                }

                // Закрываем модель: рабочие потоки, вернувшиеся из системных вызовов позже, ничего не изменят.
                lock (_lock)
                {
                    _closed = true;
                    // Прерван, если остались необработанные каталоги (в том числе при отмене до старта).
                    cancelled = Volatile.Read(ref _pending) > 0;
                }
            }

            if (_done.Task.IsFaulted)
            {
                await _done.Task.ConfigureAwait(false);
            }

            var completeStarted = _stopwatch.Elapsed;
            await Task.Run(() => _tree.Complete(_options.CountHardLinks, _options.SortMode)).ConfigureAwait(false);
            var completeElapsed = _stopwatch.Elapsed - completeStarted;
            _stopwatch.Stop();
            ReportProgress();

            var statistics = new ScanStatistics(
                _files,
                _directories,
                _linkProbes,
                _hardLinked,
                _linksNotFollowed,
                _cloudFiles,
                parallelism,
                _countLinks ? _probeMethod : null,
                _allocationRefined,
                _allocationProbes,
                completeElapsed);
            return new ScanResult(_tree, cancelled, _rootAccessible, _errorCount, _errors.AsReadOnly(), _stopwatch.Elapsed, statistics);
        }

        private void ReportProgress()
        {
            string? current = Volatile.Read(ref _currentPath);
            _progress?.Report(new ScanProgress(
                Volatile.Read(ref _files),
                Volatile.Read(ref _directories),
                Volatile.Read(ref _logical),
                Volatile.Read(ref _allocated),
                current is null ? null : ToDisplay(current),
                _stopwatch.Elapsed));
        }

        private static string ToDisplay(string extendedPath) =>
            extendedPath.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + extendedPath[8..]
            : extendedPath.StartsWith(@"\\?\", StringComparison.Ordinal) ? extendedPath[4..]
            : extendedPath;

        private void Worker(int id)
        {
            try
            {
                using var reader = new DirectoryReader();
                var context = new WorkerContext();
                var spin = default(SpinWait);
                while (!_cancellationToken.IsCancellationRequested && !Volatile.Read(ref _closed))
                {
                    if (!TryTake(id, out var item))
                    {
                        if (Volatile.Read(ref _pending) == 0)
                        {
                            break;
                        }

                        spin.SpinOnce(sleep1Threshold: 20);
                        continue;
                    }

                    spin.Reset();
                    Process(id, item, reader, context);
                    Interlocked.Decrement(ref _pending);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _done.TrySetException(ex);
            }
            finally
            {
                if (Interlocked.Decrement(ref _activeWorkers) == 0)
                {
                    _done.TrySetResult();
                }
            }
        }

        private bool TryTake(int id, out WorkItem item)
        {
            if (_queues[id].TryPopBottom(out item))
            {
                return true;
            }

            for (int k = 1; k < _queues.Length; k++)
            {
                if (_queues[(id + k) % _queues.Length].TrySteal(out item))
                {
                    return true;
                }
            }

            return false;
        }

        private sealed class WorkerContext
        {
            public char[] PathBuffer { get; set; } = new char[1024];

            public List<(NodeId Id, int Entry)> NewDirectories { get; } = [];
        }

        private unsafe void Process(int workerId, WorkItem item, DirectoryReader reader, WorkerContext context)
        {
            Volatile.Write(ref _currentPath, item.Path);
            int error = reader.Read(item.Path, followRootReparse: item.IsRoot, _cancellationToken);
            var entries = reader.Entries;
            bool tagsKnown = reader.TagsKnown;
            bool separator = !item.Path.EndsWith('\\');

            ProbeFiles(item.Path, separator, reader, context);

            context.NewDirectories.Clear();
            lock (_lock)
            {
                if (_closed)
                {
                    return;
                }

                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    var disposition = ReparsePolicy.Classify(e.Attributes, e.ReparseTag, tagsKnown, _options.DoNotExpandNotLoadedCloudFolders);
                    var traits = ReparsePolicy.TraitsFor(e.Attributes, e.ReparseTag, disposition);
                    if (disposition == EntryDisposition.Traverse)
                    {
                        traits |= NodeTraits.Incomplete;
                    }

                    var data = new NodeData(e.EndOfFile, e.AllocationSize, e.Attributes, e.ReparseTag, e.LastWrite, e.FileId, traits);
                    var child = _tree.AddChild(item.Node, reader.NameOf(e), data);
                    switch (disposition)
                    {
                        case EntryDisposition.Traverse:
                            context.NewDirectories.Add((child, i));
                            _directories++;
                            break;
                        case EntryDisposition.LinkNotFollowed:
                            _linksNotFollowed++;
                            _directories++;
                            break;
                        case EntryDisposition.CloudNotLoaded:
                            _directories++;
                            break;
                        default:
                            _files++;
                            _logical += e.EndOfFile;
                            _allocated += e.AllocationSize;
                            if ((traits & NodeTraits.Cloud) != 0)
                            {
                                _cloudFiles++;
                            }

                            if (e.LinkCount > 1)
                            {
                                _tree.RegisterHardLink(child);
                                _hardLinked++;
                            }

                            break;
                    }
                }

                if (error == Win32Error.Success)
                {
                    _tree.RemoveFlags(item.Node, NodeTraits.Incomplete);
                }
                else if (error != Win32Error.Cancelled)
                {
                    _errorCount++;
                    if (item.IsRoot)
                    {
                        _rootAccessible = false;
                    }

                    if (_errors.Count < _options.MaxStoredErrors)
                    {
                        _errors.Add(new ScanError(_tree.GetFullPath(item.Node), error));
                    }
                }
            }

            if (context.NewDirectories.Count == 0)
            {
                return;
            }

            Interlocked.Add(ref _pending, context.NewDirectories.Count);
            var queue = _queues[workerId];
            foreach (var (id, index) in context.NewDirectories)
            {
                var name = reader.NameOf(entries[index]);
                string childPath = separator ? string.Concat(item.Path, "\\", name) : string.Concat(item.Path, name);
                queue.PushBottom(new WorkItem(id, childPath, IsRoot: false));
            }
        }

        /// <summary>
        /// Отдельный запрос сведений — только для обычных файлов (не reparse, не облачные): FR-SCAN-07.
        /// Число ссылок — если включён их учёт (FR-SCAN-09); размер на диске — если запись каталога дала
        /// подозрительный 0 (<see cref="ReparsePolicy.NeedsAllocationProbe"/>, WOF).
        /// </summary>
        private unsafe void ProbeFiles(string directory, bool separator, DirectoryReader reader, WorkerContext context)
        {
            var entries = reader.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (!ReparsePolicy.MayQueryLinkCount(e.Attributes))
                {
                    continue;
                }

                bool refine = ReparsePolicy.NeedsAllocationProbe(e.Attributes, e.EndOfFile, e.AllocationSize);
                if (!_countLinks && !refine)
                {
                    continue;
                }

                var name = reader.NameOf(e);
                int length = directory.Length + (separator ? 1 : 0) + name.Length + 1;
                if (context.PathBuffer.Length < length)
                {
                    context.PathBuffer = new char[Math.Max(length, context.PathBuffer.Length * 2)];
                }

                var buffer = context.PathBuffer.AsSpan();
                directory.CopyTo(buffer);
                int pos = directory.Length;
                if (separator)
                {
                    buffer[pos++] = '\\';
                }

                name.CopyTo(buffer[pos..]);
                buffer[pos + name.Length] = '\0';

                int error;
                FileStat stat;
                var method = _probeMethod;
                fixed (char* path = buffer)
                {
                    error = FileStatProbe.Query(path, ref method, out stat);
                }

                if (method != _probeMethod)
                {
                    _probeMethod = method;
                }

                if (_countLinks)
                {
                    Interlocked.Increment(ref _linkProbes);
                    e.LinkCount = stat.Links;
                }
                else
                {
                    Interlocked.Increment(ref _allocationProbes);
                }

                if (refine && error == Win32Error.Success && stat.Allocation > 0)
                {
                    Interlocked.Increment(ref _allocationRefined);
                    e.AllocationSize = stat.Allocation;
                }

                entries[i] = e;
            }
        }
    }
}
