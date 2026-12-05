using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Model;

/// <summary>Read-only node snapshot.</summary>
[StructLayout(LayoutKind.Sequential)]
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
    public bool IsDirectory => (Flags & NodeTraits.Directory) != NodeTraits.None;

    public long Size(SizeMode mode) => mode == SizeMode.Logical ? Logical : Allocated;
}