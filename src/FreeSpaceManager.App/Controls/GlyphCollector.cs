using System.Numerics;

using Microsoft.Graphics.Canvas.Text;

namespace FreeSpaceManager.App.Controls;

/// <summary>
/// Receives the glyph runs DirectWrite shaped for a <see cref="CanvasTextLayout"/> (kerning, ligatures, right-to-left runs) and
/// keeps every glyph with its position, so that a label can be bent along an arc glyph by glyph (FR-VIZ-06).
/// </summary>
internal sealed partial class GlyphCollector : ICanvasTextRenderer
{
    public List<PlacedGlyph> Glyphs { get; } = [];

    public float Dpi => 96;

    public bool PixelSnappingDisabled => true;

    public Matrix3x2 Transform => Matrix3x2.Identity;

    /// <summary>Leftmost glyph edge (0 without glyphs).</summary>
    public float Left => Glyphs.Count == 0 ? 0 : _left;

    /// <summary>Rightmost glyph edge (0 without glyphs).</summary>
    public float Right => Glyphs.Count == 0 ? 0 : _right;

    private float _left = float.MaxValue;
    private float _right = float.MinValue;

    /// <summary>Forgets the glyphs of the previous line, so one collector serves all labels of a scene.</summary>
    public void Clear()
    {
        Glyphs.Clear();
        _left = float.MaxValue;
        _right = float.MinValue;
    }

    public void DrawGlyphRun(
        Vector2 point,
        CanvasFontFace fontFace,
        float fontSize,
        CanvasGlyph[] glyphs,
        bool isSideways,
        uint bidiLevel,
        object brush,
        CanvasTextMeasuringMode measuringMode,
        string localeName,
        string textString,
        int[] clusterMapIndices,
        uint characterIndex,
        CanvasGlyphOrientation glyphOrientation)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        bool rightToLeft = (bidiLevel & 1) != 0;
        float x = point.X;
        foreach (var glyph in glyphs)
        {
            // A right-to-left run starts at its right edge and goes left (DirectWrite).
            float left = rightToLeft ? x - glyph.Advance : x;
            Glyphs.Add(new PlacedGlyph(fontFace, fontSize, glyph, left, isSideways, bidiLevel));
            _left = Math.Min(_left, left);
            _right = Math.Max(_right, left + glyph.Advance);
            x = rightToLeft ? x - glyph.Advance : x + glyph.Advance;
        }
    }

    public void DrawStrikethrough(
        Vector2 point, float strikethroughWidth, float strikethroughThickness, float strikethroughOffset, CanvasTextDirection textDirection,
        object brush, CanvasTextMeasuringMode textMeasuringMode, string localeName, CanvasGlyphOrientation glyphOrientation)
    {
        // Labels have no strikethrough.
    }

    public void DrawUnderline(
        Vector2 point, float underlineWidth, float underlineThickness, float underlineOffset, float runHeight, CanvasTextDirection textDirection,
        object brush, CanvasTextMeasuringMode textMeasuringMode, string localeName, CanvasGlyphOrientation glyphOrientation)
    {
        // Labels have no underline.
    }

    public void DrawInlineObject(Vector2 point, ICanvasTextInlineObject inlineObject, bool isSideways, bool isRightToLeft, object brush, CanvasGlyphOrientation glyphOrientation)
    {
        // Labels have no inline objects.
    }
}
