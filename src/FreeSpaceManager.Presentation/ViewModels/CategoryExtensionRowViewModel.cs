using FreeSpaceManager.Core.Formatting;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// An extension inside an expanded category (UX-07): "‹.ext› · N files · average X", size and a bar — its share of the
/// category. A click opens "Files" of the extension.
/// </summary>
public sealed class CategoryExtensionRowViewModel
{
    internal CategoryExtensionRowViewModel(ExtensionRowViewModel source, long categorySize)
    {
        Source = source;
        Fraction = DisplayFormat.Fraction(source.Size, categorySize);
    }

    public ExtensionRowViewModel Source { get; }

    public int ExtensionId => Source.ExtensionId;

    public string Extension => Source.Extension;

    public string DetailText => " · " + Source.DetailText;

    public string SizeText => Source.SizeText;

    public double Fraction { get; }

    public uint Color => Source.Color;

    public string ToolTip => Extension + DetailText;

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Extension + ", " + SizeText + ", " + Source.DetailText;
}
