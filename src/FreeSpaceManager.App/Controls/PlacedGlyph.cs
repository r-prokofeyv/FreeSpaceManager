using Microsoft.Graphics.Canvas.Text;

namespace FreeSpaceManager.App.Controls;

/// <summary>One shaped glyph of a text line: its left edge and advance along the baseline (DIP).</summary>
internal readonly record struct PlacedGlyph(CanvasFontFace Face, float FontSize, CanvasGlyph Glyph, float Left, bool IsSideways, uint BidiLevel);
