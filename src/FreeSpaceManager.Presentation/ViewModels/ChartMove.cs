namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>An arrow key on the chart (UX-09).</summary>
public enum ChartMove
{
    /// <summary>←: the previous segment on the ring.</summary>
    Previous = 0,

    /// <summary>→: the next segment on the ring.</summary>
    Next = 1,

    /// <summary>↑: the parent folder; from ring 1 — the focus itself (no selection).</summary>
    Parent = 2,

    /// <summary>↓: the first child of a folder.</summary>
    Child = 3,
}
