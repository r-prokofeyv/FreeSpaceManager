namespace FreeSpaceManager.Core.Settings;

/// <summary>Window and panels in DIP (effective pixels), FR-SET-01.</summary>
/// <remarks>Properties with <c>set</c>, not <c>init</c>: otherwise System.Text.Json source-gen does not apply defaults for missing fields.
/// The position is physical desktop coordinates divided by the scale of the window's monitor (see <see cref="Windowing.WindowPlacement"/>).</remarks>
public sealed record WindowSettings
{
    public const double DefaultTreePaneWidth = 280;
    public const double DefaultDetailsPaneWidth = 360;

    public double X { get; set; }

    public double Y { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }

    public bool IsMaximized { get; set; }

    public double TreePaneWidth { get; set; } = DefaultTreePaneWidth;

    public double DetailsPaneWidth { get; set; } = DefaultDetailsPaneWidth;
}
