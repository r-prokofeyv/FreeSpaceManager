namespace FreeSpaceManager.Core.Shell;

/// <summary>What happened to an object after deletion "as in File Explorer" (FR-ACT-06, ARC-11).</summary>
public enum DeleteOutcome
{
    /// <summary>Still on disk: the user said "No"/"Skip"/"Cancel" in a Windows window, or Windows could not delete it.</summary>
    NotDeleted = 0,

    /// <summary>Moved to the Recycle Bin.</summary>
    Recycled = 1,

    /// <summary>Deleted permanently (the user agreed in the Windows window "Delete permanently?").</summary>
    Destroyed = 2,

    /// <summary>Gone from disk, but Windows did not report it (for example, removed by another program meanwhile).</summary>
    Missing = 3,
}

/// <summary>Result for one requested object.</summary>
/// <param name="Path">The path as it was requested.</param>
/// <param name="Nested">
/// For a folder that is still on disk: paths relative to it of the objects inside that Windows did delete
/// (a folder deleted partially); empty otherwise.
/// </param>
public sealed record DeleteItemResult(string Path, DeleteOutcome Outcome, IReadOnlyList<string> Nested);

/// <summary>Result of <see cref="IShellService.DeleteAsync"/>: one entry per requested path, in request order.</summary>
/// <param name="Unattributed">
/// Windows reported deleted objects that could not be matched to a requested path (for example, a short 8.3 path):
/// the contents of folders that are still on disk are unknown.
/// </param>
public sealed record DeleteResult(IReadOnlyList<DeleteItemResult> Items, bool Unattributed = false);

/// <summary>
/// Classification of one <c>IFileOperationProgressSink.PostDeleteItem</c> report (ADR-017, spike S2 facts):
/// only <c>S_OK</c> and <c>COPYENGINE_S_DONT_PROCESS_CHILDREN</c> mean the object is gone. Other success codes
/// (<c>COPYENGINE_S_PENDING</c> while a Windows window waits, <c>COPYENGINE_S_USER_IGNORED</c> after "Skip") leave it in place.
/// </summary>
public static class DeleteClassifier
{
    /// <summary><c>COPYENGINE_S_DONT_PROCESS_CHILDREN</c>: the object (with its contents) was processed.</summary>
    public const int DontProcessChildren = 0x00270008;

    /// <param name="hrDelete">HRESULT of the report.</param>
    /// <param name="hasNewItem">Windows reported the new object in the Recycle Bin (<c>psiNewlyCreated</c>).</param>
    public static DeleteOutcome Classify(int hrDelete, bool hasNewItem)
    {
        if (hrDelete is not (0 or DontProcessChildren))
        {
            return DeleteOutcome.NotDeleted;
        }

        return hasNewItem ? DeleteOutcome.Recycled : DeleteOutcome.Destroyed;
    }

    /// <summary>
    /// Final outcome of a requested object: the existence check after the operation wins over the reports —
    /// an object still on disk is never counted as deleted; a vanished one without a report is <see cref="DeleteOutcome.Missing"/>.
    /// </summary>
    public static DeleteOutcome Final(DeleteOutcome? reported, bool existsAfter)
    {
        if (existsAfter)
        {
            return DeleteOutcome.NotDeleted;
        }

        return reported is DeleteOutcome.Recycled or DeleteOutcome.Destroyed ? reported.Value : DeleteOutcome.Missing;
    }
}

/// <summary>
/// Collects <c>PostDeleteItem</c> reports during one operation and builds <see cref="DeleteResult"/> (ARC-11).
/// Not thread-safe: reports arrive on the shell thread.
/// </summary>
public sealed class DeleteReportCollector
{
    private const char Separator = '\\';

    private readonly IReadOnlyList<string> _requested;
    private readonly DeleteOutcome?[] _reported;
    private readonly List<string>[] _nested;
    private bool _unattributed;

    public DeleteReportCollector(IReadOnlyList<string> requested)
    {
        ArgumentNullException.ThrowIfNull(requested);
        _requested = requested;
        _reported = new DeleteOutcome?[requested.Count];
        _nested = new List<string>[requested.Count];
    }

    /// <summary>One report.</summary>
    /// <param name="requestedIndex">Index of the requested object if the reported item is that object; otherwise <see langword="null"/>.</param>
    /// <param name="path">File system path of the reported item, if Windows gave one.</param>
    public void Report(int? requestedIndex, string? path, int hrDelete, bool hasNewItem)
    {
        var outcome = DeleteClassifier.Classify(hrDelete, hasNewItem);
        if (requestedIndex is int i)
        {
            _reported[i] = outcome; // the last report wins: "pending" → "skipped" / "deleted"
            return;
        }

        if (outcome == DeleteOutcome.NotDeleted)
        {
            return;
        }

        int owner = path is null ? -1 : FindContaining(path);
        if (owner < 0)
        {
            _unattributed = true;
            return;
        }

        (_nested[owner] ??= []).Add(path![(_requested[owner].TrimEnd(Separator).Length + 1)..]);
    }

    /// <summary>Final result; <paramref name="exists"/> checks the object on disk after the operation (attributes only, NFR-SAFE-01).</summary>
    public DeleteResult Build(Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(exists);
        var items = new DeleteItemResult[_requested.Count];
        for (int i = 0; i < items.Length; i++)
        {
            var outcome = DeleteClassifier.Final(_reported[i], exists(_requested[i]));
            IReadOnlyList<string> nested = outcome == DeleteOutcome.NotDeleted && _nested[i] is { } list ? list : [];
            items[i] = new DeleteItemResult(_requested[i], outcome, nested);
        }

        return new DeleteResult(items, _unattributed);
    }

    /// <summary>Index of the requested folder that contains <paramref name="path"/>, or −1.</summary>
    private int FindContaining(string path)
    {
        for (int i = 0; i < _requested.Count; i++)
        {
            string folder = _requested[i].TrimEnd(Separator);
            if (path.Length > folder.Length + 1
                && path[folder.Length] == Separator
                && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
