namespace FreeSpaceManager.Core.Charts;

/// <summary>Color scheme of the sunburst (FR-VIZ-05).</summary>
public enum ChartScheme
{
    /// <summary>Ring-1 folders and everything inside them share a color (default).</summary>
    Branch = 0,

    /// <summary>File category colors (FR-LIST-03); a folder — its largest category, muted.</summary>
    Type = 1,

    /// <summary>A single-hue scale by modification date (<see cref="AgeScale"/>); a folder — its newest file.</summary>
    Age = 2,
}
