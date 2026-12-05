namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Access error in the list from the status bar (FR-SCAN-05).</summary>
public sealed record ScanErrorItem(string Path, string Message);
