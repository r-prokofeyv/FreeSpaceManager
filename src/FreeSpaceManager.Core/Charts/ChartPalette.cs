using FreeSpaceManager.Core.Categories;

namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// Sunburst colors, 0xAARRGGBB (ARC-09; FR-VIZ-05, UX-06 — values approved by the owner 2026-12-07).
/// By branch: ring-1 folders take the Okabe-Ito colors without black (color-blind safe) in the order that keeps neighbors
/// apart under all three color vision deficiencies; from the 8th folder the colors repeat shifted 30% toward the background;
/// deeper rings fade toward the background; files are neutral gray. By type: file category colors (<c>categories.json</c>,
/// ARC-10); a folder — its largest category, muted 45% toward the background. By age: a single-hue blue scale
/// (<see cref="AgeScale"/>), the oldest step has the most contrast with the background. No key — the file gray.
/// "N small items" — semi-transparent gray with hatching; unaccounted space — dark gray (UX-06).
/// High Contrast (<see cref="HighContrast"/>): system colors only, every scheme looks the same — segments in the window
/// color with an outline in the text color.
/// </summary>
public sealed class ChartPalette
{
    private const uint Black = 0xFF000000;
    private const uint White = 0xFFFFFFFF;

    /// <summary>Folder fill in the "by type" scheme: the category color mixed this much toward the background.</summary>
    private const double FolderMute = 0.45;

    private static readonly uint[] Branches =
    [
        0xFF0072B2, // blue
        0xFFE69F00, // orange
        0xFF009E73, // bluish green
        0xFF56B4E9, // sky blue
        0xFFD55E00, // vermillion
        0xFFCC79A7, // reddish purple
        0xFFF0E442, // yellow: last, it is the least visible on white
    ];

    private static readonly uint[] CategoryColors = [.. Enum.GetValues<FileCategory>().Select(FileCategoryClassifier.Default.GetColor)];

    private ChartPalette()
    {
    }

    public static ChartPalette Light { get; } = new()
    {
        Background = White,
        Text = Black,
        FadeStep = 0.12,
        FadeMax = 0.6,
        File = 0xFFB4B4B4,
        SmallItems = 0x80808080,
        Hatch = 0x50000000,
        Unaccounted = 0xFF5A5A5A,
        Outline = 0xFF606060,
        HoverVeil = 0x59FFFFFF,
        HoverOutline = 0xE6000000,
        Selection = Black,
        Ages = [0xFFDBE9FC, 0xFFB4D0F5, 0xFF8AB4EA, 0xFF5D94DA, 0xFF3072C1, 0xFF0051A0],
    };

    public static ChartPalette Dark { get; } = new()
    {
        Background = 0xFF202020,
        Text = White,
        FadeStep = 0.10,
        FadeMax = 0.5,
        File = 0xFF777777,
        SmallItems = 0x80808080,
        Hatch = 0x60FFFFFF,
        Unaccounted = 0xFF484848,
        Outline = 0xFFB0B0B0,
        HoverVeil = 0x40FFFFFF,
        HoverOutline = 0xF0FFFFFF,
        Selection = White,
        Ages = [0xFF2B3E57, 0xFF385984, 0xFF4A76AE, 0xFF6598D8, 0xFF8CBAF7, 0xFFC3DDFF],
    };

    /// <summary>Behind the chart; the color deeper rings fade toward.</summary>
    public uint Background { get; private init; }

    /// <summary>The theme text color: labels in High Contrast, segment outlines in High Contrast.</summary>
    public uint Text { get; private init; }

    /// <summary>"N small items" fill (UX-06: 50% gray).</summary>
    public uint SmallItems { get; private init; }

    /// <summary>Hatching lines over <see cref="SmallItems"/>.</summary>
    public uint Hatch { get; private init; }

    /// <summary>"System / unaccounted" (UX-06: dark gray).</summary>
    public uint Unaccounted { get; private init; }

    /// <summary>Dashed outline of incomplete, not-downloaded cloud and unaccounted segments (UX-06).</summary>
    public uint Outline { get; private init; }

    /// <summary>Veil over the hovered segment (FR-VIZ-03): lighter on both themes; none in High Contrast.</summary>
    public uint HoverVeil { get; private init; }

    /// <summary>Outline of the hovered segment and of its path to the center (FR-VIZ-03): the text color; High Contrast — the selection color.</summary>
    public uint HoverOutline { get; private init; }

    /// <summary>
    /// Outer outline of the selected file (FR-VIZ-04, UX-06): 3 DIP in the text color; High Contrast — the selection color. An
    /// inner 1 DIP line in <see cref="Background"/> keeps it visible on any fill.
    /// </summary>
    public uint Selection { get; private init; }

