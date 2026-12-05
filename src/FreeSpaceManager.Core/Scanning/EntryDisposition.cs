namespace FreeSpaceManager.Core.Scanning;

/// <summary>What to do with a directory entry.</summary>
public enum EntryDisposition
{
    /// <summary>File — a leaf; sizes from the directory entry.</summary>
    FileLeaf = 0,

    /// <summary>Directory — traverse.</summary>
    Traverse = 1,

    /// <summary>Link directory (name surrogate) — do not traverse; a 0 B leaf.</summary>
    LinkNotFollowed = 2,

    /// <summary>Not-downloaded cloud directory with the setting on — a leaf with unknown size.</summary>
    CloudNotLoaded = 3,
}
