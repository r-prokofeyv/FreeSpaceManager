namespace FreeSpaceManager.Core.Scanning;

/// <summary>Object access error (FR-SCAN-05).</summary>
/// <param name="Path">Path in display form.</param>
/// <param name="Win32Error">Win32 error code.</param>
public sealed record ScanError(string Path, int Win32Error);