    /// <summary>High Contrast: system colors, segment outlines (<see cref="Text"/>), no scheme colors.</summary>
    public bool IsHighContrast { get; private init; }

    private double FadeStep { get; init; }

    private double FadeMax { get; init; }

    private uint File { get; init; }

    private uint[] Ages { get; init; } = [];

    public static ChartPalette For(bool dark) => dark ? Dark : Light;

    /// <summary>
    /// High Contrast palette from the system colors (UX-06): <paramref name="window"/> — segments and the background;
    /// <paramref name="windowText"/> — outlines, labels, hatching; <paramref name="grayText"/> — dashed outlines;
    /// <paramref name="highlight"/> — hover and selection.
    /// </summary>
    public static ChartPalette HighContrast(uint window, uint windowText, uint grayText, uint highlight) => new()
    {
        Background = window,
        Text = windowText,
        File = window,
        SmallItems = window,
        Hatch = windowText,
        Unaccounted = window,
        Outline = grayText,
        HoverVeil = 0,
        HoverOutline = highlight,
        Selection = highlight,
        IsHighContrast = true,
    };

    /// <summary>Fill of <paramref name="segment"/> in <paramref name="scheme"/>.</summary>
    public uint Fill(in SunburstSegment segment, ChartScheme scheme = ChartScheme.Branch)
    {
        if (IsHighContrast)
        {
            return Background;
        }

        return segment.Kind switch
        {
            SegmentKind.SmallItems => SmallItems,
            SegmentKind.Unaccounted => Unaccounted,
            _ => scheme switch
            {
                ChartScheme.Type => TypeFill(segment),
                ChartScheme.Age => segment.AgeStep is { } step ? Ages[Math.Clamp(step, 0, Ages.Length - 1)] : File,
                _ => BranchFill(segment),
            },
        };
    }

    /// <summary>A file — its category color, a folder — its largest category muted; no key (an empty or not-downloaded folder) — gray.</summary>
    private uint TypeFill(in SunburstSegment segment)
    {
        if (segment.Category is not { } category)
        {
            return File;
        }

        uint color = CategoryColors[(int)category];
        return segment.Kind == SegmentKind.Folder ? Mix(color, Background, FolderMute) : color;
    }

    private uint BranchFill(in SunburstSegment segment)
    {
        double depth = Math.Min(FadeStep * (segment.Ring - 1), FadeMax);
        return segment.Kind == SegmentKind.Folder && segment.Branch >= 0 ? BranchColor(segment.Branch, depth) : Mix(File, Background, depth / 2);
    }

    /// <summary>
    /// Label color on <paramref name="fill"/> (FR-VIZ-06): black or white, whichever has the higher contrast (WCAG relative
    /// luminance; a translucent fill is taken over the background); High Contrast — <see cref="Text"/>.
    /// </summary>
    public uint TextOn(uint fill)
    {
        if (IsHighContrast)
        {
            return Text;
        }

        uint opaque = Mix(Background, fill | 0xFF000000, ((fill >> 24) & 0xFF) / 255.0);
        double luminance = (0.2126 * Linear(opaque >> 16)) + (0.7152 * Linear(opaque >> 8)) + (0.0722 * Linear(opaque));

        // Contrast with black (L + 0.05) / 0.05 equals contrast with white 1.05 / (L + 0.05) at L ≈ 0.179.
        return (luminance + 0.05) * (luminance + 0.05) >= 0.05 * 1.05 ? Black : White;
    }

    private uint BranchColor(int branch, double depth)
    {
        uint color = Branches[branch % Branches.Length];
        double shift = (branch / Branches.Length) % 2 != 0 ? 0.3 : 0;
        return Mix(color, Background, Math.Min(depth + shift, 0.75));
    }

    /// <summary>sRGB channel (the low byte of <paramref name="channel"/>) → linear light.</summary>
    private static double Linear(uint channel)
    {
        double c = (channel & 0xFF) / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    /// <summary>Opaque mix: <paramref name="t"/> = 0 → <paramref name="a"/>, 1 → <paramref name="b"/>.</summary>
    private static uint Mix(uint a, uint b, double t)
    {
        static uint Channel(uint x, uint y, int shift, double t) =>
            (uint)Math.Round((((x >> shift) & 0xFF) * (1 - t)) + (((y >> shift) & 0xFF) * t), MidpointRounding.ToEven) << shift;

        return 0xFF000000 | Channel(a, b, 16, t) | Channel(a, b, 8, t) | Channel(a, b, 0, t);
    }
}
