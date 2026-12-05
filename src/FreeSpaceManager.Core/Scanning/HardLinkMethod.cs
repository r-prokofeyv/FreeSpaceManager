namespace FreeSpaceManager.Core.Scanning;

/// <summary>How the hard link count is obtained (ARC-06, ADR-007).</summary>
public enum HardLinkMethod
{
    /// <summary><c>GetFileInformationByName</c> if available, otherwise by handle.</summary>
    Auto = 0,

    /// <summary><c>GetFileInformationByName(FileStatByNameInfo)</c> — without a handle.</summary>
    ByName = 1,

    /// <summary><c>CreateFileW(FILE_READ_ATTRIBUTES)</c> + <c>FileStandardInfo</c>.</summary>
    ByHandle = 2,
}
