namespace FreeSpaceManager.Presentation.Services;

/// <summary>Clipboard (FR-ACT-03). Implemented in App — <c>Windows.ApplicationModel.DataTransfer.Clipboard</c>.</summary>
public interface IClipboard
{
    /// <returns><see langword="false"/> if the clipboard is held by another program.</returns>
    bool TrySetText(string text);
}
