namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>What Narrator says when the user changes the chart selection (FR-VIZ-07): "name, size".</summary>
public sealed class ChartAnnouncementEventArgs(string text) : EventArgs
{
    public string Text { get; } = text;
}
