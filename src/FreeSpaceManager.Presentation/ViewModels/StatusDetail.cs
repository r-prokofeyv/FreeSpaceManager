using FreeSpaceManager.Core.Formatting;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// Left part of the status bar (UX-02): "Under cursor" while the pointer is over a segment or a row, otherwise "Selected".
/// </summary>
/// <param name="Label">"Under cursor" or "Selected"; empty — nothing to show.</param>
/// <param name="Name">Full path of one item; "N items" for several; "N small items" for the chart aggregate.</param>
/// <param name="Details">"size · N files · date" of one item, the total size of several.</param>
public sealed record StatusDetail(string Label, string Name, string Details)
{
    private const int MaxNameChars = 80;

    public static StatusDetail None { get; } = new(string.Empty, string.Empty, string.Empty);

    /// <summary><see cref="Name"/> with a middle ellipsis; the full one goes to the tooltip (UX-10).</summary>
    public string ShortName => DisplayFormat.MiddleEllipsis(Name, MaxNameChars);
}
