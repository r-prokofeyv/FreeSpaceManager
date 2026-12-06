namespace FreeSpaceManager.Core.Charts;

/// <summary>Sunburst layout settings (FR-VIZ-01, FR-VIZ-02). The settings page comes in I6.1; until then — defaults.</summary>
/// <param name="Rings">Number of rings around the center: 3–8, default 5.</param>
/// <param name="MinAngle">Children below this angle (degrees) are merged into "N small items": 0.5–3, default 1.</param>
public sealed record SunburstOptions(int Rings = SunburstOptions.DefaultRings, double MinAngle = SunburstOptions.DefaultMinAngle)
{
    public const int DefaultRings = 5;
    public const int MinRings = 3;
    public const int MaxRings = 8;
    public const double DefaultMinAngle = 1.0;
    public const double MinMinAngle = 0.5;
    public const double MaxMinAngle = 3.0;

    public static SunburstOptions Default { get; } = new();

    /// <summary>The values brought into their allowed ranges.</summary>
    public SunburstOptions Clamped() =>
        new(Math.Clamp(Rings, MinRings, MaxRings), double.IsNaN(MinAngle) ? DefaultMinAngle : Math.Clamp(MinAngle, MinMinAngle, MaxMinAngle));
}
