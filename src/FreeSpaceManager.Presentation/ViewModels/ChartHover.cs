namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// What is under the chart pointer (FR-VIZ-03): the tooltip and the "Under cursor" card (UX-02).
/// </summary>
/// <param name="Title">Name, "N small items" or "System / unaccounted"; the scan root by its path.</param>
/// <param name="Details">"size · N files · date"; parts that do not apply are left out.</param>
/// <param name="Glyph">Icon as in the lists (UX-07).</param>
public sealed record ChartHover(string Title, string Details, string Glyph);
