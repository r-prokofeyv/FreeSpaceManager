using System.Runtime.InteropServices;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// One segment of a <see cref="SunburstLayout"/> (ARC-08). Angles are in degrees, clockwise from 12 o'clock.
/// </summary>
/// <param name="Node">The node; <see cref="NodeId.None"/> for <see cref="SegmentKind.SmallItems"/>.</param>
/// <param name="Parent">The folder whose arc this segment divides (the focus for ring 1).</param>
/// <param name="Ring">1 — children of the focus, 2 — grandchildren, …</param>
/// <param name="StartAngle">Start angle, [0, 360).</param>
/// <param name="Sweep">Angular size, (0, 360].</param>
/// <param name="Size">Size in the layout's <see cref="SizeMode"/>; for small items — their sum.</param>
/// <param name="Kind">Folder, file, small items or unaccounted space.</param>
/// <param name="Branch">Index of the ring-1 folder the segment belongs to (color by branch, FR-VIZ-05); -1 — none.</param>
/// <param name="ItemCount">Number of merged items for <see cref="SegmentKind.SmallItems"/>; otherwise 1.</param>
/// <param name="Traits">Model flags of the node (incomplete, cloud — drawn with an outline, UX-06).</param>
/// <param name="Name">Node name; <see langword="null"/> for small items (the label is localized by the UI).</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct SunburstSegment(
    NodeId Node,
    NodeId Parent,
    int Ring,
    double StartAngle,
    double Sweep,
    long Size,
    SegmentKind Kind,
    int Branch,
    int ItemCount,
    NodeTraits Traits,
    string? Name)
{
    /// <summary>
    /// "By type" color key (FR-VIZ-05): a file's category, a folder's largest category by size; <see langword="null"/> — none
    /// or not computed (<see cref="SunburstLayout.HasColorKeys"/>).
    /// </summary>
    public FileCategory? Category { get; init; }

    /// <summary>
    /// "By age" color key (FR-VIZ-05, <see cref="AgeScale"/>): of a file's date, of a folder's newest file (its own date if it
    /// has none); <see langword="null"/> — no date or not computed.
    /// </summary>
    public int? AgeStep { get; init; }

    public double EndAngle => StartAngle + Sweep;

    /// <summary>The segment covers the whole circle (a single child, FR-MODEL-02).</summary>
    public bool IsFullCircle => Sweep >= 360 - SunburstLayout.AngleEpsilon;
}
