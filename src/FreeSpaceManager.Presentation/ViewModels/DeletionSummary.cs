namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>What deletion changed in the model (for the message, ADR-010).</summary>
internal sealed record DeletionSummary(int Recycled, int Destroyed, int NotDeleted, long RecycledBytes, long DestroyedBytes);
