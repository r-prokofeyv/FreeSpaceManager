namespace FreeSpaceManager.Core.Shell;

/// <summary>What happened to an object after deletion "as in File Explorer" (FR-ACT-06, ARC-11).</summary>
public enum DeleteOutcome
{
    /// <summary>Still on disk: the user said "No"/"Skip"/"Cancel" in a Windows window, or Windows could not delete it.</summary>
    NotDeleted = 0,

    /// <summary>Moved to the Recycle Bin.</summary>
    Recycled = 1,

    /// <summary>Deleted permanently (the user agreed in the Windows window "Delete permanently?").</summary>
    Destroyed = 2,

    /// <summary>Gone from disk, but Windows did not report it (for example, removed by another program meanwhile).</summary>
    Missing = 3,
}
