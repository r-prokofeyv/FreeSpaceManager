using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Presentation.Services;

/// <summary>Services of the "scan a target" scenario.</summary>
public sealed record ScanServices(Core.Scanning.IScanner Scanner, Core.Volumes.IVolumeService Volumes, IMemoryCompactor Compactor, IScanLog Log);
