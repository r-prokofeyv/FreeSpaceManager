namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// What is under the pointer (FR-VIZ-03): a chart segment (tooltip and status bar) or a list row (status bar only, UX-02).
/// </summary>
/// <param name="Title">Name, "N small items" or "System / unaccounted"; the scan root by its path (the tooltip).</param>
/// <param name="Details">"size · N files · date"; parts that do not apply are left out.</param>
/// <param name="Path">Full path for the status bar; <paramref name="Title"/> where there is no object on disk.</param>
public sealed record ChartHover(string Title, string Details, string Path);
