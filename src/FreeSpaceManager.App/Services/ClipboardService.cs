using FreeSpaceManager.Presentation.Services;

using Windows.ApplicationModel.DataTransfer;

namespace FreeSpaceManager.App.Services;

/// <summary>Clipboard (FR-ACT-03): the text is kept after the program closes (<c>Flush</c>).</summary>
internal sealed class ClipboardService : IClipboard
{
    public bool TrySetText(string text)
    {
        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        package.SetText(text);
        try
        {
            Clipboard.SetContent(package);
            Clipboard.Flush();
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return false; // clipboard is held by another program
        }
    }
}
