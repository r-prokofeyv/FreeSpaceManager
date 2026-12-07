using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>What a click or a key on the chart does outside it (FR-VIZ-04, FR-VIZ-02, UX-09): implemented by <see cref="ResultsViewModel"/>.</summary>
internal interface IChartHost
{
    /// <summary>A folder segment: it becomes the focus.</summary>
    void NavigateTo(NodeId id);

    /// <summary>The center: one level up.</summary>
    void GoUp();

    /// <summary>
    /// The chart selection changed (a file click, a right click, keys) or the chart got keyboard focus: the chart becomes the
    /// active pane, its selection — or the focus if there is none — is the target of the actions (UX-06).
    /// </summary>
    void ChartSelectionChanged();

    /// <summary>An "N small items" segment of <paramref name="folder"/>: "Contents" shows only those items.</summary>
    void ShowSmallItems(NodeId folder);

    /// <summary>Open a file (Enter, double click; FR-ACT-01, ADR-018 — with the cloud warning).</summary>
    Task OpenAsync(NodeId id);
}
