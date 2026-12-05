namespace FreeSpaceManager.Core.Shell;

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
