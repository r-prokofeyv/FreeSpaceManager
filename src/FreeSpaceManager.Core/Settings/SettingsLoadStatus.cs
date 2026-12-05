namespace FreeSpaceManager.Core.Settings;

/// <summary>How settings loading ended.</summary>
public enum SettingsLoadStatus
{
    /// <summary>File read.</summary>
    Loaded = 0,

    /// <summary>No file — defaults.</summary>
    Missing = 1,

    /// <summary>File corrupted: renamed to <c>settings.json.bak</c>, defaults loaded (FR-SET-03, show an InfoBar).</summary>
    CorruptReset = 2,

    /// <summary>File not read due to an I/O error (locked, access denied) — defaults, the file is left untouched.</summary>
    ReadFailed = 3,
}
