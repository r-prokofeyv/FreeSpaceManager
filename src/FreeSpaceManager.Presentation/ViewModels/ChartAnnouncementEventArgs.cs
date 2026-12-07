namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>What Narrator says when the chart selection moves by keys (FR-VIZ-07): "name, size".</summary>
public sealed class ChartAnnouncementEventArgs(string text) : EventArgs
{
    public string Text { get; } = text;
}
