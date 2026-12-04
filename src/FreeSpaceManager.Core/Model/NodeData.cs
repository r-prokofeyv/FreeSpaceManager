namespace FreeSpaceManager.Core.Model;

/// <summary>Node data produced by the scanner (input of <see cref="FileTree.AddChild"/>).</summary>
/// <param name="Logical">EndOfFile (ignored for directories — a directory size is an aggregate).</param>
/// <param name="Allocated">AllocationSize (ignored for directories).</param>
/// <param name="Attributes">FILE_ATTRIBUTE_*.</param>
/// <param name="ReparseTag">Reparse point tag or 0.</param>
/// <param name="LastWrite">FILETIME of the last write.</param>
/// <param name="FileId">128-bit FileId.</param>
/// <param name="Flags">Model flags.</param>
public readonly record struct NodeData(
    long Logical,
    long Allocated,
    uint Attributes,
    uint ReparseTag,
    long LastWrite,
    UInt128 FileId,
    NodeTraits Flags)
{
    public static NodeData Directory(NodeTraits extra = NodeTraits.None) =>
        new(0, 0, FileAttributeBits.Directory, 0, 0, UInt128.Zero, NodeTraits.Directory | extra);

    public static NodeData File(long logical, long allocated, NodeTraits extra = NodeTraits.None) =>
        new(logical, allocated, FileAttributeBits.Normal, 0, 0, UInt128.Zero, extra & ~NodeTraits.Directory);
}

/// <summary>Read-only node snapshot.</summary>
public readonly record struct NodeInfo(
    NodeId Id,
    NodeId Parent,
    long Logical,
    long Allocated,
    int FileCount,
    int DirCount,
    uint Attributes,
    uint ReparseTag,
    long LastWrite,
    UInt128 FileId,
    NodeTraits Flags)
{
    public bool IsDirectory => (Flags & NodeTraits.Directory) != 0;

    public long Size(SizeMode mode) => mode == SizeMode.Logical ? Logical : Allocated;
}
