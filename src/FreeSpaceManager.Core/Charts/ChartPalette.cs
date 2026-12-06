namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// Sunburst colors, 0xAARRGGBB (ARC-09, FR-VIZ-05 "by branch"). Provisional: the exact palettes, the "by type" and "by age"
/// schemes and High Contrast come with item I5.4 and the owner's approval.
/// Ring-1 folders take the Okabe-Ito colors (color-blind safe; black left out — it disappears on a dark background) in size
/// order; from the 8th folder the colors repeat with a lightness shift; deeper rings fade toward the background; files are
/// neutral gray; "N small items" — semi-transparent gray with hatching; unaccounted space — dark gray (UX-06).
/// </summary>
public sealed class ChartPalette
{
    private static readonly uint[] OkabeIto =
    [
        0xFFE69F00, // orange
        0xFF56B4E9, // sky blue
        0xFF009E73, // bluish green
        0xFFF0E442, // yellow
        0xFF0072B2, // blue
        0xFFD55E00, // vermillion
        0xFFCC79A7, // reddish purple
    ];

    private readonly uint _fade;
    private readonly uint _file;

    private ChartPalette(uint fade, uint file, uint smallItems, uint hatch, uint unaccounted, uint outline)
    {
        _fade = fade;
        _file = file;
        SmallItems = smallItems;
        Hatch = hatch;
        Unaccounted = unaccounted;
        Outline = outline;
    }

    public static ChartPalette Light { get; } = new(0xFFFFFFFF, 0xFFB4B4B4, 0x80808080, 0x50000000, 0xFF5A5A5A, 0xFF606060)
    {
        HoverVeil = 0x59FFFFFF,
        HoverOutline = 0xE6000000,
    };

    public static ChartPalette Dark { get; } = new(0xFF202020, 0xFF6A6A6A, 0x80808080, 0x60FFFFFF, 0xFF3C3C3C, 0xFFB0B0B0)
    {
        HoverVeil = 0x40FFFFFF,
        HoverOutline = 0xF0FFFFFF,
    };

    /// <summary>"N small items" fill (UX-06: 50% gray).</summary>
    public uint SmallItems { get; }

    /// <summary>Hatching lines over <see cref="SmallItems"/>.</summary>
    public uint Hatch { get; }

    /// <summary>"System / unaccounted" (UX-06: dark gray).</summary>
    public uint Unaccounted { get; }

    /// <summary>Dashed outline of incomplete and not-downloaded cloud folders (UX-06).</summary>
    public uint Outline { get; }

    /// <summary>Veil over the hovered segment (FR-VIZ-03): lighter on both themes.</summary>
    public uint HoverVeil { get; private init; }

    /// <summary>Outline of the hovered segment and of its path to the center (FR-VIZ-03): the text color of the theme.</summary>
    public uint HoverOutline { get; private init; }

    public static ChartPalette For(bool dark) => dark ? Dark : Light;

    /// <summary>Fill of <paramref name="segment"/>.</summary>
    public uint Fill(in SunburstSegment segment)
    {
        double depth = Math.Min(0.12 * (segment.Ring - 1), 0.6);
        return segment.Kind switch
        {
            SegmentKind.SmallItems => SmallItems,
            SegmentKind.Unaccounted => Unaccounted,
            SegmentKind.Folder when segment.Branch >= 0 => BranchColor(segment.Branch, depth),
            _ => Mix(_file, _fade, depth / 2),
        };
    }

    /// <summary>Black or white, whichever reads better on <paramref name="fill"/> (labels, FR-VIZ-06).</summary>
    public uint TextOn(uint fill)
    {
        uint opaque = Mix(_fade, fill | 0xFF000000, ((fill >> 24) & 0xFF) / 255.0);
        double r = ((opaque >> 16) & 0xFF) / 255.0;
        double g = ((opaque >> 8) & 0xFF) / 255.0;
        double b = (opaque & 0xFF) / 255.0;
        double luminance = (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
        return luminance > 0.5 ? 0xFF000000 : 0xFFFFFFFF;
    }

    private uint BranchColor(int branch, double depth)
    {
        uint color = OkabeIto[branch % OkabeIto.Length];
        double shift = (branch / OkabeIto.Length) % 2 != 0 ? 0.3 : 0;
        return Mix(color, _fade, Math.Min(depth + shift, 0.75));
    }

    /// <summary>Opaque mix: <paramref name="t"/> = 0 → <paramref name="a"/>, 1 → <paramref name="b"/>.</summary>
    private static uint Mix(uint a, uint b, double t)
    {
        static uint Channel(uint x, uint y, int shift, double t) =>
            (uint)Math.Round((((x >> shift) & 0xFF) * (1 - t)) + (((y >> shift) & 0xFF) * t), MidpointRounding.ToEven) << shift;

        return 0xFF000000 | Channel(a, b, 16, t) | Channel(a, b, 8, t) | Channel(a, b, 0, t);
    }
}
