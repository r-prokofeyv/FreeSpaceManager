namespace FreeSpaceManager.Core.Windowing;

/// <summary>Rectangle in physical desktop pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public PixelRect Intersect(PixelRect other)
    {
        int x = Math.Max(X, other.X);
        int y = Math.Max(Y, other.Y);
        int r = Math.Min(Right, other.Right);
        int b = Math.Min(Bottom, other.Bottom);
        return r <= x || b <= y ? default : new PixelRect(x, y, r - x, b - y);
    }
}

/// <summary>Window rectangle in DIP (effective pixels).</summary>
public readonly record struct DipRect(double X, double Y, double Width, double Height)
{
    public bool IsUsable => IsFinite && Width > 0 && Height > 0;

    private bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) && double.IsFinite(Height);
}

/// <summary>Monitor: work area (without the taskbar) and scale (1.0 = 96 DPI).</summary>
public sealed record MonitorArea(PixelRect WorkArea, double Scale, bool IsPrimary);

/// <summary>
/// Saving and restoring the window position in DIP (FR-SET-01, UX-02).
/// The position is stored as physical coordinates divided by the scale of the window's monitor; on restore, for each monitor
/// its scale is tried and the monitor where the window title bar ends up is chosen. A window that does not fall on any
/// monitor is moved to the primary one (centered in the work area).
/// </summary>
public static class WindowPlacement
{
    /// <summary>Minimum window width, DIP (UX-02).</summary>
    public const double MinWidth = 720;

    /// <summary>Minimum window height, DIP (UX-02).</summary>
    public const double MinHeight = 520;

    /// <summary>Height of the title bar strip used to check visibility (DIP).</summary>
    public const double TitleStrip = 32;

    /// <summary>Minimum visible width of the title bar strip (DIP) so the window can be dragged.</summary>
    public const double MinVisibleTitleWidth = 100;

    public static DipRect ToDip(PixelRect window, double scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        return new DipRect(window.X / scale, window.Y / scale, window.Width / scale, window.Height / scale);
    }

    /// <summary>Physical minimum window size for a monitor with scale <paramref name="scale"/> (UX-02).</summary>
    public static (int Width, int Height) MinSize(double scale) =>
        ((int)Math.Ceiling(MinWidth * scale), (int)Math.Ceiling(MinHeight * scale));

    /// <summary>
    /// Physical rectangle for a saved DIP rectangle, or <see langword="null"/> if the saved value
    /// is unusable or there are no monitors (then — the system default position).
    /// </summary>
    public static PixelRect? Restore(DipRect saved, IReadOnlyList<MonitorArea> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (!saved.IsUsable || monitors.Count == 0)
        {
            return null;
        }

        foreach (var monitor in monitors)
        {
            var candidate = ClampSize(Scale(saved, monitor.Scale), monitor);
            if (TitleVisibleOn(candidate, monitor))
            {
                return candidate;
            }
        }

        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        var size = ClampSize(Scale(saved, primary.Scale), primary);
        var area = primary.WorkArea;
        return new PixelRect(
            area.X + ((area.Width - size.Width) / 2),
            area.Y + ((area.Height - size.Height) / 2),
            size.Width,
            size.Height);
    }

    private static PixelRect Scale(DipRect r, double factor) =>
        new(
            (int)Math.Round(r.X * factor),
            (int)Math.Round(r.Y * factor),
            (int)Math.Round(r.Width * factor),
            (int)Math.Round(r.Height * factor));

    /// <summary>No less than the UX-02 minimum and no more than the monitor work area.</summary>
    private static PixelRect ClampSize(PixelRect r, MonitorArea monitor)
    {
        var (minW, minH) = MinSize(monitor.Scale);
        int width = Math.Min(Math.Max(r.Width, minW), Math.Max(monitor.WorkArea.Width, 1));
        int height = Math.Min(Math.Max(r.Height, minH), Math.Max(monitor.WorkArea.Height, 1));
        return r with { Width = width, Height = height };
    }

    /// <summary>The title bar strip is visible on the monitor enough to drag the window, and does not go above the work area.</summary>
    private static bool TitleVisibleOn(PixelRect window, MonitorArea monitor)
    {
        var strip = new PixelRect(window.X, window.Y, window.Width, Math.Max(1, (int)Math.Round(TitleStrip * monitor.Scale)));
        var visible = strip.Intersect(monitor.WorkArea);
        double needed = Math.Min(window.Width, MinVisibleTitleWidth * monitor.Scale);
        return visible.Width >= needed && visible.Height > 0 && window.Y >= monitor.WorkArea.Y;
    }
}
