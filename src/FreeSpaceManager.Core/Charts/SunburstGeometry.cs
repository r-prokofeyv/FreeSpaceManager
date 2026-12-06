using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// Where the sunburst sits in its control (ARC-08): center point, center circle radius and ring width, in the control's
/// units (DIP). Ring <c>k</c> (1-based) spans [<see cref="InnerRadius"/>, <see cref="OuterRadius"/>].
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct SunburstGeometry(double CenterX, double CenterY, double CenterRadius, double RingWidth, int Rings)
{
    /// <summary>Free margin around the chart.</summary>
    public const double Padding = 8;

    /// <summary>Center circle share of the radius: the center holds name, size and file count (UX-06).</summary>
    public const double CenterShare = 0.3;

    public bool IsEmpty => RingWidth <= 0;

    public double Radius => CenterRadius + (Rings * RingWidth);

    /// <summary>Fits <paramref name="rings"/> rings into a <paramref name="width"/> × <paramref name="height"/> box.</summary>
    public static SunburstGeometry Fit(double width, double height, int rings)
    {
        double radius = (Math.Min(width, height) / 2) - Padding;
        if (!(radius > 0) || rings < 1)
        {
            return new SunburstGeometry(width / 2, height / 2, 0, 0, Math.Max(rings, 1));
        }

        double center = radius * CenterShare;
        return new SunburstGeometry(width / 2, height / 2, center, (radius - center) / rings, rings);
    }

    public double InnerRadius(int ring) => RadiusAt(ring - 1);

    public double OuterRadius(int ring) => RadiusAt(ring);

    /// <summary>Radius <paramref name="rings"/> ring widths out from the center circle; fractional during a zoom (FR-VIZ-04).</summary>
    public double RadiusAt(double rings) => CenterRadius + (rings * RingWidth);

    /// <summary>Point at <paramref name="angle"/> degrees (clockwise from 12 o'clock) and <paramref name="radius"/>.</summary>
    public (double X, double Y) PointAt(double angle, double radius)
    {
        double a = angle * Math.PI / 180;
        return (CenterX + (radius * Math.Sin(a)), CenterY - (radius * Math.Cos(a)));
    }
}
