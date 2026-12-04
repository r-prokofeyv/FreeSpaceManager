namespace FreeSpaceManager.Core.Model;

/// <summary>Size mode (FR-SCAN-08).</summary>
public enum SizeMode
{
    /// <summary>"On disk" — AllocationSize (default).</summary>
    Allocated = 0,

    /// <summary>"Logical" — EndOfFile.</summary>
    Logical = 1,
}
