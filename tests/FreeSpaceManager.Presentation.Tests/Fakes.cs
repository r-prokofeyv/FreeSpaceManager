using System.Globalization;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>Strings: the key, and for formats "key(arg1|arg2)". Culture: en-US.</summary>
internal sealed class FakeStrings : IStringProvider
{
    public CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("en-US");

    public string GetString(string key) => key == "Size_Suffixes" ? "B;KB;MB;GB;TB;PB" : key;

    public string Format(string key, params object?[] args) => $"{key}({string.Join('|', args)})";
}

/// <summary>Runs the action immediately (tests have no UI thread).</summary>
internal sealed class InlineDispatcher : IUiDispatcher
{
    public bool TryEnqueue(Action action)
    {
        action();
        return true;
    }
}

/// <summary>Accumulates actions until <see cref="RunAll"/>, to test progress coalescing.</summary>
internal sealed class QueuedDispatcher : IUiDispatcher
{
    private readonly Queue<Action> _queue = new();

    public bool Accept { get; set; } = true;

    public int Count => _queue.Count;

    public bool TryEnqueue(Action action)
    {
        if (!Accept)
        {
            return false;
        }

        _queue.Enqueue(action);
        return true;
    }

    public void RunAll()
    {
        while (_queue.TryDequeue(out var a))
        {
            a();
        }
    }
}

internal sealed class FakePicker : IFolderPicker
{
    public string? Result { get; set; }

    public int Calls { get; private set; }

    public Task<string?> PickFolderAsync()
    {
        Calls++;
        return Task.FromResult(Result);
    }
}

internal sealed class FakeCompactor : IMemoryCompactor
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public void Compact() => Interlocked.Increment(ref _calls);
}

internal sealed class FakeLog : IScanLog
{
    public List<string> Entries { get; } = [];

    public void ScanStarted(string path, bool isVolumeRoot) => Add($"started {path} root={isVolumeRoot}");

    public void ScanCompleted(ScanResult result) => Add($"completed cancelled={result.Cancelled}");

    public void ScanFailed(Exception exception) => Add($"failed {exception.Message}");

    public void UnaccountedNotShown(long difference) => Add($"unaccounted-not-shown {difference}");

    public void UnaccountedSkipped(string volumeRoot, int status) => Add($"unaccounted-skipped {volumeRoot} {status}");

    public void CommandLineOptionIgnored(string argument) => Add($"ignored {argument}");

    public void PreviousTreeReleased(bool released) => Add($"previous-released {released}");

    public void ContentApplied(int rows, TimeSpan elapsed) => Add($"content-applied {rows}");

    private void Add(string s)
    {
        lock (Entries)
        {
            Entries.Add(s);
        }
    }
}

