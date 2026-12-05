namespace FreeSpaceManager.Core.Scanning;

/// <summary>What to scan.</summary>
/// <param name="Path">Normalized path in display form (<see cref="Paths.PathInputNormalizer"/>).</param>
public sealed record ScanTarget(string Path);
