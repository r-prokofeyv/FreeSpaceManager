namespace FreeSpaceManager.Core.Model;

/// <summary>
/// Слот модели (03 §5.1). FileId хранится двумя <c>ulong</c>, чтобы выравнивание было 8 байт (UInt128 выравнивается на 16).
/// Размер — 88 байт (NodeTraits — ushort).
/// </summary>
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
