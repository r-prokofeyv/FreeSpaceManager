namespace FreeSpaceManager.Core.Model;

/// <summary>FILE_ATTRIBUTE_* bits (winnt.h) — Core does not depend on the Windows API.</summary>
public static class FileAttributeBits
{
    public const uint ReadOnly = 0x1;
    public const uint Hidden = 0x2;
    public const uint System = 0x4;
    public const uint Directory = 0x10;
    public const uint Archive = 0x20;
    public const uint Normal = 0x80;
    public const uint SparseFile = 0x200;
    public const uint ReparsePoint = 0x400;
    public const uint Compressed = 0x800;
    public const uint Offline = 0x1000;
    public const uint RecallOnOpen = 0x40000;
    public const uint Pinned = 0x80000;
    public const uint Unpinned = 0x100000;
    public const uint RecallOnDataAccess = 0x400000;

    /// <summary>Attributes for which the file must not be opened even to read attributes (FR-SCAN-07).</summary>
    public const uint NeverOpenMask = RecallOnDataAccess | RecallOnOpen | Offline;
}
