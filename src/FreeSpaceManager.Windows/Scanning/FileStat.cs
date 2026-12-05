namespace FreeSpaceManager.Windows.Scanning;

/// <summary>File info from a separate query: hard link count and size on disk.</summary>
internal readonly record struct FileStat(uint Links, long Allocation);