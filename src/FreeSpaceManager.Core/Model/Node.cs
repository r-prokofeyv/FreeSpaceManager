using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Model;

/// <summary>
/// Model slot (ARC-05). FileId is stored as two <c>ulong</c> so the alignment is 8 bytes (UInt128 aligns to 16).
/// Size is 96 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Node
{
    public ulong FileIdLow;
    public ulong FileIdHigh;
    public long Logical;
    public long Allocated;
    public long LastWrite;
    public int Parent;
    public int FirstChild;
    public int NextSibling;
    public int Generation;
    public int NameOffset;
    public int FileCount;
    public int DirCount;
    public int ExtId;
    public int LinkGroup;
    public uint Attributes;
    public uint ReparseTag;
    public ushort NameLength;
    public NodeTraits Flags;

    public UInt128 FileId
    {
        readonly get => new(FileIdHigh, FileIdLow);
        set
        {
            FileIdHigh = (ulong)(value >> 64);
            FileIdLow = (ulong)value;
        }
    }
}
