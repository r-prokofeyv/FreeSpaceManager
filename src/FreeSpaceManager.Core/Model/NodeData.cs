namespace FreeSpaceManager.Core.Model;

/// <summary>Данные узла, получаемые от сканера (вход <see cref="FileTree.AddChild"/>).</summary>
/// <param name="Logical">EndOfFile (для каталогов игнорируется — размер каталога агрегатный).</param>
/// <param name="Allocated">AllocationSize (для каталогов игнорируется).</param>
/// <param name="Attributes">FILE_ATTRIBUTE_*.</param>
/// <param name="ReparseTag">Тег reparse-точки или 0.</param>
/// <param name="LastWrite">FILETIME последней записи.</param>
/// <param name="FileId">128-битный FileId.</param>
/// <param name="Flags">Флаги модели.</param>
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

/// <summary>Снимок узла для чтения.</summary>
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
