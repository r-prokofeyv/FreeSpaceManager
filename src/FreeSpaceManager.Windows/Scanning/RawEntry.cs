using System.Runtime.InteropServices;

namespace FreeSpaceManager.Windows.Scanning;

/// <summary>A directory entry read in a batch (the name: <see cref="DirectoryReader.NameOf"/>).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RawEntry
{
    public int NameStart;
    public int NameLength;
    public uint Attributes;
    public uint ReparseTag;
    public long EndOfFile;
    public long AllocationSize;
    public long LastWrite;
    public UInt128 FileId;
    public uint LinkCount;
}
