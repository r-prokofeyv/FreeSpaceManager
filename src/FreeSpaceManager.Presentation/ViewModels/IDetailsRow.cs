namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// A two-line row of the Details pane (UX-07), the same in every tab: tile, name and size, details and a right value, share
/// bar. Change notifications are for <see cref="ChevronGlyph"/>, which an expanding
/// category changes. App paints the tile and the bar: with <see cref="TileColor"/>, or with the color of the node's chart segment.
/// </summary>
public interface IDetailsRow : System.ComponentModel.INotifyPropertyChanged
{
    /// <summary>Glyph of the tile (Segoe Fluent Icons): the kind, or the category; "" when the tile shows text.</summary>
    string Glyph { get; }

    /// <summary>Text of the tile ("Extensions": the extension); "" when it shows a glyph.</summary>
    string TileText { get; }

    string Name { get; }

    string SizeText { get; }

    /// <summary>Second line; its end is trimmed first. A long path keeps its end in <see cref="DetailTail"/>.</summary>
    string DetailText { get; }

    /// <summary>The end of the second line, never trimmed (middle ellipsis, UX-10); "" — none.</summary>
    string DetailTail { get; }

    string RightText { get; }

    /// <summary>Share bar, 0…1.</summary>
    double Fraction { get; }

    string ToolTip { get; }

    /// <summary>The click affordance on the right ("" — none).</summary>
    string ChevronGlyph { get; }

    /// <summary>Category color, 0xAARRGGBB; <see langword="null"/> — the color is the node's chart segment ("Contents").</summary>
    uint? TileColor { get; }
}