internal sealed class FakeVolumeService : IVolumeService
{
    public Dictionary<string, DriveKind> Kinds { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    public Dictionary<string, Func<CancellationToken, Task<VolumeInfo>>> Infos { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    public int InfoCalls { get; private set; }

    public IReadOnlyList<string> GetVolumeRoots() => [.. Kinds.Keys];

    public DriveKind GetDriveKind(string volumeRoot) => Kinds.TryGetValue(volumeRoot, out var k) ? k : DriveKind.Unknown;

    public string? GetVolumeRoot(string path) =>
        path.Length >= 3 && path[1] == ':' ? char.ToUpperInvariant(path[0]) + @":\" : null;

    public Task<VolumeInfo> GetVolumeInfoAsync(string volumeRoot, CancellationToken cancellationToken)
    {
        InfoCalls++;
        return Infos.TryGetValue(volumeRoot, out var f)
            ? f(cancellationToken)
            : Task.FromResult(VolumeInfo.Unavailable(volumeRoot, VolumeStatus.NotReady, 21));
    }

    public static VolumeInfo Ready(string root, long total, long free, StorageKind storage = StorageKind.Ssd, string? label = "System") =>
        new(root, VolumeStatus.Ready, 0, DriveKind.Fixed, storage, label, "NTFS", 1, 4096, total, free, free);

    /// <summary>Answers of <see cref="ProbeAsync"/> in order; when empty — <see cref="ProbeDefault"/>.</summary>
    public Queue<Func<CancellationToken, Task<VolumeProbe>>> Probes { get; } = new();

    public VolumeProbe ProbeDefault { get; set; } = VolumeProbe.Ready;

    /// <summary>Roots passed to <see cref="ProbeAsync"/>.</summary>
    public List<string> ProbedRoots { get; } = [];

    public Task<VolumeProbe> ProbeAsync(string root, CancellationToken cancellationToken)
    {
        ProbedRoots.Add(root);
        return Probes.TryDequeue(out var f) ? f(cancellationToken) : Task.FromResult(ProbeDefault);
    }
}

/// <summary>Clock with timers fired by <see cref="Advance"/> (NFR-REL-03 polling).</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    public int ActiveTimers => _timers.Count(t => !t.Disposed);

    public override DateTimeOffset GetUtcNow() => _now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(callback, state, _now + dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    /// <summary>Moves time forward, firing due timers in order.</summary>
    public void Advance(TimeSpan delta)
    {
        var end = _now + delta;
        while (true)
        {
            var next = _timers.Where(t => !t.Disposed && t.Due <= end).OrderBy(t => t.Due).FirstOrDefault();
            if (next is null)
            {
                break;
            }

            _now = next.Due;
            next.Fire();
        }

        _now = end;
    }

    private sealed class ManualTimer(TimerCallback callback, object? state, DateTimeOffset due, TimeSpan period) : ITimer
    {
        public DateTimeOffset Due { get; private set; } = due;

        public bool Disposed { get; private set; }

        public void Fire()
        {
            Due = period > TimeSpan.Zero ? Due + period : DateTimeOffset.MaxValue;
            callback(state);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Scanner: returns the delegate's result; by default <see cref="Trees.Sample"/>.</summary>
internal sealed class FakeScanner : IScanner
{
    public Func<ScanTarget, IProgress<ScanProgress>?, CancellationToken, Task<ScanResult>> Handler { get; set; } =
        (t, _, _) => Task.FromResult(Trees.Result(Trees.Sample(t.Path)));

    public List<string> Targets { get; } = [];

    public ScanOptions? LastOptions { get; private set; }

    public ScannerKind Kind => ScannerKind.Api;

    public bool CanScan(ScanTarget target) => true;

    public Task<ScanResult> ScanAsync(ScanTarget target, ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        lock (Targets)
        {
            Targets.Add(target.Path);
        }

        LastOptions = options;
        return Handler(target, progress, cancellationToken);
    }
}

/// <summary>Shared setup for tests on <see cref="ResultsViewModel"/>.</summary>
internal static class ResultsTestHelpers
{
    /// <summary>Selects "Contents" rows by name and makes "Contents" the active pane.</summary>
    public static ResultsViewModel Select(ResultsViewModel r, params string[] names)
    {
        r.ActivatePane(ActivePane.Content);
        r.Content.SetSelectedRows(names.Select(n => r.Content.Items.Single(x => x.Name == n)));
        return r;
    }

    public static long RootSize(ResultsViewModel r) => r.Tree.GetInfo(r.Tree.Root).Allocated;

    /// <summary>Index of the chart segment of the node at <paramref name="relative"/> (-1 — not drawn).</summary>
    public static int IndexOf(ResultsViewModel r, string relative) => r.Chart.Layout.IndexOf(Trees.Find(r.Tree, relative));

    /// <summary>The "N small items" segment of <paramref name="parent"/> in the current layout.</summary>
    public static int SmallItemsOf(ResultsViewModel r, string parent)
    {
        var id = parent.Length == 0 ? r.Tree.Root : Trees.Find(r.Tree, parent);
        var segments = r.Chart.Layout.Segments;
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i].Kind == SegmentKind.SmallItems && segments[i].Parent == id)
            {
                return i;
            }
        }

        return -1;
    }
}

internal static class Trees
{
    /// <summary>
    /// root (root)
    ///   big\ (a.bin 600, sub\ (c.bin 100))
    ///   small\ (b.bin 50)
    ///   empty\
    ///   z.txt 250
    /// </summary>
    public static FileTree Sample(string root = @"D:\Work")
    {
        var tree = new FileTree(root, NodeData.Directory());
        var big = tree.AddChild(tree.Root, "big", NodeData.Directory());
        tree.AddChild(big, "a.bin", File(600, new DateTime(2026, 1, 2)));
        var sub = tree.AddChild(big, "sub", NodeData.Directory());
        tree.AddChild(sub, "c.bin", File(100, new DateTime(2026, 3, 1)));
        var small = tree.AddChild(tree.Root, "small", NodeData.Directory());
        tree.AddChild(small, "b.bin", File(50, new DateTime(2025, 5, 5)));
        tree.AddChild(tree.Root, "empty", NodeData.Directory());
        tree.AddChild(tree.Root, "z.txt", File(250, new DateTime(2024, 1, 1)));
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    /// <summary>Root with <paramref name="count"/> subfolders (for batch expansion).</summary>
    public static FileTree Wide(int count)
    {
        var tree = new FileTree(@"C:\Wide", NodeData.Directory());
        var parent = tree.AddChild(tree.Root, "many", NodeData.Directory());
        for (int i = 0; i < count; i++)
        {
            var d = tree.AddChild(parent, $"d{i:D5}", NodeData.Directory());
            tree.AddChild(d, "f", NodeData.File(i + 1, i + 1));
        }

        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    public static NodeId Find(FileTree tree, string relative)
    {
        var node = tree.Root;
        foreach (string part in relative.Split('\\'))
        {
            var found = NodeId.None;
            foreach (var child in tree.GetChildren(node))
            {
                if (tree.GetName(child).SequenceEqual(part))
                {
                    found = child;
                    break;
                }
            }

            if (found.IsNone)
            {
                throw new ArgumentException($"Node {relative} not found.");
            }

            node = found;
        }

        return node;
    }

    public static ScanResult Result(FileTree tree, bool cancelled = false, bool rootAccessible = true, IReadOnlyList<ScanError>? errors = null) =>
        new(
            tree,
            cancelled,
            rootAccessible,
            errors?.Count ?? 0,
            errors ?? [],
            TimeSpan.FromSeconds(24),
            new ScanStatistics(0, 0, 0, 0, 0, 0, 1, null, 0, 0, TimeSpan.Zero));

    private static NodeData File(long size, DateTime lastWrite) =>
        NodeData.File(size, size) with { LastWrite = lastWrite.ToFileTime() };
}

/// <summary>Shell: records calls, returns the given result; opens nothing.</summary>
internal sealed class FakeShell : FreeSpaceManager.Core.Shell.IShellService
{
    public List<string> Opened { get; } = [];

    public List<FreeSpaceManager.Core.Shell.ExplorerSelection> Explorer { get; } = [];

    public List<string> Properties { get; } = [];

    public FreeSpaceManager.Core.Shell.ShellOutcome Outcome { get; set; } = FreeSpaceManager.Core.Shell.ShellOutcome.Success;

    /// <summary>Set to keep "Open" pending until the test completes it.</summary>
    public TaskCompletionSource<FreeSpaceManager.Core.Shell.ShellOutcome>? PendingOpen { get; set; }

    public Task<FreeSpaceManager.Core.Shell.ShellOutcome> OpenAsync(string path, CancellationToken cancellationToken)
    {
        Opened.Add(path);
        return PendingOpen?.Task ?? Task.FromResult(Outcome);
    }

    public Task<FreeSpaceManager.Core.Shell.ShellOutcome> ShowInExplorerAsync(FreeSpaceManager.Core.Shell.ExplorerSelection selection, CancellationToken cancellationToken)
    {
        Explorer.Add(selection);
        return Task.FromResult(Outcome);
    }

    public Task<FreeSpaceManager.Core.Shell.ShellOutcome> ShowPropertiesAsync(string path, CancellationToken cancellationToken)
    {
        Properties.Add(path);
        return Task.FromResult(Outcome);
    }

    /// <summary>Requested deletions; nothing is deleted.</summary>
    public List<IReadOnlyList<string>> Deletes { get; } = [];

    /// <summary>Deletion answer; by default every object goes to the Recycle Bin.</summary>
    public Func<IReadOnlyList<string>, Task<FreeSpaceManager.Core.Shell.DeleteResult>> DeleteHandler { get; set; } =
        paths => Task.FromResult(Uniform(paths, FreeSpaceManager.Core.Shell.DeleteOutcome.Recycled));

    public int RecycleBinOpened { get; private set; }

    public static FreeSpaceManager.Core.Shell.DeleteResult Uniform(IReadOnlyList<string> paths, FreeSpaceManager.Core.Shell.DeleteOutcome outcome) =>
        new([.. paths.Select(p => new FreeSpaceManager.Core.Shell.DeleteItemResult(p, outcome, []))]);

    /// <summary>The Windows confirmation setting; on by default, so the app does not ask itself.</summary>
    public Func<Task<bool>> ConfirmsRecycleHandler { get; set; } = () => Task.FromResult(true);

    public Task<bool> ConfirmsRecycleAsync(CancellationToken cancellationToken) => ConfirmsRecycleHandler();

    public Task<FreeSpaceManager.Core.Shell.DeleteResult> DeleteAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        Deletes.Add(paths);
        return DeleteHandler(paths);
    }

    public Task<FreeSpaceManager.Core.Shell.ShellOutcome> OpenRecycleBinAsync(CancellationToken cancellationToken)
    {
        RecycleBinOpened++;
        return Task.FromResult(Outcome);
    }
}

internal sealed class FakeClipboard : IClipboard
{
    public string? Text { get; private set; }

    public bool Available { get; set; } = true;

    public bool TrySetText(string text)
    {
        if (Available)
        {
            Text = text;
        }

        return Available;
    }
}

/// <summary>Dialogs: records requests, answers with <see cref="Answer"/>.</summary>
internal sealed class FakeDialogs : IDialogService
{
    public List<DialogRequest> Requests { get; } = [];

    public DialogChoice Answer { get; set; } = DialogChoice.Close;

    public Task<DialogChoice> ShowAsync(DialogRequest request)
    {
        Requests.Add(request);
        return Task.FromResult(Answer);
    }
}

/// <summary>Windows confirmation turned off: the app asks (ADR-019).</summary>
internal static class FakeShellSettings
{
    public static void TurnWindowsConfirmationOff(this FakeShell shell) => shell.ConfirmsRecycleHandler = () => Task.FromResult(false);
}

internal sealed class FakeActionLog : IActionLog
{
    public List<(FileAction Action, int Objects, int Error, IReadOnlyList<string> Paths)> Entries { get; } = [];

    public void ActionCompleted(FileAction action, int objects, int win32Error, IReadOnlyList<string> paths) =>
        Entries.Add((action, objects, win32Error, paths));

    public List<FreeSpaceManager.Core.Shell.DeleteResult> Deletes { get; } = [];

    public void DeleteCompleted(FreeSpaceManager.Core.Shell.DeleteResult result) => Deletes.Add(result);

    public List<(FileAction Action, string Operation, Exception Exception)> Failures { get; } = [];

    public void ActionFailed(FileAction action, string operation, Exception exception) => Failures.Add((action, operation, exception));

    public List<(VolumeStatus Status, int Error)> VolumeLost { get; } = [];

    public void VolumeUnavailable(VolumeStatus status, int win32Error) => VolumeLost.Add((status, win32Error));
}

internal sealed class FakeActions
{
    public FakeShell Shell { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeDialogs Dialogs { get; } = new();

    public FakeActionLog Log { get; } = new();

    public FileActionServices Services => new(Shell, Clipboard, Dialogs, Log);
}

/// <summary>Stands in for the Windows hint (FR-LIST-03 step 3): "txt" is a document, as Windows perceives it.</summary>
internal sealed class FakeTypeHint : IFileTypeHint
{
    public static FileCategoryClassifier Classifier { get; } = new(new FakeTypeHint());

    public FileCategory? GetCategory(string extension) => extension == "txt" ? FileCategory.Documents : null;
}
