namespace FreeSpaceManager.Core.Model;

/// <summary>Режим размера (FR-SCAN-08).</summary>
public enum SizeMode
{
    /// <summary>«На диске» — AllocationSize (по умолчанию).</summary>
    Allocated = 0,

    /// <summary>«Логический» — EndOfFile.</summary>
    Logical = 1,
}
