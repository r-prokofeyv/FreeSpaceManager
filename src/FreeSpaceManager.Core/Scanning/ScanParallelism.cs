namespace FreeSpaceManager.Core.Scanning;

/// <summary>Степень параллелизма по типу носителя (03 §5.2).</summary>
public static class ScanParallelism
{
    public const int MaxLocal = 16;
    public const int Hdd = 2;
    public const int Network = 8;

    /// <summary>SSD/NVMe и неизвестный — <c>min(ProcessorCount, 16)</c>; HDD — 2; сеть — 8.</summary>
    public static int For(StorageKind kind, int processorCount) => kind switch
    {
        StorageKind.Hdd => Hdd,
        StorageKind.Network => Network,
        _ => Math.Clamp(processorCount, 1, MaxLocal),
    };
}
