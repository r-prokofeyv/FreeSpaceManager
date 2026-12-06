namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// Point → segment (ARC-08, FR-VIZ-03 AC1): polar coordinates → ring → binary search by start angle. No allocations;
/// ARC-16: ≤ 0.1 ms.
/// </summary>
public static class SunburstHitTest
{
    /// <summary>Nothing under the point.</summary>
    public const int None = -1;

    /// <summary>The center circle (the focus).</summary>
    public const int Center = -2;

    /// <summary>Index of the segment of <paramref name="layout"/> under (<paramref name="x"/>, <paramref name="y"/>), <see cref="Center"/> or <see cref="None"/>.</summary>
    public static int Find(SunburstLayout layout, in SunburstGeometry geometry, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (geometry.IsEmpty)
        {
            return None;
        }

        double dx = x - geometry.CenterX;
        double dy = y - geometry.CenterY;
        double distance = Math.Sqrt((dx * dx) + (dy * dy));
        if (distance < geometry.CenterRadius)
        {
            return Center;
        }

        int ring = (int)Math.Floor((distance - geometry.CenterRadius) / geometry.RingWidth) + 1;
        if (ring > geometry.Rings || ring > layout.RingCount)
        {
            return None;
        }

        return FindInRing(layout, ring, AngleOf(dx, dy));
    }

    /// <summary>Angle in degrees, clockwise from 12 o'clock, [0, 360), of a vector in screen coordinates (y down).</summary>
    public static double AngleOf(double dx, double dy)
    {
        double angle = Math.Atan2(dx, -dy) * 180 / Math.PI;
        return angle < 0 ? angle + 360 : angle;
    }

    /// <summary>Index of the segment of <paramref name="ring"/> that contains <paramref name="angle"/>, or <see cref="None"/>.</summary>
    internal static int FindInRing(SunburstLayout layout, int ring, double angle)
    {
        var segments = layout.Ring(ring);
        int lo = 0;
        int hi = segments.Length - 1;
        int found = -1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) / 2);
            if (segments[mid].StartAngle <= angle)
            {
                found = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return found >= 0 && angle < segments[found].EndAngle ? layout.RingStart(ring) + found : None;
    }
}
