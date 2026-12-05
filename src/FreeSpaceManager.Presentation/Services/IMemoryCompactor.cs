namespace FreeSpaceManager.Presentation.Services;

/// <summary>
/// Full garbage collection returning memory to the OS after a scan and after the tree is discarded
/// (I1, perf.md: otherwise Private Bytes grow from scan to scan). Called in the background.
/// </summary>
public interface IMemoryCompactor
{
    void Compact();
}
