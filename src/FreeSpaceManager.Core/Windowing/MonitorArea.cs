namespace FreeSpaceManager.Core.Windowing;

/// <summary>Monitor: work area (without the taskbar) and scale (1.0 = 96 DPI).</summary>
public sealed record MonitorArea(PixelRect WorkArea, double Scale, bool IsPrimary);
