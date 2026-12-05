using System.Diagnostics;

using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Paths;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Windows.Interop;
using FreeSpaceManager.Windows.Volumes;

namespace FreeSpaceManager.Windows.Scanning;

/// <summary>
/// Win32 API scanner (P1, ADR-006, ARC-06): batched directory reads, work-stealing queue,
/// reparse tag table, cloud rules, hard link accounting. Files are not opened with data access.
/// </summary>
public sealed class ApiScanner : IScanner
{
    /// <summary>Whether <c>GetFileInformationByName</c> is available (otherwise the link count comes via a handle).</summary>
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

    /// <summary>One scan run. The model is changed only under <see cref="_lock"/>; after it is closed, changes are discarded.</summary>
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

                // Close the model: worker threads returning from system calls later will change nothing.
                lock (_lock)
                {
                    _closed = true;
                    // Aborted if unprocessed directories remain (including cancellation before start).
                    cancelled = Volatile.Read(ref _pending) > 0;
                }
            }

            if (_done.Task.IsFaulted)
            {
                await _done.Task.ConfigureAwait(false);
            }

            var completeStarted = _stopwatch.Elapsed;
            // No token: a cancelled scan still returns a completed partial tree.
            await Task.Run(() => _tree.Complete(_options.CountHardLinks, _options.SortMode), CancellationToken.None).ConfigureAwait(false);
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

        private static string ToDisplay(string extendedPath)
        {
            if (extendedPath.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            {
                return @"\\" + extendedPath[8..];
            }

            return extendedPath.StartsWith(@"\\?\", StringComparison.Ordinal) ? extendedPath[4..] : extendedPath;
        }

        private void Worker(int id)
        {
            try
            {
                using var reader = new DirectoryReader();
                var context = new WorkerContext();
                var spin = default(SpinWait);
                while (!_cancellationToken.IsCancellationRequested && !Volatile.Read(ref _closed))
                {
                    if (TryTake(id, out var item))
                    {
                        spin.Reset();
                        Process(id, item, reader, context);
                        Interlocked.Decrement(ref _pending);
                    }
                    else if (Volatile.Read(ref _pending) == 0)
                    {
                        break;
                    }
                    else
                    {
                        spin.SpinOnce(sleep1Threshold: 20);
                    }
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

        private void Process(int workerId, WorkItem item, DirectoryReader reader, WorkerContext context)
        {
            Volatile.Write(ref _currentPath, item.Path);
            int error = reader.Read(item.Path, followRootReparse: item.IsRoot, _cancellationToken);
            bool separator = !item.Path.EndsWith('\\');

            ProbeFiles(item.Path, separator, reader, context);

            context.NewDirectories.Clear();
            lock (_lock)
            {
                if (_closed)
                {
                    return;
                }

                for (int i = 0; i < reader.Entries.Count; i++)
                {
                    AddEntry(item.Node, i, reader, context);
                }

                RecordOutcome(item, error);
            }

            QueueDirectories(workerId, item.Path, separator, reader, context);
        }

        /// <summary>Adds one entry to the model; called under <see cref="_lock"/>.</summary>
        private void AddEntry(NodeId parent, int index, DirectoryReader reader, WorkerContext context)
        {
            var e = reader.Entries[index];
            var disposition = ReparsePolicy.Classify(e.Attributes, e.ReparseTag, reader.TagsKnown, _options.DoNotExpandNotLoadedCloudFolders);
            var traits = ReparsePolicy.TraitsFor(e.Attributes, e.ReparseTag, disposition);
            if (disposition == EntryDisposition.Traverse)
            {
                traits |= NodeTraits.Incomplete;
            }

            var data = new NodeData(e.EndOfFile, e.AllocationSize, e.Attributes, e.ReparseTag, e.LastWrite, e.FileId, traits);
            var child = _tree.AddChild(parent, reader.NameOf(e), data);
            switch (disposition)
            {
                case EntryDisposition.Traverse:
                    context.NewDirectories.Add((child, index));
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
                    CountFile(child, e, traits);
                    break;
            }
        }

        private void CountFile(NodeId file, in RawEntry e, NodeTraits traits)
        {
            _files++;
            _logical += e.EndOfFile;
            _allocated += e.AllocationSize;
            if ((traits & NodeTraits.Cloud) != 0)
            {
                _cloudFiles++;
            }

            if (e.LinkCount > 1)
            {
                _tree.RegisterHardLink(file);
                _hardLinked++;
            }
        }

        /// <summary>Marks the directory complete or stores its read error; called under <see cref="_lock"/>.</summary>
        private void RecordOutcome(WorkItem item, int error)
        {
            if (error == Win32Error.Success)
            {
                _tree.RemoveFlags(item.Node, NodeTraits.Incomplete);
                return;
            }

            if (error == Win32Error.Cancelled)
            {
                return;
            }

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

        private void QueueDirectories(int workerId, string path, bool separator, DirectoryReader reader, WorkerContext context)
        {
            if (context.NewDirectories.Count == 0)
            {
                return;
            }

            Interlocked.Add(ref _pending, context.NewDirectories.Count);
            var queue = _queues[workerId];
            foreach (var (id, index) in context.NewDirectories)
            {
                var name = reader.NameOf(reader.Entries[index]);
                string childPath = separator ? string.Concat(path, "\\", name) : string.Concat(path, name);
                queue.PushBottom(new WorkItem(id, childPath, IsRoot: false));
            }
        }

        /// <summary>
        /// A separate info query only for regular files (not reparse, not cloud): FR-SCAN-07.
        /// Link count if link accounting is on (FR-SCAN-09); size on disk if the directory entry gave
        /// a suspicious 0 (<see cref="ReparsePolicy.NeedsAllocationProbe"/>, WOF).
        /// </summary>
        private void ProbeFiles(string directory, bool separator, DirectoryReader reader, WorkerContext context)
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

                BuildProbePath(directory, separator, reader.NameOf(e), context);
                ProbeFile(context.PathBuffer, refine, ref e);
                entries[i] = e;
            }
        }

        /// <summary>Writes the null-terminated path of a file into the worker's buffer.</summary>
        private static void BuildProbePath(string directory, bool separator, ReadOnlySpan<char> name, WorkerContext context)
        {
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
        }

        private unsafe void ProbeFile(char[] nullTerminatedPath, bool refine, ref RawEntry e)
        {
            int error;
            FileStat stat;
            var previous = _probeMethod;
            var method = previous;
            fixed (char* path = nullTerminatedPath)
            {
                error = FileStatProbe.Query(path, ref method, out stat);
            }

            // Compare-exchange: a worker still holding the old method must not undo another one's fallback.
            Interlocked.CompareExchange(ref _probeMethod, method, previous);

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
        }
    }
}
