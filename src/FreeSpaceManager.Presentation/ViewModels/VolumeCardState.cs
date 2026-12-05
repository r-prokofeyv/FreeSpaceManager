namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Volume card state (FR-SCAN-01 AC1).</summary>
public enum VolumeCardState
{
    Loading = 0,
    Ready = 1,

    /// <summary>Did not respond within 3 s — "not responding".</summary>
    NotResponding = 2,

    /// <summary>Not ready (no media, error) — "unavailable".</summary>
    Unavailable = 3,
}
