namespace FreeSpaceManager.Core.Scanning;

/// <summary>Media type — determines the degree of parallelism (ARC-06).</summary>
public enum StorageKind
{
    Unknown = 0,
    Ssd = 1,
    Hdd = 2,
    Network = 3,
    Removable = 4,
}
