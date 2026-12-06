using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>What a click on the chart does outside it (FR-VIZ-04, FR-VIZ-02): implemented by <see cref="ResultsViewModel"/>.</summary>
internal interface IChartHost
{
    /// <summary>A folder segment: it becomes the focus.</summary>
    void NavigateTo(NodeId id);

    /// <summary>The center: one level up.</summary>
    void GoUp();

    /// <summary>A file segment was selected: the chart becomes the active pane (UX-06).</summary>
    void ChartSelectionChanged();

    /// <summary>An "N small items" segment of <paramref name="folder"/>: "Contents" shows only those items.</summary>
    void ShowSmallItems(NodeId folder);
}
