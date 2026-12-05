namespace FreeSpaceManager.Core.Scanning;

/// <summary>Known reparse point tags (ntifs.h / winnt.h).</summary>
public static class ReparseTags
{
    public const uint MountPoint = 0xA0000003;
    public const uint Symlink = 0xA000000C;
    public const uint Dedup = 0x80000013;
    public const uint Nfs = 0x80000014;
    public const uint Wof = 0x80000017;
    public const uint Wci = 0x80000018;
    public const uint Cloud = 0x9000001A;
    public const uint Cloud3 = 0x9000301A;
    public const uint CloudMask = 0x9000F01A;
    public const uint AppExecLink = 0x8000001B;
    public const uint Projfs = 0x9000001C;
    public const uint LxSymlink = 0xA000001D;
    public const uint AfUnix = 0x80000023;
    public const uint OneDrive = 0x80000021;

    /// <summary><c>IsReparseTagNameSurrogate</c>: bit 29.</summary>
    public static bool IsNameSurrogate(uint tag) => (tag & 0x20000000) != 0;

    /// <summary>IO_REPARSE_TAG_CLOUD and CLOUD_1…CLOUD_F (0x9000x01A).</summary>
    public static bool IsCloud(uint tag) => (tag & 0xFFFF0FFF) == Cloud;
}
