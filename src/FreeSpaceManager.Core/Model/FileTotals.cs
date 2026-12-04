namespace FreeSpaceManager.Core.Model;

/// <summary>
/// File totals per extension id (<see cref="FileTree.GetFileTotals"/>): all files and, within them, files with the
/// <c>System</c> attribute (FR-LIST-03 step 1).
/// </summary>
public sealed class FileTotals
{
    private readonly long[] _size;
    private readonly int[] _count;
    private readonly long[] _systemSize;
    private readonly int[] _systemCount;

    internal FileTotals(int extensionCount)
    {
        _size = new long[extensionCount];
        _count = new int[extensionCount];
        _systemSize = new long[extensionCount];
        _systemCount = new int[extensionCount];
    }

    public int ExtensionCount => _size.Length;

    /// <summary>Size of all files with the extension.</summary>
    public long Size(int extensionId) => _size[extensionId];

    public int Count(int extensionId) => _count[extensionId];

    /// <summary>Size of the files with the extension that have the <c>System</c> attribute.</summary>
    public long SystemSize(int extensionId) => _systemSize[extensionId];

    public int SystemCount(int extensionId) => _systemCount[extensionId];

    internal void Add(int extensionId, bool system, long size)
    {
        _size[extensionId] += size;
        _count[extensionId]++;
        if (system)
        {
            _systemSize[extensionId] += size;
            _systemCount[extensionId]++;
        }
    }
}
