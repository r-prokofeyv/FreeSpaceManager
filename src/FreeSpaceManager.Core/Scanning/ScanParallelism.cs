namespace FreeSpaceManager.Core.Scanning;

/// <summary>Degree of parallelism by media type (ARC-06).</summary>
public static class ScanParallelism
{
    public const int MaxLocal = 16;
    public const int Hdd = 2;
    public const int Network = 8;

    /// <summary>SSD/NVMe and unknown — <c>min(ProcessorCount, 16)</c>; HDD — 2; network — 8.</summary>
    public static int For(StorageKind kind, int processorCount) => kind switch
    {
        StorageKind.Hdd => Hdd,
        StorageKind.Network => Network,
        _ => Math.Clamp(processorCount, 1, MaxLocal),
    };
}
